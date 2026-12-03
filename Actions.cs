using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace VoiceKeys
{
    internal enum ActionKind
    {
        None,
        Media,
        Key,
        Url,
        App
    }

    internal sealed class CustomAction
    {
        public string Phrase = "";
        public string Aliases = "";
        public string Label = "";
        public ActionKind Kind = ActionKind.None;
        public byte[] Keys = new byte[0];
        public string Target = "";
        public string Arguments = "";
    }

    // commands.txt lives next to VoiceKeys.exe. One command per line:
    //   open youtube => url:https://www.youtube.com
    //   open notepad => app:notepad.exe
    //   lock screen  => key:win+l
    //   play/pause   => media:playpause
    // Phrases before "=>" may be separated with "|" for aliases.
    internal static class ActionFile
    {
        public static string DefaultPath
        {
            get
            {
                string dir = Path.GetDirectoryName(System.Windows.Forms.Application.ExecutablePath);
                if (string.IsNullOrEmpty(dir))
                {
                    return "commands.txt";
                }
                return Path.Combine(dir, "commands.txt");
            }
        }

        public static List<CustomAction> Load(string path)
        {
            List<CustomAction> list = new List<CustomAction>();
            if (!File.Exists(path))
            {
                return list;
            }

            string[] lines;
            try
            {
                lines = File.ReadAllLines(path, Encoding.UTF8);
            }
            catch
            {
                return list;
            }

            foreach (string raw in lines)
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#") || line.StartsWith(";"))
                {
                    continue;
                }

                int split = line.IndexOf("=>", StringComparison.Ordinal);
                if (split <= 0)
                {
                    continue;
                }

                string left = line.Substring(0, split).Trim();
                string right = line.Substring(split + 2).Trim();
                int colon = right.IndexOf(':');
                if (left.Length == 0 || colon <= 0)
                {
                    continue;
                }

                CustomAction action = new CustomAction();
                action.Kind = KindOf(right.Substring(0, colon).Trim().ToLowerInvariant());
                action.Target = right.Substring(colon + 1).Trim();
                if (action.Kind == ActionKind.None || action.Target.Length == 0)
                {
                    continue;
                }

                string[] phrases = left.Split('|');
                List<string> kept = new List<string>();
                foreach (string phrase in phrases)
                {
                    string value = phrase.Trim().ToLowerInvariant();
                    if (value.Length > 0)
                    {
                        kept.Add(value);
                    }
                }
                if (kept.Count == 0)
                {
                    continue;
                }

                action.Phrase = kept[0];
                kept.RemoveAt(0);
                action.Aliases = string.Join(" \u00b7 ", kept.ToArray());

                if (action.Kind == ActionKind.Key && !CompileKeys(action))
                {
                    continue;
                }

                action.Label = MakeLabel(action);
                list.Add(action);
            }

            return list;
        }

        private static ActionKind KindOf(string name)
        {
            switch (name)
            {
                case "media":
                    return ActionKind.Media;
                case "key":
                case "keys":
                    return ActionKind.Key;
                case "url":
                case "open":
                    return ActionKind.Url;
                case "app":
                case "run":
                    return ActionKind.App;
                default:
                    return ActionKind.None;
            }
        }

        private static bool CompileKeys(CustomAction action)
        {
            string[] parts = action.Target.Split('+');
            List<byte> keys = new List<byte>();
            foreach (string part in parts)
            {
                byte? code = VirtualKeys.VirtualKey(part.Trim().ToLowerInvariant());
                if (!code.HasValue)
                {
                    return false;
                }
                keys.Add(code.Value);
            }
            action.Keys = keys.ToArray();
            return action.Keys.Length > 0;
        }

        private static string MakeLabel(CustomAction action)
        {
            switch (action.Kind)
            {
                case ActionKind.Media:
                    return "MEDIA " + action.Target.ToUpperInvariant();
                case ActionKind.Key:
                    return action.Target.ToUpperInvariant().Replace(" ", "");
                case ActionKind.Url:
                    string host = action.Target;
                    int scheme = host.IndexOf("://");
                    if (scheme >= 0)
                    {
                        host = host.Substring(scheme + 3);
                    }
                    if (host.StartsWith("www."))
                    {
                        host = host.Substring(4);
                    }
                    int slash = host.IndexOf('/');
                    if (slash > 0)
                    {
                        host = host.Substring(0, slash);
                    }
                    return host.ToUpperInvariant();
                default:
                    string file = Path.GetFileName(action.Target);
                    int space = file.IndexOf(' ');
                    if (space > 0)
                    {
                        file = file.Substring(0, space);
                    }
                    return file.ToUpperInvariant();
            }
        }
    }

    internal static class VirtualKeys
    {
        [DllImport("user32.dll")]
        private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

        private const uint Extended = 0x0001;
        private const uint KeyUp = 0x0002;

        public static byte? VirtualKey(string name)
        {
            if (name.Length == 1)
            {
                char c = char.ToUpperInvariant(name[0]);
                if ((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9'))
                {
                    return (byte)c;
                }
            }

            switch (name)
            {
                case "win": return 0x5B;
                case "ctrl": case "control": return 0x11;
                case "shift": return 0x10;
                case "alt": return 0x12;
                case "space": return 0x20;
                case "enter": case "return": return 0x0D;
                case "tab": return 0x09;
                case "esc": case "escape": return 0x1B;
                case "backspace": return 0x08;
                case "delete": case "del": return 0x2E;
                case "insert": return 0x2D;
                case "home": return 0x24;
                case "end": return 0x23;
                case "pageup": return 0x21;
                case "pagedown": return 0x22;
                case "left": return 0x25;
                case "up": return 0x26;
                case "right": return 0x27;
                case "down": return 0x28;
                case "printscreen": return 0x2C;
                case "playpause": return 0xB3;
                case "next": return 0xB0;
                case "prev": return 0xB1;
                case "stop": return 0xB2;
                case "mute": return 0xAD;
                case "volumeup": return 0xAF;
                case "volumedown": return 0xAE;
            }

            if (name.Length >= 2 && name[0] == 'f')
            {
                int number;
                if (int.TryParse(name.Substring(1), out number) && number >= 1 && number <= 24)
                {
                    return (byte)(0x70 + number - 1);
                }
            }

            return null;
        }

        private static bool IsExtended(byte key)
        {
            return key == 0x25 || key == 0x26 || key == 0x27 || key == 0x28 ||
                   key == 0x2C || key == 0x2D || key == 0x2E ||
                   key == 0x5B || key == 0x5C ||
                   key == 0xB0 || key == 0xB1 || key == 0xB2 || key == 0xB3 ||
                   key == 0xAD || key == 0xAE || key == 0xAF;
        }

        public static void Tap(byte key)
        {
            uint flag = IsExtended(key) ? Extended : 0;
            keybd_event(key, 0, flag, UIntPtr.Zero);
            keybd_event(key, 0, flag | KeyUp, UIntPtr.Zero);
        }

        // Presses every key in order, then releases them in reverse.
        public static void Combo(byte[] keys)
        {
            for (int i = 0; i < keys.Length; i++)
            {
                keybd_event(keys[i], 0, IsExtended(keys[i]) ? Extended : 0, UIntPtr.Zero);
            }
            for (int i = keys.Length - 1; i >= 0; i--)
            {
                keybd_event(keys[i], 0, (IsExtended(keys[i]) ? Extended : 0) | KeyUp, UIntPtr.Zero);
            }
        }
    }

    internal static class ActionRunner
    {
        public static void Run(CustomAction action)
        {
            switch (action.Kind)
            {
                case ActionKind.Media:
                    byte? media = VirtualKeys.VirtualKey(action.Target.ToLowerInvariant());
                    if (media.HasValue)
                    {
                        VirtualKeys.Tap(media.Value);
                    }
                    break;
                case ActionKind.Key:
                    VirtualKeys.Combo(action.Keys);
                    break;
                case ActionKind.Url:
                    Process.Start(new ProcessStartInfo(action.Target) { UseShellExecute = true });
                    break;
                case ActionKind.App:
                    Process.Start(StartInfo(action.Target));
                    break;
            }
        }

        private static ProcessStartInfo StartInfo(string command)
        {
            int space = command.IndexOf(' ');
            if (space < 0)
            {
                return new ProcessStartInfo(command) { UseShellExecute = true };
            }
            ProcessStartInfo info = new ProcessStartInfo(command.Substring(0, space));
            info.Arguments = command.Substring(space + 1);
            info.UseShellExecute = true;
            return info;
        }
    }
}
