using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace BaronFan
{
    /// <summary>
    /// Farbauswahl im BaronFan-Design (ersetzt den weißen Windows-Farbdialog):
    /// Sättigung/Helligkeit-Feld, Farbton-Leiste, Vorschau vorher/neu, Hex-Eingabe, Grund- und zuletzt genutzte Farben.
    /// </summary>
    public sealed class ColorPickerDialog : Form
    {
        private double _h, _s, _v;
        private readonly Color _old;
        private bool _sync;

        private readonly SvField _sv;
        private readonly HueBar _hue;
        private readonly Panel _preview;
        private readonly DarkTextField _hex;
        private readonly Label _rgb;

        public Color SelectedColor { get { return ColorUtil.FromHsv(_h, _s, _v); } }

        public ColorPickerDialog(Color initial, IList<string> basic, IList<string> recent)
        {
            _old = initial;
            ColorUtil.ToHsv(initial, out _h, out _s, out _v);

            Text = L.T("picker.title");
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            BackColor = Theme.Surface;
            ForeColor = Theme.Text;
            Font = Theme.Body;
            Icon = Theme.AppIcon;
            ClientSize = new Size(Theme.S(560), Theme.S(330));
            HandleCreated += delegate { Theme.DarkTitleBar(this); };

            int pad = Theme.S(16), field = Theme.S(230);
            _sv = new SvField(this);
            _sv.Bounds = new Rectangle(pad, pad, field, field);
            Controls.Add(_sv);
            _hue = new HueBar(this);
            _hue.Bounds = new Rectangle(_sv.Right + Theme.S(12), pad, Theme.S(24), field);
            Controls.Add(_hue);

            int x = _hue.Right + Theme.S(20), colW = ClientSize.Width - x - pad;
            Label cap = Theme.Label(L.T("picker.beforeNew"), Theme.Caption, Theme.Muted);
            cap.Location = new Point(x, pad);
            Controls.Add(cap);
            _preview = new Panel();
            _preview.Bounds = new Rectangle(x, pad + Theme.S(18), colW, Theme.S(54));
            _preview.Paint += delegate(object o, PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Theme.Surface);
                RectangleF all = new RectangleF(0.5f, 0.5f, _preview.Width - 1.5f, _preview.Height - 1.5f);
                using (GraphicsPath p = Theme.RoundRect(all, Theme.Sf(9)))
                {
                    GraphicsState st = g.Save();
                    g.SetClip(p);
                    using (SolidBrush b = new SolidBrush(_old)) g.FillRectangle(b, 0, 0, _preview.Width / 2f, _preview.Height);
                    using (SolidBrush b = new SolidBrush(SelectedColor)) g.FillRectangle(b, _preview.Width / 2f, 0, _preview.Width / 2f + 1, _preview.Height);
                    g.Restore(st);
                    using (Pen pen = new Pen(Theme.Border)) g.DrawPath(pen, p);
                }
            };
            Controls.Add(_preview);

            Label lh = Theme.Label("Hex", Theme.Body, Theme.Muted);
            lh.Location = new Point(x, _preview.Bottom + Theme.S(16));
            Controls.Add(lh);
            _hex = new DarkTextField();
            _hex.Bounds = new Rectangle(x + Theme.S(40), _preview.Bottom + Theme.S(10), Theme.S(110), Theme.S(30));
            _hex.Box.Font = Theme.Mono;
            _hex.Box.MaxLength = 7;
            _hex.Box.TextChanged += delegate
            {
                if (_sync) return;
                Color c;
                string t = _hex.Box.Text.Trim();
                if ((t.Length == 6 || t.Length == 7) && ColorUtil.TryParseHex(t, out c)) SetColor(c, false);
            };
            Controls.Add(_hex);
            _rgb = Theme.Label("", Theme.Small, Theme.Faint);
            _rgb.Location = new Point(_hex.Right + Theme.S(10), _hex.Top + Theme.S(7));
            Controls.Add(_rgb);

            int sy = _hex.Bottom + Theme.S(16);
            sy = AddSwatchRow(L.T("picker.basic"), basic, x, sy, colW);
            if (recent != null && recent.Count > 0) AddSwatchRow(L.T("picker.recent"), recent, x, sy, colW);

            Button ok = Theme.Button(L.T("common.apply"), true);
            ok.DialogResult = DialogResult.OK;
            Button cancel = Theme.Button(L.T("common.cancel"), false);
            cancel.DialogResult = DialogResult.Cancel;
            cancel.Location = new Point(ClientSize.Width - pad - cancel.Width, ClientSize.Height - pad - cancel.Height);
            ok.Location = new Point(cancel.Left - Theme.S(8) - ok.Width, cancel.Top);
            Controls.Add(ok);
            Controls.Add(cancel);
            AcceptButton = ok;
            CancelButton = cancel;

            UpdateAll(true);
        }

        private int AddSwatchRow(string caption, IList<string> colors, int x, int y, int width)
        {
            if (colors == null || colors.Count == 0) return y;
            Label cap = Theme.Label(caption, Theme.Caption, Theme.Muted);
            cap.Location = new Point(x, y);
            Controls.Add(cap);
            int size = Theme.S(26), gap = Theme.S(4), cx = x, cy = y + Theme.S(16);
            int shown = 0;
            foreach (string hex in colors)
            {
                Color c;
                if (!ColorUtil.TryParseHex(hex, out c)) continue;
                if (cx + size > x + width) break;
                ColorSwatch sw = new ColorSwatch(c);
                sw.Size = new Size(size, size);
                sw.Location = new Point(cx, cy);
                Color cc = c;
                sw.Click += delegate { SetColor(cc, true); };
                Controls.Add(sw);
                cx += size + gap;
                if (++shown >= 8) break;
            }
            return cy + size + Theme.S(10);
        }

        internal double Hue { get { return _h; } }
        internal double Sat { get { return _s; } }
        internal double Val { get { return _v; } }

        internal void SetSv(double s, double v)
        {
            _s = Math.Max(0, Math.Min(1, s));
            _v = Math.Max(0, Math.Min(1, v));
            UpdateAll(true);
        }

        internal void SetHue(double h)
        {
            _h = Math.Max(0, Math.Min(0.9999, h));
            _sv.HueChanged();
            UpdateAll(true);
        }

        private void SetColor(Color c, bool updateHex)
        {
            double h, s, v;
            ColorUtil.ToHsv(c, out h, out s, out v);
            if (s > 0 && v > 0) _h = h; // bei Grau/Schwarz den Farbton behalten
            _s = s;
            _v = v;
            _sv.HueChanged();
            UpdateAll(updateHex);
        }

        private void UpdateAll(bool updateHex)
        {
            Color c = SelectedColor;
            if (updateHex)
            {
                _sync = true;
                _hex.Box.Text = ColorUtil.ToHex(c);
                _sync = false;
            }
            _rgb.Text = "R " + c.R + "  G " + c.G + "  B " + c.B;
            _sv.Invalidate();
            _hue.Invalidate();
            _preview.Invalidate();
        }

        /// <summary>Zeigt den Dialog. Gibt die gewählte Farbe zurück oder null bei Abbruch.</summary>
        public static Color? Pick(IWin32Window owner, Color initial, IList<string> basic, IList<string> recent)
        {
            using (ColorPickerDialog d = new ColorPickerDialog(initial, basic, recent))
                return d.ShowDialog(owner) == DialogResult.OK ? d.SelectedColor : (Color?)null;
        }

        // ---------------- Sättigung (x) / Helligkeit (y) ----------------

        private sealed class SvField : Control
        {
            private readonly ColorPickerDialog _dlg;
            private Bitmap _bmp;
            private double _bmpHue = -1;
            private bool _drag;

            public SvField(ColorPickerDialog dlg)
            {
                _dlg = dlg;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
                Cursor = Cursors.Cross;
            }

            public void HueChanged() { Invalidate(); }

            private void EnsureBitmap()
            {
                if (_bmp != null && _bmp.Width == Width && _bmp.Height == Height && Math.Abs(_bmpHue - _dlg.Hue) < 1e-9) return;
                if (_bmp != null) _bmp.Dispose();
                int w = Math.Max(1, Width), h = Math.Max(1, Height);
                _bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
                int[] px = new int[w * h];
                for (int y = 0; y < h; y++)
                {
                    double v = 1.0 - (double)y / Math.Max(1, h - 1);
                    for (int x = 0; x < w; x++)
                        px[y * w + x] = ColorUtil.FromHsv(_dlg.Hue, (double)x / Math.Max(1, w - 1), v).ToArgb();
                }
                BitmapData bd = _bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
                for (int y = 0; y < h; y++) Marshal.Copy(px, y * w, new IntPtr(bd.Scan0.ToInt64() + (long)y * bd.Stride), w);
                _bmp.UnlockBits(bd);
                _bmpHue = _dlg.Hue;
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                EnsureBitmap();
                Graphics g = e.Graphics;
                g.DrawImageUnscaled(_bmp, 0, 0);
                using (Pen p = new Pen(Theme.Border)) g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float mx = (float)(_dlg.Sat * (Width - 1)), my = (float)((1 - _dlg.Val) * (Height - 1)), r = Theme.Sf(7);
                using (Pen outer = new Pen(Color.Black, Theme.Sf(3))) g.DrawEllipse(outer, mx - r, my - r, r * 2, r * 2);
                using (Pen inner = new Pen(Color.White, Theme.Sf(1.5f))) g.DrawEllipse(inner, mx - r, my - r, r * 2, r * 2);
            }

            private void Apply(Point p)
            {
                _dlg.SetSv((double)p.X / Math.Max(1, Width - 1), 1.0 - (double)p.Y / Math.Max(1, Height - 1));
            }

            protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button != MouseButtons.Left) return; _drag = true; Capture = true; Apply(e.Location); }
            protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (_drag) Apply(e.Location); }
            protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _drag = false; Capture = false; }

            protected override void Dispose(bool disposing)
            {
                if (disposing && _bmp != null) { _bmp.Dispose(); _bmp = null; }
                base.Dispose(disposing);
            }
        }

        // ---------------- Farbton (senkrecht) ----------------

        private sealed class HueBar : Control
        {
            private readonly ColorPickerDialog _dlg;
            private bool _drag;

            public HueBar(ColorPickerDialog dlg)
            {
                _dlg = dlg;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
                Cursor = Cursors.Hand;
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.Clear(Theme.Surface);
                Rectangle bar = new Rectangle(Theme.S(5), 0, Width - Theme.S(10), Height);
                using (LinearGradientBrush b = new LinearGradientBrush(new Rectangle(bar.X, bar.Y - 1, bar.Width, bar.Height + 2), Color.Red, Color.Red, 90f))
                {
                    ColorBlend cb = new ColorBlend(7);
                    for (int i = 0; i < 7; i++)
                    {
                        cb.Positions[i] = i / 6f;
                        cb.Colors[i] = ColorUtil.FromHsv(i / 6.0, 1, 1);
                    }
                    b.InterpolationColors = cb;
                    g.FillRectangle(b, bar);
                }
                using (Pen p = new Pen(Theme.Border)) g.DrawRectangle(p, bar.X, bar.Y, bar.Width - 1, bar.Height - 1);
                // Markierung: zwei Dreiecke links und rechts
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float y = (float)(_dlg.Hue * (Height - 1)), a = Theme.Sf(5);
                using (SolidBrush b = new SolidBrush(Theme.Text))
                {
                    g.FillPolygon(b, new PointF[] { new PointF(0, y - a), new PointF(a, y), new PointF(0, y + a) });
                    g.FillPolygon(b, new PointF[] { new PointF(Width, y - a), new PointF(Width - a, y), new PointF(Width, y + a) });
                }
            }

            private void Apply(Point p) { _dlg.SetHue((double)p.Y / Math.Max(1, Height - 1)); }

            protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button != MouseButtons.Left) return; _drag = true; Capture = true; Apply(e.Location); }
            protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (_drag) Apply(e.Location); }
            protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _drag = false; Capture = false; }
        }
    }
}
