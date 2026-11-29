using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace BaronFan
{
    /// <summary>Kachel für einen Lichteffekt (wie die Effektauswahl in PredatorSense).</summary>
    public sealed class EffectTile : Control
    {
        public readonly EffectInfo Info;
        private bool _selected, _hover;

        public EffectTile(EffectInfo info)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            Info = info;
            Size = new Size(Theme.S(84), Theme.S(74));
            Margin = new Padding(0, 0, Theme.S(8), Theme.S(8));
            Cursor = Cursors.Hand;
            Font = Theme.Small;
        }

        public bool Selected
        {
            get { return _selected; }
            set { if (_selected != value) { _selected = value; Invalidate(); } }
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; Invalidate(); }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Surface);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            RectangleF r = new RectangleF(1, 1, Width - 3, Height - 3);
            Color bg = _selected ? Theme.AccentDim : (_hover ? Theme.SurfaceHover : Theme.Surface2);
            using (GraphicsPath p = Theme.RoundRect(r, Theme.Sf(9)))
            using (SolidBrush b = new SolidBrush(bg))
            using (Pen pen = new Pen(_selected ? Theme.Accent : Theme.Border, _selected ? Theme.Sf(2) : 1f))
            {
                g.FillPath(b, p);
                g.DrawPath(pen, p);
            }
            Color fg = !Enabled ? Theme.Faint : (_selected ? Color.White : Theme.Text);
            RectangleF icon = new RectangleF(Width / 2f - Theme.Sf(14), Theme.Sf(9), Theme.Sf(28), Theme.Sf(28));
            DrawEffectIcon(g, Info.Effect, icon, Enabled ? (_selected ? Theme.Accent : Theme.Muted) : Theme.Faint);
            TextRenderer.DrawText(g, Info.Name, Font, new Rectangle(0, Height - Theme.S(28), Width, Theme.S(22)), fg,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }

        private static void DrawEffectIcon(Graphics g, LightEffect e, RectangleF r, Color c)
        {
            float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2, s = r.Width;
            using (Pen p = new Pen(c, Math.Max(1.6f, s / 12f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            using (SolidBrush b = new SolidBrush(c))
            {
                switch (e)
                {
                    case LightEffect.Static:
                        g.FillEllipse(b, cx - s * 0.28f, cy - s * 0.28f, s * 0.56f, s * 0.56f);
                        break;
                    case LightEffect.Breathing:
                        using (SolidBrush halo = new SolidBrush(Color.FromArgb(70, c))) g.FillEllipse(halo, cx - s * 0.46f, cy - s * 0.46f, s * 0.92f, s * 0.92f);
                        g.FillEllipse(b, cx - s * 0.22f, cy - s * 0.22f, s * 0.44f, s * 0.44f);
                        break;
                    case LightEffect.Heartbeat:
                        g.DrawLines(p, new PointF[] { new PointF(r.X, cy), new PointF(r.X + s * 0.3f, cy), new PointF(r.X + s * 0.42f, r.Y + s * 0.1f),
                            new PointF(r.X + s * 0.56f, r.Bottom - s * 0.1f), new PointF(r.X + s * 0.68f, cy), new PointF(r.Right, cy) });
                        break;
                    case LightEffect.Twinkling:
                        Star(g, b, cx - s * 0.18f, cy - s * 0.12f, s * 0.24f);
                        Star(g, b, cx + s * 0.22f, cy + s * 0.18f, s * 0.15f);
                        Star(g, b, cx + s * 0.2f, cy - s * 0.3f, s * 0.1f);
                        break;
                    case LightEffect.Rainbow:
                        Color[] rb = new Color[] { Color.FromArgb(240, 82, 82), Color.FromArgb(251, 191, 36), Color.FromArgb(52, 211, 153), Color.FromArgb(96, 165, 250), Color.FromArgb(167, 139, 250) };
                        for (int i = 0; i < rb.Length; i++)
                        {
                            float rr = s * (0.48f - i * 0.07f);
                            using (Pen rp = new Pen(c == Theme.Faint ? Theme.Faint : rb[i], s / 14f)) g.DrawArc(rp, cx - rr, cy - rr * 0.6f, rr * 2, rr * 2, 180, 180);
                        }
                        break;
                    case LightEffect.Wave:
                        using (GraphicsPath wp = new GraphicsPath())
                        {
                            wp.AddBezier(r.X, cy, r.X + s * 0.25f, cy - s * 0.4f, r.X + s * 0.25f, cy + s * 0.4f, cx, cy);
                            wp.AddBezier(cx, cy, cx + s * 0.25f, cy - s * 0.4f, cx + s * 0.25f, cy + s * 0.4f, r.Right, cy);
                            g.DrawPath(p, wp);
                        }
                        break;
                    case LightEffect.Risen:
                        g.DrawLine(p, cx, r.Bottom - s * 0.1f, cx, r.Y + s * 0.12f);
                        g.DrawLines(p, new PointF[] { new PointF(cx - s * 0.22f, r.Y + s * 0.34f), new PointF(cx, r.Y + s * 0.12f), new PointF(cx + s * 0.22f, r.Y + s * 0.34f) });
                        break;
                    case LightEffect.Stack:
                        for (int i = 0; i < 3; i++) g.FillRectangle(b, r.X + s * 0.15f, r.Bottom - s * (0.22f + i * 0.26f), s * 0.7f, s * 0.16f);
                        break;
                    case LightEffect.Extend:
                        g.DrawLine(p, r.X + s * 0.1f, cy, r.Right - s * 0.1f, cy);
                        g.DrawLines(p, new PointF[] { new PointF(r.X + s * 0.28f, cy - s * 0.18f), new PointF(r.X + s * 0.1f, cy), new PointF(r.X + s * 0.28f, cy + s * 0.18f) });
                        g.DrawLines(p, new PointF[] { new PointF(r.Right - s * 0.28f, cy - s * 0.18f), new PointF(r.Right - s * 0.1f, cy), new PointF(r.Right - s * 0.28f, cy + s * 0.18f) });
                        break;
                    case LightEffect.Meteorite:
                        g.FillEllipse(b, r.Right - s * 0.38f, r.Y + s * 0.08f, s * 0.3f, s * 0.3f);
                        g.DrawLine(p, r.Right - s * 0.32f, r.Y + s * 0.34f, r.X + s * 0.1f, r.Bottom - s * 0.1f);
                        break;
                    case LightEffect.Magic:
                        Star(g, b, cx, cy, s * 0.42f);
                        break;
                    default: // Aus
                        g.DrawArc(p, cx - s * 0.32f, cy - s * 0.28f, s * 0.64f, s * 0.64f, -60, 300);
                        g.DrawLine(p, cx, cy - s * 0.38f, cx, cy);
                        break;
                }
            }
        }

        private static void Star(Graphics g, Brush b, float cx, float cy, float r)
        {
            PointF[] pts = new PointF[8];
            for (int i = 0; i < 8; i++)
            {
                double a = i * Math.PI / 4 - Math.PI / 2;
                float rr = (i % 2 == 0) ? r : r * 0.3f;
                pts[i] = new PointF(cx + (float)Math.Cos(a) * rr, cy + (float)Math.Sin(a) * rr);
            }
            g.FillPolygon(b, pts);
        }
    }

    /// <summary>
    /// Schnellwahl der gespeicherten Lichtprofile unter der Gehäusevorschau: je Profil eine Karte mit den Farben der Zonen
    /// und dem Effekt. Ein Klick lädt das Profil (wie die Auswahlliste oben). Nur Anzeige aus den Profildateien –
    /// keine Abfrage der Hardware.
    /// </summary>
    public sealed class ProfileStrip : Control
    {
        private List<LightingConfig> _profiles = new List<LightingConfig>();
        private string _active = "";
        private int _hover = -1;
        public int Columns = 2;
        public event Action<string> ProfileClicked;

        public ProfileStrip()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            Font = Theme.Body;
        }

        public static int CardHeight { get { return Theme.S(48); } }
        public static int Gap { get { return Theme.S(8); } }

        public int Count { get { return _profiles.Count; } }

        /// <summary>Höhe für n Zeilen.</summary>
        public static int HeightForRows(int rows) { return rows <= 0 ? 0 : rows * CardHeight + (rows - 1) * Gap; }

        public void SetProfiles(List<LightingConfig> list, string active)
        {
            _profiles = list ?? new List<LightingConfig>();
            _active = active ?? "";
            Invalidate();
        }

        private Rectangle CardRect(int i)
        {
            int cols = Math.Max(1, Columns);
            int w = (Width - Gap * (cols - 1)) / cols;
            return new Rectangle((i % cols) * (w + Gap), (i / cols) * (CardHeight + Gap), w, CardHeight);
        }

        private int HitTest(Point p)
        {
            for (int i = 0; i < _profiles.Count; i++)
            {
                Rectangle r = CardRect(i);
                if (r.Bottom > Height) break; // nur ganz sichtbare Karten
                if (r.Contains(p)) return i;
            }
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int h = HitTest(e.Location);
            if (h != _hover) { _hover = h; Cursor = h >= 0 && Enabled ? Cursors.Hand : Cursors.Default; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hover >= 0) { _hover = -1; Invalidate(); }
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            int i = e.Button == MouseButtons.Left && Enabled ? HitTest(e.Location) : -1;
            Action<string> h = ProfileClicked;
            if (i >= 0 && h != null) h(_profiles[i].Name);
        }

        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }

        private static readonly Color[] RandomColors = new Color[]
        {
            Color.FromArgb(240, 82, 82), Color.FromArgb(251, 191, 36), Color.FromArgb(52, 211, 153), Color.FromArgb(96, 165, 250), Color.FromArgb(167, 139, 250)
        };

        /// <summary>Kurzbeschreibung: Effekt (gesamt) bzw. „je Zone“, „Licht aus“.</summary>
        private static string Describe(LightingConfig c)
        {
            if (c.LightsOff) return L.T("led.off");
            if (c.GlobalMode) return EffectInfo.Get(c.Global.Effect).Name + (c.Global.RandomColor && EffectInfo.Get(c.Global.Effect).AllowsRandom ? " · " + L.T("led.random") : "");
            return L.T("led.quick.perZone");
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Surface);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            TextFormatFlags f = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;
            for (int i = 0; i < _profiles.Count; i++)
            {
                Rectangle r = CardRect(i);
                if (r.Bottom > Height) break;
                LightingConfig c = _profiles[i];
                bool active = string.Equals(c.Name, _active, StringComparison.CurrentCultureIgnoreCase);
                bool hover = i == _hover && Enabled;
                RectangleF rf = new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1.5f, r.Height - 1.5f);
                using (GraphicsPath p = Theme.RoundRect(rf, Theme.Sf(9)))
                using (SolidBrush b = new SolidBrush(active ? Theme.AccentDim : hover ? Theme.SurfaceHover : Theme.Surface2))
                using (Pen pen = new Pen(active ? Theme.Accent : Theme.Border, active ? Theme.Sf(1.6f) : 1f))
                {
                    g.FillPath(b, p);
                    g.DrawPath(pen, p);
                }

                // Farbstreifen: je Zone ein Feld in ihrer Farbe (zufällige/farblose Effekte als Verlauf, aus = dunkel)
                int n = LightZones.Count;
                int sw = Theme.S(10), sh = Theme.S(26), sg = Theme.S(3);
                int sx = r.X + Theme.S(12), sy = r.Y + (r.Height - sh) / 2;
                for (int z = 0; z < n; z++)
                {
                    RectangleF cell = new RectangleF(sx + z * (sw + sg), sy, sw, sh);
                    ZoneEffect fx = c.LightsOff ? null : c.EffectiveFor(z);
                    EffectInfo info = EffectInfo.Get(fx == null ? LightEffect.Off : fx.Effect);
                    bool off = fx == null || info.Effect == LightEffect.Off;
                    bool random = !off && (!info.HasColor || (c.GlobalMode && fx.RandomColor && info.AllowsRandom));
                    if (off)
                        using (SolidBrush b = new SolidBrush(Theme.Bg)) g.FillRectangle(b, cell);
                    else if (random)
                        using (LinearGradientBrush b = new LinearGradientBrush(new RectangleF(cell.X, cell.Y - 1, cell.Width, cell.Height + 2), RandomColors[0], RandomColors[4], 90f))
                        {
                            ColorBlend cb = new ColorBlend();
                            cb.Colors = RandomColors;
                            cb.Positions = new float[] { 0f, 0.25f, 0.5f, 0.75f, 1f };
                            b.InterpolationColors = cb;
                            g.FillRectangle(b, cell);
                        }
                    else
                    {
                        Color col = fx.GetColor();
                        if (!Enabled) col = Color.FromArgb(90, col);
                        using (SolidBrush b = new SolidBrush(col)) g.FillRectangle(b, cell);
                    }
                    using (Pen pen = new Pen(Color.FromArgb(60, 0, 0, 0))) g.DrawRectangle(pen, cell.X, cell.Y, cell.Width, cell.Height);
                }

                int tx = sx + n * (sw + sg) + Theme.S(8);
                int tw = Math.Max(0, r.Right - tx - Theme.S(10));
                Size nameSz = TextRenderer.MeasureText(g, "Ag", Theme.Body, Size.Empty, TextFormatFlags.NoPadding);
                Size subSz = TextRenderer.MeasureText(g, "Ag", Theme.Tiny, Size.Empty, TextFormatFlags.NoPadding);
                int ty = r.Y + (r.Height - nameSz.Height - subSz.Height - Theme.S(2)) / 2;
                TextRenderer.DrawText(g, L.ProfileName(c.Name), Theme.Body, new Rectangle(tx, ty, tw, nameSz.Height),
                    !Enabled ? Theme.Faint : active ? Color.White : Theme.Text, f);
                TextRenderer.DrawText(g, Describe(c), Theme.Tiny, new Rectangle(tx, ty + nameSz.Height + Theme.S(2), tw, subSz.Height),
                    active ? Theme.Accent : Theme.Faint, f);
            }
        }
    }

    /// <summary>
    /// Beleuchtung im Stil von PredatorSense v4: links das Gehäuse mit den Zonen, rechts Effekt-Kacheln, Farben und
    /// nur die Regler, die der gewählte Effekt tatsächlich hat. Seltenes steckt im „⋯“-Menü.
    /// </summary>
    public sealed class LightingPage : PageBase
    {
        private static readonly string[] BasicColors = new string[]
        {
            "#00AEC7", "#3CF03C", "#FF0000", "#FFA000", "#A000FF", "#0050FF", "#FF2080", "#FFFFFF"
        };

        private readonly ToolTip _tips = Theme.CreateToolTip();
        private LightingConfig _cfg;
        private readonly List<int> _zones = new List<int>();
        private bool _sync;
        private readonly System.Windows.Forms.Timer _applyTimer = new System.Windows.Forms.Timer();
        private bool _adoptNextReadback;
        private bool _adoptSaves;

        private readonly CasePreview _preview;
        private readonly Label _previewHint, _readbackLabel;
        private readonly Segmented _power, _modeSwitch, _direction;
        private readonly FlowLayoutPanel _flow, _zoneBar, _tiles, _swatches;
        private readonly Panel _zoneRow, _directionRow, _speedRow, _durationRow, _brightnessRow;
        private readonly List<CheckBox> _zoneButtons = new List<CheckBox>();
        private readonly List<EffectTile> _tileControls = new List<EffectTile>();
        private readonly List<ColorSwatch> _swatchControls = new List<ColorSwatch>();
        private readonly ColorSwatch _customSwatch;
        private readonly Label _colorCaption;
        private readonly CheckBox _random;
        private readonly DarkSlider _brightness, _speed, _duration;
        private readonly Label _brightnessValue, _speedValue, _durationValue;
        private readonly DarkCombo _profiles;
        private readonly Button _pSave, _more;
        private readonly ContextMenuStrip _moreMenu;
        private readonly Label _status;
        private readonly ProfileStrip _quick;
        private readonly Label _quickCaption;

        public LightingPage(AppCore core, MainForm shell) : base(core, shell)
        {
            Title = L.T("led.title");
            Subtitle = L.F("led.subtitle", string.Join(", ", LightZones.Names));

            _cfg = Core.Settings.Lighting != null ? Core.Settings.Lighting.Clone() : LightingConfig.Defaults()[0];
            _adoptNextReadback = Core.Settings.Lighting == null;
            _zones.Add(0);

            _applyTimer.Interval = 220;
            _applyTimer.Tick += delegate { _applyTimer.Stop(); PushToHardware(); };

            // ---------- Kopfleiste: Profil, Speichern, ⋯ | Licht An/Aus ----------
            Panel bar = new Panel();
            bar.Dock = DockStyle.Top;
            bar.Height = Theme.S(46);
            bar.BackColor = Theme.Bg;
            Label lp = Theme.Label(L.T("common.profile"), Theme.Body, Theme.Muted);
            lp.Location = new Point(0, Theme.S(11));
            _profiles = new DarkCombo();
            _profiles.Bounds = new Rectangle(Math.Max(Theme.S(52), lp.Right + Theme.S(8)), Theme.S(6), Theme.S(240), Theme.S(28));
            _profiles.SelectedIndexChanged += delegate
            {
                if (_sync || _profiles.SelectedItem == null) return;
                LoadProfileByName(((ProfileItem)_profiles.SelectedItem).Name);
            };
            _pSave = Theme.Button(L.T("common.save"), true);
            _pSave.Location = new Point(_profiles.Right + Theme.S(8), Theme.S(4));
            _pSave.Click += delegate { SaveProfile(false); };
            _more = Theme.Button("⋯", false);
            _more.Width = Theme.S(40);
            _more.Location = new Point(_pSave.Right + Theme.S(8), Theme.S(4));
            _tips.SetToolTip(_more, L.T("led.more.tip"));
            _moreMenu = new ContextMenuStrip();
            _moreMenu.Renderer = new DarkMenuRenderer();
            _moreMenu.Opening += delegate { BuildMoreMenu(); };
            _more.Click += delegate { _moreMenu.Show(_more, new Point(0, _more.Height)); };

            _power = new Segmented();
            _power.Items = new string[] { L.T("led.on"), L.T("led.off") };
            _power.Size = new Size(Theme.S(200), Theme.S(32));
            _power.SelectedIndexChanged += delegate
            {
                if (_sync) return;
                _cfg.LightsOff = _power.SelectedIndex == 1;
                OnConfigEdited(true);
                Shell.RefreshTrayMenu();
            };
            bar.Resize += delegate { _power.Location = new Point(bar.Width - _power.Width, Theme.S(4)); };
            bar.Controls.AddRange(new Control[] { lp, _profiles, _pSave, _more, _power });

            // ---------- links: Gehäusevorschau ----------
            Card left = new Card();
            left.Dock = DockStyle.Left;
            left.Width = Theme.S(520);
            left.Caption = L.T("led.case");
            _preview = new CasePreview();
            _preview.ZoneClicked += OnZoneClicked;
            _previewHint = Theme.Label("", Theme.Small, Theme.Muted);
            _previewHint.MaximumSize = new Size(Theme.S(350), 0);
            // Firmware-Rückmeldung steht rechts unter der Zonenübersicht (Platz nach Sprache und Zonenzahl)
            _readbackLabel = Theme.Label("", Theme.Tiny, Theme.Faint);
            _readbackLabel.MaximumSize = new Size(Theme.S(350), 0);
            _readbackLabel.Margin = new Padding(Theme.S(8), Theme.S(4), 0, Theme.S(6));
            // Unter dem Gehäuse: Schnellwahl der Lichtprofile (Farben je Zone + Effekt, ein Klick lädt das Profil).
            // Ersetzt die frühere Zonenliste, die nur wiederholte, was das Bild schon zeigt.
            _quickCaption = Theme.Label(L.T("led.quick"), Theme.Caption, Theme.Accent);
            _quick = new ProfileStrip();
            _quick.ProfileClicked += delegate(string name) { LoadProfileByName(name); };
            _tips.SetToolTip(_quick, L.T("led.quick.tip"));
            left.Controls.Add(_preview);
            left.Controls.Add(_quickCaption);
            left.Controls.Add(_quick);
            left.Controls.Add(_previewHint);
            _leftCard = left;
            left.Resize += delegate { LayoutLeft(); };

            Panel gap = new Panel();
            gap.Dock = DockStyle.Left;
            gap.Width = Theme.S(14);
            gap.BackColor = Theme.Bg;

            // ---------- rechts: Steuerung (senkrechter Fluss, ausgeblendete Zeilen rücken nach) ----------
            Card right = new Card();
            right.Dock = DockStyle.Fill;
            right.Caption = L.T("led.card.control");
            _flow = new FlowLayoutPanel();
            _flow.FlowDirection = FlowDirection.TopDown;
            _flow.WrapContents = false;
            // nur senkrecht scrollen
            _flow.AutoScroll = false;
            _flow.HorizontalScroll.Maximum = 0;
            _flow.HorizontalScroll.Enabled = false;
            _flow.HorizontalScroll.Visible = false;
            _flow.AutoScroll = true;
            Theme.DarkScrollbars(_flow);
            _flow.Resize += delegate { FitToWidth(); };
            _flow.BackColor = Theme.Surface;
            right.Controls.Add(_flow);
            right.Resize += delegate { _flow.Bounds = new Rectangle(Theme.S(10), Theme.S(36), right.Width - Theme.S(20), right.Height - Theme.S(46)); };

            _modeSwitch = new Segmented();
            _modeSwitch.Items = new string[] { L.T("led.mode.global"), L.T("led.mode.zones") };
            _modeSwitch.Size = new Size(Theme.S(340), Theme.S(34));
            _modeSwitch.Margin = new Padding(Theme.S(6), Theme.S(6), 0, Theme.S(8));
            _modeSwitch.SelectedIndexChanged += delegate
            {
                if (_sync) return;
                _cfg.GlobalMode = _modeSwitch.SelectedIndex == 0;
                _cfg.LightsOff = false;
                if (!_cfg.GlobalMode && _zones.Count == 0) _zones.Add(0);
                OnConfigEdited(true);
            };
            _flow.Controls.Add(_modeSwitch);

            _zoneRow = new Panel();
            _zoneRow.BackColor = Theme.Surface;
            _zoneRow.Margin = new Padding(Theme.S(6), 0, 0, Theme.S(4));
            _zoneBar = new FlowLayoutPanel();
            _zoneBar.BackColor = Theme.Surface;
            _zoneBar.WrapContents = true;
            _zoneBar.Dock = DockStyle.Fill;
            for (int z = 0; z < LightZones.Count; z++)
            {
                int zi = z;
                CheckBox b = new CheckBox();
                b.Appearance = Appearance.Button;
                b.Text = LightZones.Name(z);
                b.FlatStyle = FlatStyle.Flat;
                b.FlatAppearance.BorderColor = Theme.Border;
                b.FlatAppearance.CheckedBackColor = Theme.AccentDim;
                b.FlatAppearance.MouseOverBackColor = Theme.SurfaceHover;
                b.BackColor = Theme.Surface2;
                b.ForeColor = Theme.Text;
                b.Font = Theme.Small;
                b.TextAlign = ContentAlignment.MiddleCenter;
                b.AutoSize = true;
                b.MinimumSize = new Size(Theme.S(90), Theme.S(30));
                b.Margin = new Padding(0, 0, Theme.S(6), Theme.S(6));
                b.Cursor = Cursors.Hand;
                b.AutoCheck = false;
                b.Click += delegate { OnZoneClicked(zi, (ModifierKeys & Keys.Control) == Keys.Control); };
                _tips.SetToolTip(b, L.T("led.zone.tip"));
                _zoneButtons.Add(b);
                _zoneBar.Controls.Add(b);
            }
            _zoneRow.Size = new Size(Theme.S(500), Theme.S(36) * (LightZones.Count > 4 ? 2 : 1));
            _zoneRow.Controls.Add(_zoneBar);
            _flow.Controls.Add(_zoneRow);

            _flow.Controls.Add(Caption(L.T("led.effect")));
            _tiles = new FlowLayoutPanel();
            _tiles.BackColor = Theme.Surface;
            _tiles.WrapContents = true;
            _tiles.Margin = new Padding(Theme.S(6), 0, 0, Theme.S(6));
            _flow.Controls.Add(_tiles);

            _colorCaption = Caption(L.T("led.color"));
            _flow.Controls.Add(_colorCaption);
            _swatches = new FlowLayoutPanel();
            _swatches.BackColor = Theme.Surface;
            // Umbrechen statt Abschneiden: bei schmaler rechter Spalte rutschen Felder (inkl. „+“) in die nächste Zeile.
            // Breite/Höhe setzt FitToWidth() passend zur verfügbaren Breite.
            _swatches.WrapContents = true;
            _swatches.Size = new Size(Theme.S(420), SwatchStepY);
            _swatches.Margin = new Padding(Theme.S(6), 0, 0, 0);
            foreach (string hex in BasicColors)
            {
                Color c;
                ColorUtil.TryParseHex(hex, out c);
                ColorSwatch sw = new ColorSwatch(c);
                sw.Size = new Size(Theme.S(34), Theme.S(34));
                string h = hex;
                sw.Click += delegate { SetColor(h); };
                _swatchControls.Add(sw);
                _swatches.Controls.Add(sw);
            }
            _customSwatch = new ColorSwatch(Theme.Surface2);
            _customSwatch.Size = new Size(Theme.S(34), Theme.S(34));
            _customSwatch.Paint += delegate(object s, PaintEventArgs e)
            {
                TextRenderer.DrawText(e.Graphics, "+", Theme.H2, _customSwatch.ClientRectangle, Theme.Text,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            };
            _customSwatch.Click += delegate { PickColor(); };
            _tips.SetToolTip(_customSwatch, L.T("led.custom.pick"));
            _swatches.Controls.Add(_customSwatch);
            _flow.Controls.Add(_swatches);

            _random = Theme.Check(L.T("led.random"), false);
            _random.Margin = new Padding(Theme.S(8), Theme.S(2), 0, Theme.S(6));
            _random.CheckedChanged += delegate
            {
                if (_sync) return;
                _cfg.Global.RandomColor = _random.Checked;
                OnConfigEdited(true);
            };
            _flow.Controls.Add(_random);

            _brightnessRow = SliderRow(L.T("led.brightness"), 1, 100, out _brightness, out _brightnessValue);
            _brightness.ValueChanged += delegate
            {
                _brightnessValue.Text = _brightness.Value + " %";
                if (_sync) return;
                int v = _brightness.Value;
                ForEachTarget(delegate(ZoneEffect fx) { fx.Brightness = v; });
                OnConfigEdited(false);
            };
            _speedRow = SliderRow(L.T("led.speed"), 1, 9, out _speed, out _speedValue);
            _speed.ValueChanged += delegate
            {
                _speedValue.Text = _speed.Value.ToString(CultureInfo.CurrentCulture);
                if (_sync) return;
                int v = _speed.Value;
                ForEachTarget(delegate(ZoneEffect fx) { fx.Speed = v; });
                OnConfigEdited(false);
            };
            _durationRow = SliderRow(L.T("led.duration"), 1, 9, out _duration, out _durationValue);
            _duration.ValueChanged += delegate
            {
                _durationValue.Text = _duration.Value.ToString(CultureInfo.CurrentCulture);
                if (_sync) return;
                int v = _duration.Value;
                ForEachTarget(delegate(ZoneEffect fx) { fx.Duration = v; });
                OnConfigEdited(false);
            };

            _directionRow = new Panel();
            _directionRow.BackColor = Theme.Surface;
            _directionRow.Size = new Size(Theme.S(460), Theme.S(40));
            _directionRow.Margin = new Padding(Theme.S(6), 0, 0, 0);
            Label ld = Theme.Label(L.T("led.direction"), Theme.Body, Theme.Muted);
            ld.Location = new Point(0, Theme.S(9));
            _direction = new Segmented();
            _direction.Items = new string[] { L.T("led.dir.left"), L.T("led.dir.right") };
            _direction.Bounds = new Rectangle(Theme.S(120), Theme.S(4), Theme.S(200), Theme.S(30));
            _direction.SelectedIndexChanged += delegate
            {
                if (_sync) return;
                int d = _direction.SelectedIndex;
                ForEachTarget(delegate(ZoneEffect fx) { fx.Direction = d; });
                OnConfigEdited(false);
            };
            _directionRow.Controls.Add(ld);
            _directionRow.Controls.Add(_direction);
            _flow.Controls.Add(_directionRow);

            _status = Theme.Label("", Theme.Small, Theme.Muted);
            _status.MaximumSize = new Size(Theme.S(460), 0);
            _status.Margin = new Padding(Theme.S(8), Theme.S(10), 0, 0);
            _flow.Controls.Add(_status);
            _flow.Controls.Add(_readbackLabel);

            Controls.Add(right);
            Controls.Add(gap);
            Controls.Add(left);
            Controls.Add(bar);

            if (!Core.Lighting.Available)
            {
                SetStatus(L.F("led.status.unavailable", Core.Wmi.Status), Theme.Warn);
                right.Enabled = false;
                _power.Enabled = false;
            }

            RefreshProfileList();
            SyncControls();
        }

        private Card _leftCard;

        /// <summary>
        /// Linke Karte: Gehäusebild so hoch, wie es bei dieser Breite braucht; darunter die Profil-Schnellwahl mit so vielen
        /// Zeilen, wie Platz ist (mindestens 160 px fürs Bild). Bild + Schnellwahl zusammen mittig im freien Raum.
        /// </summary>
        private void LayoutLeft()
        {
            Card left = _leftCard;
            if (left == null) return;
            int top = Theme.S(36), bottom = left.Height - Theme.S(52);
            int listW = Math.Max(Theme.S(160), left.Width - Theme.S(36));
            _quick.Columns = listW >= Theme.S(400) ? 2 : 1;
            int capH = _quickCaption.PreferredHeight + Theme.S(8), gapH = Theme.S(18);
            int previewW = left.Width - Theme.S(20);
            int minPreview = Theme.S(160);
            int rows = (_quick.Count + _quick.Columns - 1) / _quick.Columns;
            while (rows > 0 && bottom - top - minPreview - gapH - capH - ProfileStrip.HeightForRows(rows) < 0) rows--;
            int listH = rows > 0 ? gapH + capH + ProfileStrip.HeightForRows(rows) : 0;
            int previewH = Math.Max(minPreview, Math.Min(CasePreview.PreferredHeightFor(previewW), bottom - top - listH));
            int y = top + Math.Max(0, (bottom - top - previewH - listH) / 2);
            _preview.Bounds = new Rectangle(Theme.S(10), y, previewW, previewH);
            _quickCaption.Visible = _quick.Visible = rows > 0;
            y = _preview.Bottom + gapH;
            _quickCaption.Location = new Point(Theme.S(18), y);
            _quick.Bounds = new Rectangle(Theme.S(18), y + capH, listW, ProfileStrip.HeightForRows(rows));
            _previewHint.MaximumSize = new Size(left.Width - Theme.S(32), 0);
            _previewHint.Location = new Point(Theme.S(18), left.Height - Theme.S(44));
        }

        private Label Caption(string text)
        {
            Label l = Theme.Label(text, Theme.Caption, Theme.Accent);
            l.Margin = new Padding(Theme.S(8), Theme.S(10), 0, Theme.S(6));
            return l;
        }

        private Panel SliderRow(string label, int min, int max, out DarkSlider slider, out Label valueLabel)
        {
            Panel row = new Panel();
            row.BackColor = Theme.Surface;
            row.Size = new Size(Theme.S(460), Theme.S(40));
            row.Margin = new Padding(Theme.S(6), 0, 0, 0);
            Label l = Theme.Label(label, Theme.Body, Theme.Muted);
            l.Location = new Point(0, Theme.S(9));
            slider = new DarkSlider();
            slider.Minimum = min;
            slider.Maximum = max;
            slider.Bounds = new Rectangle(Theme.S(120), Theme.S(6), Theme.S(270), Theme.S(28));
            valueLabel = Theme.Label("", Theme.H3, Theme.Text);
            valueLabel.Location = new Point(Theme.S(400), Theme.S(9));
            row.Controls.Add(l);
            row.Controls.Add(slider);
            row.Controls.Add(valueLabel);
            _flow.Controls.Add(row);
            return row;
        }

        private void BuildMoreMenu()
        {
            _moreMenu.Items.Clear();
            ToolStripMenuItem newProfile = new ToolStripMenuItem(L.T("led.menu.saveAs"));
            newProfile.Click += delegate { SaveProfile(true); };
            ToolStripMenuItem delete = new ToolStripMenuItem(L.T("led.menu.delete"));
            delete.Enabled = !string.IsNullOrEmpty(Core.Settings.ActiveLightingProfile);
            delete.Click += delegate { DeleteProfile(); };
            ToolStripMenuItem reset = new ToolStripMenuItem(L.T("led.menu.reset"));
            reset.Click += delegate { ResetDefaults(); };
            ToolStripMenuItem read = new ToolStripMenuItem(L.T("led.menu.read"));
            read.Click += delegate
            {
                _adoptNextReadback = true;
                _adoptSaves = true;
                Core.Lighting.RequestReadback();
                SetStatus(L.T("led.status.reading"), Theme.Muted);
            };
            ToolStripMenuItem onStart = new ToolStripMenuItem(L.T("led.menu.onStart"));
            onStart.Checked = Core.Settings.ApplyLightingOnStart;
            onStart.Click += delegate
            {
                Core.Settings.ApplyLightingOnStart = !Core.Settings.ApplyLightingOnStart;
                Shell.ScheduleSave();
            };
            _moreMenu.Items.Add(newProfile);
            _moreMenu.Items.Add(delete);
            _moreMenu.Items.Add(new ToolStripSeparator());
            _moreMenu.Items.Add(reset);
            _moreMenu.Items.Add(read);
            _moreMenu.Items.Add(new ToolStripSeparator());
            _moreMenu.Items.Add(onStart);
        }

        // ---------------- Bearbeitung ----------------

        private delegate void EffectEdit(ZoneEffect fx);

        private void ForEachTarget(EffectEdit edit)
        {
            if (_cfg.GlobalMode) edit(_cfg.Global);
            else foreach (int z in _zones) edit(_cfg.Zones[z]);
        }

        private ZoneEffect Primary
        {
            get
            {
                if (_cfg.GlobalMode) return _cfg.Global;
                int z = _zones.Count > 0 ? _zones[0] : 0;
                return _cfg.Zones[z];
            }
        }

        private void OnZoneClicked(int zone, bool ctrl)
        {
            if (_cfg.GlobalMode)
            {
                _cfg.GlobalMode = false;
                _cfg.LightsOff = false;
                _zones.Clear();
                _zones.Add(zone);
                OnConfigEdited(true);
                return;
            }
            if (ctrl)
            {
                if (_zones.Contains(zone)) { if (_zones.Count > 1) _zones.Remove(zone); }
                else _zones.Add(zone);
            }
            else
            {
                _zones.Clear();
                _zones.Add(zone);
            }
            SyncControls();
        }

        private void OnTileClicked(EffectInfo info)
        {
            ForEachTarget(delegate(ZoneEffect fx)
            {
                // Von „Statisch“/„Aus“ (ohne Tempo) auf einen bewegten Effekt: langsam beginnen (Tempo/Dauer 1),
                // statt ein altes, verstecktes Tempo zu übernehmen. Zwischen bewegten Effekten bleibt das Tempo.
                if (!EffectInfo.Get(fx.Effect).HasSpeed && info.HasSpeed)
                {
                    fx.Speed = ZoneEffect.SlowSpeed;
                    fx.Duration = ZoneEffect.SlowDuration;
                }
                fx.Effect = info.Effect;
            });
            _cfg.LightsOff = false;
            OnConfigEdited(true);
        }

        private void SetColor(string hex)
        {
            Color c;
            if (!ColorUtil.TryParseHex(hex, out c)) return;
            string norm = ColorUtil.ToHex(c);
            ForEachTarget(delegate(ZoneEffect fx) { fx.Color = norm; });
            AddRecent(norm);
            _cfg.LightsOff = false;
            OnConfigEdited(true);
        }

        private void PickColor()
        {
            // eigener, dunkler Farbdialog statt des weißen Windows-Dialogs
            Color? picked = ColorPickerDialog.Pick(this, Primary.GetColor(), BasicColors, Core.Settings.RecentColors);
            if (picked.HasValue) SetColor(ColorUtil.ToHex(picked.Value));
        }

        private void AddRecent(string hex)
        {
            List<string> list = Core.Settings.RecentColors;
            list.RemoveAll(delegate(string s) { return string.Equals(s, hex, StringComparison.OrdinalIgnoreCase); });
            list.Insert(0, hex);
            while (list.Count > 16) list.RemoveAt(list.Count - 1);
        }

        public void ToggleLightsOff()
        {
            _cfg.LightsOff = !_cfg.LightsOff;
            OnConfigEdited(true);
            Shell.RefreshTrayMenu();
        }

        private void ResetDefaults()
        {
            _cfg.GlobalMode = true;
            _cfg.LightsOff = false;
            _cfg.Global = ZoneEffect.Make(LightEffect.Static, "#00AEC7", 100, 3, 3, false);
            for (int z = 0; z < LightZones.Count; z++) _cfg.Zones[z] = _cfg.Global.Clone();
            OnConfigEdited(true);
            SetStatus(L.T("led.status.reset"), Theme.Ok);
        }

        /// <summary>Nach jeder Änderung: Bedienelemente angleichen, Vorschau aktualisieren, Hardware (entprellt) setzen.</summary>
        private void OnConfigEdited(bool resync)
        {
            _cfg.Normalize();
            if (resync) SyncControls();
            else { _preview.Config = _cfg; _preview.Invalidate(); }
            Core.Settings.Lighting = _cfg.Clone();
            Shell.ScheduleSave();
            UpdateProfileDirty();
            _applyTimer.Stop();
            _applyTimer.Start();
        }

        private void PushToHardware()
        {
            if (!Core.Lighting.Available) return;
            Core.Lighting.Apply(_cfg);
            SetStatus(L.T("led.status.sending"), Theme.Muted);
        }

        private void RebuildTiles(EffectInfo[] list)
        {
            bool same = _tileControls.Count == list.Length;
            for (int i = 0; same && i < list.Length; i++) if (_tileControls[i].Info != list[i]) same = false;
            if (same) return;
            _tiles.SuspendLayout();
            _tiles.Controls.Clear();
            foreach (EffectTile t in _tileControls) t.Dispose();
            _tileControls.Clear();
            foreach (EffectInfo info in list)
            {
                EffectTile t = new EffectTile(info);
                EffectInfo captured = info;
                t.Click += delegate { OnTileClicked(captured); };
                _tileControls.Add(t);
                _tiles.Controls.Add(t);
            }
            _tiles.ResumeLayout();
            FitToWidth();
        }

        /// <summary>Passt Kacheln und Zeilen an die Breite der rechten Spalte an (keine waagerechte Bildlaufleiste).</summary>
        private void FitToWidth()
        {
            int avail = _flow.ClientSize.Width - Theme.S(26);
            if (avail < Theme.S(200)) return;
            int perRow = Math.Max(3, avail / Theme.S(92));
            int n = Math.Max(1, _tileControls.Count);
            perRow = Math.Min(perRow, n);
            int rows = (n + perRow - 1) / perRow;
            _tiles.Size = new Size(perRow * Theme.S(92), rows * Theme.S(82));
            int rowW = Math.Min(Theme.S(460), avail);
            foreach (Panel row in new Panel[] { _brightnessRow, _speedRow, _durationRow })
            {
                if (row == null) continue;
                row.Width = rowW;
                foreach (Control c in row.Controls)
                {
                    if (c is DarkSlider) c.Width = rowW - Theme.S(120) - Theme.S(64);
                    else if (c is Label && c.Left > Theme.S(100)) c.Left = rowW - Theme.S(56);
                }
            }
            if (_directionRow != null) _directionRow.Width = rowW;
            // Farbfelder: so viele je Zeile wie passen, Rest bricht um – nie abgeschnitten, nie waagerecht scrollen
            int swatchCount = _swatches.Controls.Count;
            int perLine = Math.Max(1, Math.Min(swatchCount, avail / SwatchStepX));
            int lines = (swatchCount + perLine - 1) / perLine;
            _swatches.Size = new Size(perLine * SwatchStepX, Math.Max(1, lines) * SwatchStepY);
            _status.MaximumSize = new Size(avail - Theme.S(10), 0);
            _readbackLabel.MaximumSize = new Size(avail - Theme.S(10), 0);
            _zoneRow.Width = avail;
            // Zonenknöpfe ebenfalls umbrechen lassen; Höhe folgt der tatsächlichen Zeilenzahl
            _zoneRow.Height = Math.Max(Theme.S(36), _zoneBar.GetPreferredSize(new Size(avail, 0)).Height);
            _modeSwitch.Width = Math.Min(Theme.S(340), avail);
        }

        /// <summary>Platzbedarf eines Farbfelds inkl. Abstand (34 px Feld + Rand des ColorSwatch).</summary>
        private static int SwatchStepX { get { return Theme.S(34) + Theme.S(6); } }
        private static int SwatchStepY { get { return Theme.S(34) + Theme.S(6); } }

        private void SyncControls()
        {
            _sync = true;
            bool global = _cfg.GlobalMode;
            bool off = _cfg.LightsOff;
            _power.SetSilently(off ? 1 : 0);
            _modeSwitch.SetSilently(global ? 0 : 1);
            _modeSwitch.Enabled = !off;
            _zoneRow.Visible = !global && !off;
            for (int z = 0; z < _zoneButtons.Count; z++) _zoneButtons[z].Checked = !global && _zones.Contains(z);

            ZoneEffect fx = Primary;
            List<EffectInfo> list = new List<EffectInfo>();
            foreach (EffectInfo i in (global ? EffectInfo.GlobalEffects : EffectInfo.AreaEffects))
                if (i.Effect != LightEffect.Off || !global) list.Add(i); // global schaltet der An/Aus-Schalter
            RebuildTiles(list.ToArray());
            EffectInfo info = EffectInfo.Get(fx.Effect);
            foreach (EffectTile t in _tileControls)
            {
                t.Selected = t.Info.Effect == fx.Effect;
                t.Enabled = !off;
            }

            // PO3-Welle läuft immer mit Zufallsfarben (einfarbig = nur Pulsieren) -> keine Farbauswahl, kein Haken
            bool waveRandom = global && info.Effect == LightEffect.Wave && EffectInfo.WaveAlwaysRandom;
            bool randomOn = global && fx.RandomColor && info.AllowsRandom;
            bool colorOn = info.HasColor && !off && !randomOn;
            _colorCaption.Visible = info.HasColor && !off && !waveRandom;
            _swatches.Visible = info.HasColor && !off && !waveRandom;
            foreach (ColorSwatch sw in _swatchControls)
            {
                sw.Selected = string.Equals(ColorUtil.ToHex(sw.SwatchColor), fx.Color, StringComparison.OrdinalIgnoreCase);
                sw.Enabled = colorOn;
                sw.Invalidate();
            }
            bool custom = true;
            foreach (ColorSwatch sw in _swatchControls) if (sw.Selected) custom = false;
            _customSwatch.SwatchColor = custom ? fx.GetColor() : Theme.Surface2;
            _customSwatch.Selected = custom;
            _customSwatch.Enabled = colorOn;
            _tips.SetToolTip(_customSwatch, custom ? L.F("led.custom.current", fx.Color) : L.T("led.custom.pick"));

            _random.Visible = global && info.AllowsRandom && !off && !waveRandom;
            _random.Checked = global && fx.RandomColor;

            _brightness.SetSilently(fx.Brightness);
            _brightnessValue.Text = fx.Brightness + " %";
            // Helligkeit wirkt über die Farbe (die Firmware ignoriert ihr Helligkeits-Byte) – bei Regenbogen und
            // Zufallsfarben wählt die Firmware die Farben selbst, dort gibt es deshalb keinen Regler.
            _brightnessRow.Visible = !off && info.Effect != LightEffect.Off && info.HasColor && !randomOn;
            _speed.SetSilently(fx.Speed);
            _speedValue.Text = fx.Speed.ToString(CultureInfo.CurrentCulture);
            _speedRow.Visible = info.HasSpeed && !off;
            _duration.SetSilently(fx.Duration);
            _durationValue.Text = fx.Duration.ToString(CultureInfo.CurrentCulture);
            _durationRow.Visible = info.HasDuration && !off;
            _direction.SetSilently(fx.Direction == 0 ? 0 : 1);
            _directionRow.Visible = info.HasDirection && !off;

            _preview.Config = _cfg;
            _preview.AreaMode = !global && !off;
            _preview.SelectedZones.Clear();
            _preview.SelectedZones.AddRange(_zones);
            _preview.Invalidate();
            _previewHint.Text = off ? L.T("led.hint.off")
                : global ? L.T("led.hint.global")
                : L.T("led.hint.zones");
            _sync = false;
        }

        // ---------------- Profile ----------------

        private void RefreshProfileList()
        {
            _sync = true;
            _profiles.Items.Clear();
            List<LightingConfig> all = Core.LightingProfiles.LoadAll();
            foreach (LightingConfig c in all) _profiles.Items.Add(new ProfileItem(c.Name));
            int before = _quick.Count;
            _quick.SetProfiles(all, Core.Settings.ActiveLightingProfile);
            if (_quick.Count != before) LayoutLeft();
            int idx = -1;
            for (int i = 0; i < _profiles.Items.Count; i++)
                if (string.Equals(((ProfileItem)_profiles.Items[i]).Name, Core.Settings.ActiveLightingProfile, StringComparison.CurrentCultureIgnoreCase)) idx = i;
            _profiles.SelectedIndex = idx;
            _sync = false;
            UpdateProfileDirty();
        }

        private void UpdateProfileDirty()
        {
            LightingConfig stored = null;
            foreach (LightingConfig c in Core.LightingProfiles.LoadAll())
                if (string.Equals(c.Name, Core.Settings.ActiveLightingProfile, StringComparison.CurrentCultureIgnoreCase)) stored = c;
            bool dirty = stored == null || Json.Serialize(StripName(stored)) != Json.Serialize(StripName(_cfg));
            _pSave.Enabled = dirty;
        }

        private static LightingConfig StripName(LightingConfig c)
        {
            LightingConfig x = c.Clone();
            x.Name = "";
            return x;
        }

        public void LoadProfileByName(string name)
        {
            foreach (LightingConfig c in Core.LightingProfiles.LoadAll())
            {
                if (!string.Equals(c.Name, name, StringComparison.CurrentCultureIgnoreCase)) continue;
                _cfg = c.Clone();
                Core.Settings.ActiveLightingProfile = c.Name;
                _zones.Clear();
                _zones.Add(0);
                RefreshProfileList();
                OnConfigEdited(true);
                SetStatus(L.F("led.status.loaded", L.ProfileName(c.Name)), Theme.Ok);
                Shell.RefreshTrayMenu();
                return;
            }
        }

        private void SaveProfile(bool asNew)
        {
            string name = Core.Settings.ActiveLightingProfile;
            if (asNew || string.IsNullOrEmpty(name))
            {
                name = Prompt.Ask(this, L.T("led.saveAs.title"), L.T("led.saveAs.question"),
                    string.IsNullOrEmpty(name) ? L.T("profile.myProfile") : L.F("profile.copyName", L.ProfileName(name)));
                if (string.IsNullOrWhiteSpace(name)) return;
                name = FileNames.Sanitize(name);
            }
            LightingConfig c = _cfg.Clone();
            c.Name = name;
            if (!Core.LightingProfiles.Save(c))
            {
                SetStatus(L.T("fans.status.saveFailed"), Theme.Danger);
                return;
            }
            Core.Settings.ActiveLightingProfile = name;
            Shell.ScheduleSave();
            RefreshProfileList();
            Shell.RefreshTrayMenu();
            SetStatus(L.F("led.status.saved", L.ProfileName(name)), Theme.Ok);
        }

        private void DeleteProfile()
        {
            string name = Core.Settings.ActiveLightingProfile;
            if (string.IsNullOrEmpty(name)) return;
            if (!Prompt.YesNo(this, AppInfo.Title, L.F("led.delete.confirm", L.ProfileName(name)), MessageBoxIcon.Question)) return;
            Core.LightingProfiles.Delete(name);
            Core.Settings.ActiveLightingProfile = null;
            RefreshProfileList();
            Shell.RefreshTrayMenu();
        }

        // ---------------- Rückmeldungen ----------------

        private void SetStatus(string text, Color color)
        {
            _status.Text = text;
            _status.ForeColor = color;
        }

        public void OnLightingResult(LightingResult r)
        {
            if (r.IsReadback)
            {
                if (r.ReadConfig != null)
                {
                    _readbackLabel.Text = L.F("led.readback", Describe(r.ReadConfig));
                    // Beim ersten Start (ohne gespeicherte Einstellung) bzw. auf Wunsch den echten Ist-Zustand übernehmen
                    if (_adoptNextReadback)
                    {
                        _adoptNextReadback = false;
                        _cfg = r.ReadConfig.Clone();
                        _cfg.Name = "Aktueller Zustand";
                        _zones.Clear();
                        _zones.Add(0);
                        SyncControls();
                        if (_adoptSaves)
                        {
                            Core.Settings.Lighting = _cfg.Clone();
                            Shell.ScheduleSave();
                            UpdateProfileDirty();
                        }
                        SetStatus(r.Message, r.Success ? Theme.Ok : Theme.Warn);
                    }
                }
                else if (_adoptNextReadback)
                {
                    _adoptNextReadback = false;
                    SetStatus(r.Message, Theme.Warn);
                }
                return;
            }
            SetStatus((r.Success ? "✓ " : "⚠ ") + r.Message + "  (" + r.Time.ToString("HH:mm:ss") + ")", r.Success ? Theme.Ok : Theme.Warn);
        }

        private static string Describe(LightingConfig c)
        {
            if (c.LightsOff) return L.T("led.readback.off");
            if (c.GlobalMode) return L.F("led.readback.global", EffectInfo.Get(c.Global.Effect).Name, c.Global.Color);
            List<string> parts = new List<string>();
            for (int z = 0; z < LightZones.Count; z++)
            {
                ZoneEffect fx = c.Zones[z];
                string s = LightZones.Name(z) + ": " + EffectInfo.Get(fx.Effect).Name;
                if (fx.Effect != LightEffect.Off && EffectInfo.Get(fx.Effect).HasColor) s += " " + fx.Color;
                parts.Add(s);
            }
            return string.Join(" · ", parts.ToArray());
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                // Seite wird z. B. beim Sprachwechsel neu aufgebaut: eine noch ausstehende Änderung trotzdem senden
                if (_applyTimer.Enabled) { _applyTimer.Stop(); try { PushToHardware(); } catch { } }
                _applyTimer.Dispose();
                _tips.Dispose();
            }
            base.Dispose(disposing);
        }

        /// <summary>Nur für --render-ui: Gesamt- bzw. Zonenansicht zeigen (ohne etwas an die Hardware zu senden).</summary>
        public void PreviewMode(bool global)
        {
            _cfg.GlobalMode = global;
            _cfg.LightsOff = false;
            ForEachTarget(delegate(ZoneEffect fx) { fx.Effect = LightEffect.Static; });
            _zones.Clear();
            _zones.Add(0);
            SyncControls();
            FitToWidth();
        }

        public override void OnActivated()
        {
            _preview.Animate = false; // ruhige Vorschau (kein eigener, asynchroner Takt) – kein Dauer-Neuzeichnen nötig
            Core.Lighting.RequestReadback();
        }

        public override void OnDeactivated()
        {
            _preview.Animate = false;
        }
    }
}
