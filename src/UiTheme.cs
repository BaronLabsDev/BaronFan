using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace BaronFan
{
    public static class Theme
    {
        public static float Scale = 1f;

        // ---- Farbwelt „Baron“: tiefes Schwarz, Gold (Krone) für Auswahl/Marke, Cyan für Live-Werte und Licht ----
        public static readonly Color Bg = Color.FromArgb(8, 9, 12);
        public static readonly Color Sidebar = Color.FromArgb(12, 13, 17);
        public static readonly Color Surface = Color.FromArgb(16, 18, 23);
        public static readonly Color Surface2 = Color.FromArgb(25, 28, 35);
        public static readonly Color SurfaceHover = Color.FromArgb(34, 38, 47);
        public static readonly Color Border = Color.FromArgb(38, 42, 52);
        public static readonly Color Text = Color.FromArgb(238, 240, 244);
        public static readonly Color Muted = Color.FromArgb(139, 145, 158);
        public static readonly Color Faint = Color.FromArgb(84, 90, 103);
        /// <summary>Gold der Krone – Auswahl, Hauptaktionen, Markenzeichen.</summary>
        public static readonly Color Accent = Color.FromArgb(236, 178, 46);
        public static readonly Color AccentDim = Color.FromArgb(62, 47, 14);
        public static readonly Color AccentHover = Color.FromArgb(250, 200, 84);
        /// <summary>Cyan – Live-Messwerte und Beleuchtung.</summary>
        public static readonly Color Live = Color.FromArgb(0, 204, 232);
        public static readonly Color LiveDim = Color.FromArgb(0, 58, 70);
        public static readonly Color Ok = Color.FromArgb(64, 214, 140);
        public static readonly Color Warn = Color.FromArgb(255, 170, 51);
        public static readonly Color Danger = Color.FromArgb(255, 77, 90);

        public static readonly Color CpuColor = Color.FromArgb(255, 107, 107);
        public static readonly Color GpuColor = Color.FromArgb(132, 204, 22);
        public static readonly Color SysColor = Color.FromArgb(178, 136, 255);
        public static readonly Color[] FanColors = new Color[]
        {
            Color.FromArgb(0, 204, 232), Color.FromArgb(77, 148, 255), Color.FromArgb(236, 92, 170)
        };

        public static Font Body, Small, Tiny, H1, H2, H3, Big, Huge, Mono;
        /// <summary>Technische Schrift (Bahnschrift, DIN-Stil) für Überschriften, Zahlen und Beschriftungen.</summary>
        public static Font Caption, Display, DisplayBold, Gauge, Brand;
        public static Icon AppIcon;

        private static string Family(string preferred, string fallback)
        {
            try
            {
                using (FontFamily f = new FontFamily(preferred)) return f.Name;
            }
            catch { return fallback; }
        }

        public static void Init()
        {
            try
            {
                using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) Scale = Math.Max(1f, g.DpiX / 96f);
            }
            catch { Scale = 1f; }
            string reg = Family("Bahnschrift", "Segoe UI");
            string semi = Family("Bahnschrift SemiBold", "Segoe UI Semibold");
            string light = Family("Bahnschrift Light", "Segoe UI Light");
            string semiLight = Family("Bahnschrift SemiLight", "Segoe UI Semilight");
            Body = new Font("Segoe UI", 9.5f);
            Small = new Font("Segoe UI", 8.75f);
            Tiny = new Font("Segoe UI", 8f);
            H1 = new Font(semi, 17f);
            H2 = new Font(semi, 11.5f);
            H3 = new Font(semi, 9.75f);
            Big = new Font(semiLight, 21f);
            Huge = new Font(light, 28f);
            Mono = new Font("Consolas", 9f);
            Caption = new Font(semi, 7.75f);
            Display = new Font(reg, 9.75f);
            DisplayBold = new Font(semi, 9.75f);
            Gauge = new Font(semiLight, 19f);
            Brand = new Font(semi, 15.5f);
            AppIcon = Glyphs.CreateAppIcon();
        }

        public static int S(int px) { return (int)Math.Round(px * Scale); }
        public static float Sf(float px) { return px * Scale; }

        /// <summary>
        /// Grundform aller Flächen: Rechteck mit abgeschrägten Ecken – groß oben links und unten rechts,
        /// klein an den anderen beiden („Klingen“-Form statt runder Standard-Karten).
        /// </summary>
        public static GraphicsPath RoundRect(RectangleF r, float radius)
        {
            GraphicsPath p = new GraphicsPath();
            float max = Math.Min(r.Width, r.Height) / 2f;
            float big = Math.Max(0f, Math.Min(radius, max));
            float small = Math.Min(big * 0.35f, max);
            p.AddLines(new PointF[]
            {
                new PointF(r.X + big, r.Y), new PointF(r.Right - small, r.Y), new PointF(r.Right, r.Y + small),
                new PointF(r.Right, r.Bottom - big), new PointF(r.Right - big, r.Bottom), new PointF(r.X + small, r.Bottom),
                new PointF(r.X, r.Bottom - small), new PointF(r.X, r.Y + big)
            });
            p.CloseFigure();
            return p;
        }

        /// <summary>Beschriftung in Großbuchstaben mit Laufweite (HUD-Stil).</summary>
        public static void DrawCaps(Graphics g, string text, Font f, Color c, float x, float y)
        {
            if (string.IsNullOrEmpty(text)) return;
            System.Drawing.Text.TextRenderingHint old = g.TextRenderingHint;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            float track = f.SizeInPoints * g.DpiX / 72f * 0.16f;
            using (SolidBrush b = new SolidBrush(c))
            using (StringFormat sf = (StringFormat)StringFormat.GenericTypographic.Clone())
            {
                sf.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;
                foreach (char ch in text.ToUpperInvariant())
                {
                    string s = ch.ToString();
                    g.DrawString(s, f, b, x, y, sf);
                    x += g.MeasureString(s, f, PointF.Empty, sf).Width + track;
                }
            }
            g.TextRenderingHint = old;
        }

        public static SizeF MeasureCaps(Graphics g, string text, Font f)
        {
            if (string.IsNullOrEmpty(text)) return SizeF.Empty;
            float track = f.SizeInPoints * g.DpiX / 72f * 0.16f;
            float w = 0, h = 0;
            using (StringFormat sf = (StringFormat)StringFormat.GenericTypographic.Clone())
            {
                sf.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;
                foreach (char ch in text.ToUpperInvariant())
                {
                    SizeF s = g.MeasureString(ch.ToString(), f, PointF.Empty, sf);
                    w += s.Width + track;
                    h = Math.Max(h, s.Height);
                }
            }
            return new SizeF(Math.Max(0, w - track), h);
        }

        /// <summary>Feines Punktraster als Seitenhintergrund (Instrumententafel-Optik).</summary>
        public static void PaintGrid(Graphics g, Rectangle r, Color bg)
        {
            using (SolidBrush b = new SolidBrush(bg)) g.FillRectangle(b, r);
            int step = S(22);
            using (SolidBrush d = new SolidBrush(Color.FromArgb(17, 19, 25)))
                for (int y = step / 2; y < r.Bottom; y += step)
                    for (int x = step / 2; x < r.Right; x += step)
                        g.FillRectangle(d, x, y, Math.Max(1, S(2)), Math.Max(1, S(2)));
        }

        public static Label Label(string text, Font font, Color color)
        {
            Label l = new Label();
            l.Text = text;
            l.Font = font;
            l.ForeColor = color;
            l.AutoSize = true;
            l.BackColor = Color.Transparent;
            l.UseMnemonic = false; // „&“ in Texten (z. B. „Fan & RGB“) anzeigen statt als Tastenkürzel zu verschlucken
            return l;
        }

        public static Button Button(string text, bool primary)
        {
            BladeButton b = new BladeButton(primary);
            b.Text = text;
            b.Height = S(32);
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
            {
                b.Width = (int)Math.Ceiling(g.MeasureString(text, DisplayBold).Width) + S(30);
            }
            return b;
        }

        public static DarkNumeric Number(int min, int max, int value, int width)
        {
            DarkNumeric n = new DarkNumeric();
            n.Maximum = max;
            n.Minimum = min;
            n.Value = Math.Max(min, Math.Min(max, value));
            n.Width = width;
            return n;
        }

        public static CheckBox Check(string text, bool value)
        {
            CheckBox c = new BladeCheck();
            c.Text = text;
            c.Checked = value;
            c.AutoSize = true;
            c.ForeColor = Text;
            c.BackColor = Color.Transparent;
            c.Font = Body;
            c.UseMnemonic = false;
            c.Cursor = Cursors.Hand;
            return c;
        }

        [System.Runtime.InteropServices.DllImport("uxtheme.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern int SetWindowTheme(IntPtr hwnd, string appName, string idList);

        [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        /// <summary>Dunkle Bildlaufleisten (Windows 10 1809+). Ohne Wirkung auf älteren Systemen.</summary>
        public static void DarkScrollbars(Control c)
        {
            EventHandler apply = delegate { try { SetWindowTheme(c.Handle, "DarkMode_Explorer", null); } catch { } };
            if (c.IsHandleCreated) apply(c, EventArgs.Empty);
            c.HandleCreated += apply;
        }

        /// <summary>Dunkle Titelleiste; unter Windows 11 zusätzlich Titel- und Rahmenfarbe passend zum Design.</summary>
        public static void DarkTitleBar(Form f)
        {
            try
            {
                int on = 1;
                if (DwmSetWindowAttribute(f.Handle, 20, ref on, 4) != 0) DwmSetWindowAttribute(f.Handle, 19, ref on, 4);
                int caption = Bg.R | (Bg.G << 8) | (Bg.B << 16);
                DwmSetWindowAttribute(f.Handle, 35, ref caption, 4);
                int border = Border.R | (Border.G << 8) | (Border.B << 16);
                DwmSetWindowAttribute(f.Handle, 34, ref border, 4);
                int text = Text.R | (Text.G << 8) | (Text.B << 16);
                DwmSetWindowAttribute(f.Handle, 36, ref text, 4);
            }
            catch { }
        }

        public static ToolTip CreateToolTip()
        {
            ToolTip t = new ToolTip();
            t.AutoPopDelay = 15000;
            t.InitialDelay = 400;
            t.ReshowDelay = 150;
            return t;
        }
    }

    /// <summary>Karte in „Klingen“-Form: abgeschrägte Ecken, goldene Kante oben links, Beschriftung mit Laufweite.</summary>
    public class Card : Panel
    {
        public string Caption { get; set; }
        /// <summary>Farbe der Kante oben links (Standard: Gold).</summary>
        public Color EdgeColor = Theme.Accent;

        public Card()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            BackColor = Theme.Surface;
            ForeColor = Theme.Text;
            Padding = new Padding(Theme.S(16));
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Color parentBg = Parent != null ? Parent.BackColor : Theme.Bg;
            g.Clear(parentBg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float cut = Theme.Sf(14);
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            if (r.Width < 4 || r.Height < 4) return;
            // Einfarbig: Unterelemente löschen ihren Hintergrund mit BackColor, ein Verlauf würde Kanten zeigen
            using (GraphicsPath p = Theme.RoundRect(r, cut))
            using (SolidBrush solid = new SolidBrush(BackColor))
            using (Pen pen = new Pen(Theme.Border))
            {
                g.FillPath(solid, p);
                g.DrawPath(pen, p);
            }
            // Signatur: goldene Kante an der Abschrägung oben links, feine Marke unten rechts
            using (Pen gold = new Pen(EdgeColor, Theme.Sf(2)))
            {
                g.DrawLine(gold, r.X + Theme.Sf(0.5f), r.Y + cut, r.X + cut, r.Y + Theme.Sf(0.5f));
                g.DrawLine(gold, r.X + cut, r.Y + Theme.Sf(0.5f), r.X + cut + Theme.Sf(30), r.Y + Theme.Sf(0.5f));
            }
            using (Pen tick = new Pen(Theme.Faint, Theme.Sf(1.5f)))
                g.DrawLine(tick, r.Right - cut, r.Bottom - Theme.Sf(0.5f), r.Right - Theme.Sf(0.5f), r.Bottom - cut);
            if (!string.IsNullOrEmpty(Caption))
            {
                float x = Theme.Sf(18), y = Theme.Sf(13);
                using (SolidBrush b = new SolidBrush(EdgeColor)) g.FillRectangle(b, x, y + Theme.Sf(3), Theme.Sf(4), Theme.Sf(4));
                Theme.DrawCaps(g, Caption, Theme.Caption, Theme.Muted, x + Theme.Sf(10), y);
            }
        }
    }

    /// <summary>Kontrollkästchen im Design: abgeschrägtes Kästchen, gold gefüllt mit dunklem Haken.</summary>
    public class BladeCheck : CheckBox
    {
        private bool _hover;

        public BladeCheck()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        }

        private int Box { get { return Theme.S(16); } }

        public override Size GetPreferredSize(Size proposedSize)
        {
            Size t = TextRenderer.MeasureText(Text, Font, Size.Empty, TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            return new Size(Box + Theme.S(9) + t.Width + Theme.S(2), Math.Max(Box, t.Height) + Theme.S(6));
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; Invalidate(); }
        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); if (AutoSize) Size = GetPreferredSize(Size.Empty); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            // Immer vollständig löschen – sonst bleiben in Fluss-Layouts Reste anderer Steuerelemente stehen
            g.Clear(BackColor != Color.Transparent ? BackColor : (Parent != null ? Parent.BackColor : Theme.Surface));
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int box = Box;
            RectangleF r = new RectangleF(0.5f, (Height - box) / 2f, box - 1, box - 1);
            Color edge = !Enabled ? Theme.Border : (Checked ? Theme.Accent : (_hover ? Theme.Accent : Theme.Faint));
            using (GraphicsPath p = Theme.RoundRect(r, Theme.Sf(5)))
            using (SolidBrush b = new SolidBrush(Checked ? (Enabled ? Theme.Accent : Theme.Faint) : Theme.Bg))
            using (Pen pen = new Pen(edge, Theme.Sf(1.4f)))
            {
                g.FillPath(b, p);
                g.DrawPath(pen, p);
            }
            if (Checked)
            {
                using (Pen p = new Pen(Color.FromArgb(16, 13, 6), Theme.Sf(2.2f)) { StartCap = LineCap.Square, EndCap = LineCap.Square, LineJoin = LineJoin.Miter })
                    g.DrawLines(p, new PointF[]
                    {
                        new PointF(r.X + r.Width * 0.24f, r.Y + r.Height * 0.52f),
                        new PointF(r.X + r.Width * 0.43f, r.Y + r.Height * 0.72f),
                        new PointF(r.X + r.Width * 0.78f, r.Y + r.Height * 0.30f)
                    });
            }
            Rectangle tr = new Rectangle(box + Theme.S(9), 0, Width - box - Theme.S(9), Height);
            TextRenderer.DrawText(g, Text, Font, tr, Enabled ? ForeColor : Theme.Faint,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            if (Focused && ShowFocusCues)
                using (Pen p = new Pen(Color.FromArgb(110, Theme.Accent)) { DashStyle = DashStyle.Dot })
                    g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
        }
    }

    /// <summary>Schaltfläche in Klingen-Form. Hauptaktionen sind goldgefüllt mit dunkler Schrift.</summary>
    public class BladeButton : Button
    {
        private readonly bool _primary;
        private bool _hover, _down;

        public BladeButton(bool primary)
        {
            _primary = primary;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            UseVisualStyleBackColor = false;
            BackColor = Theme.Surface2;
            ForeColor = Theme.Text;
            Font = Theme.DisplayBold;
            Cursor = Cursors.Hand;
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; _down = false; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); _down = true; Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _down = false; Invalidate(); }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Color fill, border, fg;
            if (!Enabled) { fill = Theme.Surface; border = Theme.Border; fg = Theme.Faint; }
            else if (_primary)
            {
                fill = _down ? Color.FromArgb(206, 150, 30) : (_hover ? Theme.AccentHover : Theme.Accent);
                border = fill;
                fg = Color.FromArgb(16, 13, 6);
            }
            else
            {
                fill = _down ? Theme.Border : (_hover ? Theme.SurfaceHover : Theme.Surface2);
                border = _hover ? Theme.Accent : Theme.Border;
                fg = Theme.Text;
            }
            using (GraphicsPath p = Theme.RoundRect(r, Theme.Sf(9)))
            using (SolidBrush b = new SolidBrush(fill))
            using (Pen pen = new Pen(border))
            {
                g.FillPath(b, p);
                g.DrawPath(pen, p);
            }
            TextRenderer.DrawText(g, Text, Font, ClientRectangle, fg,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            if (Focused && ShowFocusCues)
            {
                using (Pen p = new Pen(Color.FromArgb(140, _primary ? Color.Black : Theme.Accent)) { DashStyle = DashStyle.Dot })
                    g.DrawRectangle(p, Theme.S(4), Theme.S(4), Width - Theme.S(9), Height - Theme.S(9));
            }
        }
    }

    /// <summary>Status-Marke: Klingen-Form, Rautenpunkt, Beschriftung in Großbuchstaben.</summary>
    public class Chip : Control
    {
        private Color _color = Theme.Muted;

        public Chip()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            Font = Theme.Caption;
            Height = Theme.S(26);
        }

        public void Set(string text, Color color)
        {
            if (Text == text && _color == color) return;
            Text = text;
            _color = color;
            using (Graphics g = CreateGraphics()) Width = (int)Math.Ceiling(Theme.MeasureCaps(g, text, Font).Width) + Theme.S(38);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (GraphicsPath p = Theme.RoundRect(r, Theme.Sf(9)))
            using (SolidBrush b = new SolidBrush(Color.FromArgb(28, _color)))
            using (Pen pen = new Pen(Color.FromArgb(120, _color)))
            {
                g.FillPath(b, p);
                g.DrawPath(pen, p);
            }
            float cx = Theme.Sf(15), cy = Height / 2f, d = Theme.Sf(4);
            using (SolidBrush dot = new SolidBrush(_color))
                g.FillPolygon(dot, new PointF[] { new PointF(cx, cy - d), new PointF(cx + d, cy), new PointF(cx, cy + d), new PointF(cx - d, cy) });
            SizeF sz = Theme.MeasureCaps(g, Text, Font);
            Theme.DrawCaps(g, Text, Font, Theme.Text, Theme.Sf(26), (Height - sz.Height) / 2f);
        }
    }

    /// <summary>Flacher, dunkler Schieberegler mit Tastatur- und Mausradbedienung.</summary>
    [DefaultEvent("ValueChanged")]
    public class DarkSlider : Control
    {
        private int _min = 0, _max = 100, _value = 50;
        private bool _dragging;
        public Color AccentColor = Theme.Accent;

        public event EventHandler ValueChanged;
        /// <summary>Ausgelöst, wenn der Benutzer den Regler losgelassen hat (bzw. bei Tastatur/Mausrad).</summary>
        public event EventHandler ValueCommitted;

        public DarkSlider()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint | ControlStyles.Selectable, true);
            Height = Theme.S(26);
            TabStop = true;
            Cursor = Cursors.Hand;
        }

        public int Minimum { get { return _min; } set { _min = value; if (_max < _min) _max = _min; Value = _value; Invalidate(); } }
        public int Maximum { get { return _max; } set { _max = Math.Max(value, _min); Value = _value; Invalidate(); } }

        public int Value
        {
            get { return _value; }
            set
            {
                int v = Math.Max(_min, Math.Min(_max, value));
                if (v == _value) return;
                _value = v;
                Invalidate();
                EventHandler h = ValueChanged;
                if (h != null) h(this, EventArgs.Empty);
            }
        }

        /// <summary>Setzt den Wert ohne Ereignis (für das Laden aus Profilen).</summary>
        public void SetSilently(int value)
        {
            _value = Math.Max(_min, Math.Min(_max, value));
            Invalidate();
        }

        private RectangleF Track
        {
            get
            {
                float pad = Theme.Sf(10);
                return new RectangleF(pad, Height / 2f - Theme.Sf(3.5f), Math.Max(1, Width - pad * 2), Theme.Sf(3));
            }
        }

        private int ValueFromX(int x)
        {
            RectangleF t = Track;
            double ratio = (x - t.Left) / t.Width;
            ratio = Math.Max(0, Math.Min(1, ratio));
            return _min + (int)Math.Round(ratio * (_max - _min));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Surface);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            RectangleF t = Track;
            float ratio = _max > _min ? (float)(_value - _min) / (_max - _min) : 0f;
            Color acc = Enabled ? AccentColor : Theme.Faint;
            using (SolidBrush b = new SolidBrush(Theme.Surface2)) g.FillRectangle(b, t);
            // Skalenstriche (10er-Teilung)
            using (Pen tick = new Pen(Theme.Border, 1f))
                for (int i = 0; i <= 10; i++)
                {
                    float x = t.X + t.Width * i / 10f;
                    g.DrawLine(tick, x, t.Bottom + Theme.Sf(3), x, t.Bottom + Theme.Sf(i % 5 == 0 ? 7 : 5));
                }
            RectangleF fill = new RectangleF(t.X, t.Y, Math.Max(1f, t.Width * ratio), t.Height);
            using (LinearGradientBrush b = new LinearGradientBrush(new RectangleF(t.X - 1, t.Y, t.Width + 2, t.Height), ColorUtil.Mix(acc, Theme.Bg, 0.6), acc, 0f))
                g.FillRectangle(b, fill);
            float cx = t.X + t.Width * ratio, cy = t.Y + t.Height / 2f;
            float r = Theme.Sf(8f);
            if (Focused)
            {
                using (SolidBrush halo = new SolidBrush(Color.FromArgb(55, acc)))
                    g.FillPolygon(halo, Diamond(cx, cy, r + Theme.Sf(5)));
            }
            using (SolidBrush thumb = new SolidBrush(Enabled ? acc : Theme.Muted)) g.FillPolygon(thumb, Diamond(cx, cy, r));
            using (SolidBrush core = new SolidBrush(Theme.Bg)) g.FillPolygon(core, Diamond(cx, cy, r * 0.42f));
        }

        private static PointF[] Diamond(float cx, float cy, float r)
        {
            return new PointF[] { new PointF(cx, cy - r), new PointF(cx + r, cy), new PointF(cx, cy + r), new PointF(cx - r, cy) };
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (!Enabled || e.Button != MouseButtons.Left) return;
            Focus();
            _dragging = true;
            Capture = true;
            Value = ValueFromX(e.X);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_dragging) Value = ValueFromX(e.X);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (!_dragging) return;
            _dragging = false;
            Capture = false;
            Commit();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (!Enabled || !Focused) return;
            Value += e.Delta > 0 ? 1 : -1;
            Commit();
        }

        protected override bool IsInputKey(Keys keyData)
        {
            switch (keyData & Keys.KeyCode)
            {
                case Keys.Left: case Keys.Right: case Keys.Up: case Keys.Down: return true;
            }
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            int step = Math.Max(1, (_max - _min) / 10);
            int old = _value;
            switch (e.KeyCode)
            {
                case Keys.Left: case Keys.Down: Value -= 1; break;
                case Keys.Right: case Keys.Up: Value += 1; break;
                case Keys.PageDown: Value -= step; break;
                case Keys.PageUp: Value += step; break;
                case Keys.Home: Value = _min; break;
                case Keys.End: Value = _max; break;
                default: return;
            }
            if (old != _value) Commit();
            e.Handled = true;
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }

        private void Commit()
        {
            EventHandler h = ValueCommitted;
            if (h != null) h(this, EventArgs.Empty);
        }
    }

    /// <summary>
    /// Auswahlliste, komplett selbst gezeichnet (kein Windows-ComboBox mehr: dessen Themen-Animation malte beim
    /// Darüberfahren wieder den hellen Rahmen). Aufklappliste ist ein eigenes dunkles Popup.
    /// Gleiche Bedienung wie eine ComboBox: Items, SelectedIndex, SelectedItem, SelectedIndexChanged.
    /// </summary>
    [DefaultEvent("SelectedIndexChanged")]
    public class DarkCombo : Control
    {
        public sealed class ItemList : System.Collections.ObjectModel.Collection<object>
        {
            private readonly DarkCombo _owner;
            internal ItemList(DarkCombo owner) { _owner = owner; }
            public void AddRange(object[] items) { foreach (object o in items) Add(o); }
            protected override void ClearItems() { base.ClearItems(); _owner.ItemsChanged(); }
            protected override void InsertItem(int index, object item) { base.InsertItem(index, item); _owner.ItemsChanged(); }
            protected override void RemoveItem(int index) { base.RemoveItem(index); _owner.ItemsChanged(); }
            protected override void SetItem(int index, object item) { base.SetItem(index, item); _owner.ItemsChanged(); }
        }

        private readonly ItemList _items;
        private int _selected = -1;
        private bool _hover;
        private ToolStripDropDown _drop;
        private const int MaxVisibleItems = 10;

        public event EventHandler SelectedIndexChanged;

        public DarkCombo()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.UserPaint | ControlStyles.Selectable, true);
            _items = new ItemList(this);
            BackColor = Theme.Surface2;
            ForeColor = Theme.Text;
            Font = Theme.Display;
            Height = Theme.S(28);
            Cursor = Cursors.Hand;
            TabStop = true;
        }

        public ItemList Items { get { return _items; } }
        public int ItemHeight { get { return Theme.S(26); } }
        public bool DroppedDown { get { return _drop != null && _drop.Visible; } }

        public int SelectedIndex
        {
            get { return _selected; }
            set
            {
                int v = Math.Max(-1, Math.Min(_items.Count - 1, value));
                if (v == _selected) return;
                _selected = v;
                Invalidate();
                EventHandler h = SelectedIndexChanged;
                if (h != null) h(this, EventArgs.Empty);
            }
        }

        public object SelectedItem
        {
            get { return _selected >= 0 && _selected < _items.Count ? _items[_selected] : null; }
            set { SelectedIndex = value == null ? -1 : _items.IndexOf(value); }
        }

        public string GetItemText(object item) { return item == null ? "" : Convert.ToString(item, System.Globalization.CultureInfo.CurrentCulture); }

        internal void ItemsChanged()
        {
            if (_selected >= _items.Count) SelectedIndex = -1;
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (!Enabled || e.Button != MouseButtons.Left) return;
            Focus();
            // Ein Klick auf das Feld bei offener Liste schließt sie schon beim Mausdruck (AutoClose) –
            // dann nicht sofort wieder öffnen.
            if (unchecked(Environment.TickCount - _closedAt) < 250) return;
            if (DroppedDown) _drop.Close(); else ShowDropDown();
        }

        private int _closedAt = int.MinValue / 2;

        protected override bool IsInputKey(Keys keyData)
        {
            Keys k = keyData & Keys.KeyCode;
            if (k == Keys.Up || k == Keys.Down) return true;
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (!Enabled) return;
            if (e.KeyCode == Keys.F4 || (e.Alt && e.KeyCode == Keys.Down) || e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) { ShowDropDown(); e.Handled = true; }
            else if (e.KeyCode == Keys.Down && _selected < _items.Count - 1) { SelectedIndex = _selected + 1; e.Handled = true; }
            else if (e.KeyCode == Keys.Up && _selected > 0) { SelectedIndex = _selected - 1; e.Handled = true; }
        }

        private void ShowDropDown()
        {
            if (_items.Count == 0) return;
            PopupList list = new PopupList(this);
            int visible = Math.Min(MaxVisibleItems, _items.Count);
            list.Size = new Size(Width, visible * ItemHeight + 2);
            _drop = new ToolStripDropDown();
            _drop.Renderer = new DarkMenuRenderer();
            _drop.Padding = Padding.Empty;
            _drop.Margin = Padding.Empty;
            _drop.AutoSize = false;
            _drop.DropShadowEnabled = false;
            _drop.BackColor = Theme.Surface2;
            ToolStripControlHost host = new ToolStripControlHost(list);
            host.Margin = Padding.Empty;
            host.Padding = Padding.Empty;
            host.AutoSize = false;
            host.Size = list.Size;
            _drop.Items.Add(host);
            _drop.Size = list.Size;
            _drop.Closed += delegate
            {
                ToolStripDropDown d = _drop;
                _drop = null;
                _closedAt = Environment.TickCount;
                _hover = IsHandleCreated && ClientRectangle.Contains(PointToClient(Cursor.Position));
                Invalidate();
                if (d != null) BeginInvoke((MethodInvoker)delegate { d.Dispose(); });
            };
            _drop.Show(this, new Point(0, Height), ToolStripDropDownDirection.BelowRight);
            list.EnsureVisible(_selected);
            list.Focus();
            Invalidate();
        }

        internal void Choose(int index)
        {
            if (_drop != null) _drop.Close();
            SelectedIndex = index;
            Focus();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            bool open = DroppedDown;
            Color border = !Enabled ? Theme.Border : (open || Focused ? Theme.Accent : (_hover ? Theme.Faint : Theme.Border));
            using (GraphicsPath p = Theme.RoundRect(r, Theme.Sf(8)))
            using (SolidBrush b = new SolidBrush(!Enabled ? Theme.Surface : (_hover || open ? Theme.SurfaceHover : Theme.Surface2)))
            using (Pen pen = new Pen(border))
            {
                g.FillPath(b, p);
                g.DrawPath(pen, p);
            }
            string txt = GetItemText(SelectedItem);
            Rectangle tr = new Rectangle(Theme.S(10), 0, Math.Max(0, Width - Theme.S(42)), Height);
            TextRenderer.DrawText(g, txt, Font, tr, Enabled ? Theme.Text : Theme.Faint,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            using (Pen p = new Pen(Theme.Border)) g.DrawLine(p, Width - Theme.S(30), Theme.S(6), Width - Theme.S(30), Height - Theme.S(7));
            float cx = Width - Theme.Sf(15), cy = Height / 2f, a = Theme.Sf(4);
            using (Pen p = new Pen(!Enabled ? Theme.Faint : (open ? Theme.Accent : Theme.Muted), Theme.Sf(1.8f)))
            {
                if (open) g.DrawLines(p, new PointF[] { new PointF(cx - a, cy + a / 2f), new PointF(cx, cy - a / 2f), new PointF(cx + a, cy + a / 2f) });
                else g.DrawLines(p, new PointF[] { new PointF(cx - a, cy - a / 2f), new PointF(cx, cy + a / 2f), new PointF(cx + a, cy - a / 2f) });
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _drop != null) { try { _drop.Close(); _drop.Dispose(); } catch { } _drop = null; }
            base.Dispose(disposing);
        }

        /// <summary>Inhalt der Aufklappliste.</summary>
        private sealed class PopupList : Control
        {
            private readonly DarkCombo _owner;
            private int _hover = -1;
            private int _top;

            public PopupList(DarkCombo owner)
            {
                _owner = owner;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                         ControlStyles.UserPaint | ControlStyles.Selectable, true);
                Font = owner.Font;
                BackColor = Theme.Surface2;
                Cursor = Cursors.Hand;
                _hover = owner.SelectedIndex;
            }

            private int VisibleCount { get { return Math.Max(1, (Height - 2) / _owner.ItemHeight); } }

            public void EnsureVisible(int index)
            {
                if (index < 0) return;
                if (index < _top) _top = index;
                else if (index >= _top + VisibleCount) _top = index - VisibleCount + 1;
                _top = Math.Max(0, Math.Min(_top, _owner.Items.Count - VisibleCount));
                Invalidate();
            }

            private int HitTest(Point p)
            {
                int i = _top + (p.Y - 1) / _owner.ItemHeight;
                return (p.Y >= 1 && i >= 0 && i < _owner.Items.Count) ? i : -1;
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.Clear(Theme.Surface2);
                int ih = _owner.ItemHeight;
                for (int k = 0; k < VisibleCount; k++)
                {
                    int i = _top + k;
                    if (i >= _owner.Items.Count) break;
                    Rectangle r = new Rectangle(1, 1 + k * ih, Width - 2, ih);
                    bool sel = i == _owner.SelectedIndex;
                    if (sel) using (SolidBrush b = new SolidBrush(Theme.AccentDim)) g.FillRectangle(b, r);
                    else if (i == _hover) using (SolidBrush b = new SolidBrush(Theme.SurfaceHover)) g.FillRectangle(b, r);
                    if (sel) using (SolidBrush b = new SolidBrush(Theme.Accent)) g.FillRectangle(b, r.X, r.Y + Theme.S(5), Theme.S(3), r.Height - Theme.S(10));
                    Rectangle tr = new Rectangle(r.X + Theme.S(12), r.Y, r.Width - Theme.S(20), r.Height);
                    TextRenderer.DrawText(g, _owner.GetItemText(_owner.Items[i]), Font, tr, sel ? Theme.Accent : Theme.Text,
                        TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                }
                if (_owner.Items.Count > VisibleCount) // Bildlauf-Anzeige
                {
                    float frac = (float)VisibleCount / _owner.Items.Count;
                    float h = Math.Max(Theme.Sf(16), (Height - 4) * frac);
                    float y = 2 + (Height - 4 - h) * _top / Math.Max(1, _owner.Items.Count - VisibleCount);
                    using (SolidBrush b = new SolidBrush(Theme.Faint)) g.FillRectangle(b, Width - Theme.Sf(5), y, Theme.Sf(3), h);
                }
                using (Pen p = new Pen(Theme.Accent)) g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                int h = HitTest(e.Location);
                if (h != _hover) { _hover = h; Invalidate(); }
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                base.OnMouseUp(e);
                if (e.Button != MouseButtons.Left) return;
                int h = HitTest(e.Location);
                if (h >= 0) _owner.Choose(h);
            }

            protected override void OnMouseWheel(MouseEventArgs e)
            {
                base.OnMouseWheel(e);
                int max = Math.Max(0, _owner.Items.Count - VisibleCount);
                _top = Math.Max(0, Math.Min(max, _top + (e.Delta > 0 ? -1 : 1)));
                Invalidate();
            }

            protected override bool IsInputKey(Keys keyData)
            {
                Keys k = keyData & Keys.KeyCode;
                if (k == Keys.Up || k == Keys.Down || k == Keys.Enter) return true;
                return base.IsInputKey(keyData);
            }

            protected override void OnKeyDown(KeyEventArgs e)
            {
                base.OnKeyDown(e);
                int n = _owner.Items.Count;
                if (e.KeyCode == Keys.Down) { _hover = Math.Min(n - 1, Math.Max(0, _hover + 1)); EnsureVisible(_hover); e.Handled = true; }
                else if (e.KeyCode == Keys.Up) { _hover = Math.Max(0, _hover - 1); EnsureVisible(_hover); e.Handled = true; }
                else if (e.KeyCode == Keys.Enter && _hover >= 0) { _owner.Choose(_hover); e.Handled = true; }
            }
        }
    }

    /// <summary>
    /// Zahlenfeld, selbst gezeichnet (ersetzt NumericUpDown mit hellem Rahmen und hellen Pfeiltasten).
    /// Eingabe per Tastatur, Pfeiltasten, Mausrad oder Klick auf ▲/▼ (gedrückt halten = wiederholen).
    /// </summary>
    [DefaultEvent("ValueChanged")]
    public class DarkNumeric : Control
    {
        private readonly TextBox _box;
        private decimal _min, _max = 100, _value, _inc = 1;
        private int _pressed; // 1 = hoch, -1 = runter
        private bool _hover;
        private readonly Timer _repeat = new Timer();

        public event EventHandler ValueChanged;

        public DarkNumeric()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            Font = Theme.Display;
            Height = Theme.S(28);
            _box = new TextBox();
            _box.BorderStyle = BorderStyle.None;
            _box.BackColor = Theme.Surface2;
            _box.ForeColor = Theme.Text;
            _box.Font = Theme.Display;
            _box.TextAlign = HorizontalAlignment.Center;
            _box.Text = "0";
            _box.KeyDown += OnBoxKeyDown;
            _box.KeyPress += delegate(object s, KeyPressEventArgs e) { if (!char.IsDigit(e.KeyChar) && !char.IsControl(e.KeyChar) && !(e.KeyChar == '-' && _min < 0)) e.Handled = true; };
            _box.Leave += delegate { Commit(); };
            _box.GotFocus += delegate { Invalidate(); };
            _box.LostFocus += delegate { Invalidate(); };
            _box.MouseWheel += delegate(object s, MouseEventArgs e) { Commit(); Step(e.Delta > 0 ? 1 : -1); };
            Controls.Add(_box);
            _repeat.Interval = 90;
            _repeat.Tick += delegate { if (_pressed != 0) Step(_pressed); };
            LayoutBox();
        }

        public decimal Minimum { get { return _min; } set { _min = value; if (_max < _min) _max = _min; Value = _value; } }
        public decimal Maximum { get { return _max; } set { _max = Math.Max(value, _min); Value = _value; } }
        public decimal Increment { get { return _inc; } set { _inc = value <= 0 ? 1 : value; } }

        public decimal Value
        {
            get { return _value; }
            set
            {
                decimal v = Math.Max(_min, Math.Min(_max, value));
                string txt = v.ToString("0", System.Globalization.CultureInfo.CurrentCulture);
                if (_box.Text != txt) _box.Text = txt;
                if (v == _value) return;
                _value = v;
                EventHandler h = ValueChanged;
                if (h != null) h(this, EventArgs.Empty);
            }
        }

        private int ArrowWidth { get { return Theme.S(18); } }

        private void LayoutBox()
        {
            if (_box == null) return; // OnResize kommt schon aus dem Konstruktor, bevor die TextBox existiert
            int th = _box.PreferredHeight;
            _box.Bounds = new Rectangle(Theme.S(6), Math.Max(1, (Height - th) / 2), Math.Max(10, Width - ArrowWidth - Theme.S(10)), th);
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); LayoutBox(); Invalidate(); }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            _box.Enabled = Enabled;
            _box.BackColor = Enabled ? Theme.Surface2 : Theme.Surface;
            _box.ForeColor = Enabled ? Theme.Text : Theme.Faint;
            Invalidate();
        }

        private void Commit()
        {
            decimal v;
            if (decimal.TryParse(_box.Text.Trim(), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.CurrentCulture, out v)) Value = v;
            else _box.Text = _value.ToString("0", System.Globalization.CultureInfo.CurrentCulture);
        }

        private void Step(int dir)
        {
            if (!Enabled) return;
            Value = _value + dir * _inc;
            _box.SelectionStart = _box.Text.Length;
        }

        private void OnBoxKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Up) { Commit(); Step(1); e.Handled = true; e.SuppressKeyPress = true; }
            else if (e.KeyCode == Keys.Down) { Commit(); Step(-1); e.Handled = true; e.SuppressKeyPress = true; }
            else if (e.KeyCode == Keys.Enter) { Commit(); _box.SelectAll(); e.Handled = true; e.SuppressKeyPress = true; }
        }

        private int ArrowAt(Point p)
        {
            if (p.X < Width - ArrowWidth - Theme.S(2)) return 0;
            return p.Y < Height / 2 ? 1 : -1;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (!Enabled || e.Button != MouseButtons.Left) return;
            int a = ArrowAt(e.Location);
            if (a == 0) { _box.Focus(); return; }
            Commit();
            _pressed = a;
            Step(a);
            _repeat.Interval = 400; // erst nach kurzer Pause wiederholen
            _repeat.Start();
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            _pressed = 0;
            _repeat.Stop();
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_pressed != 0 && _repeat.Interval != 90) _repeat.Interval = 90;
            Cursor = ArrowAt(e.Location) != 0 ? Cursors.Hand : Cursors.IBeam;
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; _pressed = 0; _repeat.Stop(); Invalidate(); }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (_box.Focused) return; // die TextBox behandelt das Rad selbst
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Color border = !Enabled ? Theme.Border : (_box.Focused ? Theme.Accent : (_hover ? Theme.Faint : Theme.Border));
            using (GraphicsPath p = Theme.RoundRect(r, Theme.Sf(7)))
            using (SolidBrush b = new SolidBrush(Enabled ? Theme.Surface2 : Theme.Surface))
            using (Pen pen = new Pen(border))
            {
                g.FillPath(b, p);
                g.DrawPath(pen, p);
            }
            int ax = Width - ArrowWidth - Theme.S(2);
            using (Pen p = new Pen(Theme.Border)) g.DrawLine(p, ax, Theme.S(5), ax, Height - Theme.S(6));
            float cx = ax + ArrowWidth / 2f + Theme.Sf(1), a = Theme.Sf(3.5f);
            float up = Height * 0.32f, dn = Height * 0.68f;
            using (Pen pu = new Pen(!Enabled ? Theme.Faint : (_pressed == 1 ? Theme.Accent : Theme.Muted), Theme.Sf(1.6f)))
            using (Pen pd = new Pen(!Enabled ? Theme.Faint : (_pressed == -1 ? Theme.Accent : Theme.Muted), Theme.Sf(1.6f)))
            {
                g.DrawLines(pu, new PointF[] { new PointF(cx - a, up + a / 2f), new PointF(cx, up - a / 2f), new PointF(cx + a, up + a / 2f) });
                g.DrawLines(pd, new PointF[] { new PointF(cx - a, dn - a / 2f), new PointF(cx, dn + a / 2f), new PointF(cx + a, dn - a / 2f) });
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _repeat.Dispose();
            base.Dispose(disposing);
        }
    }

    /// <summary>Einzeiliges Textfeld mit dunklem, selbst gezeichnetem Rahmen (statt des hellen Windows-Rahmens).</summary>
    public class DarkTextField : Control
    {
        public readonly TextBox Box = new TextBox();

        public DarkTextField()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            Height = Theme.S(30);
            Box.BorderStyle = BorderStyle.None;
            Box.BackColor = Theme.Surface2;
            Box.ForeColor = Theme.Text;
            Box.Font = Theme.Body;
            Box.GotFocus += delegate { Invalidate(); };
            Box.LostFocus += delegate { Invalidate(); };
            Controls.Add(Box);
        }

        public override string Text { get { return Box.Text; } set { Box.Text = value; } }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            int th = Box.PreferredHeight;
            Box.Bounds = new Rectangle(Theme.S(9), Math.Max(1, (Height - th) / 2), Math.Max(10, Width - Theme.S(18)), th);
            Invalidate();
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Box.Focus(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (GraphicsPath p = Theme.RoundRect(r, Theme.Sf(7)))
            using (SolidBrush b = new SolidBrush(Theme.Surface2))
            using (Pen pen = new Pen(Box.Focused ? Theme.Accent : Theme.Border))
            {
                g.FillPath(b, p);
                g.DrawPath(pen, p);
            }
        }
    }

    /// <summary>Segmentierte Umschaltfläche (z. B. Auto | Kennlinie | Manuell).</summary>
    [DefaultEvent("SelectedIndexChanged")]
    public class Segmented : Control
    {
        private string[] _items = new string[0];
        private int _selected = 0;
        private int _hover = -1;

        public event EventHandler SelectedIndexChanged;

        public Segmented()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint | ControlStyles.Selectable, true);
            Height = Theme.S(32);
            Font = Theme.Display;
            Cursor = Cursors.Hand;
            TabStop = true;
        }

        public string[] Items
        {
            get { return _items; }
            set { _items = value ?? new string[0]; Invalidate(); }
        }

        public int SelectedIndex
        {
            get { return _selected; }
            set
            {
                if (value == _selected) return;
                _selected = value;
                Invalidate();
                EventHandler h = SelectedIndexChanged;
                if (h != null) h(this, EventArgs.Empty);
            }
        }

        public void SetSilently(int index) { _selected = index; Invalidate(); }

        private RectangleF SegmentRect(int i)
        {
            float w = (Width - 1f) / Math.Max(1, _items.Length);
            return new RectangleF(i * w, 0, w, Height - 1f);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Surface);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            RectangleF all = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (GraphicsPath p = Theme.RoundRect(all, Theme.Sf(9)))
            using (SolidBrush b = new SolidBrush(Theme.Bg))
            using (Pen pen = new Pen(Theme.Border))
            {
                g.FillPath(b, p);
                g.DrawPath(pen, p);
            }
            for (int i = 0; i < _items.Length; i++)
            {
                RectangleF r = SegmentRect(i);
                RectangleF inner = new RectangleF(r.X + Theme.Sf(3), r.Y + Theme.Sf(3), r.Width - Theme.Sf(6), r.Height - Theme.Sf(5));
                if (i > 0 && i != _selected && i - 1 != _selected)
                    using (Pen sep = new Pen(Theme.Border)) g.DrawLine(sep, r.X, r.Y + r.Height * 0.3f, r.X, r.Bottom - r.Height * 0.3f);
                if (i == _selected)
                {
                    using (GraphicsPath p = Theme.RoundRect(inner, Theme.Sf(7)))
                    using (SolidBrush b = new SolidBrush(Enabled ? Theme.AccentDim : Theme.Surface2))
                        g.FillPath(b, p);
                    using (SolidBrush bar = new SolidBrush(Enabled ? Theme.Accent : Theme.Faint))
                        g.FillRectangle(bar, inner.X + inner.Width * 0.2f, inner.Bottom - Theme.Sf(2), inner.Width * 0.6f, Theme.Sf(2));
                }
                else if (i == _hover && Enabled)
                {
                    using (GraphicsPath p = Theme.RoundRect(inner, Theme.Sf(7)))
                    using (SolidBrush b = new SolidBrush(Theme.Surface2))
                        g.FillPath(b, p);
                }
                Color fg = !Enabled ? Theme.Faint : (i == _selected ? Theme.Accent : Theme.Muted);
                TextRenderer.DrawText(g, _items[i], i == _selected ? Theme.DisplayBold : Font, Rectangle.Round(r), fg,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
            if (Focused && _selected >= 0 && _selected < _items.Length)
            {
                RectangleF r = SegmentRect(_selected);
                using (Pen p = new Pen(Color.FromArgb(120, Theme.Accent)) { DashStyle = DashStyle.Dot })
                    g.DrawRectangle(p, r.X + Theme.Sf(5), r.Y + Theme.Sf(5), r.Width - Theme.Sf(10), r.Height - Theme.Sf(9));
            }
        }

        private int HitTest(Point p)
        {
            for (int i = 0; i < _items.Length; i++) if (SegmentRect(i).Contains(p)) return i;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int h = HitTest(e.Location);
            if (h != _hover) { _hover = h; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hover = -1;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (!Enabled || e.Button != MouseButtons.Left) return;
            Focus();
            int h = HitTest(e.Location);
            if (h >= 0) SelectedIndex = h;
        }

        protected override bool IsInputKey(Keys keyData)
        {
            Keys k = keyData & Keys.KeyCode;
            if (k == Keys.Left || k == Keys.Right) return true;
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Left && _selected > 0) SelectedIndex = _selected - 1;
            else if (e.KeyCode == Keys.Right && _selected < _items.Length - 1) SelectedIndex = _selected + 1;
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
    }

    /// <summary>Farbfeld (für Farbauswahl).</summary>
    public class ColorSwatch : Control
    {
        private Color _color;
        private bool _hover;
        public bool Selected;

        public ColorSwatch(Color c)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            _color = c;
            Size = new Size(Theme.S(28), Theme.S(28));
            Cursor = Cursors.Hand;
            Margin = new Padding(0, 0, Theme.S(6), Theme.S(4));
        }

        public Color SwatchColor
        {
            get { return _color; }
            set { _color = value; Invalidate(); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Surface);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float inset = Theme.Sf(3);
            RectangleF r = new RectangleF(inset, inset, Width - inset * 2 - 1, Height - inset * 2 - 1);
            using (GraphicsPath p = Theme.RoundRect(r, Theme.Sf(5)))
            using (SolidBrush b = new SolidBrush(Enabled ? _color : ColorUtil.Mix(_color, Theme.Surface, 0.7)))
                g.FillPath(b, p);
            if (Selected || _hover)
            {
                RectangleF o = new RectangleF(0.75f, 0.75f, Width - 2.5f, Height - 2.5f);
                using (GraphicsPath p = Theme.RoundRect(o, Theme.Sf(7)))
                using (Pen pen = new Pen(Selected ? Color.White : Theme.Muted, Theme.Sf(Selected ? 2f : 1f)))
                    g.DrawPath(pen, p);
            }
            base.OnPaint(e); // Paint-Ereignis auslösen (z. B. für das „+“ des Eigene-Farbe-Felds)
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; Invalidate(); }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
    }

    public enum GlyphKind { Fan, Light, Monitor, Settings, Gpu }

    /// <summary>Vektor-Symbole und das Programmsymbol.</summary>
    public static class Glyphs
    {
        public static void Draw(Graphics g, GlyphKind kind, RectangleF r, Color c)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f, s = Math.Min(r.Width, r.Height);
            using (Pen p = new Pen(c, Math.Max(1.5f, s / 11f)))
            using (SolidBrush b = new SolidBrush(c))
            {
                p.StartCap = LineCap.Round;
                p.EndCap = LineCap.Round;
                switch (kind)
                {
                    case GlyphKind.Fan:
                        g.DrawEllipse(p, cx - s * 0.46f, cy - s * 0.46f, s * 0.92f, s * 0.92f);
                        for (int i = 0; i < 3; i++)
                        {
                            GraphicsState st = g.Save();
                            g.TranslateTransform(cx, cy);
                            g.RotateTransform(i * 120f);
                            g.FillEllipse(b, -s * 0.11f, -s * 0.40f, s * 0.22f, s * 0.36f);
                            g.Restore(st);
                        }
                        g.FillEllipse(b, cx - s * 0.08f, cy - s * 0.08f, s * 0.16f, s * 0.16f);
                        break;
                    case GlyphKind.Light:
                        g.DrawEllipse(p, cx - s * 0.17f, cy - s * 0.17f, s * 0.34f, s * 0.34f);
                        for (int i = 0; i < 8; i++)
                        {
                            double a = i * Math.PI / 4;
                            float x1 = cx + (float)Math.Cos(a) * s * 0.30f, y1 = cy + (float)Math.Sin(a) * s * 0.30f;
                            float x2 = cx + (float)Math.Cos(a) * s * 0.46f, y2 = cy + (float)Math.Sin(a) * s * 0.46f;
                            g.DrawLine(p, x1, y1, x2, y2);
                        }
                        break;
                    case GlyphKind.Monitor:
                        g.DrawLines(p, new PointF[]
                        {
                            new PointF(r.X + s * 0.05f, cy + s * 0.15f), new PointF(r.X + s * 0.28f, cy + s * 0.15f),
                            new PointF(r.X + s * 0.40f, cy - s * 0.30f), new PointF(r.X + s * 0.55f, cy + s * 0.32f),
                            new PointF(r.X + s * 0.68f, cy - s * 0.05f), new PointF(r.X + s * 0.95f, cy - s * 0.05f)
                        });
                        break;
                    case GlyphKind.Gpu:
                        // Grafikkarte: Platine mit Lüfter und Slot-Kontakten
                        using (Pen thin = new Pen(c, Math.Max(1.2f, s / 14f)))
                        {
                            g.DrawRectangle(thin, r.X + s * 0.04f, cy - s * 0.30f, s * 0.92f, s * 0.52f);
                            g.DrawEllipse(thin, cx - s * 0.20f, cy - s * 0.24f, s * 0.40f, s * 0.40f);
                            g.FillEllipse(b, cx - s * 0.06f, cy - s * 0.10f, s * 0.12f, s * 0.12f);
                            g.DrawLine(thin, r.X + s * 0.20f, cy + s * 0.22f, r.X + s * 0.20f, cy + s * 0.36f);
                            g.DrawLine(thin, r.X + s * 0.20f, cy + s * 0.36f, r.X + s * 0.60f, cy + s * 0.36f);
                        }
                        break;
                    case GlyphKind.Settings:
                        for (int i = 0; i < 3; i++)
                        {
                            float y = r.Y + s * (0.2f + i * 0.3f);
                            g.DrawLine(p, r.X + s * 0.08f, y, r.X + s * 0.92f, y);
                            float kx = r.X + s * (i == 1 ? 0.65f : (i == 0 ? 0.3f : 0.45f));
                            g.FillEllipse(b, kx - s * 0.1f, y - s * 0.1f, s * 0.2f, s * 0.2f);
                        }
                        break;
                }
            }
        }

        /// <summary>Programmsymbol aus der mehrstufigen ICO (16–256 px) – Windows wählt je Stelle die passende Größe.</summary>
        public static Icon CreateAppIcon()
        {
            try
            {
                using (System.IO.MemoryStream ms = new System.IO.MemoryStream(BuildIcoBytes()))
                    return new Icon(ms);
            }
            catch
            {
                try
                {
                    using (Bitmap bmp = CreateLogo(64, true)) return Icon.FromHandle(bmp.GetHicon());
                }
                catch { return SystemIcons.Application; }
            }
        }

        /// <summary>Größen der ICO-Datei (Taskleiste, Infobereich, Explorer, Startmenü, hohe DPI).</summary>
        public static readonly int[] IconSizes = new int[] { 16, 20, 24, 32, 40, 48, 64, 96, 128, 256 };

        /// <summary>
        /// Baut eine gültige ICO-Datei: bis 128 px als 32-Bit-DIB mit Alphakanal und UND-Maske (maximal kompatibel),
        /// 256 px als PNG (Standard seit Windows Vista).
        /// </summary>
        public static byte[] BuildIcoBytes()
        {
            List<byte[]> images = new List<byte[]>();
            foreach (int size in IconSizes)
                using (Bitmap bmp = CreateLogo(size, true))
                    images.Add(size >= 256 ? PngBytes(bmp) : DibBytes(bmp));

            using (System.IO.MemoryStream ms = new System.IO.MemoryStream())
            using (System.IO.BinaryWriter w = new System.IO.BinaryWriter(ms))
            {
                w.Write((ushort)0);                 // reserviert
                w.Write((ushort)1);                 // Typ: Symbol
                w.Write((ushort)images.Count);
                int offset = 6 + 16 * images.Count;
                for (int i = 0; i < images.Count; i++)
                {
                    int s = IconSizes[i];
                    w.Write((byte)(s >= 256 ? 0 : s)); // Breite (0 = 256)
                    w.Write((byte)(s >= 256 ? 0 : s)); // Höhe
                    w.Write((byte)0);                  // Palette
                    w.Write((byte)0);                  // reserviert
                    w.Write((ushort)1);                // Ebenen
                    w.Write((ushort)32);               // Bit pro Pixel
                    w.Write((uint)images[i].Length);
                    w.Write((uint)offset);
                    offset += images[i].Length;
                }
                foreach (byte[] img in images) w.Write(img);
                w.Flush();
                return ms.ToArray();
            }
        }

        /// <summary>Schreibt die ICO-Datei (für assets\BaronFan.ico).</summary>
        public static void SaveIco(string path)
        {
            System.IO.File.WriteAllBytes(path, BuildIcoBytes());
        }

        private static byte[] PngBytes(Bitmap bmp)
        {
            using (System.IO.MemoryStream ms = new System.IO.MemoryStream())
            {
                bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
                return ms.ToArray();
            }
        }

        /// <summary>Symbolbild im DIB-Format: BITMAPINFOHEADER (doppelte Höhe), BGRA-Zeilen von unten, dann UND-Maske.</summary>
        private static byte[] DibBytes(Bitmap src)
        {
            int w = src.Width, h = src.Height;
            int[] px = new int[w * h];
            System.Drawing.Imaging.BitmapData bd = src.LockBits(new Rectangle(0, 0, w, h), System.Drawing.Imaging.ImageLockMode.ReadOnly,
                System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            try
            {
                for (int y = 0; y < h; y++)
                    System.Runtime.InteropServices.Marshal.Copy(new IntPtr(bd.Scan0.ToInt64() + (long)y * bd.Stride), px, y * w, w);
            }
            finally { src.UnlockBits(bd); }

            int maskStride = ((w + 31) / 32) * 4;
            using (System.IO.MemoryStream ms = new System.IO.MemoryStream())
            using (System.IO.BinaryWriter wr = new System.IO.BinaryWriter(ms))
            {
                wr.Write(40); wr.Write(w); wr.Write(h * 2);
                wr.Write((ushort)1); wr.Write((ushort)32);
                wr.Write(0); wr.Write(w * h * 4 + maskStride * h);
                wr.Write(0); wr.Write(0); wr.Write(0); wr.Write(0);
                for (int y = h - 1; y >= 0; y--)
                    for (int x = 0; x < w; x++) wr.Write(px[y * w + x]); // ARGB als Little Endian = B,G,R,A
                for (int y = h - 1; y >= 0; y--)
                {
                    byte[] row = new byte[maskStride];
                    for (int x = 0; x < w; x++)
                        if (((uint)px[y * w + x] >> 24) == 0) row[x >> 3] |= (byte)(0x80 >> (x & 7)); // durchsichtig
                    wr.Write(row);
                }
                wr.Flush();
                return ms.ToArray();
            }
        }

        /// <summary>BaronFan-Logo: Labrador-Schäferhund mit schwarz-braunem Fell (Rottweiler-Färbung) und Krone.
        /// Gleiche Geometrie wie assets\logo.svg (Koordinaten 0..256).</summary>
        public static Bitmap CreateLogo(int size, bool background)
        {
            Bitmap bmp = new Bitmap(size, size);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                g.ScaleTransform(size / 256f, size / 256f);
                // Goldrand bei kleinen Symbolen (16–48 px) nicht dünner als ~1,3 Pixel, sonst verschwindet er
                DrawDog(g, background, Math.Max(6f, 1.3f * 256f / Math.Max(1, size)));
            }
            return bmp;
        }

        /// <summary>
        /// Labrador-Schäferhund-Mischling: halb stehende Kippohren, mittellange Schnauze, schwarz-braunes Fell
        /// (Rottweiler-Färbung), leicht grimmiger Blick, Krone. Gleiche Geometrie wie assets\logo.svg (0..256).
        /// </summary>
        private static void DrawDog(Graphics g, bool background, float borderWidth)
        {
            Color fur = Color.FromArgb(27, 21, 18), furEdge = Color.FromArgb(74, 52, 38);
            Color ear = Color.FromArgb(40, 30, 24), earFlap = Color.FromArgb(56, 41, 32), earInner = Color.FromArgb(120, 70, 36);
            Color tan = Color.FromArgb(184, 104, 42), tanDark = Color.FromArgb(160, 86, 30);
            Color nose = Color.FromArgb(11, 9, 8);
            if (background)
            {
                using (GraphicsPath p = Theme.RoundRect(new RectangleF(8, 8, 240, 240), 56))
                using (SolidBrush b = new SolidBrush(Color.FromArgb(22, 22, 28)))
                using (Pen pen = new Pen(Color.FromArgb(236, 178, 46), borderWidth) { LineJoin = LineJoin.Miter })
                {
                    g.FillPath(b, p);
                    g.DrawPath(pen, p);
                }
            }
            // Kippohren: unterer Teil steht, die Spitze klappt nach außen um
            for (int side = 0; side < 2; side++)
            {
                GraphicsState st = g.Save();
                if (side == 1) { g.TranslateTransform(256, 0); g.ScaleTransform(-1, 1); }
                PointF[] erect = new PointF[] { new PointF(104, 84), new PointF(84, 38), new PointF(58, 46), new PointF(66, 108) };
                using (SolidBrush b = new SolidBrush(ear)) g.FillPolygon(b, erect);
                using (Pen p = new Pen(furEdge, 3) { LineJoin = LineJoin.Round }) g.DrawPolygon(p, erect);
                using (SolidBrush b = new SolidBrush(earInner))
                    g.FillPolygon(b, new PointF[] { new PointF(96, 84), new PointF(81, 50), new PointF(66, 55), new PointF(71, 100) });
                using (GraphicsPath flap = new GraphicsPath())
                {
                    flap.AddBezier(84, 38, 76, 40, 66, 43, 58, 46);
                    flap.AddBezier(58, 46, 50, 52, 44, 60, 40, 72);
                    flap.AddBezier(40, 72, 56, 66, 74, 54, 84, 38);
                    flap.CloseFigure();
                    using (SolidBrush b = new SolidBrush(earFlap)) g.FillPath(b, flap);
                    using (Pen p = new Pen(furEdge, 3) { LineJoin = LineJoin.Round }) g.DrawPath(p, flap);
                }
                g.Restore(st);
            }
            // Kopf
            using (GraphicsPath head = new GraphicsPath())
            {
                head.AddBezier(128, 70, 168, 70, 192, 96, 192, 132);
                head.AddBezier(192, 132, 192, 160, 180, 178, 166, 192);
                head.AddBezier(166, 192, 156, 202, 142, 208, 128, 208);
                head.AddBezier(128, 208, 114, 208, 100, 202, 90, 192);
                head.AddBezier(90, 192, 76, 178, 64, 160, 64, 132);
                head.AddBezier(64, 132, 64, 96, 88, 70, 128, 70);
                head.CloseFigure();
                using (SolidBrush b = new SolidBrush(fur)) g.FillPath(b, head);
                using (Pen p = new Pen(furEdge, 3)) g.DrawPath(p, head);
            }
            // Wangen
            using (SolidBrush b = new SolidBrush(tanDark))
            {
                g.FillEllipse(b, 92 - 17, 168 - 14, 34, 28);
                g.FillEllipse(b, 164 - 17, 168 - 14, 34, 28);
            }
            // kürzere Schnauze
            using (GraphicsPath muzzle = new GraphicsPath())
            {
                muzzle.AddBezier(128, 138, 148, 138, 160, 152, 160, 172);
                muzzle.AddBezier(160, 172, 160, 192, 146, 204, 128, 204);
                muzzle.AddBezier(128, 204, 110, 204, 96, 192, 96, 172);
                muzzle.AddBezier(96, 172, 96, 152, 108, 138, 128, 138);
                muzzle.CloseFigure();
                using (SolidBrush b = new SolidBrush(tan)) g.FillPath(b, muzzle);
            }
            // dunkler Nasenrücken (Schäferhund)
            using (GraphicsPath bridge = new GraphicsPath())
            {
                bridge.AddBezier(128, 100, 136, 100, 140, 128, 139, 160);
                bridge.AddLine(139, 160, 117, 160);
                bridge.AddBezier(117, 160, 116, 128, 120, 100, 128, 100);
                bridge.CloseFigure();
                using (SolidBrush b = new SolidBrush(fur)) g.FillPath(b, bridge);
            }
            // Augen, darüber schräg nach innen abfallende Brauen = grimmiger Blick
            for (int side = 0; side < 2; side++)
            {
                GraphicsState st = g.Save();
                if (side == 1) { g.TranslateTransform(256, 0); g.ScaleTransform(-1, 1); }
                using (SolidBrush b = new SolidBrush(Color.FromArgb(150, 84, 24))) g.FillEllipse(b, 93, 119, 22, 14);
                using (SolidBrush b = new SolidBrush(Color.FromArgb(30, 16, 8))) g.FillEllipse(b, 99, 120, 12, 12);
                using (SolidBrush b = new SolidBrush(Color.White)) g.FillEllipse(b, 105, 122, 4, 4);
                // Oberlid: Fell schneidet das Auge innen oben schräg ab
                using (SolidBrush b = new SolidBrush(fur))
                    g.FillPolygon(b, new PointF[] { new PointF(90, 110), new PointF(118, 110), new PointF(118, 127), new PointF(90, 117) });
                using (Pen p = new Pen(tan, 7) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawLine(p, 86, 108, 116, 120);
                g.Restore(st);
            }
            // Nase und Maul (Mundwinkel leicht nach unten)
            using (SolidBrush b = new SolidBrush(nose)) g.FillEllipse(b, 128 - 15, 166 - 10, 30, 20);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(61, 58, 56))) g.FillEllipse(b, 123 - 4, 162 - 2.5f, 8, 5);
            using (Pen p = new Pen(nose, 4) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                g.DrawLine(p, 128, 176, 128, 187);
                g.DrawBezier(p, 128, 187, 122, 190, 116, 190, 109, 192);
                g.DrawBezier(p, 128, 187, 134, 190, 140, 190, 147, 192);
            }
            // Falten über der Nase (leicht knurrend)
            using (Pen p = new Pen(Color.FromArgb(120, 60, 22), 2.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                g.DrawBezier(p, 112, 150, 116, 147, 120, 147, 122, 149);
                g.DrawBezier(p, 144, 150, 140, 147, 136, 147, 134, 149);
            }
            DrawCrown(g);
        }

        /// <summary>Die Krone des Logos im 256er-Raster (Umriss x 84–172, y 11–82).</summary>
        public static void DrawCrown(Graphics g)
        {
            Color gold = Color.FromArgb(242, 183, 5), goldDark = Color.FromArgb(168, 120, 10);
            PointF[] crown = new PointF[] { new PointF(88, 76), new PointF(92, 36), new PointF(110, 56), new PointF(128, 22), new PointF(146, 56), new PointF(164, 36), new PointF(168, 76) };
            using (SolidBrush b = new SolidBrush(gold)) g.FillPolygon(b, crown);
            using (Pen p = new Pen(goldDark, 3) { LineJoin = LineJoin.Round }) g.DrawPolygon(p, crown);
            using (GraphicsPath band = new GraphicsPath())
            {
                band.AddRectangle(new RectangleF(88, 70, 80, 10));
                using (SolidBrush b = new SolidBrush(Color.FromArgb(217, 154, 4))) g.FillPath(b, band);
                using (Pen p = new Pen(goldDark, 2)) g.DrawPath(p, band);
            }
            using (SolidBrush b = new SolidBrush(Color.FromArgb(229, 56, 59)))
            {
                g.FillEllipse(b, 92 - 6, 34 - 6, 12, 12);
                g.FillEllipse(b, 164 - 6, 34 - 6, 12, 12);
                g.FillEllipse(b, 128 - 7, 20 - 7, 14, 14);
            }
        }

        /// <summary>Zeichnet die Logo-Krone in ein Zielrechteck (Seitenverhältnis bleibt erhalten).</summary>
        public static void DrawCrown(Graphics g, RectangleF target)
        {
            RectangleF src = new RectangleF(84, 11, 88, 71);
            float s = Math.Min(target.Width / src.Width, target.Height / src.Height);
            GraphicsState st = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TranslateTransform(target.X + (target.Width - src.Width * s) / 2f, target.Y + (target.Height - src.Height * s) / 2f);
            g.ScaleTransform(s, s);
            g.TranslateTransform(-src.X, -src.Y);
            DrawCrown(g);
            g.Restore(st);
        }
    }

    /// <summary>Dunkles Kontextmenü (Tray).</summary>
    public sealed class DarkMenuRenderer : ToolStripProfessionalRenderer
    {
        public DarkMenuRenderer() : base(new DarkColors()) { RoundedEdges = false; }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? Theme.Text : Theme.Faint;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = Theme.Muted;
            base.OnRenderArrow(e);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = e.ImageRectangle;
            using (Pen p = new Pen(Theme.Accent, 2f))
            {
                g.DrawLines(p, new PointF[]
                {
                    new PointF(r.X + r.Width * 0.2f, r.Y + r.Height * 0.55f),
                    new PointF(r.X + r.Width * 0.42f, r.Y + r.Height * 0.75f),
                    new PointF(r.X + r.Width * 0.8f, r.Y + r.Height * 0.28f)
                });
            }
        }

        private sealed class DarkColors : ProfessionalColorTable
        {
            public override Color ToolStripDropDownBackground { get { return Theme.Surface; } }
            public override Color ImageMarginGradientBegin { get { return Theme.Surface; } }
            public override Color ImageMarginGradientMiddle { get { return Theme.Surface; } }
            public override Color ImageMarginGradientEnd { get { return Theme.Surface; } }
            public override Color MenuBorder { get { return Theme.Border; } }
            public override Color MenuItemBorder { get { return Theme.AccentDim; } }
            public override Color MenuItemSelected { get { return Theme.SurfaceHover; } }
            public override Color MenuItemSelectedGradientBegin { get { return Theme.SurfaceHover; } }
            public override Color MenuItemSelectedGradientEnd { get { return Theme.SurfaceHover; } }
            public override Color MenuItemPressedGradientBegin { get { return Theme.Surface2; } }
            public override Color MenuItemPressedGradientEnd { get { return Theme.Surface2; } }
            public override Color SeparatorDark { get { return Theme.Border; } }
            public override Color SeparatorLight { get { return Theme.Border; } }
            public override Color CheckBackground { get { return Theme.AccentDim; } }
            public override Color CheckSelectedBackground { get { return Theme.AccentDim; } }
            public override Color CheckPressedBackground { get { return Theme.AccentDim; } }
        }
    }

    /// <summary>Einfacher, dunkel gestalteter Eingabedialog.</summary>
    public static class Prompt
    {
        /// <summary>
        /// Meldung im App-Design (statt MessageBox, deren Knöpfe immer der Windows-Sprache folgen).
        /// Gibt den Index des gedrückten Knopfs zurück (0 = erster/Hauptknopf), -1 = geschlossen.
        /// </summary>
        public static int Message(IWin32Window owner, string title, string text, MessageBoxIcon icon, params string[] buttons)
        {
            bool dummy;
            return Message(owner, title, text, icon, null, out dummy, buttons);
        }

        /// <summary>Wie Message, optional mit einem Kontrollkästchen unter dem Text (z. B. „Nicht mehr fragen“).</summary>
        public static int Message(IWin32Window owner, string title, string text, MessageBoxIcon icon, string checkText, out bool isChecked, params string[] buttons)
        {
            isChecked = false;
            if (buttons == null || buttons.Length == 0) buttons = new string[] { L.T("common.ok") };
            using (Form f = new Form())
            {
                f.Text = title;
                f.AutoScaleMode = AutoScaleMode.None;
                f.FormBorderStyle = FormBorderStyle.FixedDialog;
                f.StartPosition = owner != null ? FormStartPosition.CenterParent : FormStartPosition.CenterScreen;
                f.MaximizeBox = false;
                f.MinimizeBox = false;
                f.ShowInTaskbar = owner == null;
                f.TopMost = owner == null;
                f.BackColor = Theme.Surface;
                f.ForeColor = Theme.Text;
                f.Font = Theme.Body;
                f.Icon = Theme.AppIcon;
                f.HandleCreated += delegate { Theme.DarkTitleBar(f); };

                Color accent = icon == MessageBoxIcon.Error ? Theme.Danger : icon == MessageBoxIcon.Warning ? Theme.Warn
                             : icon == MessageBoxIcon.Question ? Theme.Accent : Theme.Live;
                int pad = Theme.S(20), textW = Theme.S(480);
                Panel bar = new Panel();
                bar.BackColor = accent;
                bar.Bounds = new Rectangle(0, 0, Theme.S(4), 10);
                f.Controls.Add(bar);
                Label l = Theme.Label(text ?? "", Theme.Body, Theme.Text);
                l.MaximumSize = new Size(textW, 0);
                l.Location = new Point(pad, pad);
                l.UseMnemonic = false;
                f.Controls.Add(l);

                int result = -1;
                List<Button> btns = new List<Button>();
                for (int i = 0; i < buttons.Length; i++)
                {
                    int idx = i;
                    Button b = Theme.Button(buttons[i], i == 0);
                    b.Width = Math.Max(b.Width, Theme.S(96));
                    b.Click += delegate { result = idx; f.Close(); };
                    btns.Add(b);
                    f.Controls.Add(b);
                }
                CheckBox check = null;
                if (!string.IsNullOrEmpty(checkText))
                {
                    check = Theme.Check(checkText, false);
                    check.BackColor = Theme.Surface;
                    check.ForeColor = Theme.Muted;
                    check.Location = new Point(pad, l.Bottom + Theme.S(16));
                    f.Controls.Add(check);
                }
                int bw = 0;
                foreach (Button b in btns) bw += b.Width + Theme.S(8);
                int w = Math.Max(Math.Max(l.Width, Theme.S(280)) + pad * 2, bw + pad * 2 - Theme.S(8));
                int y = (check != null ? check.Bottom : l.Bottom) + Theme.S(22);
                int x = w - pad;
                for (int i = btns.Count - 1; i >= 0; i--)
                {
                    x -= btns[i].Width;
                    btns[i].Location = new Point(x, y);
                    x -= Theme.S(8);
                }
                f.ClientSize = new Size(w, y + Theme.S(32) + pad);
                bar.Height = f.ClientSize.Height;
                f.AcceptButton = btns[0];
                f.Shown += delegate { btns[0].Focus(); };
                if (owner != null) f.ShowDialog(owner); else f.ShowDialog();
                isChecked = check != null && check.Checked;
                return result;
            }
        }

        public static bool YesNo(IWin32Window owner, string title, string text, MessageBoxIcon icon)
        {
            return Message(owner, title, text, icon, L.T("common.yesBtn"), L.T("common.noBtn")) == 0;
        }

        /// <summary>Ja/Nein mit Kontrollkästchen; isChecked zählt nur, wenn mit „Ja“ bestätigt wurde.</summary>
        public static bool YesNo(IWin32Window owner, string title, string text, MessageBoxIcon icon, string checkText, out bool isChecked)
        {
            bool yes = Message(owner, title, text, icon, checkText, out isChecked, L.T("common.yesBtn"), L.T("common.noBtn")) == 0;
            if (!yes) isChecked = false;
            return yes;
        }

        public static bool OkCancel(IWin32Window owner, string title, string text, MessageBoxIcon icon)
        {
            return Message(owner, title, text, icon, L.T("common.ok"), L.T("common.cancel")) == 0;
        }

        public static void Info(IWin32Window owner, string title, string text, MessageBoxIcon icon)
        {
            Message(owner, title, text, icon, L.T("common.ok"));
        }

        /// <summary>Zeigt einen längeren Text (z. B. Scan-Ergebnis) mit „Kopieren“.</summary>
        public static void ShowText(IWin32Window owner, string title, string text)
        {
            using (Form f = new Form())
            {
                f.Text = title;
                f.AutoScaleMode = AutoScaleMode.None;
                f.FormBorderStyle = FormBorderStyle.Sizable;
                f.StartPosition = FormStartPosition.CenterParent;
                f.MinimizeBox = false;
                f.ShowInTaskbar = false;
                f.BackColor = Theme.Surface;
                f.ForeColor = Theme.Text;
                f.Font = Theme.Body;
                f.ClientSize = new Size(Theme.S(720), Theme.S(420));
                f.Icon = Theme.AppIcon;
                f.HandleCreated += delegate { Theme.DarkTitleBar(f); };

                TextBox tb = new TextBox();
                tb.Multiline = true;
                tb.ReadOnly = true;
                tb.ScrollBars = ScrollBars.Vertical;
                tb.BackColor = Theme.Bg;
                tb.ForeColor = Theme.Text;
                tb.BorderStyle = BorderStyle.None;
                tb.Font = Theme.Mono;
                tb.WordWrap = true;
                tb.Text = (text ?? "").Replace("\r\n", "\n").Replace("\n", "\r\n");
                tb.Bounds = new Rectangle(Theme.S(14), Theme.S(14), f.ClientSize.Width - Theme.S(28), f.ClientSize.Height - Theme.S(70));
                tb.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
                Theme.DarkScrollbars(tb);
                f.Controls.Add(tb);

                Button close = Theme.Button(L.T("common.close"), true);
                close.DialogResult = DialogResult.OK;
                close.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
                close.Location = new Point(f.ClientSize.Width - close.Width - Theme.S(14), f.ClientSize.Height - Theme.S(46));
                Button copy = Theme.Button(L.T("common.copy"), false);
                copy.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
                copy.Location = new Point(close.Left - copy.Width - Theme.S(8), close.Top);
                copy.Click += delegate { try { Clipboard.SetText(tb.Text); } catch { } };
                f.Controls.Add(close);
                f.Controls.Add(copy);
                f.AcceptButton = close;
                f.CancelButton = close;
                f.Shown += delegate { tb.SelectionStart = 0; tb.SelectionLength = 0; close.Focus(); };
                f.ShowDialog(owner);
            }
        }

        public static string Ask(IWin32Window owner, string title, string question, string initial)
        {
            using (Form f = new Form())
            {
                f.Text = title;
                f.AutoScaleMode = AutoScaleMode.None;
                f.FormBorderStyle = FormBorderStyle.FixedDialog;
                f.StartPosition = FormStartPosition.CenterParent;
                f.MaximizeBox = false;
                f.MinimizeBox = false;
                f.ShowInTaskbar = false;
                f.BackColor = Theme.Surface;
                f.ForeColor = Theme.Text;
                f.Font = Theme.Body;
                f.ClientSize = new Size(Theme.S(400), Theme.S(140));
                f.Icon = Theme.AppIcon;
                f.HandleCreated += delegate { Theme.DarkTitleBar(f); };

                Label l = Theme.Label(question, Theme.Body, Theme.Text);
                l.Location = new Point(Theme.S(16), Theme.S(16));
                f.Controls.Add(l);

                DarkTextField field = new DarkTextField();
                field.Bounds = new Rectangle(Theme.S(16), Theme.S(42), Theme.S(368), Theme.S(30));
                TextBox tb = field.Box;
                tb.Text = initial ?? "";
                f.Controls.Add(field);

                Button ok = Theme.Button("OK", true);
                ok.DialogResult = DialogResult.OK;
                ok.Location = new Point(Theme.S(384) - ok.Width - Theme.S(8) - Theme.S(100), Theme.S(92));
                Button cancel = Theme.Button(L.T("common.cancel"), false);
                cancel.DialogResult = DialogResult.Cancel;
                cancel.Width = Math.Max(cancel.Width, Theme.S(100));
                cancel.Location = new Point(Theme.S(384) - cancel.Width, Theme.S(92));
                ok.Left = cancel.Left - ok.Width - Theme.S(8);
                f.Controls.Add(ok);
                f.Controls.Add(cancel);
                f.AcceptButton = ok;
                f.CancelButton = cancel;
                f.Shown += delegate { tb.SelectAll(); tb.Focus(); };
                return f.ShowDialog(owner) == DialogResult.OK ? tb.Text.Trim() : null;
            }
        }
    }
}
