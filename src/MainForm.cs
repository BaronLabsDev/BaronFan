using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace BaronFan
{
    /// <summary>Basisklasse der Seiten.</summary>
    public class PageBase : Panel
    {
        protected readonly AppCore Core;
        protected readonly MainForm Shell;
        public string Title = "";
        public string Subtitle = "";

        public PageBase(AppCore core, MainForm shell)
        {
            Core = core;
            Shell = shell;
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            Dock = DockStyle.Fill;
            Padding = new Padding(Theme.S(20), Theme.S(8), Theme.S(20), Theme.S(16));
            DoubleBuffered = true;
            ResizeRedraw = true;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Theme.PaintGrid(e.Graphics, ClientRectangle, BackColor);
        }

        public virtual void OnTelemetry(FanTelemetry t) { }
        public virtual void OnActivated() { }
        public virtual void OnDeactivated() { }
    }

    public sealed class MainForm : Form
    {
        public static MainForm Instance;

        private readonly AppCore _core;
        private readonly StartupOptions _opts;
        private bool _allowShow;
        private bool _exiting;

        private Panel _sidebar, _main, _header, _pageHost, _statusBar;
        private Label _title, _subtitle, _status, _statusRight;
        private LiveSummary _side;
        private Chip _chipFans, _chipLed;
        private readonly List<NavButton> _nav = new List<NavButton>();
        private readonly List<PageBase> _pages = new List<PageBase>();
        private int _pageIndex = -1;

        public FansPage FansPage;
        public GpuPage GpuPage;
        public LightingPage LightingPage;
        public MonitorPage MonitorPage;
        public SettingsPage SettingsPage;

        private System.Windows.Forms.Timer _uiTimer;
        private NotifyIcon _tray;
        private ContextMenuStrip _trayMenu;
        private Thread _signalThread;
        private EventWaitHandle _showEvent, _exitEvent;
        private DateTime _statusUntil = DateTime.MinValue;
        private Font _trayBold;
        private string _lastLedMessage = "";
        private bool _lastLedOk = true;

        public MainForm(AppCore core, StartupOptions opts)
        {
            Instance = this;
            _core = core;
            _opts = opts;
            _allowShow = !opts.Minimized || opts.RenderDir != null;

            Text = AppInfo.Title + " " + AppInfo.Version + " · " + core.Model.ShortName;
            Icon = Theme.AppIcon;
            AutoScaleMode = AutoScaleMode.None;
            Font = Theme.Body;
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            ClientSize = new Size(Math.Min(Theme.S(1260), wa.Width - 40), Math.Min(Theme.S(820), wa.Height - 60));
            MinimumSize = new Size(Math.Min(Theme.S(1180), wa.Width), Math.Min(Theme.S(700), wa.Height));
            DoubleBuffered = true;
            KeyPreview = true;
            PlaceWindow();
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;

            BuildLayout();
            BuildTray();

            _core.Fans.SafetyChanged += OnSafetyChanged;
            _core.GpuFan.EmergencyChanged += OnGpuEmergency;
            L.Changed += OnLanguageChanged;
            _core.Lighting.Completed += OnLightingCompleted;

            _uiTimer = new System.Windows.Forms.Timer();
            _uiTimer.Interval = 500;
            _uiTimer.Tick += OnUiTick;
            _uiTimer.Start();

            StartSignalListener();
            SelectPage(Math.Max(0, Math.Min(_pages.Count - 1, _core.Settings.LastPage)));
            UpdateChips(_core.Fans.GetTelemetry());

            if (opts.RenderDir != null)
            {
                UiRenderer r = new UiRenderer(this, opts.RenderDir);
                r.Start();
            }
            else
            {
                // Automatische Geräteerkennung, sobald das Fenster zum ersten Mal sichtbar ist
                EventHandler firstShow = null;
                firstShow = delegate
                {
                    if (!Visible) return;
                    VisibleChanged -= firstShow;
                    System.Windows.Forms.Timer t = new System.Windows.Forms.Timer();
                    t.Interval = 3000;
                    t.Tick += delegate { t.Stop(); t.Dispose(); StartCompatCheck(); };
                    t.Start();
                };
                VisibleChanged += firstShow;
            }
        }

        // ---------------- Geräteerkennung / Kompatibilität ----------------

        private bool _compatBusy;
        private CompatScanResult _lastScan, _lastTest;

        /// <summary>Öffnet ein vorausgefülltes GitHub-Issue mit dem letzten Scan-/Testergebnis (nichts wird automatisch gesendet).</summary>
        public void ReportCompat()
        {
            if (_lastScan == null)
            {
                ShowStatus(L.T("main.report.scanFirst"), Theme.Muted);
                return;
            }
            Web.Open(CompatScanner.BuildReportUrl(_core, _lastScan, _lastTest));
            ShowStatus(L.T("main.report.opened"), Theme.Ok);
        }

        private void OfferReport()
        {
            if (ModelInfo.IsBuiltInVerified(_core.Model.Model)) return; // bekanntes Modell – nichts zu melden
            if (Prompt.YesNo(this, L.T("main.report.title"), L.T("main.report.offer"), MessageBoxIcon.Question))
                ReportCompat();
        }

        private void StartCompatCheck()
        {
            ModelInfo m = _core.Model;
            if (m.FanControlVerified || _core.Fans.HardwareReady) return;
            // Automatisch nur auf Acer-Geräten (Predator Orion). Auf anderen PCs nur, wenn man selbst „Gerät prüfen“ klickt.
            if (!m.IsAcer) return;
            if (string.Equals(_core.Settings.CompatAskedModel ?? "", m.Model, StringComparison.OrdinalIgnoreCase)) return;
            RunCompatScan(true);
        }

        /// <summary>Nur lesende Prüfung aller Schnittstellen; automatic = beim Start (fragt dann ggf. nach dem Lüftertest).</summary>
        public void RunCompatScan(bool automatic)
        {
            if (_compatBusy) return;
            _compatBusy = true;
            ShowStatus(L.T("main.scan.running"), Theme.Live);
            ThreadPool.QueueUserWorkItem(delegate
            {
                CompatScanResult r = null;
                try { r = CompatScanner.Scan(_core); }
                catch (Exception ex) { Log.Warn("Geräteerkennung: " + ex.Message); }
                try { BeginInvoke((MethodInvoker)delegate { _compatBusy = false; OnCompatScanned(r, automatic); }); } catch { }
            });
        }

        private void OnCompatScanned(CompatScanResult r, bool automatic)
        {
            if (_exiting) return;
            if (r == null) { ShowStatus(L.T("main.scan.failed"), Theme.Warn); return; }
            _lastScan = r;
            _lastTest = null;
            if (automatic)
            {
                _core.Settings.CompatAskedModel = _core.Model.Model;
                ScheduleSave();
            }
            ShowStatus(L.F("main.scan.result", r.Verdict), r.FanTestPossible || r.AlreadySupported ? Theme.Ok : Theme.Muted);
            if (SettingsPage != null) SettingsPage.ShowCompatResult(r);
            if (!r.FanTestPossible)
            {
                if (!automatic) Prompt.ShowText(this, L.T("main.scan.title"), r.Text);
                else OfferReport(); // neues Gerät ohne Lüftersteuerung: trotzdem melden lohnt sich
                return;
            }
            string q = (automatic ? L.T("main.scan.newDevice") + "\n\n" : "") + r.Text + "\n" +
                       L.F("main.scan.askTest", CompatScanner.TestCeilingPercent, CompatScanner.UnknownModelMaxPercent);
            if (Prompt.YesNo(this, L.T("main.scan.dialogTitle"), q, MessageBoxIcon.Question))
                RunFanTest();
        }

        public void RunFanTest()
        {
            if (_compatBusy) return;
            if (_core.Fans.HardwareReady) { ShowStatus(L.T("test.alreadyRunning"), Theme.Muted); return; }
            _compatBusy = true;
            ShowStatus(L.T("main.test.running"), Theme.Live);
            ThreadPool.QueueUserWorkItem(delegate
            {
                CompatScanResult r = null;
                try { r = CompatScanner.FanTest(_core, delegate(string msg) { ShowStatus(L.F("main.test.progress", msg), Theme.Live); }); }
                catch (Exception ex) { Log.Warn("Lüftertest: " + ex.Message); }
                try { BeginInvoke((MethodInvoker)delegate { _compatBusy = false; OnFanTestDone(r); }); } catch { }
            });
        }

        private void OnFanTestDone(CompatScanResult r)
        {
            if (_exiting) return; // beim Beenden abgebrochen: keine Dialoge, nichts freischalten
            if (r == null) { ShowStatus(L.T("main.test.failed"), Theme.Warn); return; }
            _lastTest = r;
            if (r.Responding > 0 && !r.TestAborted)
            {
                CompatScanner.Register(_core, r);
                ShowStatus(L.F("main.test.unlocked", _core.Model.ShortName), Theme.Ok);
                OfferReport();
                if (Prompt.YesNo(this, L.T("main.test.dialogTitle"), r.Text + "\n" + L.T("main.test.restart"), MessageBoxIcon.Information))
                    RestartApplication();
            }
            else
            {
                ShowStatus(L.F("main.test.progress", r.Verdict), Theme.Warn);
                Prompt.ShowText(this, L.T("compat.test.title"), r.Text);
                OfferReport();
            }
        }

        /// <summary>Startet BaronFan neu (die neue Instanz wartet, bis diese die Lüfter zurückgegeben hat).</summary>
        public void RestartApplication()
        {
            try { System.Diagnostics.Process.Start(Application.ExecutablePath, "--restart"); }
            catch (Exception ex) { ShowStatus(L.F("main.restartFailed", ex.Message), Theme.Warn); return; }
            ExitApplication();
        }

        // ---------------- Aufbau ----------------

        private void BuildLayout()
        {
            SuspendLayout();

            _main = new Panel();
            _main.Dock = DockStyle.Fill;
            _main.BackColor = Theme.Bg;
            Controls.Add(_main);

            _sidebar = new Panel();
            _sidebar.Dock = DockStyle.Left;
            _sidebar.Width = Theme.S(224);
            _sidebar.BackColor = Theme.Sidebar;
            _sidebar.Paint += delegate(object s, PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                // Wappen-Hintergrund hinter dem Logo
                using (System.Drawing.Drawing2D.GraphicsPath p = Theme.RoundRect(new RectangleF(Theme.S(12), Theme.S(12), Theme.S(56), Theme.S(56)), Theme.Sf(14)))
                using (SolidBrush b = new SolidBrush(Color.FromArgb(22, 20, 14)))
                using (Pen pen = new Pen(Color.FromArgb(150, Theme.Accent), Theme.Sf(1.5f)))
                {
                    g.FillPath(b, p);
                    g.DrawPath(pen, p);
                }
                // Trennlinie mit goldenem Anfang
                int y = Theme.S(86);
                using (Pen p = new Pen(Theme.Border)) g.DrawLine(p, Theme.S(14), y, _sidebar.Width - Theme.S(14), y);
                using (Pen p = new Pen(Theme.Accent, Theme.Sf(2))) g.DrawLine(p, Theme.S(14), y, Theme.S(44), y);
                Theme.DrawCaps(g, L.T("main.menu"), Theme.Caption, Theme.Faint, Theme.S(16), Theme.S(98));
                // rechte Kante
                using (Pen p = new Pen(Theme.Border)) g.DrawLine(p, _sidebar.Width - 1, 0, _sidebar.Width - 1, _sidebar.Height);
            };
            Controls.Add(_sidebar);

            _statusBar = new Panel();
            _statusBar.Dock = DockStyle.Bottom;
            _statusBar.Height = Theme.S(28);
            _statusBar.BackColor = Color.FromArgb(5, 6, 8);
            _statusBar.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen p = new Pen(Theme.Border)) e.Graphics.DrawLine(p, 0, 0, _statusBar.Width, 0);
                using (Pen p = new Pen(Theme.Accent, Theme.Sf(2))) e.Graphics.DrawLine(p, 0, 0, Theme.S(64), 0);
            };
            _status = Theme.Label(L.T("main.ready"), Theme.Display, Theme.Muted);
            _status.Location = new Point(Theme.S(14), Theme.S(6));
            _statusRight = Theme.Label("", Theme.Small, Theme.Faint);
            _statusRight.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _statusBar.Controls.Add(_status);
            _statusBar.Controls.Add(_statusRight);
            _statusBar.Resize += delegate { _statusRight.Location = new Point(_statusBar.Width - _statusRight.Width - Theme.S(14), Theme.S(6)); };
            Controls.Add(_statusBar);

            // Seitenleiste: Wappen + Schriftzug
            PictureBox dog = new PictureBox();
            dog.Image = Glyphs.CreateLogo(Theme.S(50), false);
            dog.SizeMode = PictureBoxSizeMode.AutoSize;
            dog.BackColor = Color.FromArgb(22, 20, 14);
            dog.Location = new Point(Theme.S(15), Theme.S(15));
            _sidebar.Controls.Add(dog);
            Label logo1 = Theme.Label("BARON", Theme.Brand, Theme.Text);
            logo1.Location = new Point(Theme.S(76), Theme.S(16));
            _sidebar.Controls.Add(logo1);
            Label logo2 = Theme.Label("FAN", Theme.Brand, Theme.Accent);
            logo2.Location = new Point(logo1.Right - Theme.S(4), Theme.S(16));
            _sidebar.Controls.Add(logo2);
            Label sub = Theme.Label("BaronLabs · v" + AppInfo.Version, Theme.Tiny, Theme.Muted);
            sub.Location = new Point(Theme.S(78), Theme.S(44));
            _sidebar.Controls.Add(sub);
            Label model = Theme.Label(_core.Model.ShortName, Theme.Tiny, Theme.Faint);
            model.Location = new Point(Theme.S(78), Theme.S(60));
            _sidebar.Controls.Add(model);

            string[] names = new string[] { L.T("nav.fans"), L.T("gpu.nav"), L.T("nav.lighting"), L.T("nav.monitor"), L.T("nav.settings") };
            GlyphKind[] glyphs = new GlyphKind[] { GlyphKind.Fan, GlyphKind.Gpu, GlyphKind.Light, GlyphKind.Monitor, GlyphKind.Settings };
            for (int i = 0; i < names.Length; i++)
            {
                int idx = i;
                NavButton nb = new NavButton(names[i], glyphs[i]);
                nb.Number = i + 1;
                nb.Bounds = new Rectangle(0, Theme.S(116) + i * Theme.S(48), _sidebar.Width - 1, Theme.S(44));
                nb.Click += delegate { SelectPage(idx); };
                _sidebar.Controls.Add(nb);
                _nav.Add(nb);
            }

            Card live = new Card();
            live.BackColor = Theme.Surface;
            live.Caption = L.T("main.live");
            live.EdgeColor = Theme.Live;
            live.Size = new Size(_sidebar.Width - Theme.S(24), Theme.S(124));
            live.Location = new Point(Theme.S(12), _sidebar.Height - live.Height - Theme.S(12));
            live.Anchor = AnchorStyles.Left | AnchorStyles.Bottom;
            // Inhalt: CPU/GPU mit Temperatur + Drehzahl ihres Lüfters, darunter groß die beiden Gehäuselüfter
            _side = new LiveSummary();
            _side.BackColor = Theme.Surface;
            _side.Bounds = new Rectangle(Theme.S(16), Theme.S(32), live.Width - Theme.S(30), live.Height - Theme.S(38));
            live.Controls.Add(_side);
            _sidebar.Controls.Add(live);
            _sidebar.Resize += delegate { live.Top = _sidebar.Height - live.Height - Theme.S(12); };

            // Dezenter Spendenlink über der Live-Karte (nur wenn DonateUrl gesetzt ist).
            if (!string.IsNullOrEmpty(AppInfo.DonateUrl))
            {
                Color kofiDim = Color.FromArgb(
                    (Theme.Accent.R * 3 + Theme.Sidebar.R * 2) / 5,
                    (Theme.Accent.G * 3 + Theme.Sidebar.G * 2) / 5,
                    (Theme.Accent.B * 3 + Theme.Sidebar.B * 2) / 5);
                Label kofi = Theme.Label(L.T("main.kofi"), Theme.Small, kofiDim);
                kofi.AutoSize = true;
                kofi.BackColor = Theme.Sidebar;
                kofi.Cursor = Cursors.Hand;
                kofi.Anchor = AnchorStyles.Left | AnchorStyles.Bottom;
                kofi.Location = new Point(Theme.S(16), live.Top - kofi.PreferredHeight - Theme.S(6));
                kofi.MouseEnter += delegate { kofi.ForeColor = Theme.AccentHover; };
                kofi.MouseLeave += delegate { kofi.ForeColor = kofiDim; };
                kofi.Click += delegate { Web.Open(AppInfo.DonateUrl); };
                _sidebar.Controls.Add(kofi);
                _sidebar.Resize += delegate { kofi.Top = live.Top - kofi.Height - Theme.S(6); };
            }

            // Kopfzeile + Seiten
            _pageHost = new Panel();
            _pageHost.Dock = DockStyle.Fill;
            _pageHost.BackColor = Theme.Bg;
            _main.Controls.Add(_pageHost);

            _header = new Panel();
            _header.Dock = DockStyle.Top;
            _header.Height = Theme.S(78);
            _header.BackColor = Theme.Bg;
            _header.Paint += delegate(object s, PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                // Seitennummer als goldene Marke vor dem Titel
                string no = (_pageIndex + 1).ToString("00");
                RectangleF tag = new RectangleF(Theme.S(20), Theme.S(17), Theme.S(34), Theme.S(24));
                using (System.Drawing.Drawing2D.GraphicsPath p = Theme.RoundRect(tag, Theme.Sf(7)))
                using (SolidBrush b = new SolidBrush(Theme.Accent))
                    g.FillPath(b, p);
                SizeF sz = Theme.MeasureCaps(g, no, Theme.Caption);
                Theme.DrawCaps(g, no, Theme.Caption, Color.FromArgb(16, 13, 6), tag.X + (tag.Width - sz.Width) / 2f, tag.Y + (tag.Height - sz.Height) / 2f);
                // Grundlinie
                int y = _header.Height - 1;
                using (Pen p = new Pen(Theme.Border)) g.DrawLine(p, Theme.S(20), y, _header.Width - Theme.S(20), y);
                using (Pen p = new Pen(Theme.Accent, Theme.Sf(2))) g.DrawLine(p, Theme.S(20), y, Theme.S(120), y);
            };
            _title = Theme.Label("", Theme.H1, Theme.Text);
            _title.Location = new Point(Theme.S(62), Theme.S(12));
            _subtitle = Theme.Label("", Theme.Small, Theme.Muted);
            _subtitle.Location = new Point(Theme.S(64), Theme.S(46));
            _header.Controls.Add(_title);
            _header.Controls.Add(_subtitle);

            FlowLayoutPanel chips = new FlowLayoutPanel();
            chips.FlowDirection = FlowDirection.RightToLeft;
            chips.WrapContents = false;
            chips.BackColor = Theme.Bg;
            chips.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            chips.Size = new Size(Theme.S(520), Theme.S(32));
            chips.Location = new Point(_header.Width - chips.Width - Theme.S(20), Theme.S(18));
            _chipLed = new Chip();
            _chipLed.Margin = new Padding(Theme.S(8), 0, 0, 0);
            _chipFans = new Chip();
            _chipFans.Margin = new Padding(Theme.S(8), 0, 0, 0);
            chips.Controls.Add(_chipLed);
            chips.Controls.Add(_chipFans);
            _header.Controls.Add(chips);
            _header.Resize += delegate { chips.Left = _header.Width - chips.Width - Theme.S(20); };
            _main.Controls.Add(_header);

            FansPage = new FansPage(_core, this);
            GpuPage = new GpuPage(_core, this);
            LightingPage = new LightingPage(_core, this);
            MonitorPage = new MonitorPage(_core, this);
            SettingsPage = new SettingsPage(_core, this);
            _pages.Add(FansPage);
            _pages.Add(GpuPage);
            _pages.Add(LightingPage);
            _pages.Add(MonitorPage);
            _pages.Add(SettingsPage);
            foreach (PageBase p in _pages)
            {
                p.Visible = false;
                _pageHost.Controls.Add(p);
            }

            _statusRight.Text = L.F("main.dataDir", AppPaths.DataDir);
            ResumeLayout(true);
        }

        /// <summary>
        /// Sprachwechsel ohne Neustart: Oberfläche (Seiten, Seitenleiste, Tray-Menü) wird in der neuen Sprache neu
        /// aufgebaut. Lüfter-, GPU- und Lichtsteuerung laufen im AppCore unverändert weiter.
        /// </summary>
        private void OnLanguageChanged(object sender, EventArgs e)
        {
            if (IsDisposed) return;
            if (InvokeRequired) { BeginInvoke((MethodInvoker)delegate { OnLanguageChanged(sender, e); }); return; }
            int page = Math.Max(0, _pageIndex);
            SuspendLayout();
            if (_pageIndex >= 0 && _pageIndex < _pages.Count) _pages[_pageIndex].OnDeactivated();
            List<Control> old = new List<Control>();
            foreach (Control c in Controls) old.Add(c);
            Controls.Clear();
            foreach (Control c in old) { try { c.Dispose(); } catch { } }
            _nav.Clear();
            _pages.Clear();
            _pageIndex = -1;
            BuildLayout();
            ResumeLayout(true);
            SelectPage(page);
            RebuildTrayMenu();
            UpdateChips(_core.Fans.GetTelemetry());
            if (_core.Lighting != null) _core.Lighting.RequestReadback();
            ShowStatus(L.T("main.languageChanged"), Theme.Ok);
            Log.Info("Sprache gewechselt: " + L.Code);
        }

        public void SelectPage(int index)
        {
            if (index == _pageIndex || index < 0 || index >= _pages.Count) return;
            if (_pageIndex >= 0)
            {
                _pages[_pageIndex].OnDeactivated();
                _pages[_pageIndex].Visible = false;
            }
            _pageIndex = index;
            for (int i = 0; i < _nav.Count; i++) _nav[i].Selected = i == index;
            PageBase p = _pages[index];
            p.Visible = true;
            p.BringToFront();
            _title.Text = p.Title;
            _subtitle.Text = p.Subtitle;
            _header.Invalidate();
            p.OnActivated();
            _core.Settings.LastPage = index;
        }

        public int PageIndex { get { return _pageIndex; } }

        // ---------------- Tray ----------------

        private void BuildTray()
        {
            _trayMenu = new ContextMenuStrip();
            _trayMenu.Renderer = new DarkMenuRenderer();
            _trayMenu.ShowCheckMargin = true;
            _trayMenu.ShowImageMargin = false;
            _trayMenu.Opening += delegate { RebuildTrayMenu(); };
            RebuildTrayMenu();

            _tray = new NotifyIcon();
            // Infobereich: passende kleine Größe aus der mehrstufigen ICO (16 px, bei hoher DPI 20/24 px)
            try { _tray.Icon = new Icon(Theme.AppIcon, SystemInformation.SmallIconSize); }
            catch { _tray.Icon = Theme.AppIcon; }
            _tray.Text = AppInfo.Title;
            _tray.ContextMenuStrip = _trayMenu;
            _tray.Visible = true;
            _tray.MouseClick += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) ShowFromTray(); };
        }

        private void RebuildTrayMenu()
        {
            _trayMenu.Items.Clear();
            ToolStripMenuItem open = new ToolStripMenuItem(L.T("tray.open"));
            if (_trayBold == null) _trayBold = new Font(Theme.Body, FontStyle.Bold);
            open.Font = _trayBold;
            open.Click += delegate { ShowFromTray(); };
            _trayMenu.Items.Add(open);
            _trayMenu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem fans = new ToolStripMenuItem(L.T("tray.fanProfile"));
            foreach (FanProfile p in _core.FanProfiles.LoadAll())
            {
                string name = p.Name;
                ToolStripMenuItem it = new ToolStripMenuItem(L.ProfileName(name));
                it.Checked = string.Equals(_core.Settings.ActiveFanProfile, name, StringComparison.CurrentCultureIgnoreCase);
                it.Click += delegate { FansPage.LoadProfileByName(name); };
                fans.DropDownItems.Add(it);
            }
            ToolStripMenuItem allAuto = new ToolStripMenuItem(L.T("tray.allAuto"));
            allAuto.Click += delegate { FansPage.SetAllAuto(); };
            fans.DropDownItems.Add(new ToolStripSeparator());
            fans.DropDownItems.Add(allAuto);
            if (_core.GpuFan.Caps.CanWrite && _core.Settings.GpuFanExperimental)
            {
                ToolStripMenuItem gpuAuto = new ToolStripMenuItem(L.T("gpu.tray.auto"));
                gpuAuto.Checked = _core.Settings.GpuFan.Mode == FanMode.Auto;
                gpuAuto.Click += delegate { GpuPage.SetAuto(); };
                fans.DropDownItems.Add(gpuAuto);
            }
            _trayMenu.Items.Add(fans);

            ToolStripMenuItem lights = new ToolStripMenuItem(L.T("nav.lighting"));
            foreach (LightingConfig c in _core.LightingProfiles.LoadAll())
            {
                string name = c.Name;
                ToolStripMenuItem it = new ToolStripMenuItem(L.ProfileName(name));
                it.Checked = string.Equals(_core.Settings.ActiveLightingProfile, name, StringComparison.CurrentCultureIgnoreCase);
                it.Click += delegate { LightingPage.LoadProfileByName(name); };
                lights.DropDownItems.Add(it);
            }
            lights.DropDownItems.Add(new ToolStripSeparator());
            bool off = _core.Settings.Lighting != null && _core.Settings.Lighting.LightsOff;
            ToolStripMenuItem toggle = new ToolStripMenuItem(off ? L.T("tray.lightOn") : L.T("tray.lightOff"));
            toggle.Click += delegate { LightingPage.ToggleLightsOff(); };
            lights.DropDownItems.Add(toggle);
            _trayMenu.Items.Add(lights);

            _trayMenu.Items.Add(new ToolStripSeparator());
            if (!string.IsNullOrEmpty(AppInfo.DonateUrl))
            {
                ToolStripMenuItem support = new ToolStripMenuItem(L.T("tray.support"));
                support.Click += delegate { Web.Open(AppInfo.DonateUrl); };
                _trayMenu.Items.Add(support);
            }
            ToolStripMenuItem exit = new ToolStripMenuItem(L.T("tray.exit"));
            exit.Click += delegate { ExitApplication(); };
            _trayMenu.Items.Add(exit);
        }

        public void RefreshTrayMenu()
        {
            if (_trayMenu != null && !_trayMenu.Visible) RebuildTrayMenu();
        }

        public void ShowFromTray()
        {
            _allowShow = true;
            ShowInTaskbar = true;
            Show();
            if (WindowState == FormWindowState.Minimized) WindowState = _restoreState; // Vollbild bleibt Vollbild
            EnsureOnScreen();
            Activate();
            BringToFront();
        }

        // ---------------- Fensterposition / Vollbild ----------------
        //
        // Früher: StartPosition = CenterScreen -> Windows zentriert auf dem Bildschirm mit dem Mauszeiger. Lag die Maus beim
        // Start auf einem zweiten (ausgeschalteten) Monitor, war BaronFan nur noch in der Taskleiste zu sehen.
        // Jetzt: letzte Position/Größe/Vollbild merken; ohne gültige Position auf dem Hauptbildschirm öffnen.

        private FormWindowState _restoreState = FormWindowState.Normal;
        private bool _placed;

        private void PlaceWindow()
        {
            StartPosition = FormStartPosition.Manual;
            Rectangle saved;
            if (TryParseRect(_core.Settings.WindowBounds, out saved) && IsMostlyVisible(saved))
                Bounds = new Rectangle(saved.Location, new Size(Math.Max(MinimumSize.Width, saved.Width), Math.Max(MinimumSize.Height, saved.Height)));
            else
                CenterOnPrimary();
            if (_core.Settings.WindowMaximized && _opts.RenderDir == null)
            {
                WindowState = FormWindowState.Maximized;
                _restoreState = FormWindowState.Maximized;
            }
            _placed = true;
        }

        private void CenterOnPrimary()
        {
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            int w = Math.Min(Width, wa.Width), h = Math.Min(Height, wa.Height);
            Bounds = new Rectangle(wa.X + (wa.Width - w) / 2, wa.Y + (wa.Height - h) / 2, w, h);
        }

        /// <summary>Mindestens 40 % des Fensters und die Titelleiste liegen auf einem vorhandenen Bildschirm.</summary>
        private static bool IsMostlyVisible(Rectangle r)
        {
            if (r.Width < 100 || r.Height < 100) return false;
            foreach (Screen s in Screen.AllScreens)
            {
                Rectangle i = Rectangle.Intersect(s.WorkingArea, r);
                Rectangle title = Rectangle.Intersect(s.WorkingArea, new Rectangle(r.X, r.Y, r.Width, Theme.S(30)));
                if ((long)i.Width * i.Height * 10 >= (long)r.Width * r.Height * 4 && title.Width >= Theme.S(120)) return true;
            }
            return false;
        }

        /// <summary>Liegt das Fenster nicht (mehr) auf einem Bildschirm, auf den Hauptbildschirm holen.</summary>
        public void EnsureOnScreen()
        {
            Rectangle r = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            if (IsMostlyVisible(r)) return;
            bool max = WindowState == FormWindowState.Maximized || _restoreState == FormWindowState.Maximized;
            if (WindowState != FormWindowState.Normal) WindowState = FormWindowState.Normal;
            CenterOnPrimary();
            if (max) WindowState = FormWindowState.Maximized; // maximiert jetzt auf dem Hauptbildschirm
            Log.Info("Fenster lag außerhalb der sichtbaren Bildschirme – auf den Hauptbildschirm geholt.");
        }

        private void OnDisplaySettingsChanged(object sender, EventArgs e)
        {
            try { if (IsHandleCreated && Visible) BeginInvoke((MethodInvoker)EnsureOnScreen); } catch { }
        }

        private void RememberPlacement()
        {
            if (!_placed || !IsHandleCreated || _opts.RenderDir != null || WindowState == FormWindowState.Minimized) return;
            Rectangle r = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            string s = string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0},{1},{2},{3}", r.X, r.Y, r.Width, r.Height);
            bool max = WindowState == FormWindowState.Maximized;
            if (s == _core.Settings.WindowBounds && max == _core.Settings.WindowMaximized) return;
            _core.Settings.WindowBounds = s;
            _core.Settings.WindowMaximized = max;
            ScheduleSave();
        }

        private static bool TryParseRect(string s, out Rectangle r)
        {
            r = Rectangle.Empty;
            if (string.IsNullOrEmpty(s)) return false;
            string[] p = s.Split(',');
            int x, y, w, h;
            System.Globalization.CultureInfo ci = System.Globalization.CultureInfo.InvariantCulture;
            if (p.Length != 4 || !int.TryParse(p[0], System.Globalization.NumberStyles.Integer, ci, out x) || !int.TryParse(p[1], System.Globalization.NumberStyles.Integer, ci, out y) ||
                !int.TryParse(p[2], System.Globalization.NumberStyles.Integer, ci, out w) || !int.TryParse(p[3], System.Globalization.NumberStyles.Integer, ci, out h)) return false;
            r = new Rectangle(x, y, w, h);
            return true;
        }

        protected override void OnMove(EventArgs e)
        {
            base.OnMove(e);
            RememberPlacement();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.F11 && !e.Handled)
            {
                WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized;
                e.Handled = true;
            }
        }

        public void Balloon(string title, string text, ToolTipIcon icon)
        {
            if (_tray == null || !_core.Settings.TrayNotifications) return;
            try { _tray.ShowBalloonTip(6000, title, text, icon); } catch { }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.DarkTitleBar(this);
            // Ergebnisse, die vor dem Fensterhandle kamen, gingen verloren -> Ist-Zustand der LEDs erneut lesen
            if (_core.Lighting != null) _core.Lighting.RequestReadback();
        }

        protected override void SetVisibleCore(bool value)
        {
            if (!_allowShow)
            {
                value = false;
                if (!IsHandleCreated) CreateHandle();
            }
            base.SetVisibleCore(value);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (WindowState != FormWindowState.Minimized)
            {
                _restoreState = WindowState;
                RememberPlacement();
            }
            if (WindowState == FormWindowState.Minimized && _core.Settings.MinimizeToTray && !_exiting && _opts.RenderDir == null)
            {
                Hide();
                ShowInTaskbar = false;
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_exiting && e.CloseReason == CloseReason.UserClosing && _core.Settings.CloseToTray && _opts.RenderDir == null)
            {
                e.Cancel = true;
                Hide();
                ShowInTaskbar = false;
                Balloon(AppInfo.Title, L.T("main.balloon.tray"), ToolTipIcon.Info);
                return;
            }
            if (!_exiting)
            {
                _exiting = true;
                FinishExit();
            }
            base.OnFormClosing(e);
        }

        /// <summary>BaronFan wird gerade beendet (keine Dialoge mehr öffnen).</summary>
        public bool Exiting { get { return _exiting; } }

        public void ExitApplication()
        {
            if (_exiting) return;
            _exiting = true;
            FinishExit();
            Close();
        }

        private void FinishExit()
        {
            try { if (_uiTimer != null) _uiTimer.Stop(); } catch { }
            try { _core.SaveSettings(); } catch { }
            ShowStatus(L.T("main.exiting"), Theme.Muted);
            Hide();
            if (_tray != null) _tray.Visible = false;
            Application.DoEvents();
            // Laufender Lüftertest (eigener Chipzugriff, unbekannte Modelle): abbrechen und warten, bis er zurückgegeben hat
            if (!CompatScanner.AbortFanTest(true, 5000))
                Log.Warn("Beenden: Lüftertest hat sich nicht innerhalb von 5 s beendet.");
            _core.Fans.Shutdown(true);
        }

        private void StartSignalListener()
        {
            try
            {
                _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, AppInfo.ShowEventName);
                _exitEvent = new EventWaitHandle(false, EventResetMode.AutoReset, AppInfo.ExitEventName);
            }
            catch (Exception ex)
            {
                Log.Warn("Signal-Ereignisse nicht verfügbar: " + ex.Message);
                return;
            }
            _signalThread = new Thread(delegate()
            {
                WaitHandle[] handles = new WaitHandle[] { _showEvent, _exitEvent };
                while (!IsDisposed)
                {
                    int idx;
                    try { idx = WaitHandle.WaitAny(handles); }
                    catch (ObjectDisposedException) { return; }
                    catch { Thread.Sleep(200); continue; }
                    // Fensterhandle kann kurz fehlen (Start, ShowInTaskbar-Wechsel) – dann kurz warten statt aufzugeben
                    for (int wait = 0; wait < 50 && !IsHandleCreated && !IsDisposed; wait++) Thread.Sleep(100);
                    if (IsDisposed) return;
                    try
                    {
                        if (idx == 0) BeginInvoke((MethodInvoker)ShowFromTray);
                        else
                        {
                            Log.Info("Beenden-Signal empfangen (Installer/Deinstallation).");
                            BeginInvoke((MethodInvoker)ExitApplication);
                            return;
                        }
                    }
                    catch (Exception ex) { Log.Warn("Signal konnte nicht zugestellt werden: " + ex.Message); }
                }
            });
            _signalThread.IsBackground = true;
            _signalThread.Name = "Signale";
            _signalThread.Start();
        }

        // ---------------- Laufende Aktualisierung ----------------

        private void OnUiTick(object sender, EventArgs e)
        {
            FanTelemetry t = _core.Fans.GetTelemetry();
            foreach (PageBase p in _pages) p.OnTelemetry(t);
            UpdateChips(t);

            SensorSnapshot s = t.Sensors;
            int cpuShown = s.CpuShown; // Kerntemperatur, falls die CPU sie liefert (sonst Regelwert)
            UpdateLiveCard(t, cpuShown);

            if (_tray != null)
            {
                string tip = string.Format("CPU {0} · GPU {1} · {2}",
                    cpuShown > 0 ? cpuShown + "°C" : "–", s.GpuTemp > 0 ? s.GpuTemp + "°C" : "–",
                    t.SafetyActive ? L.T("tray.tip.emergency") : (t.HardwareReady ? L.F("unit.rpmN", t.Rpm[0] + "/" + t.Rpm[1] + "/" + t.Rpm[2]) : L.T("tray.tip.bios")));
                if (tip.Length > 63) tip = tip.Substring(0, 63);
                if (_tray.Text != tip) _tray.Text = tip;
            }

            if (_statusUntil != DateTime.MinValue && DateTime.Now > _statusUntil)
            {
                _statusUntil = DateTime.MinValue;
                _status.ForeColor = Theme.Muted;
                _status.Text = t.SafetyActive ? L.F("main.emergencyActive", t.SafetyReason) : L.T("main.ready");
            }
        }

        /// <summary>
        /// Live-Karte: Lüfter 0 = CPU-Kühler, 1 = Front, 2 = Heck (FanEngine.FanNames). Mit Lüftersteuerung kommen die
        /// Drehzahlen vom Lüfterchip, sonst (Chip nicht bereit) von der Acer-Firmware wie auf der Monitor-Seite. GPU-Lüfter:
        /// letzter Wert des GPU-Lüfter-Threads (NVML, 5-s-Mittel für die Anzeige) – kein zusätzlicher Treiberaufruf.
        /// </summary>
        private void UpdateLiveCard(FanTelemetry t, int cpuShown)
        {
            SensorSnapshot s = t.Sensors;
            int cpuFan, front, rear;
            bool frontWarn = false, rearWarn = false;
            if (t.HardwareReady)
            {
                cpuFan = t.Rpm[0]; front = t.Rpm[1]; rear = t.Rpm[2];
                frontWarn = t.RpmStale[1]; rearWarn = t.RpmStale[2];
            }
            else
            {
                cpuFan = s.CpuFanRpm > 0 ? s.CpuFanRpm : -1;
                front = s.SysFan1Rpm > 0 ? s.SysFan1Rpm : -1;
                rear = s.SysFan2Rpm > 0 ? s.SysFan2Rpm : -1;
            }
            string gpuFan = "";
            if (_core.GpuFan.Caps.CanRead)
            {
                GpuFanTelemetry gt = _core.GpuFan.GetTelemetry();
                int rpm = gt.RpmShown.Length > 0 ? gt.RpmShown[0] : -1;
                int pct = gt.Percent.Length > 0 ? gt.Percent[0] : -1;
                gpuFan = rpm >= 0 ? Num(rpm) : pct >= 0 ? pct + " %" : "";
            }
            _side.Set(cpuShown > 0 ? cpuShown + " °C" : "–", cpuFan >= 0 ? Num(cpuFan) : "",
                      s.GpuTemp > 0 ? s.GpuTemp + " °C" : "–", gpuFan,
                      L.T("chart.legend.front"), front >= 0 ? Num(front) : "–", frontWarn,
                      L.T("chart.legend.rear"), rear >= 0 ? Num(rear) : "–", rearWarn,
                      L.T("unit.rpm"));
        }

        private static string Num(int v) { return v.ToString(System.Globalization.CultureInfo.CurrentCulture); }

        private void UpdateChips(FanTelemetry t)
        {
            if (!_core.Fans.HardwareReady) _chipFans.Set(L.T("chip.fans.na"), Theme.Warn);
            else if (t.SafetyActive) _chipFans.Set(L.T("chip.fans.emergency"), Theme.Danger);
            else if (t.Suspended) _chipFans.Set(L.T("chip.fans.standby"), Theme.Muted);
            else
            {
                int active = 0;
                for (int i = 0; i < 3; i++) if (t.Controlled[i]) active++;
                _chipFans.Set(active == 0 ? L.T("chip.fans.bios") : L.F("chip.fans.active", active), active == 0 ? Theme.Muted : Theme.Ok);
            }

            if (!_core.Lighting.Available) _chipLed.Set(L.T("chip.led.na"), Theme.Warn);
            else if (!_lastLedOk) _chipLed.Set(L.T("chip.led.unconfirmed"), Theme.Warn);
            else if (_core.Settings.Lighting != null && _core.Settings.Lighting.LightsOff) _chipLed.Set(L.T("chip.led.off"), Theme.Muted);
            else _chipLed.Set(L.T("chip.led.ready"), Theme.Accent);
        }

        private System.Windows.Forms.Timer _saveTimer;

        /// <summary>Speichert die Einstellungen gebündelt 1,5 s nach der letzten Änderung.</summary>
        public void ScheduleSave()
        {
            if (_saveTimer == null)
            {
                _saveTimer = new System.Windows.Forms.Timer();
                _saveTimer.Interval = 1500;
                _saveTimer.Tick += delegate
                {
                    _saveTimer.Stop();
                    _core.SaveSettings();
                };
            }
            _saveTimer.Stop();
            _saveTimer.Start();
        }

        public void ShowStatus(string text, Color color)
        {
            if (InvokeRequired) { BeginInvoke((MethodInvoker)delegate { ShowStatus(text, color); }); return; }
            _status.Text = text;
            _status.ForeColor = color;
            _statusUntil = DateTime.Now.AddSeconds(8);
        }

        private void OnSafetyChanged(bool active, string reason)
        {
            if (IsDisposed) return;
            try
            {
                BeginInvoke((MethodInvoker)delegate
                {
                    if (active)
                    {
                        ShowStatus(L.F("main.safety.status", reason), Theme.Danger);
                        Balloon(L.T("main.safety.balloonTitle"), L.F("main.safety.balloon", reason), ToolTipIcon.Warning);
                    }
                    else
                    {
                        ShowStatus(L.T("fan.msg.resumed"), Theme.Ok);
                        Balloon(L.T("main.safety.okTitle"), L.T("main.safety.ok"), ToolTipIcon.Info);
                    }
                    FansPage.OnSafetyChanged(active, reason);
                });
            }
            catch { }
        }

        private void OnGpuEmergency(bool active)
        {
            if (IsDisposed) return;
            try
            {
                BeginInvoke((MethodInvoker)delegate
                {
                    if (active)
                    {
                        ShowStatus(L.F("gpu.emergency.status", GpuFanController.EmergencyC), Theme.Danger);
                        Balloon(L.T("gpu.emergency.balloonTitle"), L.F("gpu.emergency.balloon", GpuFanController.EmergencyC), ToolTipIcon.Warning);
                    }
                    else ShowStatus(L.T("gpu.emergency.over"), Theme.Ok);
                });
            }
            catch { }
        }

        private void OnLightingCompleted(LightingResult r)
        {
            if (IsDisposed) return;
            try
            {
                BeginInvoke((MethodInvoker)delegate
                {
                    if (!r.IsReadback)
                    {
                        _lastLedOk = r.Success;
                        _lastLedMessage = r.Message;
                    }
                    LightingPage.OnLightingResult(r);
                    UpdateChips(_core.Fans.GetTelemetry());
                });
            }
            catch { }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                try { Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged; } catch { }
                L.Changed -= OnLanguageChanged;
                try { if (_tray != null) { _tray.Visible = false; _tray.Dispose(); } } catch { }
                try { if (_showEvent != null) _showEvent.Close(); } catch { }
                try { if (_exitEvent != null) _exitEvent.Close(); } catch { }
                Instance = null;
            }
            base.Dispose(disposing);
        }
    }

    /// <summary>Speichert jede Seite als PNG (für Tests/Screenshots: --render-ui &lt;Ordner&gt;).</summary>
    internal sealed class UiRenderer
    {
        private readonly MainForm _form;
        private readonly string _dir;
        private int _step;
        private readonly System.Windows.Forms.Timer _timer = new System.Windows.Forms.Timer();
        private readonly List<KeyValuePair<string, MethodInvoker>> _steps = new List<KeyValuePair<string, MethodInvoker>>();

        public UiRenderer(MainForm form, string dir)
        {
            _form = form;
            _dir = dir;
            // Jeder Schritt: erst vorbereiten (Seite wählen, Zustand setzen), beim nächsten Takt aufnehmen
            Add("1_luefter", delegate { _form.SelectPage(0); });
            Add("1b_luefter_erweitert", delegate { _form.FansPage.PreviewAdvanced(true); });
            Add("1c_luefter_zu", delegate { _form.FansPage.PreviewAdvanced(false); });
            Add("2_gpu_aus", delegate { _form.SelectPage(1); _form.GpuPage.PreviewMode(FanMode.Auto, false); });
            Add("2a_gpu_auto", delegate { _form.GpuPage.PreviewMode(FanMode.Auto, true); });
            Add("2b_gpu_fest", delegate { _form.GpuPage.PreviewMode(FanMode.Manual, true); });
            Add("2c_gpu_kennlinie", delegate { _form.GpuPage.PreviewMode(FanMode.Curve, true); });
            Add("3_beleuchtung", delegate { _form.SelectPage(2); _form.LightingPage.PreviewMode(true); });
            Add("3b_beleuchtung_zonen", delegate { _form.LightingPage.PreviewMode(false); });
            Add("4_monitor", delegate { _form.SelectPage(3); });
            Add("5_einstellungen", delegate { _form.SelectPage(4); _form.SettingsPage.PreviewScroll(false); });
            Add("5b_einstellungen_unten", delegate { _form.SettingsPage.PreviewScroll(true); });
            // Sprachwechsel zur Laufzeit (wie über die Auswahlliste, aber ohne zu speichern): Oberfläche baut sich neu auf
            Add("6_nach_sprachwechsel", delegate { L.Switch(L.Code == "de" ? "en" : "de"); });
            Add("6b_nach_sprachwechsel_gpu", delegate { _form.SelectPage(1); });
        }

        private void Add(string name, MethodInvoker prepare)
        {
            _steps.Add(new KeyValuePair<string, MethodInvoker>(name, prepare));
        }

        public void Start()
        {
            Directory.CreateDirectory(_dir);
            _steps[0].Value();
            _timer.Interval = 3500;
            _timer.Tick += Tick;
            _timer.Start();
        }

        private void Tick(object sender, EventArgs e)
        {
            if (_step < _steps.Count)
            {
                try
                {
                    using (Bitmap bmp = new Bitmap(_form.Width, _form.Height))
                    {
                        _form.DrawToBitmap(bmp, new Rectangle(0, 0, _form.Width, _form.Height));
                        bmp.Save(Path.Combine(_dir, _steps[_step].Key + ".png"), System.Drawing.Imaging.ImageFormat.Png);
                    }
                }
                catch (Exception ex) { Log.Warn("Render: " + ex.Message); }
                _step++;
                if (_step < _steps.Count)
                {
                    try { _steps[_step].Value(); } catch (Exception ex) { Log.Warn("Render-Schritt: " + ex.Message); }
                }
                _timer.Interval = 2000;
            }
            else
            {
                _timer.Stop();
                _form.ExitApplication();
            }
        }
    }
}
