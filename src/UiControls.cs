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

    /// <summary>
    /// Live-Verlauf: Temperaturen (links, °C) und Drehzahlen (rechts, U/min). Auf der Monitor-Seite lässt sich jede Kurve
    /// über die Legende ein- und ausblenden (mindestens eine bleibt sichtbar); beide Achsen passen sich den sichtbaren
    /// Kurven im gezeigten Zeitraum an.
    /// </summary>
    public class LiveChart : Control
    {
        /// <summary>Puffer: 15 Minuten bei 2 Messwerten pro Sekunde (längster wählbarer Zeitraum).</summary>
        public const int BufferSamples = 15 * 120;
        /// <summary>Kennungen der sechs Monitor-Kurven (für AppSettings.ChartHidden): CPU, GPU, System, CPU-Lüfter, Front, Heck.</summary>
        public static readonly string[] SeriesIds = new string[] { "cpu", "gpu", "sys", "cpufan", "front", "rear" };

        private readonly List<ChartSample> _data = new List<ChartSample>();
        private int _capacity = 600;
        private int _minutes = 5;
        private readonly bool[] _hidden = new bool[6];
        private readonly List<KeyValuePair<Rectangle, int>> _legendHits = new List<KeyValuePair<Rectangle, int>>();
        /// <summary>Nur GPU-Temperatur und GPU-Lüfter zeichnen (GPU-Seite); sonst die sechs Monitor-Kurven.</summary>
        public bool GpuOnly;
        /// <summary>Legende anklickbar (Kurven ein-/ausblenden). Nur Monitor-Seite.</summary>
        public bool Selectable;
        /// <summary>Eine Kurve wurde über die Legende ein- oder ausgeblendet (Hidden speichern).</summary>
        public event EventHandler SeriesChanged;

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
                _minutes = Math.Max(1, Math.Min(BufferSamples / 120, value));
                _capacity = _minutes * 120; // der Puffer (15 min) bleibt erhalten, nur der Anzeigeausschnitt ändert sich
                Invalidate();
            }
        }

        /// <summary>Ausgeblendete Kurven als Liste von Kennungen („sys,rear“); leer = alle sichtbar.</summary>
        public string Hidden
        {
            get
            {
                List<string> l = new List<string>();
                for (int i = 0; i < _hidden.Length; i++) if (_hidden[i]) l.Add(SeriesIds[i]);
                return string.Join(",", l.ToArray());
            }
            set
            {
                string[] parts = (value ?? "").Split(',');
                for (int i = 0; i < _hidden.Length; i++)
                    _hidden[i] = Array.IndexOf(parts, SeriesIds[i]) >= 0;
                bool any = false;
                foreach (bool h in _hidden) if (!h) any = true;
                if (!any) for (int i = 0; i < _hidden.Length; i++) _hidden[i] = false; // nie alles ausblenden
                Invalidate();
            }
        }

        public void Add(ChartSample s)
        {
            _data.Add(s);
            // Puffer für 15 Minuten behalten, damit ein Umschalten des Zeitraums nicht leer beginnt
            while (_data.Count > BufferSamples) _data.RemoveAt(0);
            if (Visible) Invalidate();
        }

        private delegate int Selector(ChartSample s);

        private sealed class SeriesSpec
        {
            public int Index;      // Index in _hidden bzw. -1 (nicht abschaltbar)
            public Color Color;
            public string Label;
            public float Width;
            public bool Temp;      // linke Achse (°C), sonst rechte Achse (U/min)
            public int Z;          // Zeichenreihenfolge (größer = weiter oben)
            public Selector Sel;
        }

        private static SeriesSpec Spec(int index, Color c, string label, float width, bool temp, int z, Selector sel)
        {
            SeriesSpec s = new SeriesSpec();
            s.Index = index; s.Color = c; s.Label = label; s.Width = width; s.Temp = temp; s.Z = z; s.Sel = sel;
            return s;
        }

        /// <summary>Kurven in Legenden-Reihenfolge.</summary>
        private List<SeriesSpec> Specs()
        {
            List<SeriesSpec> l = new List<SeriesSpec>();
            if (GpuOnly)
            {
                // GPU-Seite: nur GPU-Temperatur (Gpu) und Drehzahl des GPU-Lüfters (R1)
                l.Add(Spec(-1, Theme.GpuColor, "GPU °C", 2.2f, true, 2, delegate(ChartSample s) { return s.Gpu; }));
                l.Add(Spec(-1, Theme.Live, L.T("chart.legend.gpuFan"), 1.6f, false, 1, delegate(ChartSample s) { return s.R1; }));
                return l;
            }
            l.Add(Spec(0, Theme.CpuColor, "CPU °C", 2.2f, true, 6, delegate(ChartSample s) { return s.Cpu; }));
            l.Add(Spec(1, Theme.GpuColor, "GPU °C", 2f, true, 5, delegate(ChartSample s) { return s.Gpu; }));
            l.Add(Spec(2, Theme.SysColor, L.T("chart.legend.system"), 1.4f, true, 1, delegate(ChartSample s) { return s.Sys; }));
            l.Add(Spec(3, Theme.FanColors[0], L.T("chart.legend.cpuFan"), 1.6f, false, 2, delegate(ChartSample s) { return s.R1; }));
            l.Add(Spec(4, Theme.FanColors[1], L.T("chart.legend.front"), 1.6f, false, 3, delegate(ChartSample s) { return s.R2; }));
            l.Add(Spec(5, Theme.FanColors[2], L.T("chart.legend.rear"), 1.6f, false, 4, delegate(ChartSample s) { return s.R3; }));
            return l;
        }

        private bool IsShown(SeriesSpec s) { return s.Index < 0 || !_hidden[s.Index]; }

        /// <summary>Achsenbereich °C: Teilung in 5-°C-Schritten, mindestens 10 °C je Abschnitt (40 °C Spanne), damit
        /// einzelne Grad Messrauschen nicht als große Zacken erscheinen; 4 Abschnitte.</summary>
        private static void TempRange(int min, int max, out int lo, out int step)
        {
            if (max <= 0) { lo = 20; step = 20; return; }
            lo = Math.Max(0, (int)Math.Floor((min - 5) / 10.0) * 10);
            int hi = (int)Math.Ceiling((max + 5) / 10.0) * 10;
            step = Math.Max(10, (int)Math.Ceiling((hi - lo) / 4.0 / 5.0) * 5);
        }

        /// <summary>Achsenbereich U/min: 0 bis Höchstwert + 15 %, Teilung in 250er-Schritten, 4 Abschnitte.</summary>
        private static int RpmStep(int max)
        {
            if (max <= 0) return 750;
            return Math.Max(250, (int)Math.Ceiling(max * 1.15 / 4.0 / 250.0) * 250);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Surface);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int left = Theme.S(44), right = Width - Theme.S(54), top = Theme.S(34), bottom = Height - Theme.S(26);
            if (right - left < 40 || bottom - top < 40) return;

            List<SeriesSpec> specs = Specs();
            int count = Math.Min(_data.Count, _capacity);
            int start = _data.Count - count;

            // Wertebereiche der sichtbaren Kurven im gezeigten Zeitraum
            bool anyTemp = false, anyRpm = false;
            int tMin = int.MaxValue, tMax = -1, rMax = -1;
            foreach (SeriesSpec s in specs)
            {
                if (!IsShown(s)) continue;
                if (s.Temp) anyTemp = true; else anyRpm = true;
                for (int i = start; i < _data.Count; i++)
                {
                    int v = s.Sel(_data[i]);
                    if (s.Temp) { if (v > 0) { tMin = Math.Min(tMin, v); tMax = Math.Max(tMax, v); } }
                    else if (v >= 0) rMax = Math.Max(rMax, v);
                }
            }
            int tLo, tStep;
            TempRange(tMin, tMax, out tLo, out tStep);
            int rStep = RpmStep(rMax);

            using (SolidBrush plot = new SolidBrush(Color.FromArgb(10, 11, 15))) g.FillRectangle(plot, left, top, right - left, bottom - top);
            using (Pen frame = new Pen(Theme.Border)) g.DrawRectangle(frame, left, top, right - left, bottom - top);
            using (Pen grid = new Pen(Color.FromArgb(30, 33, 41)) { DashStyle = DashStyle.Dot })
            using (SolidBrush axis = new SolidBrush(Theme.Faint))
            {
                for (int i = 0; i <= 4; i++)
                {
                    int y = bottom - i * (bottom - top) / 4;
                    g.DrawLine(grid, left, y, right, y);
                    if (anyTemp) g.DrawString((tLo + i * tStep) + " °C", Font, axis, Theme.S(4), y - Theme.S(7));
                    if (anyRpm) g.DrawString((i * rStep).ToString(CultureInfo.CurrentCulture), Font, axis, right + Theme.S(6), y - Theme.S(7));
                }
                g.DrawString("−" + _minutes + " min", Font, axis, left, bottom + Theme.S(6));
                string nowText = L.T("chart.now");
                SizeF nowSz = g.MeasureString(nowText, Font);
                g.DrawString(nowText, Font, axis, right - nowSz.Width, bottom + Theme.S(6));
            }

            // Legende (auf der Monitor-Seite anklickbar)
            _legendHits.Clear();
            int lx = left;
            foreach (SeriesSpec s in specs) lx = Legend(g, lx, s, IsShown(s));

            if (count < 2) return;
            List<SeriesSpec> order = new List<SeriesSpec>(specs);
            order.Sort(delegate(SeriesSpec a, SeriesSpec b) { return a.Z.CompareTo(b.Z); });
            foreach (SeriesSpec s in order)
            {
                if (!IsShown(s)) continue;
                if (s.Temp) Series(g, left, right, top, bottom, start, count, s.Color, s.Width, true, tLo, tLo + 4 * tStep, s.Sel);
                else Series(g, left, right, top, bottom, start, count, s.Color, s.Width, false, 0, 4 * rStep, s.Sel);
            }
        }

        private int Legend(Graphics g, int x, SeriesSpec s, bool shown)
        {
            int y = Theme.S(12);
            int w = Theme.S(19) + (int)Theme.MeasureCaps(g, s.Label, Theme.Caption).Width;
            if (shown)
                using (SolidBrush b = new SolidBrush(s.Color)) g.FillRectangle(b, x, y + Theme.S(5), Theme.S(14), Theme.S(3));
            else
                using (Pen p = new Pen(Color.FromArgb(110, s.Color))) g.DrawRectangle(p, x, y + Theme.S(4), Theme.S(14), Theme.S(4));
            Theme.DrawCaps(g, s.Label, Theme.Caption, shown ? Theme.Muted : Color.FromArgb(62, 67, 78), x + Theme.S(19), y);
            if (s.Index >= 0) _legendHits.Add(new KeyValuePair<Rectangle, int>(new Rectangle(x - Theme.S(4), 0, w + Theme.S(8), Theme.S(32)), s.Index));
            return x + w + Theme.S(18);
        }

        private int LegendAt(Point p)
        {
            if (!Selectable) return -1;
            foreach (KeyValuePair<Rectangle, int> kv in _legendHits) if (kv.Key.Contains(p)) return kv.Value;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Cursor c = LegendAt(e.Location) >= 0 ? Cursors.Hand : Cursors.Default;
            if (Cursor != c) Cursor = c;
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            int idx = e.Button == MouseButtons.Left ? LegendAt(e.Location) : -1;
            if (idx < 0) return;
            if (!_hidden[idx])
            {
                int shown = 0;
                foreach (bool h in _hidden) if (!h) shown++;
                if (shown <= 1) return; // mindestens eine Kurve bleibt sichtbar
            }
            _hidden[idx] = !_hidden[idx];
            Invalidate();
            EventHandler h2 = SeriesChanged;
            if (h2 != null) h2(this, EventArgs.Empty);
        }

        private void Series(Graphics g, int left, int right, int top, int bottom, int start, int count, Color c, float width, bool temp, int min, int max, Selector sel)
        {
            List<PointF> pts = new List<PointF>();
            double step = (double)(right - left) / (_capacity - 1);
            int offset = _capacity - count;
            for (int i = 0; i < count; i++)
            {
                int v = sel(_data[start + i]);
                if (v < 0 || (temp && v <= 0)) // Temperaturen: 0 = kein Sensorwert, nicht als Linie am Boden zeichnen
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

    /// <summary>
    /// Inhalt der Live-Karte in der Seitenleiste: CPU und GPU mit Temperatur und der Drehzahl ihres Lüfters (dezent, rechts
    /// ausgerichtet), darunter groß die beiden Gehäuselüfter. Lange Zahlen werden nie abgeschnitten: passt eine Zeile nicht,
    /// fällt zuerst die Einheit weg.
    /// </summary>
    public class LiveSummary : Control
    {
        private string _cpuTemp = "–", _cpuFan = "", _gpuTemp = "–", _gpuFan = "";
        private string _front = "–", _rear = "–";
        private string _frontCap = "", _rearCap = "";
        private string _unit = "";
        private bool _frontWarn, _rearWarn;

        public LiveSummary()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
        }

        /// <summary>Temperaturen als Text („48 °C“ oder „–“), Lüfter als Zahl ohne Einheit („1020“, „30 %“ oder „“ = nichts zeigen).</summary>
        public void Set(string cpuTemp, string cpuFan, string gpuTemp, string gpuFan, string frontCap, string front, bool frontWarn,
                        string rearCap, string rear, bool rearWarn, string unit)
        {
            if (cpuTemp == _cpuTemp && cpuFan == _cpuFan && gpuTemp == _gpuTemp && gpuFan == _gpuFan && front == _front && rear == _rear &&
                frontCap == _frontCap && rearCap == _rearCap && unit == _unit && frontWarn == _frontWarn && rearWarn == _rearWarn) return;
            _cpuTemp = cpuTemp; _cpuFan = cpuFan; _gpuTemp = gpuTemp; _gpuFan = gpuFan;
            _frontCap = frontCap; _front = front; _frontWarn = frontWarn;
            _rearCap = rearCap; _rear = rear; _rearWarn = rearWarn;
            _unit = unit;
            Invalidate();
        }

        private static Size Measure(Graphics g, string s, Font f)
        {
            return string.IsNullOrEmpty(s) ? Size.Empty : TextRenderer.MeasureText(g, s, f, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }

        private static void Draw(Graphics g, string s, Font f, Color c, int x, int y)
        {
            TextRenderer.DrawText(g, s, f, new Point(x, y), c, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }

        /// <summary>Zeile „CPU  48 °C ··· [Lüfter] 1020 U/min“.</summary>
        private void Row(Graphics g, int y, int h, string label, Color color, string temp, string fan)
        {
            int w = Width;
            Size lab = Measure(g, label, Theme.DisplayBold);
            Size tmp = Measure(g, temp, Theme.H2);
            int baseY = y + (h - tmp.Height) / 2;
            Draw(g, label, Theme.DisplayBold, color, 0, y + (h - lab.Height) / 2 + Theme.S(1));
            int tx = Math.Max(lab.Width + Theme.S(8), Theme.S(36));
            Draw(g, temp, Theme.H2, color, tx, baseY);
            if (string.IsNullOrEmpty(fan)) return;

            // rechts: kleines Lüftersymbol + Drehzahl (dezent); Einheit nur, wenn genug Platz ist
            int icon = Theme.S(11), gap = Theme.S(4);
            int free = w - (tx + tmp.Width + Theme.S(8));
            Size num = Measure(g, fan, Theme.Small);
            Size unit = Measure(g, _unit, Theme.Tiny);
            bool withUnit = _unit.Length > 0 && fan.IndexOf('%') < 0 && icon + gap + num.Width + Theme.S(3) + unit.Width <= free;
            bool withIcon = icon + gap + num.Width <= free;
            int right = w;
            int ny = y + (h - num.Height) / 2 + Theme.S(1);
            if (withUnit)
            {
                Draw(g, _unit, Theme.Tiny, Theme.Faint, right - unit.Width, ny + (num.Height - unit.Height));
                right -= unit.Width + Theme.S(3);
            }
            Draw(g, fan, Theme.Small, Theme.Muted, right - num.Width, ny);
            right -= num.Width;
            if (withIcon)
                Glyphs.Draw(g, GlyphKind.Fan, new RectangleF(right - gap - icon, y + (h - icon) / 2f + Theme.S(1), icon, icon), Theme.Faint);
        }

        private void Big(Graphics g, int x, int y, int w, string cap, string value, bool warn)
        {
            Theme.DrawCaps(g, cap, Theme.Caption, Theme.Faint, x, y);
            int vy = y + Theme.S(14);
            Size v = Measure(g, value, Theme.H2);
            Draw(g, value, Theme.H2, warn ? Theme.Warn : Theme.Live, x, vy);
            Size u = Measure(g, _unit, Theme.Tiny);
            if (value != "–" && _unit.Length > 0 && v.Width + Theme.S(3) + u.Width <= w)
                Draw(g, _unit, Theme.Tiny, Theme.Faint, x + v.Width + Theme.S(3), vy + v.Height - u.Height);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Surface);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int rowH = Theme.S(20);
            Row(g, 0, rowH, "CPU", Theme.CpuColor, _cpuTemp, _cpuFan);
            Row(g, rowH + Theme.S(1), rowH, "GPU", Theme.GpuColor, _gpuTemp, _gpuFan);
            int sy = rowH * 2 + Theme.S(5);
            using (Pen p = new Pen(Theme.Border)) g.DrawLine(p, 0, sy, Width, sy);
            int col = (Width - Theme.S(8)) / 2;
            Big(g, 0, sy + Theme.S(5), col, _frontCap, _front, _frontWarn);
            Big(g, col + Theme.S(8), sy + Theme.S(5), Width - col - Theme.S(8), _rearCap, _rear, _rearWarn);
        }
    }

    /// <summary>Kompakte Übersicht „Farbmarke · Name … Wert“ in Spalten (statt großer Kacheln), z. B. auf der GPU-Seite.</summary>
    public class InfoGrid : Control
    {
        private readonly List<Color> _colors = new List<Color>();
        private readonly List<string> _keys = new List<string>(), _values = new List<string>();
        public int Columns = 2;

        public InfoGrid()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
        }

        public static int RowHeight { get { return Theme.S(28); } }

        public int PreferredHeightFor(int count)
        {
            return ((count + Columns - 1) / Math.Max(1, Columns)) * RowHeight;
        }

        public void Add(Color c, string key)
        {
            _colors.Add(c);
            _keys.Add(key);
            _values.Add("–");
        }

        public int Count { get { return _keys.Count; } }

        public void SetValue(int i, string value)
        {
            if (i < 0 || i >= _values.Count || _values[i] == value) return;
            _values[i] = value;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Surface);
            int cols = Math.Max(1, Columns), rh = RowHeight, gap = Theme.S(14);
            int colW = (Width - gap * (cols - 1)) / cols;
            TextFormatFlags f = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;
            for (int i = 0; i < _keys.Count; i++)
            {
                int x = (i % cols) * (colW + gap), y = (i / cols) * rh;
                using (Pen sep = new Pen(Theme.Border)) g.DrawLine(sep, x, y + rh - 1, x + colW, y + rh - 1);
                using (SolidBrush b = new SolidBrush(_colors[i])) g.FillRectangle(b, x, y + rh / 2 - Theme.S(6), Theme.S(3), Theme.S(12));
                Size v = TextRenderer.MeasureText(g, _values[i], Theme.DisplayBold, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                int vw = Math.Min(v.Width, colW / 2);
                TextRenderer.DrawText(g, _values[i], Theme.DisplayBold, new Rectangle(x + colW - vw, y, vw, rh), Theme.Text, f | TextFormatFlags.Right);
                TextRenderer.DrawText(g, _keys[i], Theme.Small, new Rectangle(x + Theme.S(10), y, Math.Max(0, colW - vw - Theme.S(18)), rh), Theme.Muted, f);
            }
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
