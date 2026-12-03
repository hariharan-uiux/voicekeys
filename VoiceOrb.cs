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

    // Siri-style voice orb. The window is fully transparent and painted through
    // UpdateLayeredWindow, so only the globe and its two lines of telemetry show:
    // no tile, no frame. It swells with the microphone, swirls while it thinks,
    // then reports the command it ran and fades out.
    internal sealed class VoiceOrb : Form
    {
        private const int SurfaceWidth = 360;
        private const int SurfaceHeight = 312;

        private const int FieldSize = 112;   // simulated resolution of the globe
        private const int OrbSize = 208;     // diameter on screen
        private const int GlowSize = 288;    // soft halo behind it
        private const int OrbCenterY = 150;

        private readonly Bitmap _field;
        private readonly int[] _pixels;
        private readonly Bitmap _layer;
        private readonly Bitmap _surface;
        private readonly Font _heardFont;
        private readonly Font _captionFont;
        private readonly Timer _frame;
        private readonly Timer _hold;

        private OrbState _state = OrbState.Hidden;
        private string _heard = "";
        private string _caption = "";
        private float _level;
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

            _field = new Bitmap(FieldSize, FieldSize, PixelFormat.Format32bppArgb);
            _pixels = new int[FieldSize * FieldSize];
            _layer = new Bitmap(SurfaceWidth, SurfaceHeight, PixelFormat.Format32bppArgb);
            _surface = new Bitmap(SurfaceWidth, SurfaceHeight, PixelFormat.Format32bppPArgb);
            _heardFont = Theme.Mono(9f, FontStyle.Regular);
            _captionFont = Theme.Mono(7.5f, FontStyle.Bold);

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
                cp.ExStyle |= 0x00080000; // WS_EX_LAYERED
                cp.ExStyle |= 0x08000000; // WS_EX_NOACTIVATE
                cp.ExStyle |= 0x00000020; // WS_EX_TRANSPARENT (click-through)
                cp.ExStyle |= 0x00000080; // WS_EX_TOOLWINDOW
                return cp;
            }
        }

        public void Present(OrbState state, string heard, string caption, int holdMilliseconds)
        {
            _state = state;
            _heard = heard ?? "";
            _caption = caption ?? "";
            _lastUpdate = DateTime.Now;
            _hold.Stop();

            Rectangle work = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(work.Right - Width - 20, work.Bottom - Height - 20);

            if (!Visible)
            {
                _alpha = 0f;
                Show();
                Compose();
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
                MicLevel.Start();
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
            MicLevel.Poll();

            if (_state == OrbState.Hidden && _alpha <= 0.01f)
            {
                _frame.Stop();
                MicLevel.Stop();
                Hide();
                return;
            }

            if ((_state == OrbState.Listening || _state == OrbState.Speaking) &&
                (DateTime.Now - _lastUpdate).TotalSeconds > 8)
            {
                FadeOut();
            }

            float target = 0f;
            if (_state == OrbState.Speaking)
            {
                target = MicLevel.Level;
            }
            else if (_state == OrbState.Listening)
            {
                target = 0.10f + (MicLevel.Level * 0.55f);
            }
            _level += (target - _level) * 0.28f;

            float speed = 0.032f + (_level * 0.05f);
            if (_state == OrbState.Processing)
            {
                speed = 0.11f;
            }
            else if (_state == OrbState.Done)
            {
                speed = 0.05f;
            }
            _phase += speed;

            float next = _alpha + ((_targetOpacity - _alpha) * 0.18f);
            if (Math.Abs(next - _targetOpacity) < 0.01f)
            {
                next = _targetOpacity;
            }
            _alpha = next;

            Compose();
            Blit();
        }

        private void Palette(out Color a, out Color b, out Color c)
        {
            switch (_state)
            {
                case OrbState.Processing:
                    a = Color.FromArgb(251, 191, 36);
                    b = Color.FromArgb(245, 158, 11);
                    c = Color.FromArgb(244, 63, 94);
                    break;
                case OrbState.Failed:
                    a = Color.FromArgb(248, 113, 113);
                    b = Color.FromArgb(190, 24, 93);
                    c = Color.FromArgb(76, 29, 36);
                    break;
                case OrbState.Done:
                    a = Color.FromArgb(52, 211, 153);
                    b = Color.FromArgb(34, 211, 238);
                    c = Color.FromArgb(226, 250, 242);
                    break;
                default:
                    a = Color.FromArgb(16, 185, 129);
                    b = Color.FromArgb(34, 211, 238);
                    c = Color.FromArgb(99, 102, 241);
                    break;
            }
        }

        private static float Smooth(float edge0, float edge1, float value)
        {
            float t = (value - edge0) / (edge1 - edge0);
            if (t < 0f)
            {
                return 0f;
            }
            if (t > 1f)
            {
                return 1f;
            }
            return t * t * (3f - (2f * t));
        }

        // Four drifting colour wells warped by a slow sine field: liquid, not a
        // shaded sphere. Every pixel keeps its own alpha so the edge is soft.
        private void RenderField()
        {
            Color a, b, c;
            Palette(out a, out b, out c);

            float t = _phase;
            float amp = 0.30f + (_level * 0.22f);
            float x1 = (float)Math.Cos(t * 0.9) * amp;
            float y1 = (float)Math.Sin(t * 1.15) * amp;
            float x2 = (float)Math.Cos((t * 1.3) + 2.1) * amp * 0.92f;
            float y2 = (float)Math.Sin((t * 0.8) + 1.2) * amp * 0.92f;
            float x3 = (float)Math.Cos((t * 0.7) + 4.0) * amp * 0.76f;
            float y3 = (float)Math.Sin((t * 1.4) + 3.0) * amp * 0.76f;
            float k = 8f - (_level * 2f);

            for (int y = 0; y < FieldSize; y++)
            {
                float ny = (((y + 0.5f) / FieldSize) * 2f) - 1f;
                for (int x = 0; x < FieldSize; x++)
                {
                    float nx = (((x + 0.5f) / FieldSize) * 2f) - 1f;

                    float wx = nx + (0.10f * (float)Math.Sin((2.6 * ny) + (t * 1.2f)))
                                  + (0.05f * (float)Math.Sin((4.1 * nx) - (t * 0.8f)));
                    float wy = ny + (0.10f * (float)Math.Cos((2.2 * nx) - t))
                                  + (0.05f * (float)Math.Cos((3.7 * ny) + (t * 0.7f)));

                    float d = (float)Math.Sqrt((wx * wx) + (wy * wy));

                    float dx = wx - x1;
                    float dy = wy - y1;
                    float w1 = 1f / (1f + (((dx * dx) + (dy * dy)) * k));

                    dx = wx - x2;
                    dy = wy - y2;
                    float w2 = 1f / (1f + (((dx * dx) + (dy * dy)) * k * 1.15f));

                    dx = wx - x3;
                    dy = wy - y3;
                    float w3 = 1f / (1f + (((dx * dx) + (dy * dy)) * k * 0.8f));

                    float wsum = w1 + w2 + w3;
                    float r = ((a.R * w1) + (b.R * w2) + (c.R * w3)) / wsum;
                    float g = ((a.G * w1) + (b.G * w2) + (c.G * w3)) / wsum;
                    float bl = ((a.B * w1) + (b.B * w2) + (c.B * w3)) / wsum;

                    float lum = (0.299f * r) + (0.587f * g) + (0.114f * bl);
                    r = lum + ((r - lum) * 1.5f);
                    g = lum + ((g - lum) * 1.5f);
                    bl = lum + ((bl - lum) * 1.5f);

                    int index = (y * FieldSize) + x;
                    if (d > 0.98f)
                    {
                        _pixels[index] = 0;
                        continue;
                    }

                    float body = Smooth(1.05f, 0.28f, d);
                    float hue = Smooth(1.25f, 0.55f, d);

                    float shade = 1f - (0.30f * Smooth(-0.2f, 0.9f, (nx * 0.55f) + (ny * 0.85f)));
                    r *= shade;
                    g *= shade;
                    bl *= shade;

                    float hx = wx + 0.26f;
                    float hy = wy + 0.30f;
                    float spec = 1f / (1f + (((hx * hx) + (hy * hy)) * 90f));
                    r += 150f * spec * body;
                    g += 190f * spec * body;
                    bl += 220f * spec * body;

                    float alpha = body * (0.55f + (0.35f * hue) + (0.10f * _level));
                    if (alpha > 0.97f)
                    {
                        alpha = 0.97f;
                    }

                    if (alpha < 0.004f)
                    {
                        _pixels[index] = 0;
                        continue;
                    }

                    int red = r > 255f ? 255 : (int)r;
                    int green = g > 255f ? 255 : (int)g;
                    int blue = bl > 255f ? 255 : (int)bl;

                    _pixels[index] = ((int)(alpha * 255f) << 24) | (red << 16) | (green << 8) | blue;
                }
            }

            BitmapData data = _field.LockBits(new Rectangle(0, 0, FieldSize, FieldSize),
                ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            Marshal.Copy(_pixels, 0, data.Scan0, _pixels.Length);
            _field.UnlockBits(data);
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

        private void Compose()
        {
            RenderField();

            using (Graphics g = Graphics.FromImage(_layer))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;

                Rectangle glow = new Rectangle(
                    (SurfaceWidth - GlowSize) / 2, OrbCenterY - (GlowSize / 2), GlowSize, GlowSize);

                using (ImageAttributes halo = new ImageAttributes())
                {
                    ColorMatrix matrix = new ColorMatrix();
                    matrix.Matrix33 = 0.38f;
                    halo.SetColorMatrix(matrix);
                    g.DrawImage(_field, glow, 0, 0, FieldSize, FieldSize, GraphicsUnit.Pixel, halo);
                }

                Rectangle orb = new Rectangle(
                    (SurfaceWidth - OrbSize) / 2, OrbCenterY - (OrbSize / 2), OrbSize, OrbSize);
                g.DrawImage(_field, orb);

                string heard = _heard.Trim();
                if (heard.Length == 0)
                {
                    heard = "\u2026";
                }
                else if (heard.Length > 40)
                {
                    heard = heard.Substring(0, 39) + "\u2026";
                }

                DrawCentered(g, "\u201c" + heard + "\u201d", _heardFont,
                    Theme.Fore, 262);

                if (_caption.Length > 0)
                {
                    DrawCentered(g, _caption.ToUpperInvariant(), _captionFont, Accent(), 286);
                }
            }

            using (Graphics s = Graphics.FromImage(_surface))
            {
                s.Clear(Color.Transparent);
                s.CompositingMode = CompositingMode.SourceOver;
                s.CompositingQuality = CompositingQuality.HighQuality;

                using (ImageAttributes fade = new ImageAttributes())
                {
                    ColorMatrix matrix = new ColorMatrix();
                    matrix.Matrix33 = _alpha;
                    fade.SetColorMatrix(matrix);
                    s.DrawImage(_layer, new Rectangle(0, 0, SurfaceWidth, SurfaceHeight),
                        0, 0, SurfaceWidth, SurfaceHeight, GraphicsUnit.Pixel, fade);
                }
            }
        }

        // Single line, centred, with a dark outline so it stays readable on a
        // light desktop as well as a dark one. The orb floats, so there is no
        // plate behind the words.
        private static void DrawCentered(Graphics g, string text, Font font, Color color, int y)
        {
            using (StringFormat format = new StringFormat())
            {
                format.Alignment = StringAlignment.Center;
                format.LineAlignment = StringAlignment.Near;
                format.FormatFlags = StringFormatFlags.NoWrap;

                using (SolidBrush outline = new SolidBrush(Color.FromArgb(170, 0, 0, 0)))
                {
                    for (int i = 0; i < Outline.Length; i++)
                    {
                        Rectangle shadow = new Rectangle(Outline[i, 0], y + Outline[i, 1], SurfaceWidth, 24);
                        g.DrawString(text, font, outline, shadow, format);
                    }
                }

                using (SolidBrush brush = new SolidBrush(color))
                {
                    g.DrawString(text, font, brush, new Rectangle(0, y, SurfaceWidth, 24), format);
                }
            }
        }

        private static readonly int[,] Outline = { { -1, 0 }, { 1, 0 }, { 0, -1 }, { 0, 1 }, { 1, 1 } };

        private void Blit()
        {
            if (!IsHandleCreated)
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
                _field.Dispose();
                _layer.Dispose();
                _surface.Dispose();
                _heardFont.Dispose();
                _captionFont.Dispose();
                MicLevel.Stop();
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
    // Microphone level over winmm waveIn: average of 16-bit samples, smoothed.
    // Started only while the orb is on screen; any failure leaves the orb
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
