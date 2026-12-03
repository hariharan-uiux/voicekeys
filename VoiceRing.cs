using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace VoiceKeys
{
    internal enum RingState
    {
        Hidden,
        Listening,
        Speaking,
        Processing,
        Done,
        Failed
    }

    // Native stand-in for the React "voice-ring": a hairline ring tile whose
    // sweep and amplitude follow the microphone while it listens, and whose
    // colour reports the state of the command.
    internal sealed class RingOverlay : Form
    {
        private const int TileWidth = 156;
        private const int TileHeight = 150;

        private RingState _state = RingState.Hidden;
        private string _caption = "";
        private float _angle;
        private float _level;
        private float _angleSpeed = 3f;
        private float _targetOpacity;
        private readonly Timer _frame;
        private readonly Timer _hold;

        public RingOverlay()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            ClientSize = new Size(TileWidth, TileHeight);
            BackColor = Theme.Bg;
            DoubleBuffered = true;
            Opacity = 0;

            _frame = new Timer();
            _frame.Interval = 33;
            _frame.Tick += OnFrame;

            _hold = new Timer();
            _hold.Tick += delegate
            {
                _hold.Stop();
                FadeOut();
            };
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x08000000; // WS_EX_NOACTIVATE
                cp.ExStyle |= 0x00000080; // WS_EX_TOOLWINDOW
                return cp;
            }
        }

        public void Show(RingState state, string caption, int holdMilliseconds)
        {
            _state = state;
            _caption = caption;
            _hold.Stop();

            switch (state)
            {
                case RingState.Processing:
                    _angleSpeed = 13f;
                    break;
                case RingState.Speaking:
                    _angleSpeed = 7f;
                    break;
                case RingState.Done:
                case RingState.Failed:
                    _angleSpeed = 1.5f;
                    break;
                default:
                    _angleSpeed = 3.5f;
                    break;
            }

            Rectangle work = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(work.Right - Width - 24, work.Bottom - Height - 24);

            if (!Visible)
            {
                Opacity = 0;
                Show();
            }
            _targetOpacity = 0.97f;

            if (holdMilliseconds > 0)
            {
                _hold.Interval = holdMilliseconds;
                _hold.Start();
            }

            if (!_frame.Enabled)
            {
                MicLevel.Start();
                _frame.Start();
            }
        }

        public void FadeOut()
        {
            _state = RingState.Hidden;
            _targetOpacity = 0f;
            _hold.Stop();
        }

        private void OnFrame(object sender, EventArgs e)
        {
            MicLevel.Poll();

            if (_state == RingState.Hidden && Opacity <= 0.02)
            {
                _frame.Stop();
                MicLevel.Stop();
                Hide();
                return;
            }

            _angle += _angleSpeed;
            if (_angle >= 360f)
            {
                _angle -= 360f;
            }

            float target = _state == RingState.Speaking ? MicLevel.Level : (_state == RingState.Listening ? MicLevel.Level : 0f);
            _level += (target - _level) * 0.25f;

            float next = (float)Opacity + ((_targetOpacity - (float)Opacity) * 0.22f);
            if (Math.Abs(next - _targetOpacity) < 0.01f)
            {
                next = _targetOpacity;
            }
            Opacity = next;

            Invalidate();
        }

        private Color Accent()
        {
            switch (_state)
            {
                case RingState.Processing:
                    return Theme.Amber;
                case RingState.Failed:
                    return Theme.Rose;
                default:
                    return Theme.Emerald;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Theme.Fill(g, Theme.Bg, ClientRectangle);

            using (Pen frame = new Pen(Theme.Border))
            {
                g.DrawRectangle(frame, 0, 0, Width - 1, Height - 1);
            }

            using (Font mark = Theme.Mono(7f, FontStyle.Regular))
            {
                Theme.Draw(g, "+", mark, Theme.Dim, new Rectangle(3, 1, 8, 10), TextFormatFlags.Left);
                Theme.Draw(g, "+", mark, Theme.Dim, new Rectangle(Width - 11, 1, 8, 10), TextFormatFlags.Left);
            }

            int cx = Width / 2;
            int cy = 60;
            int radius = 36;
            Color accent = Accent();
            bool active = _state != RingState.Hidden;

            // Ticks: 36 divisions, every third one longer.
            for (int i = 0; i < 36; i++)
            {
                double a = (i * 10 - 90) * Math.PI / 180.0;
                bool major = i % 3 == 0;
                int from = radius + 7;
                int to = radius + (major ? 14 : 10);
                Color tick = major ? Color.FromArgb(63, 63, 70) : Theme.Border;
                using (Pen p = new Pen(tick))
                {
                    g.DrawLine(p,
                        cx + (float)(Math.Cos(a) * from), cy + (float)(Math.Sin(a) * from),
                        cx + (float)(Math.Cos(a) * to), cy + (float)(Math.Sin(a) * to));
                }
            }

            using (Pen baseRing = new Pen(Theme.Border))
            {
                g.DrawEllipse(baseRing, cx - radius, cy - radius, radius * 2, radius * 2);
            }
            using (Pen inner = new Pen(Color.FromArgb(31, 31, 35)))
            {
                int r = radius - 9;
                g.DrawEllipse(inner, cx - r, cy - r, r * 2, r * 2);
            }

            if (active)
            {
                float sweep = 70f;
                int alpha = 170;
                float thick = 2.4f;
                if (_state == RingState.Speaking)
                {
                    sweep = 46f + (_level * 90f);
                    alpha = 255;
                    thick = 2f + (_level * 2.2f);
                }
                else if (_state == RingState.Processing)
                {
                    sweep = 86f;
                    alpha = 255;
                    thick = 2.6f;
                }
                else if (_state == RingState.Done)
                {
                    sweep = 360f;
                    alpha = 255;
                }
                else if (_state == RingState.Failed)
                {
                    sweep = 40f;
                    alpha = 210;
                }

                Rectangle arc = new Rectangle(cx - radius, cy - radius, radius * 2, radius * 2);
                using (Pen p = new Pen(Color.FromArgb(alpha, accent), thick))
                {
                    p.StartCap = LineCap.Flat;
                    p.EndCap = LineCap.Flat;
                    g.DrawArc(p, arc, _angle - 90f, Math.Min(sweep, 359f));
                }

                int r2 = radius - 9;
                using (Pen p = new Pen(Color.FromArgb(70, accent), 1f))
                {
                    g.DrawArc(p, cx - r2, cy - r2, r2 * 2, r2 * 2, -_angle * 1.4f, 54f);
                }

                // Amplitude ring, moves with the voice.
                int pulse = (int)(radius - 19 + (_level * 12f));
                using (Pen p = new Pen(Color.FromArgb((int)(40 + (_level * 90)), accent), 1f))
                {
                    g.DrawEllipse(p, cx - pulse, cy - pulse, pulse * 2, pulse * 2);
                }

                Theme.Fill(g, accent, new Rectangle(cx - 3, cy - 3, 6, 6));
            }

            using (Font label = Theme.Mono(7.5f, FontStyle.Bold))
            using (Font sub = Theme.Mono(6.75f, FontStyle.Regular))
            {
                Theme.Draw(g, Caption(), label, active ? accent : Theme.Faint,
                    new Rectangle(0, 108, Width, 12),
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.Left);

                if (_caption.Length > 0)
                {
                    string text = _caption.Length > 24 ? _caption.Substring(0, 24) : _caption;
                    Theme.Draw(g, text.ToUpperInvariant(), sub, Theme.Dim,
                        new Rectangle(6, 122, Width - 12, 11),
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis);
                }
            }
        }

        private string Caption()
        {
            switch (_state)
            {
                case RingState.Listening:
                    return "LISTENING";
                case RingState.Speaking:
                    return "SPEAKING";
                case RingState.Processing:
                    return "PROCESSING";
                case RingState.Done:
                    return "COMMAND SENT";
                case RingState.Failed:
                    return "NOT RECOGNIZED";
                default:
                    return "";
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _frame.Stop();
                _frame.Dispose();
                _hold.Stop();
                _hold.Dispose();
                MicLevel.Stop();
            }
            base.Dispose(disposing);
        }
    }

    // Microphone level over winmm waveIn: average of 16-bit samples, smoothed.
    // Started only while the ring is on screen; any failure leaves the ring
    // running on its own envelope instead of throwing.
    internal static class MicLevel
    {
        public static float Level;

        private const uint WaveMapper = 0xFFFFFFFF;
        private const uint WaveHeaderDone = 0x00000001;
        private const int BufferBytes = 3200;

        private static IntPtr _device = IntPtr.Zero;
        private static IntPtr _buffer = IntPtr.Zero;
        private static IntPtr _header = IntPtr.Zero;
        private static bool _started;

        [System.Runtime.InteropServices.DllImport("winmm.dll")]
        private static extern int waveInOpen(out IntPtr handle, uint device, ref WaveFormatEx format,
            IntPtr callback, IntPtr instance, uint flags);

        [System.Runtime.InteropServices.DllImport("winmm.dll")]
        private static extern int waveInPrepareHeader(IntPtr handle, IntPtr header, uint size);

        [System.Runtime.InteropServices.DllImport("winmm.dll")]
        private static extern int waveInUnprepareHeader(IntPtr handle, IntPtr header, uint size);

        [System.Runtime.InteropServices.DllImport("winmm.dll")]
        private static extern int waveInAddBuffer(IntPtr handle, IntPtr header, uint size);

        [System.Runtime.InteropServices.DllImport("winmm.dll")]
        private static extern int waveInStart(IntPtr handle);

        [System.Runtime.InteropServices.DllImport("winmm.dll")]
        private static extern int waveInStop(IntPtr handle);

        [System.Runtime.InteropServices.DllImport("winmm.dll")]
        private static extern int waveInReset(IntPtr handle);

        [System.Runtime.InteropServices.DllImport("winmm.dll")]
        private static extern int waveInClose(IntPtr handle);

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct WaveFormatEx
        {
            public ushort FormatTag;
            public ushort Channels;
            public uint SamplesPerSecond;
            public uint AverageBytesPerSecond;
            public ushort BlockAlign;
            public ushort BitsPerSample;
            public ushort ExtraSize;
        }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct WaveHeader
        {
            public IntPtr Data;
            public uint BufferLength;
            public uint BytesRecorded;
            public IntPtr User;
            public uint Flags;
            public uint Loops;
            public IntPtr Next;
            public IntPtr Reserved;
        }

        public static void Start()
        {
            if (_started)
            {
                return;
            }

            try
            {
                WaveFormatEx format = new WaveFormatEx();
                format.FormatTag = 1;
                format.Channels = 1;
                format.SamplesPerSecond = 16000;
                format.BitsPerSample = 16;
                format.BlockAlign = 2;
                format.AverageBytesPerSecond = 32000;

                IntPtr handle;
                if (waveInOpen(out handle, WaveMapper, ref format, IntPtr.Zero, IntPtr.Zero, 0) != 0)
                {
                    return;
                }

                _device = handle;
                _buffer = System.Runtime.InteropServices.Marshal.AllocHGlobal(BufferBytes);
                int size = System.Runtime.InteropServices.Marshal.SizeOf(typeof(WaveHeader));
                _header = System.Runtime.InteropServices.Marshal.AllocHGlobal(size);
                for (int i = 0; i < size; i++)
                {
                    System.Runtime.InteropServices.Marshal.WriteByte(_header, i, 0);
                }

                WaveHeader header = new WaveHeader();
                header.Data = _buffer;
                header.BufferLength = BufferBytes;
                System.Runtime.InteropServices.Marshal.StructureToPtr(header, _header, false);

                if (waveInPrepareHeader(_device, _header, (uint)size) != 0 ||
                    waveInAddBuffer(_device, _header, (uint)size) != 0 ||
                    waveInStart(_device) != 0)
                {
                    Stop();
                    return;
                }

                _started = true;
            }
            catch
            {
                Stop();
            }
        }

        public static void Stop()
        {
            if (_device != IntPtr.Zero)
            {
                try
                {
                    waveInStop(_device);
                    waveInReset(_device);
                    if (_header != IntPtr.Zero)
                    {
                        waveInUnprepareHeader(_device, _header, (uint)System.Runtime.InteropServices.Marshal.SizeOf(typeof(WaveHeader)));
                    }
                    waveInClose(_device);
                }
                catch
                {
                }
            }

            if (_header != IntPtr.Zero)
            {
                System.Runtime.InteropServices.Marshal.FreeHGlobal(_header);
                _header = IntPtr.Zero;
            }
            if (_buffer != IntPtr.Zero)
            {
                System.Runtime.InteropServices.Marshal.FreeHGlobal(_buffer);
                _buffer = IntPtr.Zero;
            }

            _device = IntPtr.Zero;
            _started = false;
            Level = 0f;
        }

        // Call from the UI timer; cheap when no block has arrived yet.
        public static void Poll()
        {
            if (!_started || _header == IntPtr.Zero)
            {
                return;
            }

            int size = System.Runtime.InteropServices.Marshal.SizeOf(typeof(WaveHeader));
            WaveHeader header = (WaveHeader)System.Runtime.InteropServices.Marshal.PtrToStructure(_header, typeof(WaveHeader));
            if ((header.Flags & WaveHeaderDone) == 0)
            {
                return;
            }

            float peak = 0f;
            int samples = (int)(header.BytesRecorded / 2);
            if (samples > 0)
            {
                double sum = 0;
                for (int i = 0; i < samples; i++)
                {
                    short sample = System.Runtime.InteropServices.Marshal.ReadInt16(_buffer, i * 2);
                    double value = sample / 32768.0;
                    sum += value * value;
                }
                peak = (float)Math.Sqrt(sum / samples) * 7f;
                if (peak > 1f)
                {
                    peak = 1f;
                }
            }

            Level = Level > peak ? (Level * 0.82f) : peak;

            header.Flags = 0;
            header.BytesRecorded = 0;
            System.Runtime.InteropServices.Marshal.StructureToPtr(header, _header, false);
            waveInAddBuffer(_device, _header, (uint)size);
        }
    }

    // Small borderless editor for the wake word, in the same Monolith frame.
    internal sealed class KeywordForm : Form
    {
        private readonly TextBox _box;

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool ReleaseCapture();

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        public string Value { get; private set; }

        public KeywordForm(string current)
        {
            Value = current;

            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(460, 208);
            BackColor = Theme.Bg;
            ShowInTaskbar = false;
            KeyPreview = true;
            DoubleBuffered = true;

            Label title = new Label();
            title.Text = "WAKE WORD";
            title.Font = Theme.Sans(12f, FontStyle.Bold);
            title.ForeColor = Theme.Fore;
            title.BackColor = Theme.Bg;
            title.SetBounds(20, 16, 300, 22);

            Label hint = new Label();
            hint.Text = "SAY THIS BEFORE A COMMAND";
            hint.Font = Theme.Mono(7.25f, FontStyle.Regular);
            hint.ForeColor = Theme.Faint;
            hint.BackColor = Theme.Bg;
            hint.SetBounds(20, 38, 320, 14);

            _box = new TextBox();
            _box.Text = current;
            _box.Font = Theme.Mono(11f, FontStyle.Regular);
            _box.BackColor = Theme.Raised;
            _box.ForeColor = Theme.Fore;
            _box.BorderStyle = BorderStyle.FixedSingle;
            _box.SetBounds(20, 66, 420, 26);
            _box.SelectAll();

            Label note = new Label();
            note.Text = "LOWERCASE WORDS, 2-32 CHARACTERS  \u00b7  USE A COMMON ENGLISH WORD";
            note.Font = Theme.Mono(7f, FontStyle.Regular);
            note.ForeColor = Theme.Dim;
            note.BackColor = Theme.Bg;
            note.SetBounds(20, 100, 420, 14);

            HudButton cancel = new HudButton("CANCEL", Theme.Bg, Theme.Hover, Theme.Muted, true);
            cancel.SetBounds(460 - 116 - 116 - 28, 140, 116, 34);
            cancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };

            HudButton save = new HudButton("SAVE", Theme.Fore, Color.FromArgb(228, 228, 231), Color.FromArgb(24, 24, 27), false);
            save.SetBounds(460 - 116 - 20, 140, 116, 34);
            save.Click += delegate { Accept(); };

            Controls.Add(title);
            Controls.Add(hint);
            Controls.Add(_box);
            Controls.Add(note);
            Controls.Add(cancel);
            Controls.Add(save);

            _box.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    Accept();
                }
            };

            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape)
                {
                    DialogResult = DialogResult.Cancel;
                    Close();
                }
            };

            MouseDown += Drag;
            title.MouseDown += Drag;
            hint.MouseDown += Drag;
        }

        private void Drag(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left)
            {
                return;
            }
            ReleaseCapture();
            SendMessage(Handle, 0xA1, new IntPtr(0x2), IntPtr.Zero);
        }

        private void Accept()
        {
            string value = (_box.Text ?? "").Trim().ToLowerInvariant();
            System.Text.StringBuilder clean = new System.Text.StringBuilder();
            foreach (char c in value)
            {
                if (char.IsLetterOrDigit(c) || c == ' ' || c == '-' || c == '\'')
                {
                    clean.Append(c);
                }
            }
            value = clean.ToString().Trim();
            while (value.Contains("  "))
            {
                value = value.Replace("  ", " ");
            }

            if (value.Length < 2 || value.Length > 32)
            {
                _box.BackColor = Color.FromArgb(40, 18, 20);
                _box.Focus();
                return;
            }

            Value = value;
            DialogResult = DialogResult.OK;
            Close();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Theme.Fill(e.Graphics, Theme.Bg, ClientRectangle);
            using (Pen p = new Pen(Theme.Border))
            {
                e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
            }
            Theme.Line(e.Graphics, Theme.Border, 20, 60, 420, 1);
            using (Font f = Theme.Mono(7f, FontStyle.Regular))
            {
                Theme.Draw(e.Graphics, "+  SETTINGS // SPEECH", f, Theme.Dim,
                    new Rectangle(320, 16, 116, 14), TextFormatFlags.Right);
            }
        }
    }
}
