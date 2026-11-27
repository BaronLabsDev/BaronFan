using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace BaronFan
{
    /// <summary>Simuliert die Firmware-Effekte für die Vorschau (Annäherung, nicht bitgenau).</summary>
    public static class EffectSimulator
    {
        private static double Frac(double v) { return v - Math.Floor(v); }

        private static double Hash(double v)
        {
            double s = Math.Sin(v * 12.9898) * 43758.5453;
            return s - Math.Floor(s);
        }

        /// <summary>Farben für n LEDs einer Zone. zonePos (0..1) = Position im Gehäuse für die Welle.</summary>
        public static Color[] Render(ZoneEffect fx, double t, int n, double zonePos, bool global)
        {
            Color[] res = new Color[n];
            double bright = Math.Max(0.08, fx.Brightness / 100.0);
            double f = 0.12 + fx.Speed * 0.09; // Zyklen pro Sekunde
            Color baseColor = fx.GetColor();
            if (fx.RandomColor && global)
            {
                double cycle = Math.Floor(t * f);
                baseColor = ColorUtil.FromHsv(Frac(cycle * 0.618034), 1, 1);
            }

            for (int i = 0; i < n; i++)
            {
                double k;
                switch (fx.Effect)
                {
                    case LightEffect.Off:
                        res[i] = Color.Black;
                        continue;
                    case LightEffect.Breathing:
                        k = 0.5 - 0.5 * Math.Cos(2 * Math.PI * t * f * 0.8);
                        res[i] = ColorUtil.Scale(baseColor, k * bright);
                        break;
                    case LightEffect.Heartbeat:
                        {
                            double ph = Frac(t * f * 0.7);
                            double a = Math.Exp(-Math.Pow((ph - 0.08) / 0.045, 2));
                            double b = Math.Exp(-Math.Pow((ph - 0.26) / 0.05, 2)) * 0.8;
                            k = Math.Min(1, a + b);
                            res[i] = ColorUtil.Scale(baseColor, (0.06 + 0.94 * k) * bright);
                        }
                        break;
                    case LightEffect.Twinkling:
                        {
                            double slot = Math.Floor(t * f * 2.2 + Hash(i + zonePos * 31) * 7);
                            double h = Hash(i * 7.31 + slot * 1.37 + zonePos * 3.1);
                            double ph = Frac(t * f * 2.2 + Hash(i + zonePos * 31) * 7);
                            k = h > 0.62 ? Math.Sin(ph * Math.PI) : 0.05;
                            Color c = baseColor;
                            if (fx.RandomColor && global) c = ColorUtil.FromHsv(Hash(i * 3.3 + slot), 1, 1);
                            res[i] = ColorUtil.Scale(c, k * bright);
                        }
                        break;
                    case LightEffect.Rainbow:
                        res[i] = ColorUtil.FromHsv(Frac((double)i / n + t * f * 0.35 + zonePos * 0.25), 1, bright);
                        break;
                    case LightEffect.Wave:
                        {
                            double ph = Frac(t * f * 0.45 - zonePos * 0.6 - (double)i / n * 0.25);
                            k = 0.5 + 0.5 * Math.Sin(ph * 2 * Math.PI);
                            Color c = baseColor;
                            if (fx.RandomColor && global) c = ColorUtil.FromHsv(Frac(t * 0.05 + zonePos * 0.3), 1, 1);
                            res[i] = ColorUtil.Scale(c, (0.1 + 0.9 * k) * bright);
                        }
                        break;
                    default:
                        res[i] = ColorUtil.Scale(baseColor, bright);
                        break;
                }
            }
            return res;
        }
    }

    /// <summary>Stilisierte Ansicht des Orion 3000 mit den vier Lichtzonen (anklickbar).</summary>
    public class CasePreview : Control
    {
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private readonly Timer _timer = new Timer();
        private int _hover = -1;

        public LightingConfig Config;
        public readonly List<int> SelectedZones = new List<int>();
        public bool AreaMode;

        public event Action<int, bool> ZoneClicked;

        public CasePreview()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            _timer.Interval = 40;
            _timer.Tick += delegate { Invalidate(); };
        }

        public bool Animate
        {
            get { return _timer.Enabled; }
            set { _timer.Enabled = value; }
        }

        // ---------------- Geometrie: drei Ansichten wie in PredatorSense ----------------
        // Seitenverhältnisse (Breite/Höhe) nach den PredatorSense-Skizzen des PO3-655
        private const float FrontAspect = 0.4625f, SideAspect = 1.0f, RearAspect = 0.46f;

        private RectangleF _rear, _side, _front;
        private Size _layoutFor = Size.Empty;

        /// <summary>Wählt zwischen einer Reihe (Rückseite | Seite | Front) und gestapelt (Seite oben, Rückseite + Front unten),
        /// je nachdem, wo die Lüfter größer dargestellt werden.</summary>
        private void ComputeLayout()
        {
            if (_layoutFor == Size && !_rear.IsEmpty) return;
            _layoutFor = Size;
            float W = Width, H = Height;
            float gap = Theme.Sf(18), label = Theme.Sf(24), pad = Theme.Sf(8);

            // Reihe
            float hRow = Math.Min(H - label - pad * 2, (W - pad * 2 - gap * 2) / (FrontAspect + SideAspect + RearAspect));
            float rowFan = Math.Min(hRow * SideAspect * 0.225f, hRow * FrontAspect * 0.51f);
            // Gestapelt
            float hSide = Math.Min((H - label * 2 - gap - pad * 2) * 0.58f, (W - pad * 2) * 0.92f / SideAspect);
            float hSmall = Math.Min(H - label * 2 - gap - pad * 2 - hSide, (W - pad * 2 - gap) / (FrontAspect + RearAspect));
            float stackFan = Math.Min(hSide * SideAspect * 0.225f, hSmall * FrontAspect * 0.51f);

            if (rowFan >= stackFan)
            {
                float total = hRow * (FrontAspect + SideAspect + RearAspect) + gap * 2;
                float x = (W - total) / 2f, y = (H - label - hRow) / 2f;
                _rear = new RectangleF(x, y, hRow * RearAspect, hRow);
                _side = new RectangleF(_rear.Right + gap, y, hRow * SideAspect, hRow);
                _front = new RectangleF(_side.Right + gap, y, hRow * FrontAspect, hRow);
            }
            else
            {
                float y0 = pad + (H - pad * 2 - (hSide + hSmall + label * 2 + gap)) / 2f;
                _side = new RectangleF((W - hSide * SideAspect) / 2f, y0, hSide * SideAspect, hSide);
                float y1 = _side.Bottom + label + gap;
                float total = hSmall * (FrontAspect + RearAspect) + gap * 2.5f;
                float x = (W - total) / 2f;
                _rear = new RectangleF(x, y1, hSmall * RearAspect, hSmall);
                _front = new RectangleF(x + total - hSmall * FrontAspect, y1, hSmall * FrontAspect, hSmall);
            }
        }

        private RectangleF ViewRect(CaseView v)
        {
            ComputeLayout();
            return v == CaseView.Front ? _front : v == CaseView.Rear ? _rear : _side;
        }

        private static RectangleF Part(RectangleF v, float x0, float y0, float x1, float y1)
        {
            return new RectangleF(v.X + v.Width * x0, v.Y + v.Height * y0, v.Width * (x1 - x0), v.Height * (y1 - y0));
        }

        /// <summary>Lage einer Zone in ihrer Ansicht (Mittelpunkt + Durchmesser/Länge laut Modelltabelle).</summary>
        private RectangleF ZoneRect(int zone)
        {
            ZoneSpec s = LightZones.Spec(zone);
            RectangleF v = ViewRect(s.View);
            float cx = v.X + s.X * v.Width, cy = v.Y + s.Y * v.Height;
            if (s.Kind == ZoneKind.Fan)
            {
                float d = s.W * v.Width;
                return new RectangleF(cx - d / 2f, cy - d / 2f, d, d);
            }
            float w = s.W * v.Width, h = Math.Max(Theme.Sf(4), s.H * v.Height);
            return new RectangleF(cx - w / 2f, cy - h / 2f, w, h);
        }

        private static bool IsBar(int zone) { return LightZones.Spec(zone).Kind == ZoneKind.Bar; }

        private ZoneEffect EffectFor(int zone)
        {
            if (Config == null) return ZoneEffect.Make(LightEffect.Off, "#000000", 1, 1, 1, false);
            ZoneEffect fx = Config.EffectiveFor(zone);
            // Globale Effekte, die eine Zone nicht kann (z. B. Welle), laufen dort als „Pulsieren“ – genau wie auf der Hardware
            if (Config.GlobalMode && !Config.LightsOff)
            {
                LightEffect ze = EffectInfo.ZoneEffectForGlobal(fx.Effect);
                if (ze != fx.Effect) { fx = fx.Clone(); fx.Effect = ze; }
            }
            return fx;
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            _layoutFor = Size.Empty;
        }

        private static readonly Color Line = Color.FromArgb(74, 78, 88);
        private static readonly Color LineDim = Color.FromArgb(44, 47, 55);
        private static readonly Color Inside = Color.FromArgb(7, 8, 10);

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Surface);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            double t = _clock.Elapsed.TotalSeconds;
            bool global = Config == null || Config.GlobalMode || Config.LightsOff;
            ComputeLayout();

            DrawRearView(g, _rear);
            DrawSideView(g, _side);
            DrawFrontView(g, _front);
            ViewCaption(g, _rear, L.T("case.rear"));
            ViewCaption(g, _side, L.T("case.side"));
            ViewCaption(g, _front, L.T("case.front"));

            // Lichtzonen
            for (int z = 0; z < LightZones.Count; z++)
            {
                ZoneSpec spec = LightZones.Spec(z);
                ZoneEffect fx = EffectFor(z);
                RectangleF zr = ZoneRect(z);
                RectangleF v = ViewRect(spec.View);
                double pos = spec.View == CaseView.Rear ? 0.1 : spec.View == CaseView.Front ? 0.95 : 0.2 + spec.X * 0.6; // Welle: hinten -> vorne
                if (IsBar(z)) DrawBar(g, zr, EffectSimulator.Render(fx, t, 24, pos, global));
                else DrawFan(g, zr, EffectSimulator.Render(fx, t, 24, pos, global));

                bool selected = AreaMode && SelectedZones.Contains(z);
                bool hover = _hover == z;
                if (selected || hover)
                {
                    RectangleF o = RectangleF.Inflate(zr, Theme.Sf(5), Theme.Sf(5));
                    using (Pen p = new Pen(selected ? Theme.Accent : Theme.Muted, Theme.Sf(selected ? 2f : 1f)) { DashStyle = selected ? DashStyle.Solid : DashStyle.Dash })
                    {
                        if (IsBar(z)) g.DrawRectangle(p, o.X, o.Y, o.Width, o.Height);
                        else g.DrawEllipse(p, o);
                    }
                }

                // Nummernschild wie in PredatorSense + Name
                string name = LightZones.Name(z);
                SizeF sz = g.MeasureString(name, Theme.Tiny);
                PointF lp = IsBar(z)
                    ? new PointF(zr.X + (zr.Width - sz.Width) / 2f, zr.Y - sz.Height - Theme.Sf(4))
                    : new PointF(zr.X + (zr.Width - sz.Width) / 2f, zr.Bottom + Theme.Sf(4));
                lp.X = Math.Max(v.X - Theme.Sf(6), Math.Min(v.Right + Theme.Sf(6) - sz.Width, lp.X));
                RectangleF tag = new RectangleF(lp.X - Theme.Sf(4), lp.Y - Theme.Sf(1), sz.Width + Theme.Sf(6), sz.Height + Theme.Sf(1));
                using (GraphicsPath tp = Theme.RoundRect(tag, Theme.Sf(5)))
                using (SolidBrush tb = new SolidBrush(Color.FromArgb(235, Theme.Surface)))
                using (Pen tpen = new Pen(selected ? Theme.Accent : Theme.Border))
                {
                    g.FillPath(tb, tp);
                    g.DrawPath(tpen, tp);
                }
                using (SolidBrush b = new SolidBrush(selected ? Theme.Accent : (hover ? Theme.Text : Theme.Muted))) g.DrawString(name, Theme.Tiny, b, lp);
            }

            if (Config != null && Config.LightsOff)
            {
                string s = L.T("case.lightsOff");
                SizeF sz = g.MeasureString(s, Theme.H3);
                RectangleF box = new RectangleF((Width - sz.Width) / 2f - Theme.S(14), (Height - sz.Height) / 2f - Theme.S(6), sz.Width + Theme.S(28), sz.Height + Theme.S(12));
                using (GraphicsPath p = Theme.RoundRect(box, Theme.Sf(8)))
                using (SolidBrush b = new SolidBrush(Color.FromArgb(230, Theme.Surface2)))
                using (Pen pen = new Pen(Theme.Border))
                {
                    g.FillPath(b, p);
                    g.DrawPath(pen, p);
                }
                using (SolidBrush b = new SolidBrush(Theme.Text)) g.DrawString(s, Theme.H3, b, box.X + Theme.S(14), box.Y + Theme.S(6));
            }
        }

        private void ViewCaption(Graphics g, RectangleF v, string text)
        {
            SizeF sz = Theme.MeasureCaps(g, text, Theme.Caption);
            Theme.DrawCaps(g, text, Theme.Caption, Theme.Faint, v.X + (v.Width - sz.Width) / 2f, v.Bottom + Theme.Sf(8));
        }

        private static Pen Outline(float w) { return new Pen(Line, Theme.Sf(w)) { LineJoin = LineJoin.Miter }; }

        /// <summary>Seitenansicht (Glasseite): Netzteilkammer oben, Mainboard mit CPU-Sockel, RAM, Steckplätze, Frontblende rechts.</summary>
        private void DrawSideView(Graphics g, RectangleF v)
        {
            RectangleF body = Part(v, 0f, 0f, 0.84f, 1f);
            using (SolidBrush b = new SolidBrush(Inside)) g.FillRectangle(b, body);
            using (Pen p = Outline(2.2f))
            {
                g.DrawRectangle(p, body.X, body.Y, body.Width, body.Height);
                float psuY = v.Y + v.Height * 0.11f;
                g.DrawLine(p, body.X, psuY, body.Right, psuY);
                // Frontblende (steht vorne über, unten angeschrägt)
                PointF[] bezel = new PointF[]
                {
                    new PointF(body.Right, v.Y + v.Height * 0.035f), new PointF(v.X + v.Width * 0.94f, v.Y + v.Height * 0.035f),
                    new PointF(v.X + v.Width * 0.94f, v.Y + v.Height * 0.94f), new PointF(v.X + v.Width * 0.955f, v.Y + v.Height * 0.99f),
                    new PointF(body.Right, v.Bottom)
                };
                g.DrawLines(p, bezel);
            }
            using (Pen p = new Pen(LineDim, Theme.Sf(3)))
                g.DrawRectangle(p, v.X + v.Width * 0.025f, v.Y + v.Height * 0.149f, v.Width * 0.695f, v.Height * 0.712f);
            using (SolidBrush b = new SolidBrush(LineDim))
            {
                // CPU-Sockel-Kontakte rund um den Kühler
                ZoneSpec cpu = null;
                for (int z = 0; z < LightZones.Count; z++) if (LightZones.Spec(z).View == CaseView.Side && LightZones.Spec(z).Kind == ZoneKind.Fan) { cpu = LightZones.Spec(z); break; }
                if (cpu != null)
                {
                    float cx = v.X + cpu.X * v.Width, cy = v.Y + cpu.Y * v.Height, r = cpu.W * v.Width * 0.62f;
                    float pw = v.Width * 0.024f, ph = Math.Max(1.5f, v.Width * 0.011f);
                    for (int k = -2; k <= 2; k++)
                    {
                        float o = k * r * 0.33f;
                        g.FillRectangle(b, cx + o - ph / 2f, cy - r - pw, ph, pw);
                        g.FillRectangle(b, cx + o - ph / 2f, cy + r, ph, pw);
                        g.FillRectangle(b, cx - r - pw, cy + o - ph / 2f, pw, ph);
                        g.FillRectangle(b, cx + r, cy + o - ph / 2f, pw, ph);
                    }
                }
                // RAM
                g.FillRectangle(b, Part(v, 0.495f, 0.24f, 0.507f, 0.49f));
                g.FillRectangle(b, Part(v, 0.532f, 0.24f, 0.544f, 0.49f));
                // Steckplätze / Grafikkarte
                g.FillRectangle(b, Part(v, 0.11f, 0.630f, 0.40f, 0.655f));
                g.FillRectangle(b, Part(v, 0.11f, 0.730f, 0.40f, 0.755f));
            }
            using (Pen p = new Pen(LineDim, Theme.Sf(2))) { RectangleF chip = Part(v, 0.45f, 0.665f, 0.515f, 0.72f); g.DrawRectangle(p, chip.X, chip.Y, chip.Width, chip.Height); }
        }

        /// <summary>Frontansicht: Blende mit Innenfeld, Emblem oben, Lüfter unten.</summary>
        private void DrawFrontView(Graphics g, RectangleF v)
        {
            float c = v.Width * 0.09f;
            PointF[] outer = new PointF[]
            {
                new PointF(v.X, v.Y + c * 0.6f), new PointF(v.X + c * 0.6f, v.Y), new PointF(v.Right - c * 0.6f, v.Y), new PointF(v.Right, v.Y + c * 0.6f),
                new PointF(v.Right, v.Bottom), new PointF(v.Right - c, v.Bottom - c * 0.55f), new PointF(v.X + c, v.Bottom - c * 0.55f), new PointF(v.X, v.Bottom)
            };
            using (SolidBrush b = new SolidBrush(Inside)) g.FillPolygon(b, outer);
            using (Pen p = Outline(2.2f)) g.DrawPolygon(p, outer);
            RectangleF panel = Part(v, 0.154f, 0.031f, 0.849f, 0.94f);
            using (GraphicsPath gp = Theme.RoundRect(panel, v.Width * 0.06f))
            using (Pen p = Outline(1.6f))
                g.DrawPath(p, gp);
            // BaronFan-Krone an der Stelle des Herstellerlogos
            float ex = v.X + v.Width * 0.497f, ey = v.Y + v.Height * 0.215f, ew = v.Width * 0.32f;
            Glyphs.DrawCrown(g, new RectangleF(ex - ew / 2f, ey - ew * 0.4f, ew, ew * 0.8f));
        }

        /// <summary>Rückseite: Netzteilkammer oben, I/O-Blende, Mainboard-Bereich mit Hecklüfter, Slotblenden.</summary>
        private void DrawRearView(Graphics g, RectangleF v)
        {
            using (SolidBrush b = new SolidBrush(Inside)) g.FillRectangle(b, v);
            using (Pen p = Outline(2.2f))
            {
                g.DrawRectangle(p, v.X, v.Y, v.Width, v.Height);
                float psuY = v.Y + v.Height * 0.109f;
                g.DrawLine(p, v.X, psuY, v.Right, psuY);
            }
            using (Pen p = Outline(1.4f))
            {
                RectangleF io = Part(v, 0.0625f, 0.14f, 0.302f, 0.56f);
                g.DrawRectangle(p, io.X, io.Y, io.Width, io.Height);
                PointF[] mb = new PointF[]
                {
                    new PointF(v.X + v.Width * 0.326f, v.Y + v.Height * 0.14f), new PointF(v.X + v.Width * 0.904f, v.Y + v.Height * 0.14f),
                    new PointF(v.X + v.Width * 0.904f, v.Y + v.Height * 0.40f), new PointF(v.X + v.Width * 0.69f, v.Y + v.Height * 0.40f),
                    new PointF(v.X + v.Width * 0.69f, v.Y + v.Height * 0.53f), new PointF(v.X + v.Width * 0.53f, v.Y + v.Height * 0.53f),
                    new PointF(v.X + v.Width * 0.50f, v.Y + v.Height * 0.56f), new PointF(v.X + v.Width * 0.326f, v.Y + v.Height * 0.56f)
                };
                g.DrawPolygon(p, mb);
                for (int k = 0; k < 3; k++)
                {
                    RectangleF slot = Part(v, 0.0435f, 0.584f + k * 0.056f, 0.6875f, 0.615f + k * 0.056f);
                    g.DrawRectangle(p, slot.X, slot.Y, slot.Width, slot.Height);
                }
            }
        }

        private void DrawFan(Graphics g, RectangleF r, Color[] leds)
        {
            float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f, rad = r.Width / 2f;
            using (SolidBrush b = new SolidBrush(Color.FromArgb(10, 11, 14))) g.FillEllipse(b, r);

            // Leuchtring (wie die Lüfterflächen in PredatorSense) mit Glühen
            int n = leds.Length;
            float sweep = 360f / n;
            float thick = rad * 0.34f;
            float ringR = rad - thick / 2f;
            RectangleF ring = new RectangleF(cx - ringR, cy - ringR, ringR * 2, ringR * 2);
            RectangleF glow = RectangleF.Inflate(ring, thick * 0.35f, thick * 0.35f);
            for (int k = 0; k < n; k++)
            {
                Color c = leds[k];
                if (c.R + c.G + c.B < 8) continue;
                using (Pen gp = new Pen(Color.FromArgb(55, c), thick * 0.9f)) g.DrawArc(gp, glow, k * sweep - 90, sweep + 0.6f);
            }
            for (int k = 0; k < n; k++)
            {
                Color c = leds[k];
                Color draw = (c.R + c.G + c.B < 8) ? Color.FromArgb(26, 28, 34) : c;
                using (Pen p = new Pen(draw, thick)) g.DrawArc(p, ring, k * sweep - 90, sweep + 0.6f);
            }
            using (Pen p = new Pen(Line, Theme.Sf(1.4f))) g.DrawEllipse(p, r);

            // Rotor + Nabe
            using (SolidBrush blade = new SolidBrush(Color.FromArgb(30, 33, 40)))
            {
                for (int k = 0; k < 7; k++)
                {
                    GraphicsState st = g.Save();
                    g.TranslateTransform(cx, cy);
                    g.RotateTransform(k * 360f / 7f + 12f);
                    g.FillEllipse(blade, -rad * 0.08f, -rad * 0.6f, rad * 0.16f, rad * 0.36f);
                    g.Restore(st);
                }
            }
            using (SolidBrush hub = new SolidBrush(Color.FromArgb(34, 36, 42))) g.FillEllipse(hub, cx - rad * 0.26f, cy - rad * 0.26f, rad * 0.52f, rad * 0.52f);
            using (Pen p = new Pen(Color.FromArgb(10, 11, 14), Theme.Sf(1.5f))) g.DrawEllipse(p, cx - rad * 0.26f, cy - rad * 0.26f, rad * 0.52f, rad * 0.52f);
        }

        private void DrawBar(Graphics g, RectangleF r, Color[] leds)
        {
            int n = leds.Length;
            float w = r.Width / n;
            for (int k = 0; k < n; k++)
            {
                Color c = leds[k];
                if (c.R + c.G + c.B >= 8)
                {
                    RectangleF gl = new RectangleF(r.X + k * w - Theme.Sf(1), r.Y - Theme.Sf(4), w + Theme.Sf(2), r.Height + Theme.Sf(8));
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(50, c))) g.FillRectangle(b, gl);
                }
            }
            for (int k = 0; k < n; k++)
            {
                Color c = leds[k];
                Color draw = (c.R + c.G + c.B < 8) ? Color.FromArgb(26, 28, 34) : c;
                using (SolidBrush b = new SolidBrush(draw)) g.FillRectangle(b, r.X + k * w, r.Y, w + 0.5f, r.Height);
            }
        }

        private int HitZone(Point p)
        {
            for (int z = 0; z < LightZones.Count; z++)
            {
                RectangleF r = RectangleF.Inflate(ZoneRect(z), Theme.Sf(8), Theme.Sf(IsBar(z) ? 10 : 6));
                if (IsBar(z)) { if (r.Contains(p)) return z; }
                else
                {
                    float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f, rad = r.Width / 2f;
                    if ((p.X - cx) * (p.X - cx) + (p.Y - cy) * (p.Y - cy) <= rad * rad) return z;
                }
            }
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int h = HitZone(e.Location); // auch in der globalen Steuerung anklickbar (wechselt dann in den Bereichsmodus)
            if (h != _hover)
            {
                _hover = h;
                Cursor = h >= 0 ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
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
            if (e.Button != MouseButtons.Left) return;
            int z = HitZone(e.Location);
            if (z < 0) return;
            Action<int, bool> h = ZoneClicked;
            if (h != null) h(z, (ModifierKeys & Keys.Control) == Keys.Control);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _timer.Dispose();
            base.Dispose(disposing);
        }
    }
}
