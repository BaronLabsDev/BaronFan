using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace BaronFan
{
    public sealed class FanCard : Card
    {
        public readonly int Index;
        private FanConfig _cfg;
        private bool _sync;

        private readonly Label _caption, _title, _rpm, _sub1, _sub2, _state, _manualValue;
        private readonly FanGauge _gauge;
        private readonly Segmented _mode;
        private readonly DarkCombo _source;
        private readonly DarkNumeric _hyst, _ramp;
        private readonly CurveEditor _curve;
        private readonly DarkSlider _manual;
        private readonly List<Control> _curveControls = new List<Control>();

        /// <summary>Konfiguration wurde durch den Benutzer geändert (sofort anwenden).</summary>
        public event EventHandler ConfigChanged;

        public FanCard(int index, ToolTip tips)
        {
            Index = index;
            Color accent = Theme.FanColors[index];
            Padding = new Padding(0);

            EdgeColor = accent;
            _caption = Theme.Label(L.F("fans.card.caption", (index + 1).ToString("00")), Theme.Caption, accent);
            _caption.Location = new Point(Theme.S(18), Theme.S(12));
            _title = Theme.Label(FanEngine.FanNames[index], Theme.H2, Theme.Text);
            _title.Location = new Point(Theme.S(15), Theme.S(28));

            _gauge = new FanGauge();
            _gauge.RingColor = accent;
            _gauge.Caption = "PWM";
            _gauge.Bounds = new Rectangle(Theme.S(10), Theme.S(58), Theme.S(116), Theme.S(116));

            _rpm = Theme.Label(L.F("unit.rpmN", "–"), Theme.H1, Theme.Text);
            _rpm.Location = new Point(Theme.S(132), Theme.S(70));
            _sub1 = Theme.Label("", Theme.Small, Theme.Muted);
            _sub1.Location = new Point(Theme.S(134), Theme.S(102));
            _sub2 = Theme.Label("", Theme.Small, Theme.Muted);
            _sub2.Location = new Point(Theme.S(134), Theme.S(122));
            tips.SetToolTip(_sub2, L.T("fans.curveLine.tip"));
            _state = Theme.Label("", Theme.Small, Theme.Ok);
            _state.Location = new Point(Theme.S(134), Theme.S(144));

            _mode = new Segmented();
            _mode.Items = new string[] { L.T("fans.mode.auto"), L.T("fans.mode.curve"), L.T("fans.mode.manual") };
            _mode.Bounds = new Rectangle(Theme.S(16), Theme.S(186), Theme.S(300), Theme.S(32));
            _mode.SelectedIndexChanged += delegate
            {
                if (_sync || _cfg == null) return;
                _cfg.Mode = (FanMode)_mode.SelectedIndex;
                UpdateEnabled();
                Changed();
            };
            tips.SetToolTip(_mode, L.T("fans.mode.tip"));

            Label lSrc = Theme.Label(L.T("fans.sensor"), Theme.Body, Theme.Muted);
            lSrc.Location = new Point(Theme.S(16), Theme.S(234));
            _source = new DarkCombo();
            _source.Items.AddRange(new object[] { L.T("fans.source.cpu"), L.T("fans.source.gpu"), L.T("fans.source.max") });
            int srcX = Math.Max(Theme.S(80), Theme.S(16) + lSrc.PreferredWidth + Theme.S(10));
            _source.Bounds = new Rectangle(srcX, Theme.S(230), Theme.S(236), Theme.S(28));
            _source.SelectedIndexChanged += delegate
            {
                if (_sync || _cfg == null) return;
                _cfg.Source = (TempSource)_source.SelectedIndex;
                Changed();
            };

            // Positionen nach Textbreite, damit längere Übersetzungen nicht in die Zahlenfelder ragen
            // (endgültige x-Positionen setzt Relayout – erst dann stimmt die Textbreite der Beschriftungen)
            Label lHyst = _lHyst = Theme.Label(L.T("fans.hysteresis"), Theme.Body, Theme.Muted);
            lHyst.Location = new Point(Theme.S(16), Theme.S(272));
            _hyst = Theme.Number(0, 10, 2, Theme.S(50));
            _hyst.Location = new Point(lHyst.Right + Theme.S(6), Theme.S(269));
            Label lHystU = _lHystU = Theme.Label("°C", Theme.Body, Theme.Muted);
            lHystU.Location = new Point(_hyst.Right + Theme.S(3), Theme.S(272));
            _hyst.ValueChanged += delegate { if (_sync || _cfg == null) return; _cfg.HysteresisC = (int)_hyst.Value; Changed(); };
            tips.SetToolTip(_hyst, L.T("fans.hysteresis.tip"));

            Label lRamp = _lRamp = Theme.Label(L.T("fans.ramp"), Theme.Body, Theme.Muted);
            lRamp.Location = new Point(Math.Max(Theme.S(176), lHystU.Right + Theme.S(14)), Theme.S(272));
            _ramp = Theme.Number(1, 25, 2, Theme.S(50));
            _ramp.Location = new Point(lRamp.Right + Theme.S(6), Theme.S(269));
            Label lRampU = _lRampU = Theme.Label("%", Theme.Body, Theme.Muted);
            lRampU.Location = new Point(_ramp.Right + Theme.S(3), Theme.S(272));
            _ramp.ValueChanged += delegate { if (_sync || _cfg == null) return; _cfg.RampPercent = (int)_ramp.Value; Changed(); };
            tips.SetToolTip(_ramp, L.T("fans.ramp.tip"));

            _curve = new CurveEditor();
            _curve.LineColor = accent;
            _curve.MinPercent = FanEngine.MinPercent[index];
            _curve.Bounds = new Rectangle(Theme.S(8), Theme.S(306), Theme.S(316), Theme.S(200));
            _curve.CurveChanged += delegate { if (_cfg != null) Changed(); };
            tips.SetToolTip(_curve, L.T("fans.curve.tip"));

            Label lMan = Theme.Label(L.T("fans.mode.manual"), Theme.Body, Theme.Muted);
            _manual = new DarkSlider();
            _manual.AccentColor = accent;
            _manual.Minimum = FanEngine.MinPercent[index];
            _manual.Maximum = 100;
            _manualValue = Theme.Label("40 %", Theme.H3, Theme.Text);
            _manual.ValueChanged += delegate { _manualValue.Text = _manual.Value + " %"; };
            _manual.ValueCommitted += delegate
            {
                if (_sync || _cfg == null) return;
                _cfg.ManualPercent = _manual.Value;
                Changed();
            };

            _hint = Theme.Label("", Theme.Small, Theme.Muted);
            _advLink = Theme.Label(L.T("fans.advanced") + " ▾", Theme.Small, Theme.Accent);
            _advLink.Cursor = Cursors.Hand;
            _advLink.Click += delegate
            {
                _advanced = !_advanced;
                _advLink.Text = L.T("fans.advanced") + (_advanced ? " ▴" : " ▾");
                Relayout();
            };
            tips.SetToolTip(_advLink, L.T("fans.advanced.tip"));

            Controls.AddRange(new Control[] { _caption, _title, _gauge, _rpm, _sub1, _sub2, _state, _mode, lSrc, _source, lHyst, _hyst, lHystU, lRamp, _ramp, lRampU, _curve, lMan, _manual, _manualValue, _hint, _advLink });
            _curveControls.AddRange(new Control[] { _source, _hyst, _ramp });
            _advControls.AddRange(new Control[] { lSrc, _source, lHyst, _hyst, lHystU, lRamp, _ramp, lRampU });
            _manualControls.AddRange(new Control[] { lMan, _manual, _manualValue });

            Resize += delegate { Relayout(); };
        }

        /// <summary>Nur für Screenshots (--render-ui): erweiterte Einstellungen auf- oder zuklappen.</summary>
        public void PreviewAdvanced(bool open)
        {
            _advanced = open;
            _advLink.Text = L.T("fans.advanced") + (_advanced ? " ▴" : " ▾");
            Relayout();
        }

        private bool _advanced;
        private readonly Label _hint, _advLink;
        private readonly Label _lHyst, _lHystU, _lRamp, _lRampU;

        /// <summary>Zeile „Hysterese … °C   Rampe … %“ nach der tatsächlichen Textbreite anordnen (sonst überlappt das
        /// Zahlenfeld die Beschriftung – die Breite steht beim Erzeugen der Karte noch nicht fest).</summary>
        private void LayoutAdvancedRow()
        {
            int gap = Theme.S(4);
            _hyst.Width = _ramp.Width = Theme.S(46);
            _lHyst.Left = Theme.S(16);
            _hyst.Left = _lHyst.Left + _lHyst.PreferredWidth + gap;
            _lHystU.Left = _hyst.Right + Theme.S(2);
            _lRamp.Left = _lHystU.Left + _lHystU.PreferredWidth + Theme.S(10);
            _ramp.Left = _lRamp.Left + _lRamp.PreferredWidth + gap;
            _lRampU.Left = _ramp.Right + Theme.S(2);
        }
        private readonly List<Control> _advControls = new List<Control>();
        private readonly List<Control> _manualControls = new List<Control>();

        /// <summary>Zeigt nur, was zum gewählten Modus gehört (einfachere Karte).</summary>
        private void Relayout()
        {
            int w = Width, h = Height;
            FanMode mode = _cfg != null ? _cfg.Mode : FanMode.Auto;
            bool curve = mode == FanMode.Curve, manual = mode == FanMode.Manual;
            // Breiten hier setzen statt per Anker: die Karte hat beim Hinzufügen der Elemente noch ihre Standardgröße
            _mode.Width = Math.Max(Theme.S(150), w - Theme.S(32));
            _advLink.Location = new Point(w - _advLink.Width - Theme.S(16), Theme.S(14));
            _advLink.Visible = curve;
            bool adv = _advanced && curve;
            foreach (Control c in _advControls) c.Visible = adv;
            if (adv) LayoutAdvancedRow();
            _source.Width = Math.Max(Theme.S(120), w - _source.Left - Theme.S(16));
            int top = adv ? Theme.S(306) : Theme.S(230);
            _curve.Visible = curve;
            _curve.Bounds = new Rectangle(Theme.S(8), top, Math.Max(Theme.S(150), w - Theme.S(16)), Math.Max(Theme.S(120), h - top - Theme.S(12)));

            foreach (Control c in _manualControls) c.Visible = manual;
            LayoutManual(w);

            _hint.Visible = !curve;
            _hint.MaximumSize = new Size(Math.Max(Theme.S(100), w - Theme.S(32)), 0);
            _hint.Text = manual ? L.T("fans.hint.manual") : L.T("fans.hint.auto");
            _hint.Location = new Point(Theme.S(16), manual ? Theme.S(284) : Theme.S(236));
        }

        private void LayoutManual(int w)
        {
            Control lMan = _manualControls.Count > 0 ? _manualControls[0] : null;
            if (lMan != null) lMan.Location = new Point(Theme.S(16), Theme.S(246));
            int mx = lMan != null ? Math.Max(Theme.S(80), lMan.Right + Theme.S(8)) : Theme.S(80);
            _manual.Bounds = new Rectangle(mx, Theme.S(242), Math.Max(Theme.S(60), w - mx - Theme.S(64)), Theme.S(28));
            _manualValue.Location = new Point(w - Theme.S(56), Theme.S(245));
        }

        private void Changed()
        {
            EventHandler h = ConfigChanged;
            if (h != null) h(this, EventArgs.Empty);
        }

        public void Bind(FanConfig cfg)
        {
            _cfg = cfg;
            _sync = true;
            _mode.SetSilently((int)cfg.Mode);
            _source.SelectedIndex = (int)cfg.Source;
            _hyst.Value = Math.Max(0, Math.Min(10, cfg.HysteresisC));
            _ramp.Value = Math.Max(1, Math.Min(25, cfg.RampPercent));
            _manual.SetSilently(cfg.ManualPercent);
            _manualValue.Text = _manual.Value + " %";
            _curve.Points = cfg.Points;
            _sync = false;
            UpdateEnabled();
        }

        private void UpdateEnabled()
        {
            if (_cfg == null) return;
            bool curve = _cfg.Mode == FanMode.Curve;
            foreach (Control c in _curveControls) c.Enabled = curve;
            _curve.Active = curve;
            _manual.Enabled = _cfg.Mode == FanMode.Manual;
            Relayout();
        }

        /// <summary>Höchstgrenze des Lüfters (aus den Einstellungen) für Regler und Kennlinie übernehmen.</summary>
        public void SetLimit(int maxPercent)
        {
            _manual.Maximum = Math.Max(_manual.Minimum + 1, maxPercent);
            _manualValue.Text = _manual.Value + " %";
            _curve.MaxPercent = maxPercent;
            _curve.Invalidate();
        }

        public void SetHardwareAvailable(bool available)
        {
            _mode.Enabled = available;
            _gauge.Enabled = available;
            if (!available)
            {
                foreach (Control c in _curveControls) c.Enabled = false;
                _manual.Enabled = false;
                _curve.Active = false;
            }
            else UpdateEnabled();
        }

        public void UpdateTelemetry(FanTelemetry t)
        {
            int i = Index;
            if (!t.HardwareReady)
            {
                _rpm.Text = L.F("unit.rpmN", "–");
                _sub1.Text = L.T("fans.noRegister");
                _sub2.Text = "";
                _state.Text = "";
                return;
            }
            _rpm.Text = L.F("unit.rpmN", t.Rpm[i].ToString(CultureInfo.CurrentCulture)) + (t.RpmStale[i] ? " ⚠" : "");
            _rpm.ForeColor = t.RpmStale[i] ? Theme.Warn : Theme.Text;
            int dutyPct = (int)Math.Round(t.Duty[i] * 100.0 / 255.0);
            _gauge.Percent = dutyPct;
            _sub1.Text = L.F("fans.target", t.TargetPercent[i], t.MaxPercent[i]) + (t.MaxLearned[i] ? " " + L.T("fans.lowered") : "");
            _sub1.ForeColor = t.MaxLearned[i] ? Theme.Warn : Theme.Muted;
            string src = _cfg == null ? "" : (_cfg.Source == TempSource.Cpu ? "CPU" : _cfg.Source == TempSource.Gpu ? "GPU" : "max(CPU, GPU)");
            string eff = t.EffectiveTemp[i] > 0 ? t.EffectiveTemp[i] + " °C" : "–";
            if (t.Modes[i] == FanMode.Curve)
            {
                // Kurve: rechnet mit dem (geglätteten) Mainboard-Wert – daneben die aktuelle Kerntemperatur, damit klar ist,
                // warum die Zahl von der Live-Anzeige abweicht (nur beim CPU-Sensor, sonst würde die Zeile zu lang)
                string line = L.F("fans.curveLine", src, eff);
                int core = t.Sensors.CpuCoreNow;
                if (_cfg != null && _cfg.Source == TempSource.Cpu && core > 0) line += L.F("fans.coreSuffix", core);
                _sub2.Text = line;
            }
            else _sub2.Text = L.F("fans.sourceLine", src, eff);

            if (t.Suspended) { _state.Text = L.T("fans.state.standby"); _state.ForeColor = Theme.Muted; }
            else if (t.SafetyActive) { _state.Text = L.T("fans.state.emergency"); _state.ForeColor = Theme.Danger; }
            else if (t.Releasing[i]) { _state.Text = L.T("fans.state.releasing"); _state.ForeColor = Theme.Warn; }
            else if (t.Modes[i] == FanMode.Curve) { _state.Text = L.T("fans.state.curve"); _state.ForeColor = Theme.Ok; }
            else if (t.Modes[i] == FanMode.Manual) { _state.Text = L.F("fans.state.fixed", t.TargetPercent[i]); _state.ForeColor = Theme.Ok; }
            else { _state.Text = L.T("fans.state.auto"); _state.ForeColor = Theme.Muted; }

            if (_cfg != null && _cfg.Mode == FanMode.Curve && !t.SafetyActive) _curve.SetLive(t.EffectiveTemp[i], t.TargetPercent[i]);
            else _curve.SetLive(t.EffectiveTemp[i], -1);
        }
    }

    public sealed class FansPage : PageBase
    {
        private readonly ToolTip _tips = Theme.CreateToolTip();
        private readonly DarkCombo _profiles;
        private readonly Label _dirty;
        private readonly Button _save, _saveAs, _delete, _quiet, _allAuto;
        private readonly Panel _banner;
        private readonly Label _bannerText;
        private readonly Button _bannerButton;
        private readonly FanCard[] _cards = new FanCard[3];
        private bool _sync;

        public FansPage(AppCore core, MainForm shell) : base(core, shell)
        {
            Title = L.T("fans.title");
            Subtitle = L.T("fans.subtitle");

            TableLayoutPanel grid = new TableLayoutPanel();
            grid.Dock = DockStyle.Fill;
            grid.ColumnCount = 3;
            grid.RowCount = 1;
            grid.BackColor = Theme.Bg;
            grid.Padding = new Padding(0, Theme.S(8), 0, 0);
            for (int i = 0; i < 3; i++) grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.333f));
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            for (int i = 0; i < 3; i++)
            {
                FanCard c = new FanCard(i, _tips);
                c.Dock = DockStyle.Fill;
                c.Margin = new Padding(i == 0 ? 0 : Theme.S(6), 0, i == 2 ? 0 : Theme.S(6), 0);
                c.ConfigChanged += OnCardChanged;
                _cards[i] = c;
                grid.Controls.Add(c, i, 0);
            }
            Controls.Add(grid);

            _banner = new Panel();
            _banner.Dock = DockStyle.Top;
            _banner.Height = Theme.S(44);
            _banner.BackColor = Color.FromArgb(58, 24, 28);
            _banner.Visible = false;
            _bannerText = Theme.Label("", Theme.Body, Theme.Text);
            _bannerText.Location = new Point(Theme.S(14), Theme.S(12));
            _bannerButton = Theme.Button(L.T("fans.banner.release"), true);
            _bannerButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _bannerButton.Click += delegate
            {
                string msg;
                bool ok = Core.Fans.TryClearSafety(out msg);
                Shell.ShowStatus(msg, ok ? Theme.Ok : Theme.Warn);
                if (ok) ApplyWorking();
            };
            _banner.Controls.Add(_bannerText);
            _banner.Controls.Add(_bannerButton);
            _banner.Resize += delegate { _bannerButton.Location = new Point(_banner.Width - _bannerButton.Width - Theme.S(8), Theme.S(6)); };
            Controls.Add(_banner);

            Panel bar = new Panel();
            bar.Dock = DockStyle.Top;
            bar.Height = Theme.S(46);
            bar.BackColor = Theme.Bg;
            Label lp = Theme.Label(L.T("common.profile"), Theme.Body, Theme.Muted);
            lp.Location = new Point(0, Theme.S(11));
            _profiles = new DarkCombo();
            _profiles.Bounds = new Rectangle(Math.Max(Theme.S(52), lp.Right + Theme.S(8)), Theme.S(6), Theme.S(190), Theme.S(28));
            _profiles.SelectedIndexChanged += delegate
            {
                if (_sync || _profiles.SelectedItem == null) return;
                LoadProfileByName(((ProfileItem)_profiles.SelectedItem).Name);
            };
            _dirty = Theme.Label("", Theme.Small, Theme.Warn);
            _dirty.Location = new Point(_profiles.Right + Theme.S(6), Theme.S(12));

            _save = Theme.Button(L.T("common.save"), true);
            _saveAs = Theme.Button(L.T("fans.new"), false);
            _delete = Theme.Button(L.T("common.delete"), false);
            _save.Click += delegate { SaveProfile(false); };
            _saveAs.Click += delegate { SaveProfile(true); };
            _delete.Click += delegate { DeleteProfile(); };
            _tips.SetToolTip(_saveAs, L.T("fans.new.tip"));
            int x = _profiles.Right + Theme.S(94);
            foreach (Button b in new Button[] { _save, _saveAs, _delete })
            {
                b.Location = new Point(x, Theme.S(4));
                x += b.Width + Theme.S(8);
            }

            _quiet = Theme.Button(L.T("fans.quiet"), false);
            _allAuto = Theme.Button(L.T("fans.allAuto"), false);
            _quiet.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _allAuto.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _quiet.Click += delegate { HoldQuiet(); };
            _allAuto.Click += delegate { SetAllAuto(); };
            _tips.SetToolTip(_quiet, L.T("fans.quiet.tip"));
            _tips.SetToolTip(_allAuto, L.T("fans.allAuto.tip"));
            bar.Resize += delegate
            {
                _allAuto.Location = new Point(bar.Width - _allAuto.Width, Theme.S(4));
                _quiet.Location = new Point(_allAuto.Left - _quiet.Width - Theme.S(8), Theme.S(4));
            };
            bar.Controls.AddRange(new Control[] { lp, _profiles, _dirty, _save, _saveAs, _delete, _quiet, _allAuto });
            Controls.Add(bar);

            bool hw = Core.Fans.HardwareReady;
            foreach (FanCard c in _cards) c.SetHardwareAvailable(hw);
            if (!hw)
            {
                string err = Core.Fans.InitError ?? "";
                _banner.BackColor = Color.FromArgb(58, 46, 20);
                string kind = Core.Fans.InitErrorKind ?? "";
                _bannerText.Text = L.F("fans.banner.unreachable", err);
                _bannerText.AutoEllipsis = true;
                _tips.SetToolTip(_bannerText, err);
                _bannerButton.Visible = false;
                _banner.Visible = true;
                _quiet.Enabled = false;
                _allAuto.Enabled = false;

                // Hilfe-Knopf passend zur Ursache (häufigster Fall auf fremden PCs: PawnIO fehlt)
                Button help = null;
                if (kind == "pawnio")
                {
                    help = Theme.Button(L.T("fans.banner.pawnio"), true);
                    help.Click += delegate { Web.Open("https://pawnio.eu"); Shell.ShowStatus(L.T("fans.status.pawnio"), Theme.Muted); };
                }
                else if (!Core.Model.FanControlVerified && kind == "unverified")
                {
                    help = Theme.Button(L.T("compat.scan"), true);
                    help.Click += delegate { Shell.RunCompatScan(false); };
                }
                if (help != null)
                {
                    help.Anchor = AnchorStyles.Top | AnchorStyles.Right;
                    _banner.Controls.Add(help);
                    EventHandler place = delegate
                    {
                        help.Location = new Point(_banner.Width - help.Width - Theme.S(8), Theme.S(6));
                        _bannerText.AutoSize = false;
                        _bannerText.Size = new Size(Math.Max(Theme.S(100), help.Left - Theme.S(24)), Theme.S(22));
                    };
                    _banner.Resize += place;
                    place(_banner, EventArgs.Empty);
                }
            }

            RefreshProfileList();
            BindWorking();
        }

        private FanProfile Working { get { return Core.Settings.WorkingFanProfile; } }

        public void RefreshLimits()
        {
            for (int i = 0; i < 3; i++) _cards[i].SetLimit(Core.Settings.FanMaxPercent[i]);
        }

        /// <summary>Nur für Screenshots (--render-ui).</summary>
        public void PreviewAdvanced(bool open)
        {
            foreach (FanCard c in _cards) c.PreviewAdvanced(open);
        }

        /// <summary>Profile wurden außerhalb dieser Seite geändert (z. B. Umschalten des CPU-Kühlers) – neu anzeigen.</summary>
        public void ReloadWorking()
        {
            BindWorking();
            RefreshProfileList();
        }

        private void BindWorking()
        {
            RefreshLimits();
            for (int i = 0; i < 3; i++) _cards[i].Bind(Working.Fans[i]);
            if (!Core.Fans.HardwareReady) foreach (FanCard c in _cards) c.SetHardwareAvailable(false);
            UpdateDirty();
        }

        private void RefreshProfileList()
        {
            _sync = true;
            _profiles.Items.Clear();
            foreach (FanProfile p in Core.FanProfiles.LoadAll()) _profiles.Items.Add(new ProfileItem(p.Name));
            int idx = -1;
            for (int i = 0; i < _profiles.Items.Count; i++)
                if (string.Equals(((ProfileItem)_profiles.Items[i]).Name, Core.Settings.ActiveFanProfile, StringComparison.CurrentCultureIgnoreCase)) idx = i;
            _profiles.SelectedIndex = idx;
            _sync = false;
            _delete.Enabled = idx >= 0 && !Core.FanProfiles.IsDefault(Core.Settings.ActiveFanProfile);
        }

        private void UpdateDirty()
        {
            FanProfile stored = Core.FanProfiles.Get(Core.Settings.ActiveFanProfile);
            bool dirty = stored == null || !stored.SameSettings(Working);
            _dirty.Text = dirty ? L.T("fans.dirty") : "";
            _save.Enabled = dirty && stored != null;
        }

        private void OnCardChanged(object sender, EventArgs e)
        {
            ApplyWorking();
            UpdateDirty();
        }

        private void ApplyWorking()
        {
            Working.Normalize();
            bool ok = Core.Fans.ApplyProfile(Working);
            if (!ok) Shell.ShowStatus(L.T("fans.status.locked"), Theme.Warn);
            Shell.ScheduleSave();
        }

        public void LoadProfileByName(string name)
        {
            FanProfile p = Core.FanProfiles.Get(name);
            if (p == null) return;
            Core.Settings.ActiveFanProfile = p.Name;
            Core.Settings.WorkingFanProfile = p.Clone();
            BindWorking();
            RefreshProfileList();
            ApplyWorking();
            Shell.ShowStatus(L.F("fans.status.profileActive", L.ProfileName(p.Name)), Theme.Ok);
            Shell.RefreshTrayMenu();
        }

        private void SaveProfile(bool asNew)
        {
            string name = Core.Settings.ActiveFanProfile;
            if (asNew)
            {
                name = Prompt.Ask(this, L.T("fans.saveAs.title"), L.T("fans.saveAs.question"), L.F("profile.copyName", L.ProfileName(name)));
                if (string.IsNullOrWhiteSpace(name)) return;
                name = FileNames.Sanitize(name);
            }
            FanProfile p = Working.Clone();
            p.Name = name;
            if (!Core.FanProfiles.Save(p))
            {
                Shell.ShowStatus(L.T("fans.status.saveFailed"), Theme.Danger);
                return;
            }
            Core.Settings.ActiveFanProfile = name;
            Working.Name = name;
            Shell.ScheduleSave();
            RefreshProfileList();
            UpdateDirty();
            Shell.RefreshTrayMenu();
            Shell.ShowStatus(L.F("fans.status.saved", L.ProfileName(name)), Theme.Ok);
        }

        private void DeleteProfile()
        {
            string name = Core.Settings.ActiveFanProfile;
            if (Core.FanProfiles.IsDefault(name)) return;
            if (!Prompt.YesNo(this, AppInfo.Title, L.F("fans.delete.confirm", L.ProfileName(name)), MessageBoxIcon.Question)) return;
            Core.FanProfiles.Delete(name);
            LoadProfileByName("Leise");
        }

        private void HoldQuiet()
        {
            FanTelemetry t = Core.Fans.GetTelemetry();
            for (int i = 0; i < 3; i++)
            {
                int pct = t.AutoPercent[i] > 0 ? (int)Math.Round(t.AutoPercent[i]) : (int)Math.Round(t.Duty[i] * 100.0 / 255.0);
                Working.Fans[i].Mode = FanMode.Manual;
                Working.Fans[i].ManualPercent = Math.Max(FanEngine.MinPercent[i], Math.Min(100, pct));
            }
            BindWorking();
            ApplyWorking();
            Shell.ShowStatus(L.T("fans.status.quiet"), Theme.Ok);
        }

        public void SetAllAuto()
        {
            for (int i = 0; i < 3; i++) Working.Fans[i].Mode = FanMode.Auto;
            BindWorking();
            ApplyWorking();
            Shell.ShowStatus(L.T("fans.status.allAuto"), Theme.Ok);
        }

        public void OnSafetyChanged(bool active, string reason)
        {
            if (!Core.Fans.HardwareReady) return;
            _banner.BackColor = Color.FromArgb(58, 24, 28);
            _bannerText.Text = L.F("fans.banner.emergency", reason);
            _bannerButton.Visible = true;
            _banner.Visible = active;
        }

        public override void OnTelemetry(FanTelemetry t)
        {
            if (!Visible) return;
            foreach (FanCard c in _cards) c.UpdateTelemetry(t);
            if (Core.Fans.HardwareReady && t.SafetyActive != _banner.Visible) OnSafetyChanged(t.SafetyActive, t.SafetyReason);
        }
    }
}
