using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace RoTrap
{
    static class Theme
    {
        public static readonly Color Back = Color.FromArgb(15, 10, 13);
        public static readonly Color Side = Color.FromArgb(9, 6, 8);
        public static readonly Color Card = Color.FromArgb(27, 18, 22);
        public static readonly Color Control = Color.FromArgb(47, 30, 36);
        public static readonly Color Hover = Color.FromArgb(70, 39, 47);
        public static readonly Color Edge = Color.FromArgb(52, 33, 40);
        public static readonly Color Text = Color.FromArgb(247, 240, 241);
        public static readonly Color Dim = Color.FromArgb(166, 143, 150);
        public static readonly Color Accent = Color.FromArgb(235, 40, 62);
        public static readonly Color AccentHot = Color.FromArgb(255, 82, 92);
        public static readonly Color AccentDark = Color.FromArgb(128, 10, 36);

        public static float Scale = 1f;
        public static int S(int value) { return (int)Math.Round(value * Scale); }

        public static Color Mix(Color a, Color b, float t)
        {
            return Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }

        public static GraphicsPath Round(RectangleF r, float radius)
        {
            var path = new GraphicsPath();
            float d = Math.Max(1, Math.Min(radius * 2, Math.Min(r.Width, r.Height)));
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static void Smooth(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        }

        public static Font Font(float size, bool bold)
        {
            return new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular);
        }

        public static Label Label(string text, int x, int y, int w, int h, bool dim = false, float size = 9.5f, bool bold = false)
        {
            return new Label { Text = text, Left = x, Top = y, Width = w, Height = h, ForeColor = dim ? Dim : Text, Font = Font(size, bold), UseMnemonic = false };
        }

        // The RoTrap mark: a red rounded tile with a slanted play shape.
        public static void Logo(Graphics g, RectangleF r)
        {
            using (var path = Round(r, r.Width * 0.28f))
            using (var fill = new LinearGradientBrush(r, AccentHot, AccentDark, 55f))
                g.FillPath(fill, path);
            float u = r.Width / 32f;
            using (var white = new SolidBrush(Color.White))
                g.FillPolygon(white, new[] { new PointF(r.X + 11 * u, r.Y + 8 * u), new PointF(r.X + 25 * u, r.Y + 16 * u), new PointF(r.X + 11 * u, r.Y + 24 * u) });
            using (var cut = new SolidBrush(AccentDark))
                g.FillPolygon(cut, new[] { new PointF(r.X + 14 * u, r.Y + 13 * u), new PointF(r.X + 19 * u, r.Y + 16 * u), new PointF(r.X + 14 * u, r.Y + 19 * u) });
        }

        public static void Prepare(Form f, int w, int h)
        {
            f.Text = "RoTrap";
            f.Font = Font(9.5f, false);
            f.AutoScaleMode = AutoScaleMode.None; // scaled by hand with Theme.Scale
            f.ClientSize = new Size(S(w), S(h));
            f.BackColor = Back;
            f.ForeColor = Text;
            f.FormBorderStyle = FormBorderStyle.FixedSingle;
            f.MaximizeBox = false;
            f.StartPosition = FormStartPosition.CenterScreen;
            try { f.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            f.HandleCreated += (s, e) => { DarkTitleBar(f.Handle); ApplyWindowStyle(f); };
        }

        [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

        static void DarkTitleBar(IntPtr window)
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) return;
            try
            {
                int on = 1;
                DwmSetWindowAttribute(window, 20, ref on, 4);
                int colour = 9 | (6 << 8) | (8 << 16); // Windows 11 caption colour, matching the sidebar
                DwmSetWindowAttribute(window, 35, ref colour, 4);
            }
            catch { }
        }

        [System.Runtime.InteropServices.DllImport("uxtheme.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern int SetWindowTheme(IntPtr window, string app, string ids);

        public static void DarkScrollBars(IntPtr window)
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) return;
            try { SetWindowTheme(window, "DarkMode_Explorer", null); }
            catch { }
        }

        public static int Opacity = 92; // percent; the whole window fades evenly

        public static void ApplyWindowStyle(Form f)
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) return;
            f.Opacity = Math.Max(70, Math.Min(100, Opacity)) / 100.0;
            try
            {
                int round = 2; // Windows 11 rounded corners
                DwmSetWindowAttribute(f.Handle, 33, ref round, 4);
            }
            catch (Exception ex) { Log.Write("Rounded window corners are not available: " + ex.Message); }
        }

        public static void Error(string message)
        {
            MessageBox.Show(message, "RoTrap", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    // A rounded box that groups related settings.
    class Card : Panel
    {
        public Card(int x, int y, int w, int h)
        {
            SetBounds(x, y, w, h);
            BackColor = Theme.Card;
            DoubleBuffered = true;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Theme.Back);
            Theme.Smooth(g);
            using (var path = Theme.Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), Theme.S(22)))
            using (var fill = new SolidBrush(Theme.Card))
            using (var edge = new Pen(Theme.Edge))
            {
                g.FillPath(fill, path);
                g.DrawPath(edge, path);
            }
        }
    }

    // The large banner on the Play page.
    class Hero : Panel
    {
        public string Heading = "Ready to play";
        string status = "";
        public string Status { get { return status; } set { status = value; Invalidate(); } }

        public Hero(int x, int y, int w, int h)
        {
            SetBounds(x, y, w, h);
            BackColor = Theme.Back;
            DoubleBuffered = true;
        }

        // Also used by the button on top, so its rounded corners blend into the banner.
        public void Backdrop(Graphics g)
        {
            g.Clear(Theme.Back);
            Theme.Smooth(g);
            var r = new RectangleF(0, 0, Width, Height);
            using (var path = Theme.Round(r, Theme.S(32)))
            {
                using (var fill = new LinearGradientBrush(r, Theme.Mix(Theme.AccentDark, Theme.Accent, 0.25f), Color.FromArgb(38, 12, 20), 22f))
                    g.FillPath(fill, path);
                var state = g.Save();
                g.SetClip(path, CombineMode.Intersect);
                using (var glow = new SolidBrush(Color.FromArgb(22, 255, 255, 255)))
                {
                    g.FillEllipse(glow, Width - Theme.S(250), -Theme.S(120), Theme.S(330), Theme.S(330));
                    g.FillEllipse(glow, Width - Theme.S(190), -Theme.S(60), Theme.S(210), Theme.S(210));
                }
                g.Restore(state);
            }
            float mark = Theme.S(104);
            Theme.Logo(g, new RectangleF(Width - Theme.S(137), (Height - mark) / 2, mark, mark));
            using (var big = Theme.Font(22f, true))
            using (var small = Theme.Font(9.5f, false))
            using (var white = new SolidBrush(Theme.Text))
            using (var soft = new SolidBrush(Color.FromArgb(215, 247, 225, 228)))
            {
                g.DrawString(Heading, big, white, Theme.S(24), Theme.S(24));
                g.DrawString(status, small, soft, new RectangleF(Theme.S(28), Theme.S(74), Theme.S(420), Theme.S(44)));
            }
        }

        protected override void OnPaint(PaintEventArgs e) { Backdrop(e.Graphics); }
    }

    // Base for controls that fade smoothly when the pointer is over them.
    abstract class Animated : Control
    {
        readonly Timer timer = new Timer { Interval = 15 };
        protected float Glow, Slide;
        bool over, down;
        protected bool Down { get { return down; } }
        protected virtual float SlideTarget { get { return 0; } }

        protected Animated()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
            Cursor = Cursors.Hand;
            TabStop = true;
            timer.Tick += (s, e) =>
            {
                Glow = Step(Glow, over || Focused ? 1 : 0);
                Slide = Step(Slide, SlideTarget);
                if (Glow == (over || Focused ? 1 : 0) && Slide == SlideTarget) timer.Stop();
                Invalidate();
            };
        }

        static float Step(float now, float target) { return Math.Abs(target - now) < 0.18f ? target : now + Math.Sign(target - now) * 0.18f; }

        protected void Animate() { timer.Start(); }
        protected override void OnMouseEnter(EventArgs e) { over = true; Animate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { over = down = false; Animate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { down = true; Focus(); Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnGotFocus(EventArgs e) { Animate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Animate(); base.OnLostFocus(e); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) OnClick(EventArgs.Empty);
            base.OnKeyDown(e);
        }

        protected void ClearBehind(Graphics g)
        {
            var hero = Parent as Hero;
            if (hero == null) { g.Clear(Parent.BackColor); Theme.Smooth(g); return; }
            var state = g.Save();
            g.TranslateTransform(-Left, -Top);
            hero.Backdrop(g);
            g.Restore(state);
            Theme.Smooth(g);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) timer.Dispose();
            base.Dispose(disposing);
        }
    }

    class FlatButton : Animated
    {
        public bool Primary;

        public FlatButton(string text, int x, int y, int w, int h)
        {
            Text = text;
            SetBounds(x, y, w, h);
            Font = Theme.Font(9.5f, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            ClearBehind(g);
            var r = new RectangleF(0.5f, 0.5f + (Down ? 1 : 0), Width - 1.5f, Height - 2f);
            using (var path = Theme.Round(r, Height / 2f))
            {
                if (Primary)
                    using (var fill = new LinearGradientBrush(r, Theme.Mix(Theme.Accent, Theme.AccentHot, Glow), Theme.Mix(Color.FromArgb(182, 18, 52), Theme.Accent, Glow), 25f))
                        g.FillPath(fill, path);
                else
                    using (var fill = new SolidBrush(Theme.Mix(Theme.Control, Theme.Hover, Glow)))
                    using (var edge = new Pen(Theme.Mix(Theme.Edge, Theme.Accent, Glow * 0.7f)))
                    {
                        g.FillPath(fill, path);
                        g.DrawPath(edge, path);
                    }
            }
            using (var brush = new SolidBrush(Primary ? Color.White : Theme.Text))
            using (var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString(Text, Font, brush, r, format);
        }
    }

    // An on/off switch.
    class Toggle : Animated
    {
        bool value;
        public event EventHandler CheckedChanged;
        protected override float SlideTarget { get { return value ? 1 : 0; } }

        public bool Checked
        {
            get { return value; }
            set
            {
                if (this.value == value) return;
                this.value = value;
                Animate();
                if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty);
            }
        }

        public Toggle(bool initial, int x, int y)
        {
            value = initial;
            Slide = initial ? 1 : 0;
            SetBounds(x, y, 48, 26);
        }

        protected override void OnClick(EventArgs e) { Checked = !Checked; base.OnClick(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            ClearBehind(g);
            var track = new RectangleF(1, 1, Width - 3, Height - 3);
            using (var path = Theme.Round(track, track.Height / 2))
            using (var fill = new SolidBrush(Theme.Mix(Theme.Mix(Theme.Control, Theme.Hover, Glow), Theme.Mix(Theme.Accent, Theme.AccentHot, Glow), Slide)))
                g.FillPath(fill, path);
            float knob = track.Height - Theme.S(6);
            using (var white = new SolidBrush(Theme.Mix(Theme.Dim, Color.White, Slide)))
                g.FillEllipse(white, track.X + Theme.S(3) + Slide * (track.Width - knob - Theme.S(6)), track.Y + Theme.S(3), knob, knob);
        }
    }

    // A dark drop-down list.
    class Picker : Animated
    {
        readonly string[] labels;
        int index;
        ContextMenuStrip menu;
        public event Action<int> Picked;

        public Picker(string[] labels, int selected, int x, int y, int w)
        {
            this.labels = labels;
            index = selected;
            SetBounds(x, y, w, 30);
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            if (menu != null) menu.Dispose();
            menu = new ContextMenuStrip { Renderer = new ToolStripProfessionalRenderer(new MenuColors()), ShowImageMargin = false, BackColor = Theme.Card, Font = Font };
            for (int i = 0; i < labels.Length; i++)
            {
                int choice = i;
                var item = new ToolStripMenuItem(labels[i]) { ForeColor = i == index ? Theme.AccentHot : Theme.Text, AutoSize = false, Width = Width, Height = Theme.S(28) };
                item.Click += (s, a) => { index = choice; Invalidate(); if (Picked != null) Picked(choice); };
                menu.Items.Add(item);
            }
            menu.Show(this, new Point(0, Height + 2));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            ClearBehind(g);
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (var path = Theme.Round(r, Height / 2f))
            using (var fill = new SolidBrush(Theme.Mix(Theme.Control, Theme.Hover, Glow)))
            using (var edge = new Pen(Theme.Mix(Theme.Edge, Theme.Accent, Glow * 0.7f)))
            {
                g.FillPath(fill, path);
                g.DrawPath(edge, path);
            }
            using (var brush = new SolidBrush(Theme.Text))
            using (var format = new StringFormat { LineAlignment = StringAlignment.Center })
                g.DrawString(labels[index], Font, brush, new RectangleF(Theme.S(10), 0, Width - Theme.S(40), Height), format);
            using (var pen = new Pen(Theme.Dim, 1.6f * Theme.Scale))
            {
                float x = Width - Theme.S(22), y = Height / 2f - Theme.S(2);
                g.DrawLines(pen, new[] { new PointF(x, y), new PointF(x + Theme.S(5), y + Theme.S(5)), new PointF(x + Theme.S(10), y) });
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && menu != null) menu.Dispose();
            base.Dispose(disposing);
        }

        class MenuColors : ProfessionalColorTable
        {
            public override Color MenuItemSelected { get { return Theme.Hover; } }
            public override Color MenuItemBorder { get { return Theme.Accent; } }
            public override Color MenuBorder { get { return Theme.Edge; } }
            public override Color ToolStripDropDownBackground { get { return Theme.Card; } }
        }
    }

    // Sidebar entry: line icon, name, and a red marker when selected.
    class NavButton : Animated
    {
        bool selected;
        public bool Selected { get { return selected; } set { selected = value; Invalidate(); } }

        public NavButton(string text, int x, int y, int w, int h)
        {
            Text = text;
            SetBounds(x, y, w, h);
            Font = Theme.Font(10f, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            ClearBehind(g);
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (var path = Theme.Round(r, Height / 2f))
            {
                if (selected)
                    using (var fill = new LinearGradientBrush(r, Color.FromArgb(92, 18, 36), Color.FromArgb(30, 12, 18), 0f))
                        g.FillPath(fill, path);
                else if (Glow > 0)
                    using (var fill = new SolidBrush(Theme.Mix(Theme.Side, Theme.Card, Glow)))
                        g.FillPath(fill, path);
            }
            if (selected)
                using (var mark = Theme.Round(new RectangleF(0, Theme.S(11), Theme.S(4), Height - Theme.S(22)), Theme.S(2)))
                using (var red = new SolidBrush(Theme.AccentHot))
                    g.FillPath(red, mark);

            var state = g.Save();
            g.TranslateTransform(Theme.S(16), (Height - Theme.S(16)) / 2f);
            g.ScaleTransform(Theme.Scale, Theme.Scale);
            using (var pen = new Pen(selected ? Theme.AccentHot : Theme.Mix(Theme.Dim, Theme.Text, Glow), 1.7f))
            {
                pen.LineJoin = LineJoin.Round;
                if (Text == "Play") g.DrawPolygon(pen, new[] { new Point(3, 1), new Point(14, 8), new Point(3, 15) });
                else if (Text == "Mods")
                {
                    g.DrawRectangle(pen, 1, 1, 5, 5); g.DrawRectangle(pen, 10, 1, 5, 5);
                    g.DrawRectangle(pen, 1, 10, 5, 5); g.DrawRectangle(pen, 10, 10, 5, 5);
                }
                else if (Text == "Boost")
                    g.DrawPolygon(pen, new[] { new Point(9, 0), new Point(2, 9), new Point(7, 9), new Point(6, 16), new Point(14, 6), new Point(9, 6) });
                else if (Text == "FastFlags")
                {
                    g.DrawLine(pen, 2, 0, 2, 16);
                    g.DrawPolygon(pen, new[] { new Point(2, 1), new Point(15, 3), new Point(11, 6), new Point(15, 10), new Point(2, 9) });
                }
                else
                    using (var dot = new SolidBrush(pen.Color))
                    {
                        for (int i = 0; i < 3; i++) g.DrawLine(pen, 0, 2 + i * 6, 16, 2 + i * 6);
                        g.FillEllipse(dot, 9, -1, 6, 6); g.FillEllipse(dot, 2, 5, 6, 6); g.FillEllipse(dot, 7, 11, 6, 6);
                    }
            }
            g.Restore(state);
            using (var brush = new SolidBrush(selected ? Theme.Text : Theme.Mix(Theme.Dim, Theme.Text, Glow)))
            using (var format = new StringFormat { LineAlignment = StringAlignment.Center })
                g.DrawString(Text, Font, brush, new RectangleF(Theme.S(44), 0, Width - Theme.S(44), Height), format);
        }
    }

    // Horizontal slider for a whole number.
    class Slider : Animated
    {
        readonly int min, max;
        int value;
        public event Action<int> Changed; // while dragging
        public event Action<int> Released; // when the choice is final

        public Slider(int min, int max, int value, int x, int y, int w)
        {
            this.min = min; this.max = max;
            this.value = Math.Max(min, Math.Min(max, value));
            SetBounds(x, y, w, 26);
        }

        void Set(int next)
        {
            next = Math.Max(min, Math.Min(max, next));
            if (next == value) return;
            value = next;
            Invalidate();
            if (Changed != null) Changed(value);
        }

        void FromMouse(int x) { float pad = Height / 2f; Set(min + (int)Math.Round((x - pad) / (Width - pad * 2) * (max - min))); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); FromMouse(e.X); }
        protected override void OnMouseMove(MouseEventArgs e) { if (Down) FromMouse(e.X); base.OnMouseMove(e); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); if (Released != null) Released(value); }
        protected override bool IsInputKey(Keys key) { return key == Keys.Left || key == Keys.Right || base.IsInputKey(key); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode != Keys.Left && e.KeyCode != Keys.Right) return;
            Set(value + (e.KeyCode == Keys.Right ? 1 : -1));
            if (Released != null) Released(value);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            ClearBehind(g);
            float pad = Height / 2f, line = Theme.S(6);
            float at = pad + (Width - pad * 2) * (value - min) / (max - min);
            var all = new RectangleF(pad, pad - line / 2, Width - pad * 2, line);
            using (var path = Theme.Round(all, line / 2))
            using (var back = new SolidBrush(Theme.Control)) g.FillPath(back, path);
            using (var path = Theme.Round(new RectangleF(pad, all.Y, Math.Max(line, at - pad), line), line / 2))
            using (var fill = new SolidBrush(Theme.Accent)) g.FillPath(fill, path);
            float knob = Theme.S(16) + Glow * Theme.S(3);
            using (var white = new SolidBrush(Color.White)) g.FillEllipse(white, at - knob / 2, pad - knob / 2, knob, knob);
        }
    }

    // Progress bar in the theme colour; a value below zero means "still working".
    class RedBar : Control
    {
        readonly Timer timer = new Timer { Interval = 20 };
        int value = -1;
        float offset;
        public int Value { get { return value; } set { this.value = Math.Min(100, value); Invalidate(); } }

        public RedBar()
        {
            DoubleBuffered = true;
            timer.Tick += (s, e) => { if (value < 0) { offset = (offset + 0.012f) % 1f; Invalidate(); } };
            timer.Start();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) timer.Dispose();
            base.Dispose(disposing);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent.BackColor);
            Theme.Smooth(g);
            var all = new RectangleF(0, 0, Width - 1, Height - 1);
            using (var path = Theme.Round(all, all.Height / 2))
            {
                using (var back = new SolidBrush(Theme.Control)) g.FillPath(back, path);
                g.SetClip(path);
                var part = value >= 0 ? new RectangleF(0, 0, Width * value / 100f, Height)
                                      : new RectangleF(offset * Width * 1.4f - Width * 0.4f, 0, Width * 0.4f, Height);
                if (part.Width >= 1)
                    using (var fill = new LinearGradientBrush(new RectangleF(part.X - 1, 0, part.Width + 2, Height), Theme.AccentDark, Theme.AccentHot, 0f))
                        g.FillRectangle(fill, part);
            }
        }
    }
}
