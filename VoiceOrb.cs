using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace VoiceKeys
{
    internal enum OrbState
    {
        Hidden,
        Listening,
        Speaking,
        Processing,
        Done,
        Failed
    }

    // Siri/Google Assistant-style voice orb. Fully transparent layered window
    // painted through UpdateLayeredWindow: no window chrome, no tile frame.
    // Pulses with the microphone audio level, swirls during recognition/execution,
    // displays live command telemetry, and smoothly fades out.
    internal sealed class VoiceOrb : Form
    {
        private const int SurfaceWidth = 360;
        private const int SurfaceHeight = 312;

        private const int OrbSize = 196;     // Base orb diameter
        private const int GlowSize = 270;    // Outer ambient glow diameter
        private const int OrbCenterY = 145;

        private readonly Bitmap _surface;
        private readonly Font _heardFont;
        private readonly Font _captionFont;
        private readonly Timer _frame;
        private readonly Timer _hold;

        private OrbState _state = OrbState.Hidden;
        private string _heard = "";
        private string _caption = "";
        private float _micLevel;
        private float _smoothLevel;
        private float _phase;
        private float _alpha;
        private float _targetOpacity;
        private DateTime _lastUpdate;

        public VoiceOrb()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            ClientSize = new Size(SurfaceWidth, SurfaceHeight);
            BackColor = Theme.Bg;
            DoubleBuffered = true;

            _surface = new Bitmap(SurfaceWidth, SurfaceHeight, PixelFormat.Format32bppPArgb);
            _heardFont = Theme.Mono(9f, FontStyle.Regular);
            _captionFont = Theme.Mono(7.5f, FontStyle.Bold);

            _frame = new Timer();
            _frame.Interval = 28; // ~35 fps, smooth and lightweight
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
                cp.ExStyle |= 0x00080000; // WS_EX_LAYERED
                cp.ExStyle |= 0x08000000; // WS_EX_NOACTIVATE
                cp.ExStyle |= 0x00000020; // WS_EX_TRANSPARENT (click-through)
                cp.ExStyle |= 0x00000080; // WS_EX_TOOLWINDOW
                return cp;
            }
        }

        public void SetMicLevel(float level)
        {
            _micLevel = Math.Max(0f, Math.Min(1f, level));
        }

        public void Present(OrbState state, string heard, string caption, int holdMilliseconds)
        {
            _state = state;
            _heard = heard ?? "";
            _caption = caption ?? "";
            _lastUpdate = DateTime.Now;
            _hold.Stop();

            Rectangle work = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(work.Right - Width - 24, work.Bottom - Height - 24);

            if (!Visible)
            {
                _alpha = 0.05f;
                Show();
                Render();
                Blit();
            }
            _targetOpacity = 1f;

            if (holdMilliseconds > 0)
            {
                _hold.Interval = holdMilliseconds;
                _hold.Start();
            }

            if (!_frame.Enabled)
            {
                _frame.Start();
            }
        }

        public void FadeOut()
        {
            _state = OrbState.Hidden;
            _targetOpacity = 0f;
            _hold.Stop();
        }

        private void OnFrame(object sender, EventArgs e)
        {
            if (_state == OrbState.Hidden && _alpha <= 0.02f)
            {
                _frame.Stop();
                Hide();
                return;
            }

            if ((_state == OrbState.Listening || _state == OrbState.Speaking) &&
                (DateTime.Now - _lastUpdate).TotalSeconds > 10)
            {
                FadeOut();
            }

            // Smooth audio response
            float target = 0f;
            if (_state == OrbState.Speaking)
            {
                target = _micLevel;
            }
            else if (_state == OrbState.Listening)
            {
                target = 0.12f + (_micLevel * 0.65f);
            }
            _smoothLevel += (target - _smoothLevel) * 0.32f;

            // Phase animation speed
            float speed = 0.045f + (_smoothLevel * 0.08f);
            if (_state == OrbState.Processing)
            {
                speed = 0.14f;
            }
            else if (_state == OrbState.Done)
            {
                speed = 0.06f;
            }
            _phase += speed;

            // Fade opacity smoothing
            float next = _alpha + ((_targetOpacity - _alpha) * 0.22f);
            if (Math.Abs(next - _targetOpacity) < 0.01f)
            {
                next = _targetOpacity;
            }
            _alpha = next;

            Render();
            Blit();
        }

        private void Palette(out Color c1, out Color c2, out Color c3)
        {
            switch (_state)
            {
                case OrbState.Processing:
                    c1 = Color.FromArgb(251, 191, 36);  // Amber
                    c2 = Color.FromArgb(245, 158, 11);  // Orange
                    c3 = Color.FromArgb(239, 68, 68);   // Red
                    break;
                case OrbState.Failed:
                    c1 = Color.FromArgb(248, 113, 113); // Rose
                    c2 = Color.FromArgb(225, 29, 72);   // Crimson
                    c3 = Color.FromArgb(159, 18, 57);   // Dark rose
                    break;
                case OrbState.Done:
                    c1 = Color.FromArgb(52, 211, 153);  // Mint/Emerald
                    c2 = Color.FromArgb(34, 211, 238);  // Cyan
                    c3 = Color.FromArgb(16, 185, 129);  // Green
                    break;
                default:
                    // Listening & Speaking: vibrant Siri-style Emerald -> Cyan -> Indigo
                    c1 = Color.FromArgb(52, 211, 153);  // Emerald
                    c2 = Color.FromArgb(56, 189, 248);  // Sky Cyan
                    c3 = Color.FromArgb(129, 140, 248); // Indigo
                    break;
            }
        }

        private Color Accent()
        {
            switch (_state)
            {
                case OrbState.Processing:
                    return Theme.Amber;
                case OrbState.Failed:
                    return Theme.Rose;
                default:
                    return Theme.Emerald;
            }
        }

        // Fast, hardware-friendly anti-aliased GDI+ rendering (takes <1ms per frame)
        private void Render()
        {
            Color c1, c2, c3;
            Palette(out c1, out c2, out c3);

            using (Graphics g = Graphics.FromImage(_surface))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;

                int cx = SurfaceWidth / 2;
                int cy = OrbCenterY;

                float amp = _smoothLevel;
                float breath = (float)Math.Sin(_phase * 0.8f) * 0.05f;
                float scale = 1f + breath + (amp * 0.22f);

                int curGlow = (int)(GlowSize * scale);
                int curOrb = (int)(OrbSize * scale);

                // 1. Outer ambient glow halo
                using (GraphicsPath haloPath = new GraphicsPath())
                {
                    Rectangle haloRect = new Rectangle(cx - (curGlow / 2), cy - (curGlow / 2), curGlow, curGlow);
                    haloPath.AddEllipse(haloRect);
                    using (PathGradientBrush pgb = new PathGradientBrush(haloPath))
                    {
                        pgb.CenterPoint = new PointF(cx, cy);
                        int glowAlpha = (int)(75f * _alpha);
                        pgb.CenterColor = Color.FromArgb(glowAlpha, c2);
                        pgb.SurroundColors = new[] { Color.FromArgb(0, c1) };
                        g.FillEllipse(pgb, haloRect);
                    }
                }

                // 2. Multi-tone fluid orb body
                using (GraphicsPath orbPath = new GraphicsPath())
                {
                    Rectangle orbRect = new Rectangle(cx - (curOrb / 2), cy - (curOrb / 2), curOrb, curOrb);
                    orbPath.AddEllipse(orbRect);
                    using (PathGradientBrush pgb = new PathGradientBrush(orbPath))
                    {
                        float fdx = (float)Math.Cos(_phase) * (curOrb * 0.22f);
                        float fdy = (float)Math.Sin(_phase * 1.2f) * (curOrb * 0.22f);
                        pgb.CenterPoint = new PointF(cx + fdx, cy + fdy);
                        int orbAlpha = (int)(225f * _alpha);
                        pgb.CenterColor = Color.FromArgb(orbAlpha, c1);
                        pgb.SurroundColors = new[] { Color.FromArgb((int)(140f * _alpha), c3) };
                        g.FillEllipse(pgb, orbRect);
                    }
                }

                // 3. Inner fluid harmonic highlights (swirling fluid bubbles)
                int innerSize = (int)(curOrb * 0.65f);
                for (int i = 0; i < 3; i++)
                {
                    float angle = _phase + (i * 2.094f); // 120 deg apart
                    float dist = (curOrb * 0.20f) * (0.8f + (amp * 0.5f));
                    float ix = cx + ((float)Math.Cos(angle) * dist);
                    float iy = cy + ((float)Math.Sin(angle * 1.1f) * dist);

                    using (GraphicsPath bubblePath = new GraphicsPath())
                    {
                        Rectangle bRect = new Rectangle((int)(ix - (innerSize / 2)), (int)(iy - (innerSize / 2)), innerSize, innerSize);
                        bubblePath.AddEllipse(bRect);
                        using (PathGradientBrush pgb = new PathGradientBrush(bubblePath))
                        {
                            pgb.CenterPoint = new PointF(ix, iy);
                            Color bColor = (i == 0) ? c2 : ((i == 1) ? c3 : c1);
                            pgb.CenterColor = Color.FromArgb((int)(110f * _alpha), bColor);
                            pgb.SurroundColors = new[] { Color.FromArgb(0, bColor) };
                            g.FillEllipse(pgb, bRect);
                        }
                    }
                }

                // 4. Specular core shine
                using (GraphicsPath shinePath = new GraphicsPath())
                {
                    int shineW = (int)(curOrb * 0.45f);
                    int shineH = (int)(curOrb * 0.35f);
                    Rectangle sRect = new Rectangle(cx - (shineW / 2), cy - (int)(curOrb * 0.35f), shineW, shineH);
                    shinePath.AddEllipse(sRect);
                    using (PathGradientBrush pgb = new PathGradientBrush(shinePath))
                    {
                        pgb.CenterPoint = new PointF(cx, cy - (curOrb * 0.25f));
                        pgb.CenterColor = Color.FromArgb((int)(120f * _alpha), Color.White);
                        pgb.SurroundColors = new[] { Color.FromArgb(0, Color.White) };
                        g.FillEllipse(pgb, sRect);
                    }
                }

                // 5. Live Telemetry Text
                string heard = _heard.Trim();
                if (heard.Length == 0)
                {
                    heard = "\u2026";
                }
                else if (heard.Length > 36)
                {
                    heard = heard.Substring(0, 35) + "\u2026";
                }

                DrawCentered(g, "\u201c" + heard + "\u201d", _heardFont, Theme.Fore, 258, _alpha);

                if (_caption.Length > 0)
                {
                    DrawCentered(g, _caption.ToUpperInvariant(), _captionFont, Accent(), 282, _alpha);
                }
            }
        }

        private static void DrawCentered(Graphics g, string text, Font font, Color color, int y, float alpha)
        {
            using (StringFormat format = new StringFormat())
            {
                format.Alignment = StringAlignment.Center;
                format.LineAlignment = StringAlignment.Near;
                format.FormatFlags = StringFormatFlags.NoWrap;

                int outlineAlpha = (int)(180f * alpha);
                using (SolidBrush outline = new SolidBrush(Color.FromArgb(outlineAlpha, 0, 0, 0)))
                {
                    for (int i = 0; i < Outline.Length; i++)
                    {
                        Rectangle shadow = new Rectangle(Outline[i, 0], y + Outline[i, 1], SurfaceWidth, 24);
                        g.DrawString(text, font, outline, shadow, format);
                    }
                }

                int textAlpha = (int)(255f * alpha);
                using (SolidBrush brush = new SolidBrush(Color.FromArgb(textAlpha, color)))
                {
                    g.DrawString(text, font, brush, new Rectangle(0, y, SurfaceWidth, 24), format);
                }
            }
        }

        private static readonly int[,] Outline = { { -1, 0 }, { 1, 0 }, { 0, -1 }, { 0, 1 }, { 1, 1 } };

        private void Blit()
        {
            if (!IsHandleCreated || IsDisposed)
            {
                return;
            }

            IntPtr screen = NativeMethods.GetDC(IntPtr.Zero);
            IntPtr memory = NativeMethods.CreateCompatibleDC(screen);
            IntPtr handle = _surface.GetHbitmap(Color.FromArgb(0));
            IntPtr previous = NativeMethods.SelectObject(memory, handle);

            try
            {
                NativeMethods.SIZE size = new NativeMethods.SIZE();
                size.cx = SurfaceWidth;
                size.cy = SurfaceHeight;

                NativeMethods.POINT source = new NativeMethods.POINT();
                NativeMethods.POINT destination = new NativeMethods.POINT();
                destination.x = Left;
                destination.y = Top;

                NativeMethods.BLENDFUNCTION blend = new NativeMethods.BLENDFUNCTION();
                blend.BlendOp = 0;
                blend.BlendFlags = 0;
                blend.SourceConstantAlpha = 255;
                blend.AlphaFormat = 1; // AC_SRC_ALPHA

                NativeMethods.UpdateLayeredWindow(Handle, screen, ref destination, ref size,
                    memory, ref source, 0, ref blend, 2);
            }
            finally
            {
                NativeMethods.SelectObject(memory, previous);
                NativeMethods.DeleteObject(handle);
                NativeMethods.DeleteDC(memory);
                NativeMethods.ReleaseDC(IntPtr.Zero, screen);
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
                _surface.Dispose();
                _heardFont.Dispose();
                _captionFont.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    internal static class NativeMethods
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct POINT
        {
            public int x;
            public int y;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct SIZE
        {
            public int cx;
            public int cy;
        }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        public struct BLENDFUNCTION
        {
            public byte BlendOp;
            public byte BlendFlags;
            public byte SourceConstantAlpha;
            public byte AlphaFormat;
        }

        [DllImport("user32.dll")]
        public static extern IntPtr GetDC(IntPtr window);

        [DllImport("user32.dll")]
        public static extern int ReleaseDC(IntPtr window, IntPtr dc);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UpdateLayeredWindow(IntPtr window, IntPtr destinationDc,
            ref POINT destination, ref SIZE size, IntPtr sourceDc, ref POINT source,
            int colorKey, ref BLENDFUNCTION blend, int flags);

        [DllImport("gdi32.dll")]
        public static extern IntPtr CreateCompatibleDC(IntPtr dc);

        [DllImport("gdi32.dll")]
        public static extern bool DeleteDC(IntPtr dc);

        [DllImport("gdi32.dll")]
        public static extern IntPtr SelectObject(IntPtr dc, IntPtr handle);

        [DllImport("gdi32.dll")]
        public static extern bool DeleteObject(IntPtr handle);
    }

    // Small borderless editor for the wake word, in the same Monolith frame.
    internal sealed class KeywordForm : Form
    {
        private readonly TextBox _box;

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
                else if (e.KeyCode == Keys.Escape)
                {
                    e.SuppressKeyPress = true;
                    DialogResult = DialogResult.Cancel;
                    Close();
                }
            };
        }

        private void Accept()
        {
            string clean = (_box.Text ?? "").Trim().ToLowerInvariant();
            if (clean.Length >= 2 && clean.Length <= 32)
            {
                Value = clean;
                DialogResult = DialogResult.OK;
                Close();
            }
            else
            {
                System.Media.SystemSounds.Beep.Play();
            }
        }
    }
}
