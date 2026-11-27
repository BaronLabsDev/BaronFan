using System;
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
        private readonly Label _name, _temp, _tempCaption, _rpm, _state, _details;
        private readonly FanGauge _gauge;
        private readonly Segmented _mode;
        private readonly Label _manualLabel, _manualValue, _hint;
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
            _gauge = new FanGauge();
            _gauge.RingColor = Theme.GpuColor;
            _gauge.Caption = L.T("gpu.gauge");
            _gauge.Bounds = new Rectangle(Theme.S(10), Theme.S(72), Theme.S(150), Theme.S(150));
            _temp = Theme.Label("– °C", Theme.Huge, Theme.Text);
            _temp.Location = new Point(Theme.S(172), Theme.S(84));
            _tempCaption = Theme.Label(L.T("gpu.tempCaption"), Theme.Small, Theme.Muted);
            _tempCaption.Location = new Point(Theme.S(176), Theme.S(132));
            _rpm = Theme.Label("", Theme.H3, Theme.Text);
            _rpm.Location = new Point(Theme.S(176), Theme.S(158));
            _state = Theme.Label("", Theme.Small, Theme.Muted);
            _state.Location = new Point(Theme.S(176), Theme.S(186));
            _details = Theme.Label("", Theme.Small, Theme.Faint);
            _details.Location = new Point(Theme.S(16), Theme.S(240));
            _details.Text = BuildDetails(caps);
            _left.Controls.AddRange(new Control[] { _name, _gauge, _temp, _tempCaption, _rpm, _state, _details });
            _left.Resize += delegate
            {
                int w = _left.Width - Theme.S(32);
                _details.MaximumSize = new Size(w, 0);
                _name.MaximumSize = new Size(w, 0);
                foreach (Label l in new Label[] { _tempCaption, _rpm, _state }) l.MaximumSize = new Size(Math.Max(Theme.S(80), _left.Width - l.Left - Theme.S(16)), 0);
            };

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

            _hint = Theme.Label("", Theme.Small, Theme.Faint);
            _right.Controls.AddRange(new Control[] { _optIn, _mode,_manualLabel, _manual, _manualValue, _curve, _hint });
            _right.Resize += delegate { Relayout(); };

            Controls.Add(_right);
            Controls.Add(gap);
            Controls.Add(_left);
            Controls.Add(spacer);
            Controls.Add(_banner);

            Bind();
        }

        private string BuildDetails(GpuFanCaps caps)
        {
            string s = L.F("gpu.details.vendor", caps.Vendor.Length > 0 ? caps.Vendor : "–", caps.Driver.Length > 0 ? caps.Driver : "–");
            if (caps.CanRead)
            {
                s += "\n" + L.F("gpu.details.fans", caps.FanCount, caps.RpmAvailable ? L.T("common.yes") : L.T("common.no"));
                if (caps.MinPercent >= 0) s += "\n" + L.F("gpu.details.range", caps.MinPercent, caps.MaxPercent, Core.GpuFan.MinPercent);
            }
            s += "\n" + (caps.CanWrite ? L.T("gpu.details.writeOk") : L.F("gpu.details.writeNo", caps.Reason));
            return s;
        }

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
            if (on && !Prompt.YesNo(this, AppInfo.Title, L.F("gpu.optin.confirm", Core.GpuFan.Caps.Name, Core.GpuFan.MinPercent, GpuFanController.EmergencyC), MessageBoxIcon.Warning))
            {
                _sync = true; _optIn.Checked = false; _sync = false;
                return;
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

        private void Relayout()
        {
            int w = _right.Width;
            FanMode m = Cfg.Mode;
            bool manual = m == FanMode.Manual, curve = m == FanMode.Curve;
            int y0 = ModeTop;
            _optIn.MaximumSize = new Size(Math.Max(Theme.S(100), w - Theme.S(32)), 0);
            _mode.Location = new Point(Theme.S(16), y0);
            _mode.Width = Math.Max(Theme.S(200), Math.Min(Theme.S(520), w - Theme.S(32)));
            _manualLabel.Visible = _manual.Visible = _manualValue.Visible = manual;
            _manualLabel.Location = new Point(Theme.S(16), y0 + Theme.S(58));
            int lw = _manualLabel.PreferredWidth + Theme.S(16);
            _manual.Bounds = new Rectangle(Theme.S(16) + lw, y0 + Theme.S(54), Math.Max(Theme.S(80), w - Theme.S(32) - lw - Theme.S(64)), Theme.S(28));
            _manualValue.Location = new Point(w - Theme.S(16) - Theme.S(52), y0 + Theme.S(57));

            _hint.MaximumSize = new Size(Math.Max(Theme.S(100), w - Theme.S(32)), 0);
            _hint.Text = !_enabled ? L.F("gpu.hint.disabled", Core.GpuFan.Caps.Reason)
                : !Active ? L.T("gpu.hint.optin")
                : manual ? L.F("gpu.hint.fixed", Core.GpuFan.MinPercent, GpuFanController.EmergencyC)
                : curve ? L.F("gpu.hint.curve", GpuFanController.EmergencyC)
                : L.T("gpu.hint.auto");
            _hint.Text += "\n\n" + L.F("gpu.hint.safety", Core.GpuFan.MinPercent, GpuFanController.EmergencyC, GpuFanController.ResumeBelowC);
            _hint.Location = new Point(Theme.S(16), _right.Height - _hint.PreferredHeight - Theme.S(18));

            _curve.Visible = curve;
            _curve.Active = curve && Active;
            int top = y0 + Theme.S(50);
            _curve.Bounds = new Rectangle(Theme.S(8), top, Math.Max(Theme.S(150), w - Theme.S(16)), Math.Max(Theme.S(120), _hint.Top - top - Theme.S(10)));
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
            if (!Visible) return;
            GpuFanTelemetry t = Core.GpuFan.GetTelemetry();
            int temp = t.Temp > 0 ? t.Temp : ft.Sensors.GpuTemp;
            _temp.Text = temp > 0 ? temp + " °C" : "– °C";
            _temp.ForeColor = temp >= GpuFanController.EmergencyC ? Theme.Danger : temp >= GpuFanController.ResumeBelowC ? Theme.Warn : Theme.Text;
            int pct = t.Percent.Length > 0 ? t.Percent[0] : -1;
            _gauge.Enabled = pct >= 0;
            _gauge.Percent = Math.Max(0, pct);
            string rpm = "";
            for (int i = 0; i < t.Rpm.Length; i++)
                if (t.Rpm[i] >= 0) rpm += (rpm.Length > 0 ? " · " : "") + t.Rpm[i].ToString(CultureInfo.CurrentCulture);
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
