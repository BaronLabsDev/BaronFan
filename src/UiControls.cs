using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace BaronFan
{
    /// <summary>Grafischer Kennlinien-Editor: Punkte mit der Maus ziehen, Live-Arbeitspunkt wird angezeigt.</summary>
    public class CurveEditor : Control
    {
        private const int TMin = 20, TMax = 100;
        private List<CurvePoint> _points = new List<CurvePoint>();
        private int _drag = -1, _hover = -1;

        public int MinPercent = 5;
        /// <summary>Höchstgrenze des Lüfters (gestrichelte Linie; Punkte lassen sich nicht darüber ziehen).</summary>
        public int MaxPercent = 100;
        public int CurrentTemp = -1;
        public int CurrentPercent = -1;
        public Color LineColor = Theme.Accent;
        private bool _active = true;

        public event EventHandler CurveChanging;
        public event EventHandler CurveChanged;

        public CurveEditor()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            Font = Theme.Tiny;
        }

        public List<CurvePoint> Points
        {
            get { return _points; }
            set { _points = value ?? new List<CurvePoint>(); Invalidate(); }
        }

        public bool Active
        {
            get { return _active; }
            set { _active = value; Cursor = value ? Cursors.Default : Cursors.No; Invalidate(); }
        }

        public void SetLive(int temp, int percent)
        {
            if (temp == CurrentTemp && percent == CurrentPercent) return;
            CurrentTemp = temp;
            CurrentPercent = percent;
            Invalidate();
        }

        private Rectangle Plot
        {
            get
            {
                int l = Theme.S(34), r = Theme.S(10), t = Theme.S(10), b = Theme.S(22);
                return new Rectangle(l, t, Math.Max(20, Width - l - r), Math.Max(20, Height - t - b));
            }
        }

        private PointF ToScreen(int temp, int pct)
        {
            Rectangle r = Plot;
            float x = r.Left + (Math.Max(TMin, Math.Min(TMax, temp)) - TMin) / (float)(TMax - TMin) * r.Width;
            float y = r.Bottom - Math.Max(0, Math.Min(100, pct)) / 100f * r.Height;
            return new PointF(x, y);
        }

        private void FromScreen(Point p, out int temp, out int pct)
        {
            Rectangle r = Plot;
            temp = (int)Math.Round(TMin + (p.X - r.Left) / (double)r.Width * (TMax - TMin));
            pct = (int)Math.Round((r.Bottom - p.Y) / (double)r.Height * 100.0);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Surface);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            Rectangle r = Plot;
            Color line = _active ? LineColor : Theme.Faint;

            using (SolidBrush plotBg = new SolidBrush(Color.FromArgb(10, 11, 15))) g.FillRectangle(plotBg, r);
            using (Pen frame = new Pen(Theme.Border)) g.DrawRectangle(frame, r);
            using (Pen grid = new Pen(Color.FromArgb(30, 33, 41)) { DashStyle = DashStyle.Dot })
            using (SolidBrush txt = new SolidBrush(Theme.Faint))
            {
                for (int p = 0; p <= 100; p += 25)
                {
                    PointF a = ToScreen(TMin, p);
                    g.DrawLine(grid, r.Left, a.Y, r.Right, a.Y);
                    string s = p + "%";
                    SizeF sz = g.MeasureString(s, Font);
                    g.DrawString(s, Font, txt, r.Left - sz.Width - Theme.S(3), a.Y - sz.Height / 2);
                }
                for (int t = TMin; t <= TMax; t += 10)
                {
                    PointF a = ToScreen(t, 0);
                    g.DrawLine(grid, a.X, r.Top, a.X, r.Bottom);
                    if ((t - TMin) % 20 == 0)
                    {
                        string s = t + "°";
                        SizeF sz = g.MeasureString(s, Font);
                        g.DrawString(s, Font, txt, a.X - sz.Width / 2, r.Bottom + Theme.S(3));
                    }
                }
            }

            if (_points.Count >= 2)
            {
                List<PointF> pts = new List<PointF>();
                PointF first = ToScreen(_points[0].T, _points[0].P);
                pts.Add(new PointF(r.Left, first.Y));
                foreach (CurvePoint cp in _points) pts.Add(ToScreen(cp.T, cp.P));
                PointF last = ToScreen(_points[_points.Count - 1].T, _points[_points.Count - 1].P);
                pts.Add(new PointF(r.Right, last.Y));

                List<PointF> poly = new List<PointF>(pts);
                poly.Add(new PointF(r.Right, r.Bottom));
                poly.Add(new PointF(r.Left, r.Bottom));
                using (LinearGradientBrush fill = new LinearGradientBrush(r, Color.FromArgb(_active ? 90 : 35, line), Color.FromArgb(5, line), 90f))
                    g.FillPolygon(fill, poly.ToArray());
                using (Pen p = new Pen(line, Theme.Sf(2.2f)))
                {
                    p.LineJoin = LineJoin.Round;
                    g.DrawLines(p, pts.ToArray());
                }

                for (int i = 0; i < _points.Count; i++)
                {
                    PointF sp = ToScreen(_points[i].T, _points[i].P);
                    float rad = Theme.Sf(i == _drag || i == _hover ? 7.5f : 6f);
                    using (SolidBrush outer = new SolidBrush(i == _drag || i == _hover ? Theme.Accent : line))
                    using (SolidBrush inner = new SolidBrush(Color.FromArgb(10, 11, 15)))
                    {
                        g.FillPolygon(outer, new PointF[] { new PointF(sp.X, sp.Y - rad), new PointF(sp.X + rad, sp.Y), new PointF(sp.X, sp.Y + rad), new PointF(sp.X - rad, sp.Y) });
                        float ri = rad * 0.42f;
                        g.FillPolygon(inner, new PointF[] { new PointF(sp.X, sp.Y - ri), new PointF(sp.X + ri, sp.Y), new PointF(sp.X, sp.Y + ri), new PointF(sp.X - ri, sp.Y) });
                    }
                }
            }

            if (MaxPercent < 100)
            {
                PointF mp = ToScreen(TMin, MaxPercent);
                using (Pen p = new Pen(Color.FromArgb(160, Theme.Danger)) { DashStyle = DashStyle.Dash })
                    g.DrawLine(p, r.Left, mp.Y, r.Right, mp.Y);
                using (SolidBrush b = new SolidBrush(Color.FromArgb(200, Theme.Danger)))
                    g.DrawString("max " + MaxPercent + " %", Font, b, r.Left + Theme.S(4), mp.Y - Theme.S(14));
            }

            // Live-Arbeitspunkt
            if (CurrentTemp > 0)
            {
                PointF lp = ToScreen(CurrentTemp, Math.Max(0, CurrentPercent));
                using (Pen dash = new Pen(Color.FromArgb(120, Theme.Ok)) { DashStyle = DashStyle.Dash })
                    g.DrawLine(dash, lp.X, r.Top, lp.X, r.Bottom);
                if (CurrentPercent >= 0)
                {
                    float rad = Theme.Sf(6);
                    using (Pen p = new Pen(Theme.Ok, Theme.Sf(2)))
                    using (SolidBrush b = new SolidBrush(Theme.Ok))
                    {
                        g.DrawEllipse(p, lp.X - rad, lp.Y - rad, rad * 2, rad * 2);
                        g.FillEllipse(b, lp.X - rad / 2.5f, lp.Y - rad / 2.5f, rad / 1.25f, rad / 1.25f);
                    }
                }
            }

            int label = _drag >= 0 ? _drag : _hover;
            if (label >= 0 && label < _points.Count && _active)
            {
                CurvePoint cp = _points[label];
                PointF sp = ToScreen(cp.T, cp.P);
                string s = cp.T + " °C → " + cp.P + " %";
                SizeF sz = g.MeasureString(s, Theme.Small);
                float bx = Math.Min(r.Right - sz.Width - Theme.S(8), Math.Max(r.Left, sp.X - sz.Width / 2 - Theme.S(4)));
                float by = sp.Y - sz.Height - Theme.S(14);
                if (by < r.Top) by = sp.Y + Theme.S(12);
                RectangleF box = new RectangleF(bx, by, sz.Width + Theme.S(8), sz.Height + Theme.S(4));
                using (GraphicsPath p = Theme.RoundRect(box, Theme.Sf(4)))
                using (SolidBrush b = new SolidBrush(Color.FromArgb(235, Theme.Surface2)))
                using (Pen pen = new Pen(line))
                {
                    g.FillPath(b, p);
                    g.DrawPath(pen, p);
                }
                using (SolidBrush tb = new SolidBrush(Theme.Text))
                    g.DrawString(s, Theme.Small, tb, box.X + Theme.S(4), box.Y + Theme.S(2));
            }

            if (!_active)
            {
                string s = L.T("curve.inactive");
                SizeF sz = g.MeasureString(s, Theme.Small);
                using (SolidBrush b = new SolidBrush(Theme.Muted))
                    g.DrawString(s, Theme.Small, b, r.Right - sz.Width - Theme.S(6), r.Top + Theme.S(4));
            }
        }

        private int HitPoint(Point p)
        {
            float best = Theme.Sf(11);
            int idx = -1;
            for (int i = 0; i < _points.Count; i++)
            {
                PointF sp = ToScreen(_points[i].T, _points[i].P);
                float d = (float)Math.Sqrt((p.X - sp.X) * (p.X - sp.X) + (p.Y - sp.Y) * (p.Y - sp.Y));
                if (d <= best) { best = d; idx = i; }
            }
            return idx;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (!_active || e.Button != MouseButtons.Left) return;
            _drag = HitPoint(e.Location);
            if (_drag >= 0) { Capture = true; Invalidate(); }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!_active) return;
            if (_drag < 0)
            {
                int h = HitPoint(e.Location);
                if (h != _hover) { _hover = h; Cursor = h >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
                return;
            }
            int t, p;
            FromScreen(e.Location, out t, out p);
            int minT = _drag == 0 ? TMin : _points[_drag - 1].T + 1;
            int maxT = _drag == _points.Count - 1 ? TMax : _points[_drag + 1].T - 1;
            int minP = _drag == 0 ? MinPercent : Math.Max(MinPercent, _points[_drag - 1].P);
            int maxP = Math.Min(MaxPercent, _drag == _points.Count - 1 ? 100 : _points[_drag + 1].P);
            if (maxP < minP) maxP = minP;
            CurvePoint cp = _points[_drag];
            int nt = Math.Max(minT, Math.Min(maxT, t));
            int np = Math.Max(minP, Math.Min(maxP, p));
            if (nt != cp.T || np != cp.P)
            {
                cp.T = nt;
                cp.P = np;
                Invalidate();
                EventHandler h = CurveChanging;
                if (h != null) h(this, EventArgs.Empty);
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_drag < 0) return;
            _drag = -1;
            Capture = false;
            Invalidate();
            EventHandler h = CurveChanged;
            if (h != null) h(this, EventArgs.Empty);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hover >= 0 && _drag < 0) { _hover = -1; Invalidate(); }
        }
    }

    /// <summary>Ringanzeige für den PWM-Tastgrad.</summary>
    public class FanGauge : Control
    {
        private int _percent;
        public Color RingColor = Theme.Accent;
        public string Caption = "PWM";

        public FanGauge()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
        }

        public int Percent
        {
            get { return _percent; }
            set { int v = Math.Max(0, Math.Min(100, value)); if (v != _percent) { _percent = v; Invalidate(); } }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Surface);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            // Durchgehender Ring: Hintergrundbogen + farbiger Bogen bis zum aktuellen Tastgrad
            float thick = Theme.Sf(10);
            float size = Math.Min(Width, Height) - thick - Theme.Sf(4);
            RectangleF rect = new RectangleF((Width - size) / 2f, (Height - size) / 2f, size, size);
            Color on = Enabled ? RingColor : Theme.Faint;
            using (Pen bg = new Pen(Theme.Surface2, thick)) g.DrawArc(bg, rect, 135, 270);
            if (_percent > 0)
            {
                float sweep = Math.Max(1f, 270f * _percent / 100f);
                using (Pen glow = new Pen(Color.FromArgb(45, on), thick + Theme.Sf(6))) g.DrawArc(glow, rect, 135, sweep);
                using (Pen fg = new Pen(on, thick)) g.DrawArc(fg, rect, 135, sweep);
            }
            // Außenmarken 0 / 50 / 100
            using (Pen p = new Pen(Theme.Faint, Theme.Sf(1.2f)))
            {
                float ro = size / 2f + thick * 0.9f, ri = size / 2f + thick * 0.6f;
                float cx = Width / 2f, cy = Height / 2f;
                foreach (float a in new float[] { 135f, 270f, 405f })
                {
                    double rad = a * Math.PI / 180.0;
                    g.DrawLine(p, cx + (float)Math.Cos(rad) * ri, cy + (float)Math.Sin(rad) * ri, cx + (float)Math.Cos(rad) * ro, cy + (float)Math.Sin(rad) * ro);
                }
            }
            string txt = Enabled ? _percent.ToString(CultureInfo.InvariantCulture) : "–";
            TextRenderer.DrawText(g, txt, Theme.Gauge, new Rectangle(0, 0, Width, Height - Theme.S(8)), Theme.Text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            string cap = Enabled ? Caption + " %" : Caption;
            SizeF cs = Theme.MeasureCaps(g, cap, Theme.Caption);
            Theme.DrawCaps(g, cap, Theme.Caption, Theme.Muted, (Width - cs.Width) / 2f, rect.Bottom - Theme.Sf(18));
        }
    }

    public struct ChartSample
    {
        public int Cpu, Gpu, Sys;
        public int R1, R2, R3;
    }

    /// <summary>Live-Verlauf: Temperaturen (links, °C) und Drehzahlen (rechts, U/min).</summary>
    public class LiveChart : Control
    {
        private readonly List<ChartSample> _data = new List<ChartSample>();
        private int _capacity = 360;
        private int _minutes = 3;

        public LiveChart()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            Font = Theme.Tiny;
        }

        /// <summary>Anzeigezeitraum in Minuten (bei 2 Messwerten pro Sekunde).</summary>
        public int Minutes
        {
            get { return _minutes; }
            set
            {
                _minutes = Math.Max(1, value);
                _capacity = _minutes * 120; // der Puffer (10 min) bleibt erhalten, nur der Anzeigeausschnitt ändert sich
                Invalidate();
            }
        }

        public void Add(ChartSample s)
        {
            _data.Add(s);
            // Puffer für 10 Minuten behalten, damit ein Umschalten des Zeitraums nicht leer beginnt
            while (_data.Count > 1200) _data.RemoveAt(0);
            if (Visible) Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Surface);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int left = Theme.S(44), right = Width - Theme.S(54), top = Theme.S(34), bottom = Height - Theme.S(26);
            if (right - left < 40 || bottom - top < 40) return;

            using (SolidBrush plot = new SolidBrush(Color.FromArgb(10, 11, 15))) g.FillRectangle(plot, left, top, right - left, bottom - top);
            using (Pen frame = new Pen(Theme.Border)) g.DrawRectangle(frame, left, top, right - left, bottom - top);
            using (Pen grid = new Pen(Color.FromArgb(30, 33, 41)) { DashStyle = DashStyle.Dot })
            using (SolidBrush axis = new SolidBrush(Theme.Faint))
            {
                for (int i = 0; i <= 4; i++)
                {
                    int y = bottom - i * (bottom - top) / 4;
                    g.DrawLine(grid, left, y, right, y);
                    g.DrawString((20 + i * 20) + " °C", Font, axis, Theme.S(4), y - Theme.S(7));
                    g.DrawString((i * 750).ToString(CultureInfo.CurrentCulture), Font, axis, right + Theme.S(6), y - Theme.S(7));
                }
                g.DrawString("−" + _minutes + " min", Font, axis, left, bottom + Theme.S(6));
                string nowText = L.T("chart.now");
                SizeF nowSz = g.MeasureString(nowText, Font);
                g.DrawString(nowText, Font, axis, right - nowSz.Width, bottom + Theme.S(6));
            }

            int lx = left;
            lx = Legend(g, lx, Theme.CpuColor, "CPU °C");
            lx = Legend(g, lx, Theme.GpuColor, "GPU °C");
            lx = Legend(g, lx, Theme.SysColor, L.T("chart.legend.system"));
            lx = Legend(g, lx, Theme.FanColors[0], L.T("chart.legend.cpuFan"));
            lx = Legend(g, lx, Theme.FanColors[1], L.T("chart.legend.front"));
            Legend(g, lx, Theme.FanColors[2], L.T("chart.legend.rear"));

            int count = Math.Min(_data.Count, _capacity);
            if (count < 2) return;
            int start = _data.Count - count;
            Series(g, left, right, top, bottom, start, count, Theme.SysColor, 1.4f, 20, 100, delegate(ChartSample s) { return s.Sys; });
            Series(g, left, right, top, bottom, start, count, Theme.FanColors[0], 1.6f, 0, 3000, delegate(ChartSample s) { return s.R1; });
            Series(g, left, right, top, bottom, start, count, Theme.FanColors[1], 1.6f, 0, 3000, delegate(ChartSample s) { return s.R2; });
            Series(g, left, right, top, bottom, start, count, Theme.FanColors[2], 1.6f, 0, 3000, delegate(ChartSample s) { return s.R3; });
            Series(g, left, right, top, bottom, start, count, Theme.GpuColor, 2f, 20, 100, delegate(ChartSample s) { return s.Gpu; });
            Series(g, left, right, top, bottom, start, count, Theme.CpuColor, 2.2f, 20, 100, delegate(ChartSample s) { return s.Cpu; });
        }

        private int Legend(Graphics g, int x, Color c, string text)
        {
            int y = Theme.S(12);
            using (SolidBrush b = new SolidBrush(c)) g.FillRectangle(b, x, y + Theme.S(5), Theme.S(14), Theme.S(3));
            Theme.DrawCaps(g, text, Theme.Caption, Theme.Muted, x + Theme.S(19), y);
            return x + Theme.S(19) + (int)Theme.MeasureCaps(g, text, Theme.Caption).Width + Theme.S(18);
        }

        private delegate int Selector(ChartSample s);

        private void Series(Graphics g, int left, int right, int top, int bottom, int start, int count, Color c, float width, int min, int max, Selector sel)
        {
            List<PointF> pts = new List<PointF>();
            double step = (double)(right - left) / (_capacity - 1);
            int offset = _capacity - count;
            for (int i = 0; i < count; i++)
            {
                int v = sel(_data[start + i]);
                if (v < 0 || (min > 0 && v <= 0)) // Temperaturen: 0 = kein Sensorwert, nicht als Linie am Boden zeichnen
                {
                    Flush(g, pts, c, width);
                    continue;
                }
                double n = Math.Max(0, Math.Min(1, (double)(v - min) / (max - min)));
                pts.Add(new PointF((float)(left + (offset + i) * step), (float)(bottom - n * (bottom - top))));
            }
            Flush(g, pts, c, width);
        }

        private static void Flush(Graphics g, List<PointF> pts, Color c, float width)
        {
            if (pts.Count >= 2)
            {
                using (Pen p = new Pen(c, Theme.Sf(width))) { p.LineJoin = LineJoin.Round; g.DrawLines(p, pts.ToArray()); }
            }
            pts.Clear();
        }
    }

    /// <summary>Kachel für einen Messwert (Monitor-Seite).</summary>
    public class StatTile : Control
    {
        public string Title = "";
        public string Value = "–";
        public string Sub = "";
        public Color AccentColor = Theme.Accent;

        public StatTile()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            Size = new Size(Theme.S(180), Theme.S(92));
            Margin = new Padding(0, 0, Theme.S(12), Theme.S(12));
        }

        public void Set(string value, string sub)
        {
            if (value == Value && sub == Sub) return;
            Value = value;
            Sub = sub;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float cut = Theme.Sf(12);
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (GraphicsPath p = Theme.RoundRect(r, cut))
            {
                using (LinearGradientBrush b = new LinearGradientBrush(new RectangleF(0, 0, Width, Height), Color.FromArgb(22, AccentColor), Theme.Surface, 45f))
                using (SolidBrush solid = new SolidBrush(Theme.Surface))
                {
                    g.FillPath(solid, p);
                    g.FillPath(b, p);
                }
                using (Pen pen = new Pen(Theme.Border)) g.DrawPath(pen, p);
            }
            // farbige Kante an der Abschrägung + Leiste
            using (Pen a = new Pen(AccentColor, Theme.Sf(2.5f)))
            {
                g.DrawLine(a, r.X + Theme.Sf(1), r.Y + cut, r.X + cut, r.Y + Theme.Sf(1));
                g.DrawLine(a, r.X + Theme.Sf(1), r.Y + cut, r.X + Theme.Sf(1), r.Y + cut + Theme.Sf(26));
            }
            Theme.DrawCaps(g, Title, Theme.Caption, Theme.Muted, Theme.Sf(16), Theme.Sf(13));
            TextRenderer.DrawText(g, Value, Theme.Big, new Point(Theme.S(13), Theme.S(31)), Theme.Text, TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, Sub, Theme.Tiny, new Point(Theme.S(16), Height - Theme.S(22)), Theme.Faint, TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        }
    }

    /// <summary>Navigationseintrag der Seitenleiste.</summary>
    public class NavButton : Control
    {
        public GlyphKind Glyph;
        /// <summary>Laufende Nummer (01, 02 …) rechts im Eintrag.</summary>
        public int Number;
        private bool _selected, _hover;

        public NavButton(string text, GlyphKind glyph)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint | ControlStyles.Selectable, true);
            Text = text;
            Glyph = glyph;
            Font = Theme.Body;
            Height = Theme.S(44);
            Cursor = Cursors.Hand;
            TabStop = true;
        }

        public bool Selected
        {
            get { return _selected; }
            set { _selected = value; Invalidate(); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Sidebar);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            RectangleF r = new RectangleF(Theme.S(12), Theme.S(3), Width - Theme.S(24), Height - Theme.S(6));
            if (_selected)
            {
                using (GraphicsPath p = Theme.RoundRect(r, Theme.Sf(10)))
                {
                    using (LinearGradientBrush b = new LinearGradientBrush(r, Color.FromArgb(70, Theme.Accent), Color.FromArgb(0, Theme.Accent), 0f))
                        g.FillPath(b, p);
                    using (Pen pen = new Pen(Color.FromArgb(90, Theme.Accent))) g.DrawPath(pen, p);
                }
                using (SolidBrush a = new SolidBrush(Theme.Accent))
                    g.FillRectangle(a, 0, Theme.S(8), Theme.S(4), Height - Theme.S(16));
            }
            else if (_hover)
            {
                using (GraphicsPath p = Theme.RoundRect(r, Theme.Sf(10)))
                using (SolidBrush b = new SolidBrush(Theme.Surface))
                    g.FillPath(b, p);
            }
            Color fg = _selected ? Theme.Text : (_hover ? Theme.Text : Theme.Muted);
            Glyphs.Draw(g, Glyph, new RectangleF(Theme.S(26), (Height - Theme.S(18)) / 2f, Theme.S(18), Theme.S(18)), _selected ? Theme.Accent : Theme.Muted);
            TextRenderer.DrawText(g, Text, _selected ? Theme.DisplayBold : Theme.Display, new Rectangle(Theme.S(56), 0, Width - Theme.S(90), Height), fg,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPadding);
            if (Number > 0)
            {
                string n = Number.ToString("00");
                SizeF sz = Theme.MeasureCaps(g, n, Theme.Caption);
                Theme.DrawCaps(g, n, Theme.Caption, _selected ? Theme.Accent : Theme.Faint, r.Right - sz.Width - Theme.Sf(12), (Height - sz.Height) / 2f);
            }
            if (Focused && ShowFocusCues)
            {
                using (Pen p = new Pen(Color.FromArgb(90, Theme.Accent)) { DashStyle = DashStyle.Dot })
                    g.DrawRectangle(p, Rectangle.Round(r));
            }
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) OnClick(EventArgs.Empty);
        }
    }
}
