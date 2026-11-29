using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Text;
using System.Windows.Forms;

namespace BaronFan
{
    public sealed class MonitorPage : PageBase
    {
        private readonly StatTile _cpu, _gpu, _sys, _ctl, _f1, _f2, _f3, _gpuFan;
        private readonly LiveChart _chart;
        private readonly Segmented _range;
        private int _minCpu = int.MaxValue, _maxCpu = int.MinValue, _minGpu = int.MaxValue, _maxGpu = int.MinValue;

        public MonitorPage(AppCore core, MainForm shell) : base(core, shell)
        {
            Title = L.T("mon.title");
            Subtitle = L.T("mon.subtitle");

            FlowLayoutPanel tiles = new FlowLayoutPanel();
            tiles.Dock = DockStyle.Top;
            tiles.Height = Theme.S(216);
            tiles.AutoSize = true; // Höhe folgt der Anzahl Zeilen (je nach Fensterbreite)
            tiles.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            tiles.WrapContents = true;
            tiles.BackColor = Theme.Bg;
            tiles.Padding = new Padding(0, Theme.S(4), 0, 0);
            // Reihe 1: Temperaturen + Regelung, Reihe 2: Lüfter. Jeder physische Lüfter nur einmal (Chip und Acer-Firmware
            // melden dieselben: CPU = Firmware #2, Front = #4, Heck = #5). Der Netzteil-Lüfter hängt nicht am Lüfterchip und
            // wird nicht mehr angezeigt; an seiner Stelle der GPU-Lüfter (Werte, die der GPU-Lüfter-Thread ohnehin liest).
            _cpu = Tile(tiles, L.T("mon.tile.cpuTemp"), Theme.CpuColor);
            _gpu = Tile(tiles, L.T("mon.tile.gpuTemp"), Theme.GpuColor);
            _sys = Tile(tiles, L.T("mon.tile.sysTemp"), Theme.SysColor);
            _ctl = Tile(tiles, L.T("mon.tile.control"), Theme.Accent);
            _f1 = Tile(tiles, L.T("mon.tile.cpuFan"), Theme.FanColors[0]);
            _f2 = Tile(tiles, L.T("mon.tile.frontFan"), Theme.FanColors[1]);
            _f3 = Tile(tiles, L.T("mon.tile.rearFan"), Theme.FanColors[2]);
            _gpuFan = Tile(tiles, L.T("mon.tile.gpuFan"), Theme.GpuColor);
            // 4 Kacheln je Reihe, Breite folgt dem Fenster
            Resize += delegate
            {
                int avail = ClientSize.Width - Padding.Horizontal - Theme.S(2);
                int w = Math.Max(Theme.S(170), avail / 4 - Theme.S(12));
                foreach (Control c in tiles.Controls) c.Width = w;
            };

            Card chartCard = new Card();
            chartCard.Dock = DockStyle.Fill;
            chartCard.Caption = L.T("mon.history");
            _chart = new LiveChart();
            _chart.Minutes = Core.Settings.ChartMinutes;
            _chart.Selectable = true;
            _chart.Hidden = Core.Settings.ChartHidden;
            _chart.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            _chart.SeriesChanged += delegate
            {
                Core.Settings.ChartHidden = _chart.Hidden;
                Shell.ScheduleSave();
            };
            // kleiner Hinweis neben der Zeitraum-Auswahl (statt Tooltip über dem ganzen Diagramm)
            Label toggleHint = Theme.Label(L.T("chart.toggle.hint"), Theme.Tiny, Theme.Faint);
            toggleHint.BackColor = Theme.Surface;
            _range = new Segmented();
            _range.Items = new string[] { "1 min", "5 min", "15 min" };
            _range.SetSilently(Core.Settings.ChartMinutes == 1 ? 0 : Core.Settings.ChartMinutes == 15 ? 2 : 1);
            _range.Size = new Size(Theme.S(210), Theme.S(28));
            _range.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _range.SelectedIndexChanged += delegate
            {
                int m = _range.SelectedIndex == 0 ? 1 : _range.SelectedIndex == 2 ? 15 : 5;
                _chart.Minutes = m;
                Core.Settings.ChartMinutes = m;
                Shell.ScheduleSave();
            };
            chartCard.Controls.Add(_chart);
            chartCard.Controls.Add(_range);
            chartCard.Controls.Add(toggleHint);
            toggleHint.BringToFront();
            chartCard.Resize += delegate
            {
                _range.Location = new Point(chartCard.Width - _range.Width - Theme.S(14), Theme.S(8));
                toggleHint.Location = new Point(_range.Left - toggleHint.PreferredWidth - Theme.S(12), _range.Top + (_range.Height - toggleHint.PreferredHeight) / 2);
                _chart.Bounds = new Rectangle(Theme.S(8), Theme.S(40), chartCard.Width - Theme.S(16), chartCard.Height - Theme.S(48));
            };

            Controls.Add(chartCard);
            Controls.Add(tiles);
        }

        private static StatTile Tile(Control parent, string title, Color c)
        {
            StatTile t = new StatTile();
            t.Title = title;
            t.AccentColor = c;
            parent.Controls.Add(t);
            return t;
        }

        private static string Rpm(int v) { return v >= 0 ? L.F("unit.rpmN", v.ToString(CultureInfo.CurrentCulture)) : "–"; }
        private static string Temp(int v) { return v > 0 ? v + " °C" : "–"; }

        public override void OnTelemetry(FanTelemetry t)
        {
            SensorSnapshot s = t.Sensors;
            // CPU: Kerntemperatur anzeigen, wenn die CPU sie liefert; der Regelwert (Mainboard-Sensor) steht darunter
            int cpuShown = s.CpuShown, core = s.CpuCoreNow;
            ChartSample cs = new ChartSample();
            cs.Cpu = cpuShown; cs.Gpu = s.GpuTemp; cs.Sys = s.SysTemp;
            cs.R1 = t.HardwareReady ? t.Rpm[0] : s.CpuFanRpm;
            cs.R2 = t.HardwareReady ? t.Rpm[1] : s.SysFan1Rpm;
            cs.R3 = t.HardwareReady ? t.Rpm[2] : s.SysFan2Rpm;
            _chart.Add(cs);

            if (cpuShown > 0) { _minCpu = Math.Min(_minCpu, cpuShown); _maxCpu = Math.Max(_maxCpu, cpuShown); }
            if (s.GpuTemp > 0) { _minGpu = Math.Min(_minGpu, s.GpuTemp); _maxGpu = Math.Max(_maxGpu, s.GpuTemp); }
            if (!Visible) return;

            string cpuSub;
            if (core > 0) cpuSub = L.F("mon.cpu.coreSub", _maxCpu, s.CpuTemp > 0 ? s.CpuTemp.ToString() : "–");
            else cpuSub = _maxCpu > 0 ? "min " + _minCpu + " · max " + _maxCpu + " °C" : L.T(Core.Sensors.CpuFromMsr ? "mon.src.cpu" : "mon.src.firmware");
            _cpu.Set(Temp(cpuShown), cpuSub);
            _gpu.Set(Temp(s.GpuTemp), _maxGpu > 0 ? "min " + _minGpu + " · max " + _maxGpu + " °C" : Core.Gpu.Status);
            _sys.Set(Temp(s.SysTemp), L.T(Core.Sensors.SysTempPaused ? "mon.pausedFw" : "mon.src.board"));
            int[] firmware = new int[] { s.CpuFanRpm, s.SysFan1Rpm, s.SysFan2Rpm };
            for (int i = 0; i < 3; i++)
            {
                StatTile tile = i == 0 ? _f1 : i == 1 ? _f2 : _f3;
                if (t.HardwareReady && t.RpmStale[i])
                    tile.Set(Rpm(t.Rpm[i]) + " ⚠", L.T("mon.frozen"));
                else if (t.HardwareReady)
                    tile.Set(Rpm(t.Rpm[i]), string.Format(CultureInfo.CurrentCulture, "PWM {0} % · {1}", (int)Math.Round(t.Duty[i] * 100.0 / 255.0),
                        t.Modes[i] == FanMode.Auto ? "BIOS" : t.Modes[i] == FanMode.Curve ? L.T("fans.mode.curve") : L.T("fans.mode.manual")));
                else tile.Set(Rpm(firmware[i]), L.T("mon.firmwareOnly"));
            }
            SetControlTile(t);
            SetGpuFanTile();
        }

        private static string ModeShort(FanMode m)
        {
            return m == FanMode.Auto ? "BIOS" : m == FanMode.Curve ? L.T("fans.mode.curve") : L.T("fans.mode.manual");
        }

        /// <summary>Regelung: aktives Lüfterprofil und Modus der drei Lüfter (nur Anzeige aus Einstellungen und Telemetrie).</summary>
        private void SetControlTile(FanTelemetry t)
        {
            if (t.SafetyActive) { _ctl.Set(L.T("mon.ctl.emergency"), t.SafetyReason); return; }
            if (!t.HardwareReady) { _ctl.Set("BIOS", L.T("mon.ctl.unavailable")); return; }
            if (t.Suspended) { _ctl.Set("BIOS", L.T("mon.ctl.standby")); return; }
            string name = Core.Settings.ActiveFanProfile;
            string value = string.IsNullOrEmpty(name) ? L.T("mon.ctl.custom") : L.ProfileName(name);
            string modes = t.Modes[0] == t.Modes[1] && t.Modes[1] == t.Modes[2]
                ? L.F("mon.ctl.allModes", ModeShort(t.Modes[0]))
                : ModeShort(t.Modes[0]) + " · " + ModeShort(t.Modes[1]) + " · " + ModeShort(t.Modes[2]);
            if (Core.Settings.QuietMode) modes += " · " + L.T("mon.ctl.quiet");
            _ctl.Set(value, modes);
        }

        /// <summary>GPU-Lüfter: letzter Stand des GPU-Lüfter-Threads (kein zusätzlicher Treiberaufruf).</summary>
        private void SetGpuFanTile()
        {
            GpuFanCaps caps = Core.GpuFan.Caps;
            if (!caps.CanRead)
            {
                _gpuFan.Set("–", L.T("gpu.state.noread")); // Grund steht auf der GPU-Seite (Kachel bleibt kurz)
                return;
            }
            GpuFanTelemetry g = Core.GpuFan.GetTelemetry();
            int rpm = g.RpmShown.Length > 0 ? g.RpmShown[0] : -1; // 5-s-Mittel (nur Anzeige)
            int pct = g.Percent.Length > 0 ? g.Percent[0] : -1;
            string value = rpm >= 0 ? Rpm(rpm) : pct >= 0 ? pct + " %" : "–";
            string state = g.Emergency ? L.F("mon.gpuFan.emergency", GpuFanController.EmergencyC)
                : g.Suspended ? L.T("mon.ctl.standby")
                : g.Controlled && g.Mode == FanMode.Manual ? L.T("mon.gpuFan.fixed")
                : g.Controlled && g.Mode == FanMode.Curve ? L.T("fans.mode.curve")
                : L.T("mon.gpuFan.driver");
            _gpuFan.Set(value, rpm >= 0 && pct >= 0 ? pct + " % · " + state : state);
        }
    }

    public sealed class SettingsPage : PageBase
    {
        private readonly CheckBox _autostart, _minTray, _closeTray, _notify, _autoResume;
        private readonly Label _autostartHint;
        private readonly CheckBox _experimental;
        private readonly DarkNumeric _cpuLimit, _gpuLimit, _watchdog, _ledDelay;
        private readonly Label _info;
        private bool _sync;

        public SettingsPage(AppCore core, MainForm shell) : base(core, shell)
        {
            Title = L.T("set.title");
            Subtitle = L.T("set.subtitle");
            AutoScroll = true;
            Theme.DarkScrollbars(this);

            TableLayoutPanel grid = new TableLayoutPanel();
            grid.Dock = DockStyle.Top; // Seite scrollt, wenn das Fenster kleiner ist
            grid.ColumnCount = 2;
            grid.RowCount = 4;
            grid.BackColor = Theme.Bg;
            grid.Padding = new Padding(0, Theme.S(8), 0, 0);
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.S(262)));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.S(296)));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.S(170)));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.S(310)));
            grid.Height = Theme.S(8) + Theme.S(262) + Theme.S(296) + Theme.S(170) + Theme.S(310);
            Controls.Add(grid);
            _grid = grid;

            // --- Start & Hintergrund ---
            Card start = MakeCard(L.T("set.card.start"));
            int y = Theme.S(42);
            _autostart = AddCheck(start, L.T("set.autostart"), false, ref y);
            y += Theme.S(12); // Platz für den Hinweis darunter
            _minTray = AddCheck(start, L.T("set.minTray"), Core.Settings.MinimizeToTray, ref y);
            _closeTray = AddCheck(start, L.T("set.closeTray"), Core.Settings.CloseToTray, ref y);
            _notify = AddCheck(start, L.T("set.notify"), Core.Settings.TrayNotifications, ref y);
            _ledDelay = AddNumber(start, L.T("set.ledDelay"), 0, 120, Core.Settings.LightingStartDelaySeconds, "s", ref y);
            AddLanguageRow(start, ref y);
            _autostart.CheckedChanged += OnAutostartChanged;
            _autostartHint = Theme.Label(L.T("set.autostart.hint"), Theme.Tiny, Theme.Warn);
            _autostartHint.Location = new Point(Theme.S(34), Theme.S(42) + Theme.S(24));
            _autostartHint.Visible = false;
            start.Controls.Add(_autostartHint);
            _minTray.CheckedChanged += delegate { Core.Settings.MinimizeToTray = _minTray.Checked; Shell.ScheduleSave(); };
            _closeTray.CheckedChanged += delegate { Core.Settings.CloseToTray = _closeTray.Checked; Shell.ScheduleSave(); };
            _notify.CheckedChanged += delegate { Core.Settings.TrayNotifications = _notify.Checked; Shell.ScheduleSave(); };
            _ledDelay.ValueChanged += delegate { Core.Settings.LightingStartDelaySeconds = (int)_ledDelay.Value; Shell.ScheduleSave(); };
            grid.Controls.Add(start, 0, 0);

            // --- Sicherheit ---
            Card safety = MakeCard(L.T("set.card.safety"));
            y = Theme.S(42);
            _cpuLimit = AddNumber(safety, L.T("set.cpuLimit"), 50, 100, Core.Settings.CpuLimitC, "°C", ref y);
            _gpuLimit = AddNumber(safety, L.T("set.gpuLimit"), 50, 95, Core.Settings.GpuLimitC, "°C", ref y);
            _watchdog = AddNumber(safety, L.T("set.watchdog"), 3, 30, Core.Settings.WatchdogSeconds, "s", ref y);
            _autoResume = AddCheck(safety, L.T("set.autoResume"), Core.Settings.AutoResumeAfterCooldown, ref y);
            Label expl = Theme.Label(L.T("set.safety.expl"), Theme.Small, Theme.Faint);
            expl.Location = new Point(Theme.S(16), y + Theme.S(2));
            expl.MaximumSize = new Size(Theme.S(440), 0);
            safety.Controls.Add(expl);
            EventHandler limits = delegate
            {
                if (_sync) return;
                Core.Settings.CpuLimitC = (int)_cpuLimit.Value;
                Core.Settings.GpuLimitC = (int)_gpuLimit.Value;
                Core.Settings.WatchdogSeconds = (int)_watchdog.Value;
                Core.Settings.AutoResumeAfterCooldown = _autoResume.Checked;
                Core.ApplyLimits();
                Shell.ScheduleSave();
            };
            _cpuLimit.ValueChanged += limits;
            _gpuLimit.ValueChanged += limits;
            _watchdog.ValueChanged += limits;
            _autoResume.CheckedChanged += limits;
            grid.Controls.Add(safety, 1, 0);

            // Experimentelle Lüftersteuerung nur auf nicht geprüften Modellen anbieten
            if (!Core.Model.FanControlVerified && Core.Model.IsAcer)
            {
                y += Theme.S(40);
                _experimental = AddCheck(safety, L.T("set.experimental"), Core.Settings.AllowExperimentalFanControl, ref y);
                _experimental.ForeColor = Theme.Warn;
                _experimental.CheckedChanged += delegate
                {
                    if (_sync) return;
                    if (_experimental.Checked && !Prompt.YesNo(this, AppInfo.Title, L.F("set.experimental.confirm", Core.Model.Model), MessageBoxIcon.Warning))
                    {
                        _sync = true; _experimental.Checked = false; _sync = false;
                        return;
                    }
                    Core.Settings.AllowExperimentalFanControl = _experimental.Checked;
                    if (_experimental.Checked)
                    {
                        // ungeprüftes Modell: vorsichtige Höchstgrenze wie nach dem Lüftertest
                        for (int i = 0; i < Core.Settings.FanMaxPercent.Count; i++)
                            Core.Settings.FanMaxPercent[i] = Math.Min(Core.Settings.FanMaxPercent[i], CompatScanner.UnknownModelMaxPercent);
                        Core.ApplyLimits();
                    }
                    Shell.ScheduleSave();
                    Shell.ShowStatus(L.F("set.experimental.status", CompatScanner.UnknownModelMaxPercent), Theme.Warn);
                };
                PlaceBelow(_experimental, expl, Theme.S(14));
            }

            BuildQuietCard(grid);
            BuildLimitsCard(grid);

            // --- Info, Diagnose & Unterstützung ---
            BuildCompatCard(grid);

            Card diag = MakeCard(L.T("set.card.diag"));
            grid.Controls.Add(diag, 0, 3);
            grid.SetColumnSpan(diag, 2);

            Button save = Theme.Button(L.T("set.diag.save"), true);
            save.Click += delegate { SaveReport(); };
            Button copy = Theme.Button(L.T("common.copy"), false);
            copy.Click += delegate
            {
                try
                {
                    Clipboard.SetText(BuildReport());
                    Shell.ShowStatus(L.T("set.diag.copied"), Theme.Ok);
                }
                catch (Exception ex) { Shell.ShowStatus(L.F("set.diag.copyFailed", ex.Message), Theme.Warn); }
            };
            Button issue = Theme.Button(L.T("set.diag.issue"), false);
            issue.Click += delegate { Web.Open(AppInfo.IssuesUrl); };
            Button logs = Theme.Button(L.T("set.diag.logs"), false);
            logs.Click += delegate { OpenFolder(AppPaths.LogsDir); };
            Button data = Theme.Button(L.T("set.diag.data"), false);
            data.Click += delegate { OpenFolder(AppPaths.DataDir); };
            FlowLayoutPanel row1 = PlaceRow(diag, Theme.S(40), save, copy, issue, logs, data);

            Button project = Theme.Button(L.T("set.diag.project"), false);
            project.Click += delegate { Web.Open(AppInfo.ProjectUrl); };
            Button donate = Theme.Button(L.T("set.diag.donate"), true);
            donate.Click += delegate { Web.Open(AppInfo.DonateUrl); };
            donate.Visible = !string.IsNullOrEmpty(AppInfo.DonateUrl);
            Button licenses = Theme.Button(L.T("set.diag.licenses"), false);
            licenses.Click += delegate { ShowLicenses(); };
            Button uninstall = Theme.Button(L.T("set.diag.uninstall"), false);
            uninstall.Click += delegate
            {
                if (!SelfInstaller.IsInstalled) { Shell.ShowStatus(L.T("set.diag.notInstalled"), Theme.Muted); return; }
                try { Process.Start(SelfInstaller.InstalledExe, "--uninstall"); }
                catch (Exception ex) { Shell.ShowStatus(L.F("set.diag.uninstallFailed", ex.Message), Theme.Warn); }
            };
            FlowLayoutPanel row2 = donate.Visible ? PlaceRow(diag, Theme.S(80), project, donate, licenses, uninstall)
                                                  : PlaceRow(diag, Theme.S(80), project, licenses, uninstall);
            PlaceBelow(row2, row1, 0);

            _info = Theme.Label("", Theme.Mono, Theme.Muted);
            _info.Location = new Point(Theme.S(16), Theme.S(124));
            diag.Controls.Add(_info);
            PlaceBelow(_info, row2, Theme.S(4));
            Label disclaimer = Theme.Label(AppInfo.Disclaimer, Theme.Tiny, Theme.Faint);
            disclaimer.Location = new Point(Theme.S(16), Theme.S(124));
            diag.Controls.Add(disclaimer);
            PlaceBelow(disclaimer, _info, Theme.S(10));

            // Höhe jeder Kartenzeile folgt dem Inhalt (Textumbruch je nach Fensterbreite und Sprache)
            foreach (Control c in grid.Controls) c.Resize += delegate { ReflowCards(); };
        }

        // ---------------- Karten-Layout: Textumbruch + Höhe nach Inhalt ----------------

        private readonly System.Collections.Generic.List<Control[]> _below = new System.Collections.Generic.List<Control[]>();
        private readonly System.Collections.Generic.Dictionary<Control, int> _belowGap = new System.Collections.Generic.Dictionary<Control, int>();
        private bool _reflowing;

        /// <summary>Hält <paramref name="c"/> immer mit Abstand unter <paramref name="anchor"/> (auch wenn dessen Text umbricht).</summary>
        private void PlaceBelow(Control c, Control anchor, int gap)
        {
            _below.Add(new Control[] { c, anchor });
            _belowGap[c] = gap;
        }

        /// <summary>
        /// Begrenzt alle Beschriftungen auf die Kartenbreite (Umbruch statt Überlauf nach rechts) und setzt jede
        /// Rasterzeile so hoch wie ihr Inhalt plus einheitlichem Innenabstand unten – nichts wird abgeschnitten.
        /// </summary>
        private void ReflowCards()
        {
            TableLayoutPanel grid = _grid;
            if (grid == null || _reflowing) return;
            _reflowing = true;
            try
            {
                int pad = Theme.S(18); // Innenabstand unten, wie oben/links (Card.Padding 16 + Kante)
                int[] need = new int[grid.RowCount];
                foreach (Control c in grid.Controls)
                {
                    Card card = c as Card;
                    if (card == null || card.Width < Theme.S(100)) continue;
                    foreach (Control ch in card.Controls)
                    {
                        if (!(ch is Label || ch is FlowLayoutPanel) || !ch.AutoSize) continue;
                        int maxW = Math.Max(Theme.S(80), card.Width - ch.Left - Theme.S(16));
                        if (ch.MaximumSize.Width != maxW) ch.MaximumSize = new Size(maxW, 0);
                    }
                    foreach (Control[] pair in _below)
                        if (pair[0].Parent == card) pair[0].Top = pair[1].Bottom + _belowGap[pair[0]];
                    int bottom = 0;
                    foreach (Control ch in card.Controls) bottom = Math.Max(bottom, ch.Bottom);
                    int row = grid.GetRow(card);
                    if (row >= 0 && row < need.Length) need[row] = Math.Max(need[row], bottom + pad + card.Margin.Vertical);
                }
                int total = grid.Padding.Vertical;
                for (int r = 0; r < need.Length; r++)
                {
                    if (need[r] <= 0) need[r] = (int)grid.RowStyles[r].Height;
                    if (Math.Abs(grid.RowStyles[r].Height - need[r]) > 0.5f) grid.RowStyles[r].Height = need[r];
                    total += need[r];
                }
                if (grid.Height != total) grid.Height = total;
            }
            finally { _reflowing = false; }
        }

        // ---------------- Geräteerkennung ----------------

        private Label _compatStatus;
        private Button _compatTest;

        private void BuildCompatCard(TableLayoutPanel grid)
        {
            Card c = MakeCard(L.T("set.card.compat"));
            grid.Controls.Add(c, 0, 2);
            grid.SetColumnSpan(c, 2);
            ModelInfo m = Core.Model;
            string state = m.FanControlVerified
                ? (ModelInfo.IsBuiltInVerified(m.Model) ? L.T("compat.state.verified")
                   : ModelInfo.IsReported(m.Model) ? L.T("compat.state.reported") : L.T("compat.state.byTest"))
                : (Core.Fans.HardwareReady ? L.T("compat.state.experimental") : L.T("compat.state.locked"));
            _compatStatus = Theme.Label(m.ShortName + ": " + state, Theme.Body, m.FanControlVerified ? Theme.Ok : Theme.Text);
            _compatStatus.Location = new Point(Theme.S(16), Theme.S(40));
            _compatStatus.MaximumSize = new Size(Theme.S(900), 0);
            c.Controls.Add(_compatStatus);
            // GPU-Lüfter: Ergebnis der lesenden Prüfung beim Start
            GpuFanCaps gc = Core.GpuFan.Caps;
            _compatGpu = Theme.Label(L.F("compat.gpu", gc.CanWrite ? L.F("compat.gpu.ok", gc.Name) : gc.Reason),
                Theme.Small, gc.CanWrite ? Theme.Ok : Theme.Muted);
            _compatGpu.Location = new Point(Theme.S(16), Theme.S(64));
            c.Controls.Add(_compatGpu);
            PlaceBelow(_compatGpu, _compatStatus, Theme.S(4));

            Button scan = Theme.Button(L.T("compat.scan"), false);
            scan.Click += delegate { Shell.RunCompatScan(false); };
            _compatTest = Theme.Button(L.T("compat.test"), false);
            _compatTest.Enabled = !Core.Fans.HardwareReady;
            _compatTest.Click += delegate
            {
                if (Prompt.OkCancel(this, L.T("compat.test.title"),
                        L.F("compat.test.confirm", CompatScanner.TestCeilingPercent, CompatScanner.UnknownModelMaxPercent), MessageBoxIcon.Question))
                    Shell.RunFanTest();
            };
            Button report = Theme.Button(L.T("compat.report"), false);
            report.Click += delegate { Shell.ReportCompat(); };
            FlowLayoutPanel row = PlaceRow(c, Theme.S(94), scan, _compatTest, report);
            PlaceBelow(row, _compatGpu, Theme.S(12));

            Label expl = Theme.Label(L.T("compat.expl"), Theme.Small, Theme.Faint);
            expl.Location = new Point(Theme.S(16), Theme.S(136));
            c.Controls.Add(expl);
            PlaceBelow(expl, row, Theme.S(4));
        }

        private Label _compatGpu;

        public void ShowCompatResult(CompatScanResult r)
        {
            if (_compatStatus == null || r == null) return;
            _compatStatus.Text = L.F("compat.result", Core.Model.ShortName, r.Verdict, r.ChipText);
            _compatStatus.ForeColor = r.AlreadySupported || r.FanTestPossible ? Theme.Ok : Theme.Muted;
            _compatTest.Enabled = r.FanTestPossible && !Core.Fans.HardwareReady;
            ReflowCards();
        }

        // ---------------- Ruhige Regelung ----------------

        private void BuildQuietCard(TableLayoutPanel grid)
        {
            Card quiet = MakeCard(L.T("set.card.quiet"));
            int y = Theme.S(42);
            CheckBox on = AddCheck(quiet, L.T("set.quiet.on"), Core.Settings.QuietMode, ref y);
            DarkNumeric smooth = AddNumber(quiet, L.T("set.quiet.smooth"), 1, 60, Core.Settings.QuietSmoothingSeconds, "s", ref y);
            DarkNumeric band = AddNumber(quiet, L.T("set.quiet.band"), 1, 20, Core.Settings.QuietDeadBandPercent, L.T("set.quiet.bandUnit"), ref y);
            DarkNumeric hold = AddNumber(quiet, L.T("set.quiet.hold"), 0, 120, Core.Settings.QuietHoldSeconds, "s", ref y);
            Label expl = Theme.Label(L.T("set.quiet.expl"), Theme.Small, Theme.Faint);
            expl.Location = new Point(Theme.S(16), y + Theme.S(2));
            expl.MaximumSize = new Size(Theme.S(440), 0);
            quiet.Controls.Add(expl);
            EventHandler changed = delegate
            {
                if (_sync) return;
                Core.Settings.QuietMode = on.Checked;
                Core.Settings.QuietSmoothingSeconds = (int)smooth.Value;
                Core.Settings.QuietDeadBandPercent = (int)band.Value;
                Core.Settings.QuietHoldSeconds = (int)hold.Value;
                smooth.Enabled = band.Enabled = hold.Enabled = on.Checked;
                Core.ApplyLimits();
                Shell.ScheduleSave();
            };
            on.CheckedChanged += changed;
            smooth.ValueChanged += changed;
            band.ValueChanged += changed;
            hold.ValueChanged += changed;
            smooth.Enabled = band.Enabled = hold.Enabled = on.Checked;
            grid.Controls.Add(quiet, 0, 1);
        }

        // ---------------- Höchstgrenzen & Vermessung ----------------

        private readonly ToolTip _tips = Theme.CreateToolTip();
        private readonly DarkNumeric[] _maxNum = new DarkNumeric[3];
        private readonly Label[] _measured = new Label[3];
        private Button _calibrate;
        private TableLayoutPanel _grid;

        private void BuildLimitsCard(TableLayoutPanel grid)
        {
            Card lim = MakeCard(L.T("set.card.limits"));
            int y = Theme.S(42);
            for (int i = 0; i < 3; i++)
            {
                int idx = i;
                _maxNum[i] = AddNumber(lim, L.F("set.limits.max", FanEngine.FanNames[i]), FanEngine.MinPercent[i] + 10, FanEngine.DefaultMaxPercent,
                                       Core.Settings.FanMaxPercent[i], "%", ref y);
                _measured[i] = Theme.Label("", Theme.Small, Theme.Faint);
                _measured[i].Location = new Point(_maxNum[i].Right + Theme.S(36), _maxNum[i].Top + Theme.S(5));
                lim.Controls.Add(_measured[i]);
                _maxNum[i].ValueChanged += delegate
                {
                    if (_sync) return;
                    Core.Settings.FanMaxPercent[idx] = (int)_maxNum[idx].Value;
                    Core.ApplyLimits();
                    Shell.FansPage.RefreshLimits();
                    Shell.ScheduleSave();
                };
            }
            // CPU-Kühler: Acer-Original oder nachgerüstet (unterschiedliche Höchstdrehzahl)
            CheckBox aftermarket = AddCheck(lim, L.T("set.limits.aftermarket"), Core.Settings.CpuCoolerAftermarket, ref y);
            _tips.SetToolTip(aftermarket, L.F("set.limits.aftermarket.tip", AppSettings.CpuFanMaxRpmStock, AppSettings.CpuFanMaxRpmAftermarket));
            DarkNumeric cpuRpm = AddNumber(lim, L.T("set.limits.cpuRpm"), 800, 4000, Core.Settings.CpuFanMaxRpm, L.T("unit.rpm"), ref y);
            cpuRpm.Increment = 100;
            aftermarket.CheckedChanged += delegate
            {
                if (_sync) return;
                bool on = aftermarket.Checked;
                Core.Settings.CpuCoolerAftermarket = on;
                Core.Settings.CpuFanMaxRpm = on ? AppSettings.CpuFanMaxRpmAftermarket : AppSettings.CpuFanMaxRpmStock;
                _sync = true; cpuRpm.Value = Core.Settings.CpuFanMaxRpm; _sync = false;
                Core.ApplyLimits();
                // Unveränderte Standardprofile auf die Kurven für diesen Kühler setzen (eigene Profile bleiben)
                Core.SyncDefaultProfilesForCooler();
                Shell.FansPage.ReloadWorking();
                Shell.ScheduleSave();
                Shell.ShowStatus(L.F(on ? "set.limits.aftermarket.on" : "set.limits.aftermarket.off", Core.Settings.CpuFanMaxRpm), Theme.Ok);
            };
            cpuRpm.ValueChanged += delegate
            {
                if (_sync) return;
                Core.Settings.CpuFanMaxRpm = (int)cpuRpm.Value;
                Core.ApplyLimits();
                Shell.ScheduleSave();
            };
            DarkNumeric rpmMax = AddNumber(lim, L.T("set.limits.caseRpm"), 800, 4000, Core.Settings.CaseFanMaxRpm, L.T("unit.rpm"), ref y);
            rpmMax.Increment = 100;
            rpmMax.ValueChanged += delegate
            {
                if (_sync) return;
                Core.Settings.CaseFanMaxRpm = (int)rpmMax.Value;
                Core.ApplyLimits();
                Shell.ScheduleSave();
            };
            _calibrate = Theme.Button(L.T("set.calibrate"), true);
            _calibrate.Location = new Point(Theme.S(16), y + Theme.S(4));
            _calibrate.Enabled = Core.Fans.HardwareReady;
            _calibrate.Click += delegate { RunCalibration(); };
            lim.Controls.Add(_calibrate);
            Label expl = Theme.Label(L.F("set.calibrate.expl", FanEngine.SafeDefaultMaxPercent), Theme.Small, Theme.Faint);
            expl.Location = new Point(Theme.S(16), y + Theme.S(42));
            expl.MaximumSize = new Size(Theme.S(440), 0);
            lim.Controls.Add(expl);
            UpdateMeasuredLabels();
            grid.Controls.Add(lim, 1, 1);
        }

        private void UpdateMeasuredLabels()
        {
            for (int i = 0; i < 3; i++)
            {
                int rpm = Core.Settings.FanMeasuredMaxRpm[i];
                _measured[i].Text = rpm > 0 ? L.F("set.limits.measured", rpm, Core.Settings.FanMaxPercent[i]) : L.T("set.limits.notMeasured");
            }
        }

        private void RunCalibration()
        {
            if (!Prompt.YesNo(this, AppInfo.Title, L.T("set.calibrate.confirm"), MessageBoxIcon.Question)) return;
            _calibrate.Enabled = false;
            System.Threading.Thread th = new System.Threading.Thread(delegate()
            {
                FanCalibrationResult[] res = new FanCalibrationResult[3];
                for (int i = 0; i < 3; i++)
                {
                    res[i] = Core.Fans.Calibrate(i, delegate(string msg) { Shell.ShowStatus(L.F("set.calibrate.progress", msg), Theme.Accent); });
                    if (res[i].Aborted) break;
                }
                try { BeginInvoke((MethodInvoker)delegate { CalibrationDone(res); }); } catch { }
            });
            th.IsBackground = true;
            th.Name = "Lüfter-Vermessung";
            th.Start();
        }

        private void CalibrationDone(FanCalibrationResult[] res)
        {
            if (Shell.Exiting || IsDisposed) return; // beim Beenden abgebrochen: keine Grenzen übernehmen, kein Dialog
            _calibrate.Enabled = Core.Fans.HardwareReady;
            StringBuilder sb = new StringBuilder();
            _sync = true;
            for (int i = 0; i < 3; i++)
            {
                FanCalibrationResult r = res[i];
                if (r == null) { sb.AppendLine(FanEngine.FanNames[i] + ": " + L.T("set.calibrate.notMeasured")); continue; }
                sb.AppendLine(FanEngine.FanNames[i] + ": " + r.Message);
                sb.AppendLine("   " + r.Describe());
                if (!r.Aborted && r.FanDetected)
                {
                    int max = Math.Max(FanEngine.MinPercent[i] + 10, r.RecommendedMaxPercent);
                    Core.Settings.FanMaxPercent[i] = max;
                    Core.Settings.FanMeasuredMaxRpm[i] = r.MaxRpm;
                    _maxNum[i].Value = max;
                }
            }
            _sync = false;
            Core.ApplyLimits();
            Shell.FansPage.RefreshLimits();
            Shell.ScheduleSave();
            UpdateMeasuredLabels();
            Shell.ShowStatus(L.T("set.calibrate.done"), Theme.Ok);
            Prompt.Info(this, L.T("set.calibrate.title"), sb.ToString(), MessageBoxIcon.Information);
        }

        /// <summary>Knopfreihe, die bei schmaler Karte umbricht (Breite begrenzt ReflowCards).</summary>
        private static FlowLayoutPanel PlaceRow(Control parent, int y, params Button[] buttons)
        {
            FlowLayoutPanel row = new FlowLayoutPanel();
            row.BackColor = Theme.Surface;
            row.WrapContents = true;
            row.AutoSize = true;
            row.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            row.Margin = Padding.Empty;
            row.Padding = Padding.Empty;
            row.Location = new Point(Theme.S(16), y);
            foreach (Button b in buttons)
            {
                if (!b.Visible) continue;
                b.Margin = new Padding(0, 0, Theme.S(8), Theme.S(8));
                row.Controls.Add(b);
            }
            parent.Controls.Add(row);
            return row;
        }

        private void SaveReport()
        {
            using (SaveFileDialog d = new SaveFileDialog())
            {
                d.Title = L.T("set.diag.saveTitle");
                d.Filter = L.T("set.diag.filter");
                d.FileName = L.T("set.diag.filePrefix") + Core.Model.ShortName.Replace(' ', '_') + "-" + DateTime.Now.ToString("yyyyMMdd-HHmm") + ".txt";
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    System.IO.File.WriteAllText(d.FileName, BuildReport(), new UTF8Encoding(true));
                    Shell.ShowStatus(L.T("set.diag.saved"), Theme.Ok);
                }
                catch (Exception ex) { Shell.ShowStatus(L.F("set.diag.saveFailed", ex.Message), Theme.Warn); }
            }
        }

        private void ShowLicenses()
        {
            Prompt.Info(this, L.T("set.diag.licenses"),
                AppInfo.Title + " " + AppInfo.Version + " – © 2026 " + AppInfo.Publisher + "\n" +
                L.T("lic.text") + "\n\n" + AppInfo.Disclaimer + "\n\n" + L.T("lic.details"),
                MessageBoxIcon.Information);
        }

        private static Card MakeCard(string caption)
        {
            Card c = new Card();
            c.Caption = caption;
            c.Dock = DockStyle.Fill;
            c.Margin = new Padding(0, 0, Theme.S(12), Theme.S(12));
            return c;
        }

        private static CheckBox AddCheck(Control parent, string text, bool value, ref int y)
        {
            CheckBox c = Theme.Check(text, value);
            c.Location = new Point(Theme.S(16), y);
            parent.Controls.Add(c);
            y += Theme.S(32);
            return c;
        }

        private static DarkNumeric AddNumber(Control parent, string text, int min, int max, int value, string unit, ref int y)
        {
            Label l = Theme.Label(text, Theme.Body, Theme.Text);
            l.Location = new Point(Theme.S(16), y + Theme.S(4));
            DarkNumeric n = Theme.Number(min, max, value, Theme.S(64));
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
                n.Location = new Point(Math.Max(Theme.S(190), Theme.S(28) + (int)g.MeasureString(text, Theme.Body).Width), y);
            Label u = Theme.Label(unit, Theme.Body, Theme.Muted);
            u.Location = new Point(n.Right + Theme.S(6), y + Theme.S(4));
            parent.Controls.Add(l);
            parent.Controls.Add(n);
            parent.Controls.Add(u);
            y += Theme.S(36);
            return n;
        }

        private static void OpenFolder(string path)
        {
            try { Process.Start("explorer.exe", "\"" + path + "\""); } catch { }
        }

        private void OnAutostartChanged(object sender, EventArgs e)
        {
            if (_sync) return;
            string err;
            bool ok = _autostart.Checked ? Autostart.Enable(SelfInstaller.InstalledExe, 10, out err) : Autostart.Disable(out err);
            if (!ok)
            {
                _sync = true;
                _autostart.Checked = !_autostart.Checked;
                _sync = false;
                Prompt.Info(this, AppInfo.Title, L.F("set.autostart.failed", err), MessageBoxIcon.Warning);
                return;
            }
            Shell.ShowStatus(_autostart.Checked ? L.T("set.autostart.on") : L.T("set.autostart.off"), Theme.Ok);
        }

        /// <summary>Nur für --render-ui: an den Anfang bzw. das Ende der Seite scrollen.</summary>
        public void PreviewScroll(bool bottom)
        {
            AutoScrollPosition = new Point(0, bottom ? DisplayRectangle.Height : 0);
        }

        public override void OnActivated()
        {
            _sync = true;
            _autostart.Checked = Autostart.IsEnabled();
            // Eine Aufgabe mit höchsten Rechten darf nur die installierte Kopie (schreibgeschützter Programmordner) starten
            _autostart.Enabled = SelfInstaller.RunningFromInstallDir || _autostart.Checked;
            _autostartHint.Visible = !SelfInstaller.RunningFromInstallDir;
            _sync = false;
            _info.Text = BuildInfo();
            ReflowCards();
        }

        private string BuildInfo()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine(AppInfo.Title + " " + AppInfo.Version + " by " + AppInfo.Publisher + "  ·  " + Environment.OSVersion.VersionString + "  ·  .NET " + Environment.Version);
            sb.AppendLine(Row("info.device") + Core.Model.Describe());
            sb.AppendLine(Row("info.zones") + L.F("info.zonesValue", string.Join(", ", LightZones.Names), Core.Wmi.LedLongForm ? "16" : "8"));
            ItePwmController chip = Core.Fans.Chip;
            sb.AppendLine(Row("info.chip") + (Core.Fans.HardwareReady
                ? L.F("info.chipValue", chip.BaseAddress.ToString("X4", CultureInfo.InvariantCulture), chip.LibraryPath)
                : L.F("info.chipNone", Core.Fans.InitError)));
            sb.AppendLine(Row("info.wmi") + Core.Wmi.Status);
            sb.AppendLine(Row("info.gpu") + Core.Gpu.Status);
            GpuFanCaps gc = Core.GpuFan.Caps;
            sb.AppendLine(Row("info.gpuFan") + (!gc.CanWrite ? gc.Reason : Core.Settings.GpuFanExperimental ? L.F("info.gpuFanOk", gc.FanCount, ModeName(Core.Settings.GpuFan.Mode)) : L.T("info.gpuFanOff")));
            sb.AppendLine(Row("info.language") + L.NativeName(L.Code));
            sb.AppendLine(Row("info.data") + AppPaths.DataDir);
            sb.AppendLine(Row("info.program") + AppPaths.InstallDir);
            return sb.ToString();
        }

        /// <summary>Beschriftung einer Info-Zeile, auf gleiche Breite aufgefüllt (Festbreitenschrift).</summary>
        private static string Row(string key) { return L.T(key).PadRight(12) + ": "; }

        private static string ModeName(FanMode m)
        {
            return m == FanMode.Manual ? L.T("gpu.mode.fixed") : m == FanMode.Curve ? L.T("gpu.mode.curve") : L.T("gpu.mode.auto");
        }

        // ---------------- Sprache ----------------

        private DarkCombo _language;

        /// <summary>Sprachauswahl (wirkt sofort, ohne Neustart; gespeichert in Registry + Einstellungsdatei).</summary>
        private void AddLanguageRow(Control parent, ref int y)
        {
            y += Theme.S(4);
            Label l = Theme.Label(L.T("set.language"), Theme.Body, Theme.Text);
            l.Location = new Point(Theme.S(16), y + Theme.S(4));
            _language = new DarkCombo();
            foreach (string code in L.Supported) _language.Items.Add(L.NativeName(code));
            _language.SelectedIndex = Array.IndexOf(L.Supported, L.Code);
            _language.Bounds = new Rectangle(Math.Max(Theme.S(190), l.Right + Theme.S(12)), y, Theme.S(160), Theme.S(28));
            _language.SelectedIndexChanged += delegate
            {
                if (_sync || _language.SelectedIndex < 0) return;
                string code = L.Supported[_language.SelectedIndex];
                if (code == L.Code) return;
                Core.Settings.Language = code;
                L.WriteRegistry(code);
                Core.SaveSettings();
                // Erst nach dem Ereignis umschalten: dabei wird die Oberfläche samt dieser Auswahlliste neu aufgebaut
                BeginInvoke((MethodInvoker)delegate { L.Switch(code); });
            };
            parent.Controls.Add(l);
            parent.Controls.Add(_language);
            y += Theme.S(36);
        }

        private string BuildReport()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine(L.F("report.diag.header", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")));
            sb.Append(BuildInfo());
            FanTelemetry t = Core.Fans.GetTelemetry();
            SensorSnapshot s = t.Sensors;
            sb.AppendLine(Row("report.diag.sensors") + L.F("report.diag.sensorsValue",
                s.CpuTemp, s.GpuTemp, s.SysTemp, s.CpuFanRpm, s.SysFan1Rpm, s.SysFan2Rpm, s.SysFan3Rpm));
            for (int i = 0; i < 3; i++)
                sb.AppendLine(L.F("report.diag.fan", i + 1, t.Rpm[i], t.Duty[i].ToString("X2", CultureInfo.InvariantCulture), t.TargetPercent[i], t.Modes[i], t.Controlled[i]));
            GpuFanTelemetry gt = Core.GpuFan.GetTelemetry();
            sb.AppendLine(Row("report.diag.gpuFan") + L.F("report.diag.gpuFanValue", gt.Temp,
                gt.Percent.Length > 0 ? gt.Percent[0] : -1, gt.Rpm.Length > 0 ? gt.Rpm[0] : -1, gt.Mode, gt.Controlled, gt.Emergency));
            sb.AppendLine(Row("report.diag.emergency") + (t.SafetyActive ? L.F("report.diag.emergencyYes", t.SafetyReason) : L.T("common.no")));
            sb.AppendLine(L.F("report.diag.bios", t.BiosCorrections, Core.Fans.HoldIntervalMs));
            sb.AppendLine(L.F("report.diag.isa", ItePwmController.MaxLockMs));
            sb.AppendLine(L.F("report.diag.stalls", StallWatch.Count, StallWatch.CountWhileControlled, StallWatch.MaxMs));
            sb.AppendLine(L.F("report.diag.cpuTemp", Core.Sensors.CpuTempSource, Core.Sensors.WmiSlowCount));
            sb.AppendLine(L.F("report.diag.msr", s.CpuMsr > 0 ? s.CpuMsr.ToString() : "–",
                Core.Sensors.MaxCpuMsr > 0 ? Core.Sensors.MaxCpuMsr.ToString() : "–",
                Core.Sensors.MaxMsrGap != int.MinValue ? Core.Sensors.MaxMsrGap.ToString() : "–",
                FanEngine.MsrEmergencyC(s)));
            string stale = (t.RpmStale[0] ? "CPU " : "") + (t.RpmStale[1] ? L.T("chart.legend.front") + " " : "") + (t.RpmStale[2] ? L.T("chart.legend.rear") : "");
            sb.AppendLine(L.F("report.diag.repairs", t.RegisterRepairs, stale.Length > 0 ? stale : L.T("scan.none")));
            sb.AppendLine(Row("report.diag.limits") + L.F("report.diag.limitsValue",
                string.Join(" / ", Core.Settings.FanMaxPercent.ConvertAll(delegate(int x) { return x + " %"; }).ToArray()),
                Core.Settings.QuietMode ? L.T("common.on") : L.T("common.off")));
            sb.AppendLine(Row("report.diag.profile") + L.ProfileName(Core.Settings.ActiveFanProfile));
            sb.AppendLine(Row("report.diag.cooler") + L.F(Core.Settings.CpuCoolerAftermarket ? "report.diag.coolerAfter" : "report.diag.coolerStock", Core.Settings.CpuFanMaxRpm));
            sb.AppendLine(Row("report.diag.light") + (Core.Settings.Lighting == null ? L.T("report.diag.lightUnchanged") : Json.Serialize(Core.Settings.Lighting).Replace(Environment.NewLine, " ")));
            if (Core.Wmi.Available)
            {
                // Während der Lüftersteuerung keine zusätzlichen Firmware-Aufrufe (15 WMI-Aufrufe, hier im UI-Thread)
                if (Core.Fans.HardwareReady && Core.Fans.Chip.AnyTouched) sb.AppendLine(L.T("report.diag.firmwareLightPaused"));
                else
                {
                    sb.AppendLine(L.T("report.diag.firmwareLight"));
                    sb.Append(Core.Wmi.DescribeLighting());
                }
            }
            sb.AppendLine(L.T("report.diag.log"));
            string[] recent = Log.GetRecent();
            for (int i = Math.Max(0, recent.Length - 40); i < recent.Length; i++) sb.AppendLine(recent[i]);
            return Privacy.Scrub(sb.ToString());
        }
    }
}
