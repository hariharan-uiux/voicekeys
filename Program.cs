using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Speech.Recognition;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace VoiceKeys
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            bool createdNew;
            using (Mutex mutex = new Mutex(true, "VoiceKeys.SingleInstance", out createdNew))
            {
                if (!createdNew)
                {
                    return;
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new TrayApp());
            }
        }
    }

    internal sealed class TrayApp : ApplicationContext
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunName = "VoiceKeys";
        private const string SettingKey = @"Software\VoiceKeys";

        private const byte VkMediaNext = 0xB0;
        private const byte VkMediaPrev = 0xB1;
        private const byte VkMediaStop = 0xB2;
        private const byte VkMediaPlayPause = 0xB3;
        private const byte VkVolumeMute = 0xAD;
        private const byte VkVolumeDown = 0xAE;
        private const byte VkVolumeUp = 0xAF;

        private const uint KeyEventExtended = 0x0001;
        private const uint KeyEventKeyUp = 0x0002;

        private readonly NotifyIcon _tray;
        private readonly ContextMenuStrip _menu;
        private readonly ToolStripMenuItem _listenItem;
        private readonly ToolStripMenuItem _wakeItem;
        private readonly ToolStripMenuItem _beepItem;
        private readonly ToolStripMenuItem _startupItem;
        private readonly ToolStripMenuItem _orbItem;

        private SpeechRecognitionEngine _engine;
        private RecognizerInfo _recognizer;
        private System.Windows.Forms.Timer _restartTimer;

        private bool _listening = true;
        private bool _requireWake = true;
        private bool _awake;
        private DateTime _awakeUntil = DateTime.MinValue;
        private bool _orbEnabled = true;
        private string _wakeWord = "computer";
        private bool _beep = true;
        private bool _micWarned;
        private bool _disposed;
        private string _last = "Starting";
        private string _engineLabel = "Starting";
        private string _lastHeard = "";
        private int _lastConfidence;
        private HudForm _hud;
        private int _hudRows = -1;
        private List<CustomAction> _custom = new List<CustomAction>();
        private readonly Control _marshal = new Control();
        private VoiceOrb _orb;
        private System.Windows.Forms.Timer _orbTimer;
        private string _orbCaption = "";
        private DateTime _orbShownAt = DateTime.MinValue;

        [DllImport("user32.dll")]
        private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

        [DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr hIcon);

        public TrayApp()
        {
            IntPtr unused = _marshal.Handle;
            LoadWakeWord();

            _tray = new NotifyIcon();
            _tray.Icon = CreateIcon();
            SetTrayText("Starting");
            _tray.Visible = true;

            _menu = new ContextMenuStrip();
            _menu.Renderer = new MonolithMenuRenderer();
            _menu.Font = Theme.Mono(9f, FontStyle.Regular);
            _menu.BackColor = Theme.Bg;
            _menu.ForeColor = Theme.Muted;
            _menu.ShowImageMargin = false;
            _menu.ShowCheckMargin = true;
            _menu.DropShadowEnabled = false;
            _menu.Padding = new Padding(0, 4, 0, 4);
            _menu.MinimumSize = new Size(248, 0);

            _listenItem = new ToolStripMenuItem("Listening");
            _listenItem.Checked = true;
            _listenItem.Click += delegate { SetListening(!_listening); };
            _menu.Items.Add(Style(_listenItem));

            _wakeItem = new ToolStripMenuItem("Require \"" + _wakeWord + "\"");
            _wakeItem.Checked = true;
            _wakeItem.Click += delegate
            {
                _requireWake = !_requireWake;
                _wakeItem.Checked = _requireWake;
                RebuildGrammar();
                SetTrayText(_requireWake ? "Wake word on" : "Wake word off");
            };
            _menu.Items.Add(Style(_wakeItem));

            _beepItem = new ToolStripMenuItem("Beep on command");
            _beepItem.Checked = true;
            _beepItem.Click += delegate
            {
                _beep = !_beep;
                _beepItem.Checked = _beep;
            };
            _menu.Items.Add(Style(_beepItem));

            _menu.Items.Add(new ToolStripSeparator());

            _startupItem = new ToolStripMenuItem("Start with Windows");
            _startupItem.Checked = IsStartupEnabled();
            _startupItem.Click += delegate
            {
                bool wanted = !_startupItem.Checked;
                if (SetStartup(wanted))
                {
                    _startupItem.Checked = wanted;
                }
            };
            _menu.Items.Add(Style(_startupItem));

            ToolStripMenuItem keywordItem = new ToolStripMenuItem("Set wake word...");
            keywordItem.Click += delegate { EditWakeWord(); };
            _menu.Items.Add(Style(keywordItem));

            _orbItem = new ToolStripMenuItem("Voice orb");
            _orbItem.Checked = true;
            _orbItem.Click += delegate
            {
                _orbEnabled = !_orbEnabled;
                _orbItem.Checked = _orbEnabled;
                if (!_orbEnabled)
                {
                    Ui(delegate
                    {
                        if (_orb != null)
                        {
                            _orb.FadeOut();
                        }
                    });
                }
            };
            _menu.Items.Add(Style(_orbItem));

            ToolStripMenuItem commandsItem = new ToolStripMenuItem("Command panel");
            commandsItem.Click += delegate { ShowHud(); };
            _menu.Items.Add(Style(commandsItem));

            ToolStripMenuItem reloadItem = new ToolStripMenuItem("Reload commands");
            reloadItem.Click += delegate
            {
                LoadCommands();
                RebuildGrammar();
                SetTrayText(_custom.Count + " custom commands");
            };
            _menu.Items.Add(Style(reloadItem));

            _menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem exitItem = new ToolStripMenuItem("Exit");
            exitItem.Click += delegate
            {
                Dispose();
                ExitThread();
            };
            _menu.Items.Add(Style(exitItem));

            _tray.ContextMenuStrip = _menu;
            _tray.DoubleClick += delegate { SetListening(!_listening); };

            SystemEvents.PowerModeChanged += OnPowerModeChanged;

            LoadCommands();
            StartEngine();
        }

        private void StartEngine()
        {
            try
            {
                ReadOnlyCollection<RecognizerInfo> installed = SpeechRecognitionEngine.InstalledRecognizers();
                if (installed == null || installed.Count == 0)
                {
                    _engineLabel = "NO RECOGNIZER";
                    SetTrayText("No speech recognizer");
                    _tray.ShowBalloonTip(8000, "VoiceKeys",
                        "Windows has no speech recognizer installed. Open Settings > Time & Language > Speech and add your language, then restart VoiceKeys.",
                        ToolTipIcon.Warning);
                    _listenItem.Enabled = false;
                    return;
                }

                _recognizer = PickRecognizer(installed);
                _engine = new SpeechRecognitionEngine(_recognizer);
                _engine.SetInputToDefaultAudioDevice();
                LoadGrammars();

                _engine.SpeechRecognized += OnSpeechRecognized;
                _engine.SpeechDetected += OnSpeechDetected;
                _engine.SpeechHypothesized += OnSpeechHypothesized;
                _engine.SpeechRecognitionRejected += OnSpeechRejected;
                _engine.RecognizeCompleted += OnRecognizeCompleted;
                _engine.AudioLevelUpdated += OnAudioLevelUpdated;

                _engine.RecognizeAsync(RecognizeMode.Multiple);
                _micWarned = false;
                _engineLabel = "SAPI " + _recognizer.Culture.Name.ToUpperInvariant();
                _wakeItem.Text = "Require \"" + _wakeWord + "\"";

                SetTrayText("Listening");

                if (_recognizer.Culture.TwoLetterISOLanguageName != "en")
                {
                    _tray.ShowBalloonTip(8000, "VoiceKeys",
                        "Windows is using the " + _recognizer.Culture.DisplayName +
                        " speech engine, but VoiceKeys commands are English. Install English speech in Windows Settings, then restart VoiceKeys.",
                        ToolTipIcon.Warning);
                }
                else
                {
                    _tray.ShowBalloonTip(4000, "VoiceKeys is listening",
                        _requireWake
                            ? "Say \"" + _wakeWord + " next\" or \"" + _wakeWord + " pause\"."
                            : "Say \"next\" or \"pause\".",
                        ToolTipIcon.Info);
                }
            }
            catch (Exception ex)
            {
                _engineLabel = "NO MIC INPUT";
                SetTrayText("Mic unavailable");
                if (!_micWarned)
                {
                    _micWarned = true;
                    _tray.ShowBalloonTip(8000, "VoiceKeys could not start",
                        "Check that a microphone is connected and allowed for desktop apps.\n\n" + ex.Message,
                        ToolTipIcon.Error);
                }
                ScheduleRestart(5000);
            }
        }

        private static RecognizerInfo PickRecognizer(ReadOnlyCollection<RecognizerInfo> installed)
        {
            RecognizerInfo best = null;

            foreach (RecognizerInfo info in installed)
            {
                if (string.Equals(info.Culture.Name, "en-US", StringComparison.OrdinalIgnoreCase))
                {
                    return info;
                }
            }

            foreach (RecognizerInfo info in installed)
            {
                if (string.Equals(info.Culture.TwoLetterISOLanguageName, "en", StringComparison.OrdinalIgnoreCase))
                {
                    best = info;
                    break;
                }
            }

            return best != null ? best : installed[0];
        }

        private Choices BuildCommandsChoice()
        {
            Choices commands = new Choices();

            Add(commands, "playpause", "play", "pause", "play pause", "resume", "continue");
            Add(commands, "next", "next track", "next song", "skip", "skip song", "skip track");
            Add(commands, "prev", "previous", "previous track", "previous song", "last song");
            Add(commands, "stop", "stop music", "stop the music", "stop playback");
            Add(commands, "volup", "volume up", "louder", "turn it up", "increase volume");
            Add(commands, "voldown", "volume down", "quieter", "turn it down", "decrease volume", "lower volume");
            Add(commands, "mute", "mute sound", "unmute", "toggle mute", "silence");

            for (int i = 0; i < _custom.Count; i++)
            {
                try
                {
                    commands.Add(new SemanticResultValue(_custom[i].Phrase, "__cmd" + i));
                }
                catch
                {
                    // A custom phrase that duplicates a built-in is skipped.
                }
            }

            return commands;
        }

        private static GrammarBuilder PhraseBuilder(string phrase)
        {
            GrammarBuilder gb = new GrammarBuilder();
            string[] words = (phrase ?? "").Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string w in words)
            {
                gb.Append(w);
            }
            return gb;
        }

        private void LoadGrammars()
        {
            Choices commands = BuildCommandsChoice();

            if (_requireWake)
            {
                // 1. Standalone Wake Word Grammar (e.g. "computer", "hey computer")
                Choices wakeChoices = new Choices();
                wakeChoices.Add(new SemanticResultValue(PhraseBuilder(_wakeWord), "wake:trigger"));
                wakeChoices.Add(new SemanticResultValue(PhraseBuilder("hey " + _wakeWord), "wake:trigger"));
                wakeChoices.Add(new SemanticResultValue(PhraseBuilder("ok " + _wakeWord), "wake:trigger"));

                GrammarBuilder wakeBuilder = new GrammarBuilder(wakeChoices);
                wakeBuilder.Culture = _recognizer.Culture;
                Grammar wakeGrammar = new Grammar(wakeBuilder);
                wakeGrammar.Name = "wake";
                _engine.LoadGrammar(wakeGrammar);

                // 2. One-shot combined grammar ("computer next", "hey computer open youtube")
                GrammarBuilder oneShotBuilder = new GrammarBuilder();
                oneShotBuilder.Culture = _recognizer.Culture;
                oneShotBuilder.Append(wakeChoices);
                oneShotBuilder.Append(commands);
                Grammar oneShotGrammar = new Grammar(oneShotBuilder);
                oneShotGrammar.Name = "oneshot";
                _engine.LoadGrammar(oneShotGrammar);
            }

            // 3. Command Grammar (matches commands directly when awake or when requireWake is false)
            GrammarBuilder cmdBuilder = new GrammarBuilder(commands);
            cmdBuilder.Culture = _recognizer.Culture;
            Grammar cmdGrammar = new Grammar(cmdBuilder);
            cmdGrammar.Name = "commands";
            _engine.LoadGrammar(cmdGrammar);
        }

        private static void Add(Choices choices, string value, params string[] phrases)
        {
            foreach (string phrase in phrases)
            {
                choices.Add(new SemanticResultValue(phrase, value));
            }
        }

        private void RebuildGrammar()
        {
            if (_engine == null)
            {
                return;
            }

            try
            {
                _engine.UnloadAllGrammars();
                LoadGrammars();
            }
            catch (Exception ex)
            {
                SetTrayText("Grammar error");
                _tray.ShowBalloonTip(5000, "VoiceKeys", ex.Message, ToolTipIcon.Error);
            }
        }

        private void OnAudioLevelUpdated(object sender, AudioLevelUpdatedEventArgs e)
        {
            if (_orb != null && !_orb.IsDisposed)
            {
                _orb.SetMicLevel(e.AudioLevel / 100f);
            }
        }

        private void OnSpeechRecognized(object sender, SpeechRecognizedEventArgs e)
        {
            if (!_listening || e.Result == null || e.Result.Semantics == null || e.Result.Semantics.Value == null)
            {
                return;
            }

            string val = Convert.ToString(e.Result.Semantics.Value);
            _lastHeard = e.Result.Text;
            _lastConfidence = (int)Math.Round(e.Result.Confidence * 100);

            // Filter out low confidence noise
            if (e.Result.Confidence < 0.35f)
            {
                SetTrayText("Heard \"" + e.Result.Text + "\" (unsure)");
                return;
            }

            // Case 1: Standalone Wake Word detected ("computer", "hey computer")
            if (val == "wake:trigger")
            {
                _awake = true;
                _awakeUntil = DateTime.Now.AddSeconds(8);
                SetTrayText("Listening for command...");
                if (_beep)
                {
                    try { System.Media.SystemSounds.Asterisk.Play(); } catch { }
                }
                OrbAsync(OrbState.Listening, _wakeWord, "SAY A COMMAND", 0);
                return;
            }

            // Case 2: A command was recognized
            bool allowed = !_requireWake || _awake || HasWakeWord(_lastHeard);
            if (!allowed)
            {
                // Wake word required, but not awake and no wake word spoken. Ignore false triggers.
                return;
            }

            _awake = false;
            _awakeUntil = DateTime.MinValue;

            OrbSequence(_lastHeard);
            Execute(val);
        }

        private void OnSpeechRejected(object sender, SpeechRecognitionRejectedEventArgs e)
        {
            if (_engine != null && _listening)
            {
                SetTrayText(_awake ? "Listening for command..." : "Listening");
            }

            if (_awake && DateTime.Now < _awakeUntil)
            {
                OrbAsync(OrbState.Failed, "", "NOT RECOGNIZED", 1100);
            }
        }

        private void OnSpeechDetected(object sender, SpeechDetectedEventArgs e)
        {
            if (!_listening)
            {
                return;
            }
            if (!_requireWake || _awake)
            {
                OrbAsync(OrbState.Speaking, "", "LISTENING...", 0);
            }
        }

        private void OnSpeechHypothesized(object sender, SpeechHypothesizedEventArgs e)
        {
            if (!_listening || e.Result == null)
            {
                return;
            }

            string text = (e.Result.Text ?? "").ToLowerInvariant().Trim();
            if (_awake && DateTime.Now < _awakeUntil)
            {
                OrbAsync(OrbState.Speaking, text, "LISTENING...", 0);
            }
            else if (HasWakeWord(text))
            {
                OrbAsync(OrbState.Listening, _wakeWord, "SAY A COMMAND", 0);
            }
        }

        private bool HasWakeWord(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return false;
            }
            return text.ToLowerInvariant().Contains(_wakeWord);
        }

        private void OrbAsync(OrbState state, string heard, string caption, int hold)
        {
            if (!_orbEnabled)
            {
                return;
            }

            _orbShownAt = DateTime.Now;
            Ui(delegate
            {
                if (_orb == null || _orb.IsDisposed)
                {
                    _orb = new VoiceOrb();
                }
                _orb.Present(state, heard, caption, hold);
            });
        }

        private void OrbSequence(string caption)
        {
            if (!_orbEnabled)
            {
                return;
            }

            _orbShownAt = DateTime.Now;
            _orbCaption = caption;

            Ui(delegate
            {
                if (_orb == null || _orb.IsDisposed)
                {
                    _orb = new VoiceOrb();
                }
                _orb.Present(OrbState.Processing, caption, "", 0);

                if (_orbTimer == null)
                {
                    _orbTimer = new System.Windows.Forms.Timer();
                    _orbTimer.Tick += delegate
                    {
                        _orbTimer.Stop();
                        if (_orb != null && !_orb.IsDisposed)
                        {
                            _orb.Present(OrbState.Done, _orbCaption, "COMMAND SENT", 1000);
                        }
                        _orbShownAt = DateTime.MinValue;
                    };
                }
                _orbTimer.Stop();
                _orbTimer.Interval = 420;
                _orbTimer.Start();
            });
        }

        private void Ui(Action action)
        {
            if (_marshal.InvokeRequired)
            {
                _marshal.BeginInvoke(action);
                return;
            }
            action();
        }

        private void EditWakeWord()
        {
            using (KeywordForm dialog = new KeywordForm(_wakeWord))
            {
                if (dialog.ShowDialog() == DialogResult.OK && dialog.Value != _wakeWord)
                {
                    SaveWakeWord(dialog.Value);
                }
            }
        }

        private void LoadWakeWord()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(SettingKey, false))
                {
                    if (key == null)
                    {
                        return;
                    }
                    string value = key.GetValue("WakeWord") as string;
                    if (!string.IsNullOrEmpty(value))
                    {
                        _wakeWord = value;
                    }
                }
            }
            catch
            {
            }
        }

        private void SaveWakeWord(string word)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(SettingKey))
                {
                    key.SetValue("WakeWord", word);
                }
            }
            catch (Exception ex)
            {
                _tray.ShowBalloonTip(6000, "VoiceKeys",
                    "Could not save the wake word.\n\n" + ex.Message, ToolTipIcon.Warning);
                return;
            }

            _wakeWord = word;
            _wakeItem.Text = "Require \"" + word + "\"";
            RebuildGrammar();
            SetTrayText("Wake word: " + word);
        }

        private void OnRecognizeCompleted(object sender, RecognizeCompletedEventArgs e)
        {
            if (_disposed)
            {
                return;
            }

            if (e.Error != null)
            {
                SetTrayText("Mic error");
                ScheduleRestart(3000);
            }
        }

        private void Execute(string command)
        {
            if (command != null && command.StartsWith("__cmd", StringComparison.Ordinal))
            {
                int index;
                if (int.TryParse(command.Substring(5), out index) && index >= 0 && index < _custom.Count)
                {
                    CustomAction custom = _custom[index];
                    try
                    {
                        ActionRunner.Run(custom);
                        Confirm(custom.Label);
                    }
                    catch (Exception ex)
                    {
                        SetTrayText("Command failed");
                        _tray.ShowBalloonTip(5000, "VoiceKeys",
                            "Could not run \"" + custom.Phrase + "\".\n\n" + ex.Message,
                            ToolTipIcon.Error);
                    }
                }
                return;
            }

            switch (command)
            {
                case "playpause":
                    Tap(VkMediaPlayPause);
                    Confirm("Play / Pause");
                    break;
                case "next":
                    Tap(VkMediaNext);
                    Confirm("Next track");
                    break;
                case "prev":
                    Tap(VkMediaPrev);
                    Confirm("Previous track");
                    break;
                case "stop":
                    Tap(VkMediaStop);
                    Confirm("Stop");
                    break;
                case "volup":
                    Tap(VkVolumeUp);
                    Confirm("Volume up");
                    break;
                case "voldown":
                    Tap(VkVolumeDown);
                    Confirm("Volume down");
                    break;
                case "mute":
                    Tap(VkVolumeMute);
                    Confirm("Mute");
                    break;
            }
        }

        private void Confirm(string label)
        {
            SetTrayText(label);

            if (!_beep)
            {
                return;
            }

            try
            {
                Console.Beep(1400, 45);
            }
            catch
            {
                // Some audio drivers do not expose the system beep.
            }
        }

        private static void Tap(byte virtualKey)
        {
            keybd_event(virtualKey, 0, KeyEventExtended, UIntPtr.Zero);
            keybd_event(virtualKey, 0, KeyEventExtended | KeyEventKeyUp, UIntPtr.Zero);
        }

        private void SetListening(bool listening)
        {
            _listening = listening;
            _listenItem.Checked = listening;
            SetTrayText(listening ? "Listening" : "Paused");

            if (_engine == null)
            {
                return;
            }

            try
            {
                if (listening)
                {
                    _engine.RecognizeAsync(RecognizeMode.Multiple);
                }
                else
                {
                    _engine.RecognizeAsyncCancel();
                }
            }
            catch
            {
                // Engine may be restarting.
            }
        }

        private void ScheduleRestart(int milliseconds)
        {
            if (_disposed)
            {
                return;
            }

            if (_restartTimer != null)
            {
                _restartTimer.Stop();
                _restartTimer.Dispose();
                _restartTimer = null;
            }

            _restartTimer = new System.Windows.Forms.Timer();
            _restartTimer.Interval = milliseconds;
            _restartTimer.Tick += delegate
            {
                _restartTimer.Stop();
                _restartTimer.Dispose();
                _restartTimer = null;

                if (_disposed)
                {
                    return;
                }

                try
                {
                    if (_engine != null)
                    {
                        _engine.Dispose();
                        _engine = null;
                    }
                }
                catch
                {
                }

                StartEngine();
            };
            _restartTimer.Start();
        }

        private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
        {
            if (e.Mode != PowerModes.Resume)
            {
                return;
            }

            try
            {
                if (_engine != null)
                {
                    _engine.Dispose();
                    _engine = null;
                }
            }
            catch
            {
            }

            StartEngine();
        }

        private void SetTrayText(string text)
        {
            _last = text;
            string value = "VoiceKeys - " + text;
            if (value.Length > 63)
            {
                value = value.Substring(0, 63);
            }
            _tray.Text = value;
        }

        private void ShowHud()
        {
            List<HudRow> rows = BuildRows();

            if (_hud != null && !_hud.IsDisposed)
            {
                if (_hudRows == rows.Count)
                {
                    if (_hud.WindowState == FormWindowState.Minimized)
                    {
                        _hud.WindowState = FormWindowState.Normal;
                    }
                    _hud.Activate();
                    _hud.RefreshState();
                    return;
                }

                Point last = _hud.Location;
                _hud.FormClosed -= OnHudClosed;
                _hud.Dispose();
                _hud = null;

                _hud = new HudForm(GetHudState, delegate { SetListening(!_listening); }, rows);
                _hud.FormClosed += OnHudClosed;
                _hud.Location = last;
                _hud.Show();
                _hud.Activate();
                _hudRows = rows.Count;
                return;
            }

            _hud = new HudForm(GetHudState, delegate { SetListening(!_listening); }, rows);
            _hud.FormClosed += OnHudClosed;
            _hud.Show();
            _hud.Activate();
            _hudRows = rows.Count;
        }

        private void OnHudClosed(object sender, FormClosedEventArgs e)
        {
            _hud = null;
            _hudRows = -1;
        }

        private List<HudRow> BuildRows()
        {
            List<HudRow> rows = new List<HudRow>();
            rows.Add(new HudRow("01", "play / pause", "resume \u00b7 continue", "PLAY / PAUSE"));
            rows.Add(new HudRow("02", "next", "next track \u00b7 skip song", "NEXT TRACK"));
            rows.Add(new HudRow("03", "previous", "previous track \u00b7 last song", "PREVIOUS"));
            rows.Add(new HudRow("04", "stop", "stop music \u00b7 stop playback", "STOP"));
            rows.Add(new HudRow("05", "volume up", "louder \u00b7 turn it up", "VOLUME +"));
            rows.Add(new HudRow("06", "volume down", "quieter \u00b7 turn it down", "VOLUME \u2212"));
            rows.Add(new HudRow("07", "mute", "unmute \u00b7 silence", "MUTE"));

            for (int i = 0; i < _custom.Count; i++)
            {
                rows.Add(new HudRow((rows.Count + 1).ToString("00"),
                    _custom[i].Phrase, _custom[i].Aliases, _custom[i].Label));
            }

            return rows;
        }

        private void LoadCommands()
        {
            _custom = ActionFile.Load(ActionFile.DefaultPath);
        }

        private HudState GetHudState()
        {
            HudState state = new HudState();
            state.Listening = _listening;
            state.RequireWake = _requireWake;
            state.EngineReady = _engine != null;
            state.Engine = _engineLabel;
            state.WakeWord = _wakeWord;
            state.LastHeard = _lastHeard;
            state.Confidence = _lastConfidence;
            return state;
        }

        private static ToolStripMenuItem Style(ToolStripMenuItem item)
        {
            item.Padding = new Padding(4, 3, 14, 3);
            item.ForeColor = Theme.Muted;
            return item;
        }

        private static bool IsStartupEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey, false))
                {
                    if (key == null)
                    {
                        return false;
                    }
                    return key.GetValue(RunName) != null;
                }
            }
            catch
            {
                return false;
            }
        }

        private bool SetStartup(bool enabled)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey, true))
                {
                    if (key == null)
                    {
                        return false;
                    }

                    if (enabled)
                    {
                        key.SetValue(RunName, "\"" + Application.ExecutablePath + "\"");
                    }
                    else
                    {
                        key.DeleteValue(RunName, false);
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                MessageBox.Show("Could not change the startup setting.\n\n" + ex.Message,
                    "VoiceKeys", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
        }

        private static Icon CreateIcon()
        {
            Bitmap bitmap = new Bitmap(32, 32);
            using (Graphics g = Graphics.FromImage(bitmap))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);

                Color purple = Color.FromArgb(81, 78, 179);
                using (SolidBrush brush = new SolidBrush(purple))
                {
                    g.FillEllipse(brush, 11, 2, 10, 16);
                    g.FillRectangle(brush, 15, 18, 2, 6);
                    g.FillRectangle(brush, 10, 24, 12, 2);
                }

                using (Pen pen = new Pen(purple, 2))
                {
                    g.DrawArc(pen, 8, 7, 16, 15, 0, 180);
                }
            }

            IntPtr handle = bitmap.GetHicon();
            Icon icon = Icon.FromHandle(handle);
            Icon clone = (Icon)icon.Clone();
            DestroyIcon(handle);
            bitmap.Dispose();
            return clone;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _disposed = true;
                SystemEvents.PowerModeChanged -= OnPowerModeChanged;

                if (_restartTimer != null)
                {
                    _restartTimer.Stop();
                    _restartTimer.Dispose();
                    _restartTimer = null;
                }

                if (_engine != null)
                {
                    try
                    {
                        _engine.Dispose();
                    }
                    catch
                    {
                    }
                    _engine = null;
                }

                if (_tray != null)
                {
                    _tray.Visible = false;
                    _tray.Dispose();
                }

                if (_menu != null)
                {
                    _menu.Dispose();
                }

                if (_hud != null && !_hud.IsDisposed)
                {
                    _hud.Dispose();
                }

                if (_orbTimer != null)
                {
                    _orbTimer.Stop();
                    _orbTimer.Dispose();
                }

                if (_orb != null && !_orb.IsDisposed)
                {
                    _orb.Dispose();
                }

                _marshal.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
