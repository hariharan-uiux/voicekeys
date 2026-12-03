using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace VoiceKeys
{
    // Monolith Technical Grid: edge-to-edge 1px hairlines, zero radius,
    // monospace telemetry, colour only for verifiable status.
    internal static class Theme
    {
        public static readonly Color Bg = Color.FromArgb(9, 9, 11);
        public static readonly Color Raised = Color.FromArgb(18, 18, 21);
        public static readonly Color Hover = Color.FromArgb(24, 24, 27);
        public static readonly Color Border = Color.FromArgb(39, 39, 42);
        public static readonly Color Fore = Color.FromArgb(250, 250, 250);
        public static readonly Color Muted = Color.FromArgb(161, 161, 170);
        public static readonly Color Faint = Color.FromArgb(113, 113, 122);
        public static readonly Color Dim = Color.FromArgb(82, 82, 91);
        public static readonly Color Emerald = Color.FromArgb(52, 211, 153);
        public static readonly Color Amber = Color.FromArgb(251, 191, 36);
        public static readonly Color Rose = Color.FromArgb(248, 113, 113);

        public static Font Mono(float size, FontStyle style)
        {
            return new Font("Consolas", size, style, GraphicsUnit.Point);
        }

        public static Font Sans(float size, FontStyle style)
        {
            return new Font("Segoe UI", size, style, GraphicsUnit.Point);
        }

        public static void Fill(Graphics g, Color color, Rectangle r)
        {
            using (SolidBrush b = new SolidBrush(color))
            {
                g.FillRectangle(b, r);
            }
        }

        public static void Line(Graphics g, Color color, int x, int y, int w, int h)
        {
            Fill(g, color, new Rectangle(x, y, w, h));
        }

        public static void Draw(Graphics g, string text, Font font, Color color, Rectangle r, TextFormatFlags flags)
        {
            TextRenderer.DrawText(g, text, font, r, color,
                flags | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
        }

        // Returns the painted width of the chip, including its 1px frame.
        public static int Chip(Graphics g, string text, int x, int y, int height, Font font, Color fg)
        {
            int width = TextRenderer.MeasureText(g, text, font).Width + 16;
            Rectangle frame = new Rectangle(x, y, width, height);
            Fill(g, Hover, frame);
            using (Pen p = new Pen(Border))
            {
                g.DrawRectangle(p, x, y, width - 1, height - 1);
            }
            TextRenderer.DrawText(g, text, font, frame, fg,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
            return width;
        }
    }

    internal struct HudState
    {
        public bool Listening;
        public bool RequireWake;
        public bool EngineReady;
        public string Engine;
        public string WakeWord;
        public string LastHeard;
        public int Confidence;
    }

    internal sealed class HudHeader : Panel
    {
        public HudHeader()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer, true);
            BackColor = Theme.Bg;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Theme.Fill(g, Theme.Bg, ClientRectangle);
            Theme.Line(g, Theme.Border, 0, Height - 1, Width, 1);

            using (Font title = Theme.Sans(12.5f, FontStyle.Bold))
            using (Font tag = Theme.Mono(7.25f, FontStyle.Regular))
            using (Font ver = Theme.Mono(7.25f, FontStyle.Regular))
            {
                Theme.Draw(g, "VOICEKEYS", title, Theme.Fore,
                    new Rectangle(18, 9, 260, 20), TextFormatFlags.Left);
                Theme.Draw(g, "VOICE  >  MEDIA KEYS  //  LOCAL", tag, Theme.Faint,
                    new Rectangle(19, 29, 320, 12), TextFormatFlags.Left);
                Theme.Draw(g, "v1.2", ver, Theme.Dim,
                    new Rectangle(Width - 200, 0, 108, Height),
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
            }
        }
    }

    internal sealed class StatCell : Panel
    {
        private readonly string _caption;
        private string _value = "";
        private string _sub = "";
        private Color _accent = Theme.Fore;
        private bool _alive;

        public StatCell(string caption)
        {
            _caption = caption;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer, true);
            BackColor = Theme.Bg;
        }

        public void Set(string value, Color accent, bool alive)
        {
            if (value == _value && accent == _accent && alive == _alive)
            {
                return;
            }
            _value = value;
            _accent = accent;
            _alive = alive;
            Invalidate();
        }

        public void SetSub(string text)
        {
            if (text == _sub)
            {
                return;
            }
            _sub = text;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Theme.Fill(g, Theme.Bg, ClientRectangle);
            Theme.Line(g, Theme.Border, Width - 1, 0, 1, Height);
            Theme.Line(g, Theme.Border, 0, Height - 1, Width, 1);

            using (Font cap = Theme.Mono(7.25f, FontStyle.Regular))
            using (Font val = Theme.Mono(10.5f, FontStyle.Bold))
            {
                Theme.Draw(g, _caption, cap, Theme.Faint,
                    new Rectangle(14, 13, Width - 28, 12), TextFormatFlags.Left);

                if (_alive)
                {
                    Theme.Fill(g, _accent, new Rectangle(14, 35, 6, 6));
                }

                Theme.Draw(g, _value, val, _accent,
                    new Rectangle(_alive ? 28 : 14, 29, Width - (_alive ? 42 : 28), 18),
                    TextFormatFlags.Left | TextFormatFlags.EndEllipsis);

                if (_sub.Length > 0)
                {
                    Theme.Draw(g, _sub, cap, Theme.Dim,
                        new Rectangle(14, 51, Width - 28, 11), TextFormatFlags.Left);
                }
            }
        }
    }

    internal sealed class CommandRow : Panel
    {
        private readonly string _index;
        private readonly string _phrase;
        private readonly string _aliases;
        private readonly string _action;
        private bool _hover;

        public CommandRow(string index, string phrase, string aliases, string action)
        {
            _index = index;
            _phrase = phrase;
            _aliases = aliases;
            _action = action;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer, true);
            BackColor = Theme.Bg;
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Theme.Fill(g, _hover ? Theme.Raised : Theme.Bg, ClientRectangle);
            Theme.Line(g, Theme.Border, 0, Height - 1, Width, 1);

            using (Font idx = Theme.Mono(8f, FontStyle.Regular))
            using (Font chip = Theme.Mono(9f, FontStyle.Regular))
            using (Font aliasFont = Theme.Mono(8f, FontStyle.Regular))
            using (Font actionFont = Theme.Mono(8f, FontStyle.Bold))
            {
                Theme.Draw(g, _index, idx, Theme.Dim, new Rectangle(16, 0, 24, Height),
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter);

                int chipHeight = 24;
                int x = 44;
                x += Theme.Chip(g, _phrase, x, (Height - chipHeight) / 2, chipHeight, chip, Theme.Fore) + 10;

                int actionLeft = Width - 190;
                Rectangle aliasRect = new Rectangle(x, 0, Math.Max(0, actionLeft - x - 8), Height);
                Theme.Draw(g, _aliases, aliasFont, Theme.Faint, aliasRect,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);

                Theme.Draw(g, _action, actionFont, Theme.Muted,
                    new Rectangle(Width - 174, 0, 158, Height),
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
            }
        }
    }

    internal sealed class SectionHeader : Panel
    {
        private string _prefix = "PREFIX  computer +";
        private string _count = "07";

        public void SetCount(int value)
        {
            string next = value.ToString("00");
            if (next != _count)
            {
                _count = next;
                Invalidate();
            }
        }

        public void SetPrefix(bool requireWake, string wakeWord)
        {
            string next = requireWake ? "PREFIX  " + wakeWord + " +" : "PREFIX  none";
            if (next != _prefix)
            {
                _prefix = next;
                Invalidate();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Theme.Fill(g, Theme.Bg, ClientRectangle);
            Theme.Line(g, Theme.Border, 0, Height - 1, Width, 1);

            using (Font label = Theme.Mono(8f, FontStyle.Bold))
            using (Font tag = Theme.Mono(7.5f, FontStyle.Regular))
            {
                Theme.Draw(g, "+  COMMAND SET", label, Theme.Muted,
                    new Rectangle(16, 0, 200, Height), TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
                Theme.Draw(g, _count, tag, Theme.Emerald,
                    new Rectangle(150, 0, 30, Height), TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
                Theme.Draw(g, _prefix, tag, Theme.Dim,
                    new Rectangle(Width - 330, 0, 314, Height),
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
            }
        }
    }

    internal sealed class HudRow
    {
        public string Index;
        public string Phrase;
        public string Aliases;
        public string Action;

        public HudRow(string index, string phrase, string aliases, string action)
        {
            Index = index;
            Phrase = phrase;
            Aliases = aliases;
            Action = action;
        }
    }

    internal sealed class HudButton : Button
    {
        private readonly Color _idle;
        private readonly Color _over;

        public HudButton(string caption, Color back, Color hover, Color text, bool outline)
        {
            Text = caption;
            _idle = back;
            _over = hover;
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = outline ? 1 : 0;
            FlatAppearance.BorderColor = Theme.Border;
            FlatAppearance.MouseOverBackColor = hover;
            FlatAppearance.MouseDownBackColor = hover;
            BackColor = back;
            ForeColor = text;
            Font = Theme.Mono(8.25f, FontStyle.Bold);
            Cursor = Cursors.Hand;
            TabStop = false;
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            BackColor = _over;
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            BackColor = _idle;
            base.OnMouseLeave(e);
        }
    }

    internal sealed class HudForm : Form
    {
        private const int W = 780;
        private const int MaxRows = 12;

        private readonly Func<HudState> _state;
        private readonly Action _toggle;
        private readonly StatCell _mic;
        private readonly StatCell _wake;
        private readonly StatCell _engine;
        private readonly StatCell _heard;
        private readonly SectionHeader _section;
        private readonly HudButton _pause;
        private readonly Timer _poll;

        public HudForm(Func<HudState> state, Action toggle, List<HudRow> rows)
        {
            _state = state;
            _toggle = toggle;

            if (rows.Count > MaxRows)
            {
                rows = rows.GetRange(0, MaxRows);
            }
            int h = 156 + (rows.Count * 50) + 24 + 70;

            Text = "VoiceKeys";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(W + 2, h + 2);
            BackColor = Theme.Border;
            Padding = new Padding(1);
            ShowInTaskbar = false;
            KeyPreview = true;
            AutoScaleMode = AutoScaleMode.None;
            DoubleBuffered = true;
            MaximizeBox = false;
            MinimizeBox = false;

            Panel root = new Panel();
            root.Dock = DockStyle.Fill;
            root.BackColor = Theme.Bg;
            root.MouseDown += DragWindow;

            HudHeader header = new HudHeader();
            header.SetBounds(0, 0, W, 48);
            header.MouseDown += DragWindow;

            HudButton minimize = new HudButton("\u2014", Theme.Bg, Theme.Hover, Theme.Muted, false);
            minimize.SetBounds(W - 88, 0, 44, 47);
            minimize.Font = Theme.Sans(9f, FontStyle.Regular);
            minimize.Click += delegate { WindowState = FormWindowState.Minimized; };

            HudButton close = new HudButton("\u00d7", Theme.Bg, Theme.Hover, Theme.Muted, false);
            close.SetBounds(W - 44, 0, 44, 47);
            close.Font = Theme.Sans(11f, FontStyle.Regular);
            close.Click += delegate { Close(); };

            _mic = new StatCell("MIC INPUT");
            _wake = new StatCell("WAKE WORD");
            _engine = new StatCell("ENGINE");
            _heard = new StatCell("LAST HEARD");
            int cellWidth = W / 4;
            _mic.SetBounds(0, 48, cellWidth, 72);
            _wake.SetBounds(cellWidth, 48, cellWidth, 72);
            _engine.SetBounds(cellWidth * 2, 48, cellWidth, 72);
            _heard.SetBounds(cellWidth * 3, 48, cellWidth, 72);
            StatCell[] strip = new StatCell[] { _mic, _wake, _engine, _heard };
            for (int i = 0; i < strip.Length; i++)
            {
                strip[i].MouseDown += DragWindow;
            }

            _section = new SectionHeader();
            _section.SetBounds(0, 120, W, 36);
            _section.SetCount(rows.Count);
            _section.MouseDown += DragWindow;

            Panel rowsHost = new Panel();
            rowsHost.SetBounds(0, 156, W, rows.Count * 50);
            rowsHost.BackColor = Theme.Bg;

            for (int i = 0; i < rows.Count; i++)
            {
                CommandRow row = new CommandRow(rows[i].Index, rows[i].Phrase, rows[i].Aliases, rows[i].Action);
                row.SetBounds(0, i * 50, W, 50);
                rowsHost.Controls.Add(row);
            }

            Panel meta = new Panel();
            meta.SetBounds(0, 156 + (rows.Count * 50), W, 24);
            meta.BackColor = Theme.Bg;
            meta.Paint += delegate(object s, PaintEventArgs e)
            {
                Theme.Line(e.Graphics, Theme.Border, 0, 0, meta.Width, 1);
                using (Font f = Theme.Mono(7f, FontStyle.Regular))
                {
                    Theme.Draw(e.Graphics, "SAPI GRAMMAR  //  OFFLINE  //  NO NETWORK", f, Theme.Dim,
                        new Rectangle(16, 0, meta.Width - 32, meta.Height), TextFormatFlags.Left);
                    Theme.Draw(e.Graphics, "BUILD 1.1.0", f, Theme.Dim,
                        new Rectangle(16, 0, meta.Width - 32, meta.Height), TextFormatFlags.Right);
                }
            };

            Panel footer = new Panel();
            footer.SetBounds(0, h - 70, W, 70);
            footer.BackColor = Theme.Bg;
            footer.Paint += delegate(object s, PaintEventArgs e)
            {
                Theme.Line(e.Graphics, Theme.Border, 0, 0, footer.Width, 1);
                using (Font f = Theme.Mono(7.5f, FontStyle.Regular))
                {
                    Theme.Draw(e.Graphics, "ESC  CLOSE      TRAY ICON DOUBLE-CLICK   LISTEN / PAUSE",
                        f, Theme.Dim, new Rectangle(16, 0, 420, footer.Height),
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
                }
            };

            _pause = new HudButton("PAUSE", Theme.Bg, Theme.Hover, Theme.Muted, true);
            _pause.SetBounds(W - 132 - 116 - 28, 18, 132, 34);
            _pause.Click += delegate { _toggle(); RefreshState(); };

            HudButton done = new HudButton("CLOSE", Theme.Fore, Color.FromArgb(228, 228, 231), Color.FromArgb(24, 24, 27), false);
            done.SetBounds(W - 116 - 16, 18, 116, 34);
            done.Click += delegate { Close(); };

            footer.Controls.Add(_pause);
            footer.Controls.Add(done);
            meta.MouseDown += DragWindow;
            footer.MouseDown += DragWindow;

            root.Controls.Add(meta);
            root.Controls.Add(footer);
            root.Controls.Add(_section);
            root.Controls.Add(rowsHost);
            root.Controls.Add(_heard);
            root.Controls.Add(_engine);
            root.Controls.Add(_wake);
            root.Controls.Add(_mic);
            root.Controls.Add(header);
            root.Controls.Add(close);
            root.Controls.Add(minimize);
            close.BringToFront();
            minimize.BringToFront();

            Controls.Add(root);

            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape)
                {
                    Close();
                }
            };

            _poll = new Timer();
            _poll.Interval = 400;
            _poll.Tick += delegate { RefreshState(); };
            _poll.Start();

            RefreshState();
        }

        private void DragWindow(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left)
            {
                return;
            }
            ReleaseCapture();
            SendMessage(Handle, 0xA1, new IntPtr(0x2), IntPtr.Zero);
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool ReleaseCapture();

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        public void RefreshState()
        {
            HudState s = _state();

            if (!s.EngineReady)
            {
                _mic.Set("OFFLINE", Theme.Rose, true);
                _engine.Set(s.Engine, Theme.Rose, true);
            }
            else
            {
                _mic.Set(s.Listening ? "ACTIVE" : "PAUSED", s.Listening ? Theme.Emerald : Theme.Amber, true);
                _engine.Set(s.Engine, Theme.Muted, false);
            }

            _wake.Set(s.RequireWake ? s.WakeWord.ToUpperInvariant() + " +" : "ANY PHRASE",
                s.RequireWake ? Theme.Fore : Theme.Amber, false);

            string heard = "\u2014";
            Color heardColor = Theme.Faint;
            if (!string.IsNullOrEmpty(s.LastHeard))
            {
                heard = "\u201c" + s.LastHeard + "\u201d";
                heardColor = s.Confidence >= 60 ? Theme.Fore : Theme.Amber;
            }
            _heard.Set(heard, heardColor, false);

            _engine.SetSub(s.EngineReady ? "GRAMMAR 07  " + (s.RequireWake ? "GATED" : "BARE") : "RESTARTING");
            _heard.SetSub(s.LastHeard.Length > 0 ? "CONF " + s.Confidence + "%" : "NO UTTERANCE");

            _section.SetPrefix(s.RequireWake, s.WakeWord);
            _pause.Text = s.Listening ? "PAUSE" : "RESUME";
            _pause.ForeColor = s.Listening ? Theme.Muted : Theme.Fore;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _poll != null)
            {
                _poll.Stop();
                _poll.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    // Dark tray menu: flat surfaces, hairline separators, emerald check squares.
    internal sealed class MonolithColors : ProfessionalColorTable
    {
        public override Color MenuBorder { get { return Theme.Border; } }
        public override Color MenuItemBorder { get { return Theme.Hover; } }
        public override Color MenuItemSelected { get { return Theme.Hover; } }
        public override Color MenuItemSelectedGradientBegin { get { return Theme.Hover; } }
        public override Color MenuItemSelectedGradientEnd { get { return Theme.Hover; } }
        public override Color MenuItemPressedGradientBegin { get { return Theme.Raised; } }
        public override Color MenuItemPressedGradientEnd { get { return Theme.Raised; } }
        public override Color ToolStripDropDownBackground { get { return Theme.Bg; } }
        public override Color ImageMarginGradientBegin { get { return Theme.Bg; } }
        public override Color ImageMarginGradientMiddle { get { return Theme.Bg; } }
        public override Color ImageMarginGradientEnd { get { return Theme.Bg; } }
        public override Color SeparatorDark { get { return Theme.Border; } }
        public override Color SeparatorLight { get { return Theme.Border; } }
        public override Color CheckBackground { get { return Theme.Bg; } }
        public override Color CheckSelectedBackground { get { return Theme.Hover; } }
        public override Color CheckPressedBackground { get { return Theme.Hover; } }
    }

    internal sealed class MonolithMenuRenderer : ToolStripProfessionalRenderer
    {
        private readonly Font _font = Theme.Mono(9f, FontStyle.Regular);

        public MonolithMenuRenderer() : base(new MonolithColors())
        {
            RoundedEdges = false;
        }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            Theme.Fill(e.Graphics, Theme.Bg, new Rectangle(Point.Empty, e.ToolStrip.Size));
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            using (Pen p = new Pen(Theme.Border))
            {
                e.Graphics.DrawRectangle(p, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
            }
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected || !e.Item.Enabled)
            {
                return;
            }
            Rectangle fill = new Rectangle(1, 1, e.Item.Width - 2, e.Item.Height - 2);
            Theme.Fill(e.Graphics, Theme.Hover, fill);
            Theme.Line(e.Graphics, Theme.Muted, 1, 3, 1, e.Item.Height - 6);
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextFont = _font;
            e.TextColor = !e.Item.Enabled ? Theme.Dim : (e.Item.Selected ? Theme.Fore : Theme.Muted);
            base.OnRenderItemText(e);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            Rectangle box = new Rectangle(e.ImageRectangle.X + 2,
                e.ImageRectangle.Y + (e.ImageRectangle.Height / 2) - 4, 9, 9);

            Theme.Fill(e.Graphics, Theme.Emerald, box);
            using (Pen tick = new Pen(Theme.Bg, 1.6f))
            {
                e.Graphics.DrawLine(tick, box.Left + 2, box.Top + 4, box.Left + 4, box.Top + 6);
                e.Graphics.DrawLine(tick, box.Left + 4, box.Top + 6, box.Right - 2, box.Top + 2);
            }
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            Theme.Line(e.Graphics, Theme.Border, 12, e.Item.Height / 2, e.Item.Width - 24, 1);
        }
    }
}
