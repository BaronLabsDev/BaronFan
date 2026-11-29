using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace BaronFan
{
    /// <summary>
    /// GPU-Lüfter: Anzeige (Temperatur, % und RPM) und Steuerung über den NVIDIA-Treiber (NVML).
    /// Modi wie bei den Gehäuselüftern: Automatisch (Treiber) – Fest (%) – Kennlinie.
    /// Nicht unterstützte oder unbekannte GPUs: alles ausgegraut, mit Begründung; es wird nie geschrieben.
    /// </summary>
    public sealed class GpuPage : PageBase
    {
        private readonly ToolTip _tips = Theme.CreateToolTip();
        private readonly Panel _banner;
        private readonly Label _bannerText;
        private readonly Card _left, _right;
        private readonly Label _name, _temp, _tempCaption, _rpm, _state;
        private readonly FanGauge _gauge;
        // Linke Karte: Eigenschaften (lesend beim Start ermittelt), Werte seit Programmstart, Verlauf
        private readonly Label _subline, _statsCaption, _noData;
        private readonly Label[] _statTemp, _statFan;
        private readonly LiveChart _chart;
        private bool _hasData;
        private int _tMin = int.MaxValue, _tMax = -1, _rpmMax = -1, _pctMax = -1;
        // Rechte Karte: Modus, eine kurze Hinweiszeile, Kennlinie, darunter kompakt der Zusammenhang mit den
        // CPU-/Gehäuselüftern (aus Profil und Einstellungen) und eine Sicherheitszeile; Erklärungen stehen in Tooltips.
        private readonly Label _linkCaption, _modeHint, _safety;
        private readonly InfoGrid _links;
        private readonly Segmented _mode;
        private readonly Label _manualLabel, _manualValue;
        private readonly DarkSlider _manual;
        private readonly CurveEditor _curve;
        private readonly CheckBox _optIn;
        private readonly bool _enabled; // GPU unterstützt (bzw. Vorschau)
        private bool _sync;

        private FanConfig Cfg { get { return Core.Settings.GpuFan; } }
        /// <summary>Unterstützt und experimentelle Steuerung vom Nutzer eingeschaltet.</summary>
        private bool Active { get { return _enabled && Core.Settings.GpuFanExperimental; } }
        /// <summary>Oberkante der Modus-Auswahl (unter dem Opt-in-Schalter, falls vorhanden).</summary>
        private int ModeTop { get { return _enabled ? Theme.S(80) : Theme.S(40); } }

        public GpuPage(AppCore core, MainForm shell) : base(core, shell)
        {
            Title = L.T("gpu.title");
            Subtitle = L.T("gpu.subtitle");
            GpuFanCaps caps = Core.GpuFan.Caps;
            // Vorschau (--render-ui) zeigt die Bedienung wie auf einem unterstützten System, schreibt aber nie
            _enabled = caps.CanWrite || (Core.Preview && caps.CanRead);

            // ---------- Hinweisleiste (nicht unterstützt) ----------
            _banner = new Panel();
            _banner.Dock = DockStyle.Top;
            _banner.Height = Theme.S(44);
            _banner.BackColor = Color.FromArgb(58, 46, 20);
            _bannerText = Theme.Label("", Theme.Body, Theme.Text);
            _bannerText.Location = new Point(Theme.S(14), Theme.S(12));
            _bannerText.AutoEllipsis = true;
            _banner.Controls.Add(_bannerText);
            _banner.Resize += delegate
            {
                _bannerText.AutoSize = false;
                _bannerText.Size = new Size(Math.Max(Theme.S(100), _banner.Width - Theme.S(28)), Theme.S(22));
            };
            _banner.Visible = !_enabled;
            _bannerText.Text = L.F("gpu.banner.unsupported", caps.Reason);
            _tips.SetToolTip(_bannerText, caps.Reason);

            Panel spacer = new Panel();
            spacer.Dock = DockStyle.Top;
            spacer.Height = Theme.S(8);
            spacer.BackColor = Theme.Bg;
            spacer.Visible = !_enabled;

            // ---------- links: Anzeige ----------
            _left = new Card();
            _left.Dock = DockStyle.Left;
            _left.Width = Theme.S(400);
            _left.Caption = L.T("gpu.card.status");
            _left.EdgeColor = Theme.GpuColor;
            _name = Theme.Label(caps.Name.Length > 0 ? caps.Name : L.T("gpu.unknownName"), Theme.H2, Theme.Text);
            _name.Location = new Point(Theme.S(16), Theme.S(38));
            // Eine ruhige Zeile unter dem Namen; alle Details (Lüfter, Bereich, Steuerung) im Tooltip
            _subline = Theme.Label(L.F("gpu.subline", caps.Vendor.Length > 0 ? caps.Vendor : "–", caps.Driver.Length > 0 ? caps.Driver : "–"), Theme.Small, Theme.Faint);
            _subline.Location = new Point(Theme.S(17), Theme.S(64));
            _subline.Visible = caps.Vendor.Length > 0 || caps.Driver.Length > 0; // keine GPU: keine „– · Treiber –“-Zeile
            _tips.SetToolTip(_name, BuildDetails(caps));
            _tips.SetToolTip(_subline, BuildDetails(caps));
            _gauge = new FanGauge();
            _gauge.RingColor = Theme.GpuColor;
            _gauge.Caption = L.T("gpu.gauge");
            _gauge.Bounds = new Rectangle(Theme.S(10), Theme.S(88), Theme.S(150), Theme.S(150));
            _temp = Theme.Label("– °C", Theme.Huge, Theme.Text);
            _temp.Location = new Point(Theme.S(172), Theme.S(100));
            _tempCaption = Theme.Label(L.T("gpu.tempCaption"), Theme.Small, Theme.Muted);
            _tempCaption.Location = new Point(Theme.S(176), Theme.S(148));
            _rpm = Theme.Label("", Theme.H3, Theme.Text);
            _rpm.Location = new Point(Theme.S(176), Theme.S(174));
            _tips.SetToolTip(_rpm, L.T("gpu.rpm.tip"));
            _state = Theme.Label("", Theme.Small, Theme.Muted);
            _state.Location = new Point(Theme.S(176), Theme.S(202));
            _left.Controls.AddRange(new Control[] { _name, _subline, _gauge, _temp, _tempCaption, _rpm, _state });

            // Werte seit Programmstart (aus den ohnehin gelesenen Messwerten)
            _statsCaption = Theme.Label(L.T("gpu.stats.caption"), Theme.Caption, Theme.Accent);
            _left.Controls.Add(_statsCaption);
            _statTemp = InfoRow(L.T("gpu.stats.temp"), "–", Theme.Text);
            _statFan = InfoRow(L.T("gpu.stats.fan"), "–", Theme.Text);

            // Verlauf: GPU-Temperatur und GPU-Lüfter
            _chart = new LiveChart();
            _chart.GpuOnly = true;
            _chart.Minutes = Core.Settings.ChartMinutes;
            _noData = Theme.Label(L.T("gpu.chart.none"), Theme.Small, Theme.Faint);
            _left.Controls.Add(_chart);
            _left.Controls.Add(_noData);
            _hasData = caps.CanRead || Core.Gpu.NvmlDevice != IntPtr.Zero;
            _left.Resize += delegate { LayoutLeft(); };

            Panel gap = new Panel();
            gap.Dock = DockStyle.Left;
            gap.Width = Theme.S(14);
            gap.BackColor = Theme.Bg;

            // ---------- rechts: Steuerung ----------
            _right = new Card();
            _right.Dock = DockStyle.Fill;
            _right.Caption = L.T("gpu.card.control");
            _right.EdgeColor = Theme.GpuColor;
            _optIn = Theme.Check(L.T("gpu.optin"), Core.Settings.GpuFanExperimental);
            _optIn.ForeColor = Theme.Warn;
            _optIn.Location = new Point(Theme.S(16), Theme.S(42));
            _optIn.Visible = _enabled;
            _optIn.CheckedChanged += delegate { OnOptInChanged(); };
            _tips.SetToolTip(_optIn, L.T("gpu.optin.tip"));
            _mode = new Segmented();
            _mode.Items = new string[] { L.T("gpu.mode.auto"), L.T("gpu.mode.fixed"), L.T("gpu.mode.curve") };
            _mode.Location = new Point(Theme.S(16), Theme.S(40));
            _mode.Size = new Size(Theme.S(420), Theme.S(34));
            _mode.SelectedIndexChanged += delegate
            {
                if (_sync) return;
                Cfg.Mode = _mode.SelectedIndex == 1 ? FanMode.Manual : _mode.SelectedIndex == 2 ? FanMode.Curve : FanMode.Auto;
                Changed();
                Relayout();
            };
            _tips.SetToolTip(_mode, L.T("gpu.mode.tip"));

            _manualLabel = Theme.Label(L.T("gpu.fixed.label"), Theme.Body, Theme.Muted);
            _manual = new DarkSlider();
            _manual.AccentColor = Theme.GpuColor;
            _manual.Minimum = Core.GpuFan.MinPercent;
            _manual.Maximum = Core.GpuFan.MaxPercent;
            _manualValue = Theme.Label("", Theme.H3, Theme.Text);
            _manual.ValueChanged += delegate { _manualValue.Text = _manual.Value + " %"; };
            _manual.ValueCommitted += delegate
            {
                if (_sync) return;
                Cfg.ManualPercent = _manual.Value;
                Changed();
            };
            _tips.SetToolTip(_manual, L.F("gpu.fixed.tip", Core.GpuFan.MinPercent));

            _curve = new CurveEditor();
            _curve.LineColor = Theme.GpuColor;
            _curve.MinPercent = Core.GpuFan.MinPercent;
            _curve.MaxPercent = Core.GpuFan.MaxPercent;
            _curve.CurveChanged += delegate { if (!_sync) Changed(); };
            _tips.SetToolTip(_curve, L.T("fans.curve.tip"));

            _modeHint = Theme.Label("", Theme.Small, Theme.Faint);
            _modeHint.AutoEllipsis = true;
            _linkCaption = Theme.Label(L.T("gpu.link.caption"), Theme.Caption, Theme.Accent);
            // Zusammenhang mit den übrigen Lüftern: drei Lüfter laut aktivem Profil + GPU-Notfallgrenze, kompakt in zwei Spalten
            _links = new InfoGrid();
            for (int i = 0; i < 3; i++) _links.Add(Theme.FanColors[i], FanEngine.FanNames[i]);
            _links.Add(Theme.Warn, L.T("set.gpuLimit"));
            _safety = Theme.Label(L.F("gpu.safety.short", Core.GpuFan.MinPercent, GpuFanController.EmergencyC), Theme.Tiny, Theme.Faint);
            _safety.AutoEllipsis = true;
            _tips.SetToolTip(_safety, L.F("gpu.hint.safety", Core.GpuFan.MinPercent, GpuFanController.EmergencyC, GpuFanController.ResumeBelowC));
            _right.Controls.AddRange(new Control[] { _optIn, _mode, _modeHint, _manualLabel, _manual, _manualValue, _curve, _linkCaption, _links, _safety });
            UpdateLinkTiles();
            _right.Resize += delegate { Relayout(); };

            Controls.Add(_right);
            Controls.Add(gap);
            Controls.Add(_left);
            Controls.Add(spacer);
            Controls.Add(_banner);

            Bind();
        }

        /// <summary>Zeile „Beschriftung | Wert“ in der linken Karte (Position setzt LayoutLeft).</summary>
        private Label[] InfoRow(string key, string value, Color valueColor)
        {
            Label k = Theme.Label(key, Theme.Small, Theme.Muted);
            Label v = Theme.Label(value, Theme.Small, valueColor);
            _left.Controls.Add(k);
            _left.Controls.Add(v);
            return new Label[] { k, v };
        }

        private static int PlaceRow(Label[] r, int x, int vx, int vw, int y)
        {
            r[0].Location = new Point(x, y);
            r[1].MaximumSize = new Size(vw, 0);
            r[1].Location = new Point(vx, y);
            int h = Math.Max(r[0].GetPreferredSize(Size.Empty).Height, r[1].GetPreferredSize(new Size(vw, 0)).Height);
            return y + h + Theme.S(4);
        }

        /// <summary>Linke Karte unter der Ringanzeige: Tabelle, „Seit Programmstart“, Verlauf bis zum unteren Rand.</summary>
        private void LayoutLeft()
        {
            int x = Theme.S(16), w = Math.Max(Theme.S(100), _left.Width - Theme.S(32));
            _name.MaximumSize = new Size(w, 0);
            _subline.MaximumSize = new Size(w, 0);
            foreach (Label l in new Label[] { _tempCaption, _rpm, _state }) l.MaximumSize = new Size(Math.Max(Theme.S(80), _left.Width - l.Left - Theme.S(16)), 0);
            int keyW = Math.Max(_statTemp[0].PreferredWidth, _statFan[0].PreferredWidth);
            int vx = x + keyW + Theme.S(12);
            int vw = Math.Max(Theme.S(80), _left.Width - vx - Theme.S(16));
            int y = Theme.S(256);
            _statsCaption.Location = new Point(x, y);
            y += _statsCaption.PreferredHeight + Theme.S(6);
            y = PlaceRow(_statTemp, x, vx, vw, y);
            y = PlaceRow(_statFan, x, vx, vw, y);
            y += Theme.S(8);
            int chartH = _left.Height - y - Theme.S(14);
            _chart.Visible = _hasData && chartH >= Theme.S(120); // zu wenig Platz (kleines Fenster): lieber kein gequetschter Verlauf
            if (_chart.Visible) _chart.Bounds = new Rectangle(Theme.S(8), y, _left.Width - Theme.S(16), chartH);
            _noData.Visible = !_hasData;
            _noData.MaximumSize = new Size(w, 0);
            _noData.Location = new Point(x, y + Theme.S(4));
        }

        /// <summary>Alle Eigenschaften der Grafikkarte (lesend beim Start ermittelt) – als Tooltip, damit die Karte ruhig bleibt.</summary>
        private string BuildDetails(GpuFanCaps caps)
        {
            string s = L.T("gpu.info.vendor") + ": " + (caps.Vendor.Length > 0 ? caps.Vendor : "–")
                     + "\n" + L.T("gpu.info.driver") + ": " + (caps.Driver.Length > 0 ? caps.Driver : "–");
            if (caps.CanRead)
            {
                s += "\n" + L.T("gpu.info.fans") + ": " + L.F("gpu.info.fansValue", caps.FanCount, caps.RpmAvailable ? L.T("common.yes") : L.T("common.no"));
                if (caps.MinPercent >= 0) s += "\n" + L.T("gpu.info.range") + ": " + L.F("gpu.info.rangeValue", caps.MinPercent, caps.MaxPercent, Core.GpuFan.MinPercent);
            }
            return s + "\n" + L.T("gpu.info.control") + ": " + (caps.CanWrite ? L.T("gpu.info.controlOk") : L.F("gpu.info.controlNo", caps.Reason));
        }

        /// <summary>Kacheln „Worauf die Lüfter reagieren“: Modus und Temperaturquelle der drei Lüfter laut aktivem Profil
        /// sowie die GPU-Notfallgrenze (nur Einstellungen, kein Hardware-Zugriff).</summary>
        private void UpdateLinkTiles()
        {
            FanProfile p = Core.Settings.WorkingFanProfile;
            for (int i = 0; i < 3; i++)
            {
                FanConfig f = p != null && p.Fans != null && i < p.Fans.Count ? p.Fans[i] : null;
                if (f == null) _links.SetValue(i, "–");
                else if (f.Mode == FanMode.Auto) _links.SetValue(i, "BIOS");
                else if (f.Mode == FanMode.Manual) _links.SetValue(i, f.ManualPercent + " %");
                else if (f.Source == TempSource.Cpu) _links.SetValue(i, "CPU");
                else if (f.Source == TempSource.Gpu) _links.SetValue(i, "GPU");
                else _links.SetValue(i, "CPU + GPU");
            }
            _links.SetValue(3, Core.Settings.GpuLimitC + " °C");
            if (_tipLimit != Core.Settings.GpuLimitC)
            {
                _tipLimit = Core.Settings.GpuLimitC;
                _tips.SetToolTip(_links, L.T("gpu.link.tip") + "\n\n" + L.F("gpu.link.limit", _tipLimit, L.T("set.title") + " › " + L.T("set.card.safety")));
            }
        }

        private int _tipLimit = -1;

        private void Bind()
        {
            _sync = true;
            FanMode m = Cfg.Mode;
            _mode.SetSilently(m == FanMode.Manual ? 1 : m == FanMode.Curve ? 2 : 0);
            _manual.SetSilently(Math.Max(_manual.Minimum, Math.Min(_manual.Maximum, Cfg.ManualPercent)));
            _manualValue.Text = _manual.Value + " %";
            _curve.Points = Cfg.Points;
            _optIn.Checked = Core.Settings.GpuFanExperimental;
            _sync = false;
            _mode.Enabled = Active;
            _manual.Enabled = Active;
            Relayout();
        }

        private void OnOptInChanged()
        {
            if (_sync) return;
            bool on = _optIn.Checked;
            // Rückfrage beim Einschalten – mit „Nicht mehr fragen“ (die Sicherheitsgrenzen gelten unverändert)
            if (on && !Core.Settings.GpuOptInDontAsk)
            {
                bool dontAsk;
                if (!Prompt.YesNo(this, AppInfo.Title, L.F("gpu.optin.confirm", Core.GpuFan.Caps.Name, Core.GpuFan.MinPercent, GpuFanController.EmergencyC),
                                  MessageBoxIcon.Warning, L.T("common.dontAskAgain"), out dontAsk))
                {
                    _sync = true; _optIn.Checked = false; _sync = false;
                    return;
                }
                if (dontAsk) Core.Settings.GpuOptInDontAsk = true;
            }
            Core.Settings.GpuFanExperimental = on;
            // Ausschalten: sofort an den Treiber; beim nächsten Einschalten beginnt es wieder mit „Automatisch“
            if (!on) Cfg.Mode = FanMode.Auto;
            Core.GpuFan.Apply(Cfg);
            Core.GpuFan.Allowed = on;
            Shell.ScheduleSave();
            Shell.ShowStatus(L.T(on ? "gpu.optin.on" : "gpu.optin.off"), on ? Theme.Warn : Theme.Ok);
            Bind();
        }

        /// <summary>
        /// Aufbau der rechten Karte (oben nach unten): Opt-in, Modus, eine kurze Hinweiszeile (Details im Tooltip),
        /// bei „Fest“ der Schieberegler, dann die Kennlinie (wie auf der Lüfterseite immer sichtbar, außerhalb von
        /// „Kennlinie“ inaktiv), unten kompakt „Worauf die Lüfter reagieren“ und eine Sicherheitszeile.
        /// Ohne unterstützte GPU entfällt die Kennlinie; die Übersicht rückt unter den Hinweis.
        /// </summary>
        private void Relayout()
        {
            int w = _right.Width;
            int x = Theme.S(16), cw = Math.Max(Theme.S(150), w - Theme.S(32));
            FanMode m = Cfg.Mode;
            bool manual = m == FanMode.Manual, curve = m == FanMode.Curve;
            int y0 = ModeTop;
            _optIn.MaximumSize = new Size(cw, 0);
            _mode.Location = new Point(x, y0);
            _mode.Width = Math.Max(Theme.S(200), Math.Min(Theme.S(520), cw));

            // Eine Hinweiszeile unter dem Modus; der ausführliche Text steht im Tooltip
            string shortHint, longHint;
            if (!_enabled) { shortHint = L.T("gpu.short.disabled"); longHint = L.F("gpu.hint.disabled", Core.GpuFan.Caps.Reason); }
            else if (!Active) { shortHint = L.T("gpu.short.optin"); longHint = L.T("gpu.hint.optin"); }
            else if (manual) { shortHint = L.F("gpu.short.fixed", Core.GpuFan.MinPercent); longHint = L.F("gpu.hint.fixed", Core.GpuFan.MinPercent, GpuFanController.EmergencyC); }
            else if (curve) { shortHint = L.T("gpu.short.curve"); longHint = L.F("gpu.hint.curve", GpuFanController.EmergencyC); }
            else { shortHint = L.T("gpu.short.auto"); longHint = L.T("gpu.hint.auto"); }
            _modeHint.Text = shortHint;
            _modeHint.AutoSize = false;
            _modeHint.Bounds = new Rectangle(x + Theme.S(2), _mode.Bottom + Theme.S(8), cw, _modeHint.PreferredHeight);
            _tips.SetToolTip(_modeHint, longHint);
            int y = _modeHint.Bottom + Theme.S(10);

            _manualLabel.Visible = _manual.Visible = _manualValue.Visible = manual;
            if (manual)
            {
                _manualLabel.Location = new Point(x, y + Theme.S(4));
                int lw = _manualLabel.PreferredWidth + Theme.S(16);
                _manual.Bounds = new Rectangle(x + lw, y, Math.Max(Theme.S(80), cw - lw - Theme.S(64)), Theme.S(28));
                _manualValue.Location = new Point(w - Theme.S(16) - Theme.S(52), y + Theme.S(3));
                y += Theme.S(42);
            }

            // Unterer Block: Sicherheitszeile ganz unten, darüber die Übersicht
            _links.Columns = cw >= Theme.S(380) ? 2 : 1;
            int gridH = _links.PreferredHeightFor(_links.Count);
            _safety.AutoSize = false;
            _safety.Bounds = new Rectangle(x, _right.Height - Theme.S(16) - _safety.PreferredHeight, cw, _safety.PreferredHeight);
            _safety.Visible = _enabled; // ohne steuerbare GPU gibt es nichts abzusichern
            int blockH = _linkCaption.PreferredHeight + Theme.S(6) + gridH;
            int blockTop = _safety.Top - Theme.S(14) - blockH;

            _curve.Visible = _enabled;
            _curve.Active = curve && Active;
            if (_enabled)
            {
                _curve.Bounds = new Rectangle(Theme.S(8), y, Math.Max(Theme.S(150), w - Theme.S(16)), Math.Max(Theme.S(120), blockTop - Theme.S(14) - y));
                blockTop = Math.Max(blockTop, _curve.Bottom + Theme.S(14));
            }
            else blockTop = y + Theme.S(8); // keine Kennlinie: Übersicht direkt unter dem Hinweis
            _linkCaption.Location = new Point(x, blockTop);
            _links.Bounds = new Rectangle(x, _linkCaption.Bottom + Theme.S(6), cw, gridH);
            _links.Invalidate();
            bool linkFits = _links.Bottom <= _safety.Top - Theme.S(6);
            _linkCaption.Visible = _links.Visible = linkFits;
        }

        private void Changed()
        {
            Cfg.Normalize(GpuFanController.MinManualPercent);
            Core.GpuFan.Apply(Cfg);
            Shell.ScheduleSave();
            FanMode m = Cfg.Mode;
            Shell.ShowStatus(m == FanMode.Auto ? L.T("gpu.status.auto")
                : m == FanMode.Manual ? L.F("gpu.status.fixed", Cfg.ManualPercent)
                : L.T("gpu.status.curve"), Theme.Ok);
        }

        /// <summary>Von außen (Tray): GPU-Lüfter an die Treiber-Automatik.</summary>
        public void SetAuto()
        {
            Cfg.Mode = FanMode.Auto;
            Bind();
            Changed();
        }

        /// <summary>Nur für --render-ui: einen Modus anzeigen, ohne ihn zu speichern.</summary>
        public void PreviewMode(FanMode m, bool optedIn)
        {
            Core.Settings.GpuFanExperimental = optedIn;
            Cfg.Mode = m;
            Bind();
        }

        public override void OnTelemetry(FanTelemetry ft)
        {
            // Verlauf und Werte seit Programmstart auch sammeln, solange die Seite nicht sichtbar ist (nur vorhandene Messwerte)
            GpuFanTelemetry t = Core.GpuFan.GetTelemetry();
            int temp = t.Temp > 0 ? t.Temp : ft.Sensors.GpuTemp;
            int rpm0 = t.Rpm.Length > 0 ? t.Rpm[0] : -1;
            int pct0 = t.Percent.Length > 0 ? t.Percent[0] : -1;
            if (temp > 0) { _tMin = Math.Min(_tMin, temp); _tMax = Math.Max(_tMax, temp); }
            _rpmMax = Math.Max(_rpmMax, rpm0);
            _pctMax = Math.Max(_pctMax, pct0);
            ChartSample cs = new ChartSample();
            cs.Gpu = temp; cs.R1 = rpm0; cs.R2 = cs.R3 = -1;
            _chart.Add(cs);
            if (!_hasData && temp > 0) { _hasData = true; LayoutLeft(); }
            if (!Visible) return;

            if (_chart.Minutes != Core.Settings.ChartMinutes) _chart.Minutes = Core.Settings.ChartMinutes;
            _statTemp[1].Text = _tMax > 0 ? L.F("gpu.stats.tempValue", _tMin, _tMax) : "–";
            string fan = _rpmMax >= 0 ? L.F("unit.rpmN", _rpmMax.ToString(CultureInfo.CurrentCulture)) : "";
            if (_pctMax >= 0) fan += (fan.Length > 0 ? " · " : "") + _pctMax + " %";
            _statFan[1].Text = fan.Length > 0 ? fan : "–";
            UpdateLinkTiles();
            _temp.Text = temp > 0 ? temp + " °C" : "– °C";
            _temp.ForeColor = temp >= GpuFanController.EmergencyC ? Theme.Danger : temp >= GpuFanController.ResumeBelowC ? Theme.Warn : Theme.Text;
            int pct = t.Percent.Length > 0 ? t.Percent[0] : -1;
            _gauge.Enabled = pct >= 0;
            _gauge.Percent = Math.Max(0, pct);
            string rpm = "";
            for (int i = 0; i < t.RpmShown.Length; i++) // 5-s-Mittel (nur Anzeige); Verlauf und „höchstens“ zeigen Rohwerte
                if (t.RpmShown[i] >= 0) rpm += (rpm.Length > 0 ? " · " : "") + t.RpmShown[i].ToString(CultureInfo.CurrentCulture);
            string pcts = "";
            for (int i = 0; i < t.Percent.Length; i++)
                if (t.Percent[i] >= 0) pcts += (pcts.Length > 0 ? " · " : "") + t.Percent[i] + " %";
            _rpm.Text = rpm.Length > 0 ? L.F("gpu.rpm", rpm) + (t.Percent.Length > 1 ? "  (" + pcts + ")" : "") : (pcts.Length > 0 ? pcts : "–");
            if (!Core.GpuFan.Caps.CanRead) { _state.Text = L.T("gpu.state.noread"); _state.ForeColor = Theme.Muted; }
            else if (t.Emergency) { _state.Text = L.F("gpu.state.emergency", GpuFanController.EmergencyC); _state.ForeColor = Theme.Danger; }
            else if (t.WriteFailed) { _state.Text = L.T("gpu.state.writeFailed"); _state.ForeColor = Theme.Warn; }
            else if (t.Suspended) { _state.Text = L.T("gpu.state.standby"); _state.ForeColor = Theme.Muted; }
            else if (t.Controlled && t.Mode == FanMode.Manual) { _state.Text = L.F("gpu.state.fixed", t.TargetPercent); _state.ForeColor = Theme.Ok; }
            else if (t.Controlled && t.Mode == FanMode.Curve) { _state.Text = L.F("gpu.state.curve", t.TargetPercent); _state.ForeColor = Theme.Ok; }
            else { _state.Text = L.T("gpu.state.auto"); _state.ForeColor = Theme.Muted; }

            if (Cfg.Mode == FanMode.Curve) _curve.SetLive(temp, t.Controlled && !t.Emergency ? t.TargetPercent : -1);
            else _curve.SetLive(temp, -1);
        }
    }
}
