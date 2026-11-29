using System;
using System.Diagnostics;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("BaronFan")]
[assembly: AssemblyDescription("BaronFan – Lüfter & RGB für Acer Predator Orion (inoffiziell)")]
[assembly: AssemblyCompany("BaronLabs")]
[assembly: AssemblyProduct("BaronFan")]
[assembly: AssemblyCopyright("© 2026 BaronLabs · GPL-3.0")]
[assembly: AssemblyVersion("1.1.3.0")]
[assembly: AssemblyFileVersion("1.1.3.0")]
[assembly: AssemblyInformationalVersion("1.1.3")]

namespace BaronFan
{
    public sealed class StartupOptions
    {
        public bool Install;
        public bool Uninstall;
        public bool Purge;
        public bool Quiet;
        public bool Minimized;
        public bool SelfTest;
        public string ReportFile;
        public bool LedTest;
        public bool FanTest;
        public bool GpuTest;
        public string RenderDir;
        public string DataDir;
        /// <summary>Sprache erzwingen („de“/„en“), z. B. für Screenshots. Wird nicht gespeichert.</summary>
        public string Lang;
        /// <summary>Nur Test: Installationsdialog als PNG in diesen Ordner speichern.</summary>
        public string RenderInstaller;
        /// <summary>Neustart aus dem Programm: auf das Ende der alten Instanz warten.</summary>
        public bool Restart;

        public static StartupOptions Parse(string[] args)
        {
            StartupOptions o = new StartupOptions();
            for (int i = 0; i < args.Length; i++)
            {
                string a = (args[i] ?? "").Trim();
                string k = a.TrimStart('-', '/').ToLowerInvariant();
                string next = i + 1 < args.Length ? args[i + 1] : null;
                bool nextIsValue = next != null && !next.StartsWith("--");
                switch (k)
                {
                    case "install": o.Install = true; break;
                    case "uninstall": o.Uninstall = true; break;
                    case "purge": o.Purge = true; break;
                    case "quiet": o.Quiet = true; break;
                    case "minimized": o.Minimized = true; break;
                    case "selftest":
                        o.SelfTest = true;
                        if (nextIsValue) { o.ReportFile = next; i++; }
                        break;
                    case "ledtest": o.LedTest = true; break;
                    case "fantest": o.FanTest = true; break;
                    case "gputest": o.GpuTest = true; break;
                    case "render-ui": if (nextIsValue) { o.RenderDir = next; i++; } break;
                    case "datadir": if (nextIsValue) { o.DataDir = next; i++; } break;
                    case "restart": o.Restart = true; break;
                    case "lang": if (nextIsValue) { o.Lang = next; i++; } break;
                    case "render-installer": if (nextIsValue) { o.RenderInstaller = next; i++; } break;
                }
            }
            return o;
        }
    }

    /// <summary>Hält alle Dienste zusammen (Sensoren, Lüfter, Beleuchtung, Profile, Einstellungen).</summary>
    public sealed class AppCore : IDisposable
    {
        public AppSettings Settings { get; private set; }
        public AcerGamingWmi Wmi { get; private set; }
        public GpuSensor Gpu { get; private set; }
        public GpuFanController GpuFan { get; private set; }
        /// <summary>Screenshot-Modus (--render-ui): keinerlei Schreibzugriffe auf Hardware.</summary>
        public bool Preview { get; private set; }
        public SensorHub Sensors { get; private set; }
        public FanEngine Fans { get; private set; }
        public LightingService Lighting { get; private set; }
        public FanProfileStore FanProfiles { get; private set; }
        public LightingProfileStore LightingProfiles { get; private set; }
        public ModelInfo Model { get; private set; }

        private bool _started;

        public void Start(StartupOptions opts)
        {
            // Gerät und Lichtzonen zuerst bestimmen: Profile/Einstellungen werden auf die Zonenzahl normalisiert
            Model = ModelInfo.Detect();
            Wmi = new AcerGamingWmi();
            LightZones.Configure(Model.Family, Wmi.Available ? Wmi.ProbeAreas() : null);

            Settings = AppSettings.Load();
            ModelInfo.SetLocallyVerified(Settings.CompatibleModels);
            if (opts.RenderDir == null) CompatScanner.RegisterReported(this); // gemeldete Modelle (z. B. PO3-630): 70-%-Grenze setzen
            FanProfiles = new FanProfileStore(AppPaths.FanProfilesDir);
            FanProfiles.EnsureDefaults(Settings.CpuCoolerAftermarket);
            LightingProfiles = new LightingProfileStore(AppPaths.LightingProfilesDir);
            LightingProfiles.EnsureDefaults();

            Gpu = new GpuSensor();
            Sensors = new SensorHub(Wmi, Gpu);
            Sensors.Start();

            // Screenshot-Modus (--render-ui): niemals Lüfter- oder LED-Hardware beschreiben (läuft evtl. neben der echten Instanz)
            bool preview = opts.RenderDir != null;
            Preview = preview;

            // GPU-Lüfter: Fähigkeiten nur lesend prüfen; Standard ist die Treiber-Automatik
            GpuFan = new GpuFanController(Gpu);
            GpuFan.ReadOnly = preview;
            GpuFan.Allowed = Settings.GpuFanExperimental;
            GpuFan.Apply(Settings.GpuFan);
            GpuFan.Start();

            Fans = new FanEngine(Sensors);
            ApplyLimits();
            if (preview) Fans.DisableHardware(L.T("fan.err.preview"));
            else Fans.Initialize(Model, Settings.AllowExperimentalFanControl);
            FanProfile working = Settings.WorkingFanProfile;
            if (working == null) working = FanProfiles.Get(Settings.ActiveFanProfile);
            if (working == null) working = FanProfile.Defaults(Settings.CpuCoolerAftermarket)[0];
            working.Normalize();
            working = UpdatedWorkingProfile(working);
            Settings.WorkingFanProfile = working;
            Fans.ApplyProfile(working);
            if (!preview)
            {
                // Freeze-Fix PO3-630 (Log 1.1.2): Acer-WMI-Abfragen (Firmware-Aufruf/SMI) hingen bei aktiver Lüftersteuerung
                // gelegentlich 2,6 s und mit ihnen das ganze System. Deshalb während der Lüftersteuerung KEINE Firmware-Abfragen:
                //  * CPU-Temperatur direkt aus der CPU (MSR),
                //  * Systemtemperatur und 4. Lüfter vom Lüfterchip – die Register werden hier, VOR der Übernahme, per Abgleich
                //    mit den Firmware-Werten bestimmt (ohne Lüftersteuerung liefen diese Abfragen ohne Hänger).
                FanEngine fe = Fans;
                string msrErr;
                CpuMsrTemp msr = CpuMsrTemp.TryCreate(out msrErr);
                if (msr != null) Sensors.UseCpuMsr(msr);
                else Log.Info("CPU-Temperatur aus der CPU (MSR) nicht verfügbar: " + msrErr + " – Quelle bleibt Acer-WMI.");
                // Ohne Acer-WMI gibt es keine Firmware-Werte, die pausiert werden könnten (sonst Anzeige „pausiert“)
                if (!Wmi.Available) Sensors.FirmwareHasSysTemp = Sensors.FirmwareHasFan4 = false;
                if (fe.HardwareReady && Wmi.Available)
                {
                    try
                    {
                        ChipSensorMap map = ChipSensorMap.Learn(Wmi, fe.Chip, msr);
                        if (map.CpuTempReg >= 0) Sensors.ChipCpuTemp = () => map.ReadCpuTemp(fe.Chip);
                        if (map.SysTempReg >= 0) Sensors.ChipSysTemp = () => map.ReadSysTemp(fe.Chip);
                        if (map.Fan4Index >= 0) Sensors.ChipFan4 = () => map.ReadFan4(fe.Chip);
                        Sensors.FirmwareHasSysTemp = map.FirmwareSys;
                        Sensors.FirmwareHasFan4 = map.FirmwareFan4;
                    }
                    catch (Exception ex) { Log.Warn("Sensorabgleich fehlgeschlagen: " + ex.Message); }
                }
                StallWatch.FansControlled = () => fe.HardwareReady && fe.Chip.AnyTouched;
                Sensors.ChipInUse = StallWatch.FansControlled;
            }
            Fans.Start();
            if (!preview) StallWatch.Start(); // protokolliert Systemhänger (Freeze-Meldungen zuordnen)

            Lighting = new LightingService(Wmi);
            Lighting.ReadOnly = preview;
            Lighting.Start();
            if (!preview && Settings.Lighting != null && Settings.ApplyLightingOnStart)
                Lighting.ApplyDelayed(Settings.Lighting, opts.Minimized ? Settings.LightingStartDelaySeconds : 0, true);
            Lighting.RequestReadback();

            SystemEvents.PowerModeChanged += OnPowerModeChanged;
            SystemEvents.SessionEnding += OnSessionEnding;
            _started = true;
            Log.Info("Dienste gestartet. Lüfter: " + (Fans.HardwareReady ? "bereit" : "nicht verfügbar (" + Fans.InitError + ")") + ", Licht: " + Wmi.Status);
        }

        /// <summary>Aktives Standardprofil noch unverändert mit veralteten Kurven (1.0 oder anderer CPU-Kühler)?
        /// -> die aktuellen Kurven aus dem Profilordner übernehmen. Eigene/geänderte Profile bleiben, wie sie sind.</summary>
        private FanProfile UpdatedWorkingProfile(FanProfile working)
        {
            if (!FanProfile.IsOutdatedDefault(working, Settings.ActiveFanProfile, Settings.CpuCoolerAftermarket)) return working;
            FanProfile updated = FanProfiles.Get(Settings.ActiveFanProfile);
            return updated != null ? updated.Clone() : working;
        }

        /// <summary>Nach dem Umschalten des CPU-Kühlers: unveränderte Standardprofile (und das aktive, falls unverändert)
        /// auf die passenden Kurven setzen. Gibt true zurück, wenn sich das aktive Profil geändert hat.</summary>
        public bool SyncDefaultProfilesForCooler()
        {
            FanProfiles.EnsureDefaults(Settings.CpuCoolerAftermarket);
            FanProfile working = Settings.WorkingFanProfile;
            if (working == null) return false;
            FanProfile updated = UpdatedWorkingProfile(working);
            if (ReferenceEquals(updated, working)) return false;
            Settings.WorkingFanProfile = updated;
            Fans.ApplyProfile(updated);
            return true;
        }

        public void ApplyLimits()
        {
            Fans.CpuLimitC = Settings.CpuLimitC;
            Fans.GpuLimitC = Settings.GpuLimitC;
            Fans.WatchdogSeconds = Settings.WatchdogSeconds;
            Fans.AutoResume = Settings.AutoResumeAfterCooldown;
            for (int i = 0; i < 3; i++) Fans.MaxPercent[i] = Settings.FanMaxPercent[i];
            Fans.MaxRpm[0] = Settings.CpuFanMaxRpm;
            Fans.MaxRpm[1] = Settings.CaseFanMaxRpm;
            Fans.MaxRpm[2] = Settings.CaseFanMaxRpm;
            Fans.QuietMode = Settings.QuietMode;
            Fans.QuietSmoothingSeconds = Settings.QuietSmoothingSeconds;
            Fans.QuietDeadBandPercent = Settings.QuietDeadBandPercent;
            Fans.QuietHoldSeconds = Settings.QuietHoldSeconds;
            if (GpuFan != null)
            {
                // „Ruhige Regelung“ gilt auch für die GPU-Kennlinie (nur Glättung des Sollwerts)
                GpuFan.QuietSmoothingSeconds = Settings.QuietSmoothingSeconds;
                GpuFan.QuietDeadBandPercent = Settings.QuietDeadBandPercent;
                GpuFan.QuietHoldSeconds = Settings.QuietHoldSeconds;
                GpuFan.QuietMode = Settings.QuietMode;
            }
        }

        public void SaveSettings()
        {
            // Vorschau (--render-ui) verändert Einstellungen nur für die Screenshots (z. B. GPU-Opt-in, Modus) – nie speichern,
            // sonst übernähme die echte App sie beim nächsten Start, falls die Vorschau ohne --datadir lief.
            if (Preview || Settings == null) return;
            Settings.Save();
        }

        // Jedes Standby/Abmelden erhöht die Generation; ein verzögertes Fortsetzen gilt nur für seine eigene Generation.
        private int _powerGeneration;

        private void ResumeLater(int delayMs, bool reapplyLighting, string reason)
        {
            int gen = Interlocked.Increment(ref _powerGeneration);
            ThreadPool.QueueUserWorkItem(delegate
            {
                Thread.Sleep(delayMs);
                if (gen != Thread.VolatileRead(ref _powerGeneration)) return; // inzwischen erneut Standby -> verwerfen
                Log.Info(reason);
                Fans.Resume();
                if (GpuFan != null) GpuFan.Resume();
                if (reapplyLighting && Settings.Lighting != null && Settings.ApplyLightingOnStart)
                    Lighting.ApplyDelayed(Settings.Lighting, 5, true);
            });
        }

        private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
        {
            if (e.Mode == PowerModes.Suspend)
            {
                Interlocked.Increment(ref _powerGeneration);
                if (GpuFan != null) GpuFan.Suspend(); // vor dem Ruhezustand an die Treiber-Automatik
                CompatScanner.AbortFanTest(false, 1000); // laufender Lüftertest: sofort zurückgeben (Windows wartet nur ~2 s)
                Fans.Suspend();
            }
            else if (e.Mode == PowerModes.Resume)
            {
                ResumeLater(3000, true, "Aufgewacht.");
            }
        }

        private void OnSessionEnding(object sender, SessionEndingEventArgs e)
        {
            Log.Info("Windows wird abgemeldet/heruntergefahren – Lüfter an das BIOS übergeben.");
            try { SaveSettings(); } catch { }
            Interlocked.Increment(ref _powerGeneration);
            if (GpuFan != null) GpuFan.Suspend();
            CompatScanner.AbortFanTest(false, 3000);
            Fans.Suspend();
            // Läuft das Programm nach 60 s noch, wurde das Abmelden abgebrochen -> Steuerung fortsetzen
            ResumeLater(60000, false, "Abmelden/Herunterfahren wurde abgebrochen – Lüftersteuerung läuft weiter.");
        }

        public void Dispose()
        {
            if (_started)
            {
                SystemEvents.PowerModeChanged -= OnPowerModeChanged;
                SystemEvents.SessionEnding -= OnSessionEnding;
            }
            if (Lighting != null) Lighting.Dispose();
            // Sensor-Thread zuerst anhalten: Er liest seit 1.1.3 auch Register des Lüfterchips (CPU-/Systemtemperatur) und
            // soll nicht mehr zugreifen, während der Chip (PawnIO, ISA-Sperre) freigegeben wird. Die Lüfter sind zu diesem
            // Zeitpunkt bereits über Fans.Shutdown an das BIOS zurückgegeben.
            if (Sensors != null) Sensors.Dispose();
            if (Fans != null) Fans.Dispose();
            if (GpuFan != null) GpuFan.Dispose(); // Treiber-Automatik, bevor NVML entladen wird
            if (Gpu != null) Gpu.Dispose();
            if (Wmi != null) Wmi.Dispose();
        }
    }

    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            StartupOptions opts = StartupOptions.Parse(args);
            AppPaths.Init(opts.DataDir);
            Log.Init(AppPaths.LogsDir);
            Log.Info("==== " + AppInfo.Title + " " + AppInfo.Version + " startet (" + string.Join(" ", args) + ")");
            Theme.Init();
            // Sprache: --lang > Registry (Installer/App) > Einstellungsdatei > Windows-Anzeigesprache
            AppSettings peek = Json.Load<AppSettings>(AppPaths.SettingsFile);
            L.Init(L.Resolve(opts.Lang, peek != null ? peek.Language : null));
            Log.Info("Sprache: " + L.Code);

            // Muss vor dem ersten Fenster (auch vor jeder MessageBox) passieren
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);

            if (opts.RenderInstaller != null)
            {
                // Nur Screenshot des Installationsdialogs (beide Varianten) – installiert nichts
                System.IO.Directory.CreateDirectory(opts.RenderInstaller);
                InstallDialog.Show(true, System.IO.Path.Combine(opts.RenderInstaller, "installer_" + L.Code + ".png"));
                return 0;
            }

            if (opts.SelfTest)
            {
                int rc = SelfTest.Run(opts);
                if (opts.RenderDir == null) return rc;
            }

            if (opts.Install || opts.Uninstall)
            {
                string msg;
                bool ok;
                if (opts.Install)
                {
                    // Sichtbare Installation: erst Sprache wählen (Dialog in der gewählten Sprache);
                    // still (--quiet): Sprache aus --lang bzw. bisheriger Wahl/Windows-Sprache
                    if (!opts.Quiet && InstallDialog.Show(false) != InstallChoice.Install) return 1;
                    ok = SelfInstaller.Install(!opts.Quiet, out msg);
                }
                else
                {
                    if (!opts.Quiet && !Prompt.YesNo(null, AppInfo.Title, L.T("inst.uninstall.confirm"), MessageBoxIcon.Question)) return 1;
                    ok = SelfInstaller.Uninstall(opts.Purge, out msg);
                }
                if (!opts.Quiet && (!ok || opts.Uninstall))
                    Prompt.Info(null, AppInfo.Title, msg, ok ? MessageBoxIcon.Information : MessageBoxIcon.Error);
                return ok ? 0 : 1;
            }

            if (opts.RenderDir == null && !opts.Minimized && !opts.Restart && !SelfInstaller.RunningFromInstallDir)
            {
                if (SelfInstaller.OfferInstallation()) return 0;
            }

            bool createdNew;
            Mutex instance = new Mutex(true, AppInfo.InstanceMutexName, out createdNew);
            // Neustart: bis zu 20 s warten, bis die alte Instanz die Lüfter zurückgegeben und sich beendet hat
            for (int wait = 0; !createdNew && opts.Restart && wait < 40; wait++)
            {
                instance.Dispose();
                Thread.Sleep(500);
                instance = new Mutex(true, AppInfo.InstanceMutexName, out createdNew);
            }
            if (!createdNew)
            {
                if (opts.RenderDir == null)
                {
                    try
                    {
                        EventWaitHandle show = EventWaitHandle.OpenExisting(AppInfo.ShowEventName);
                        show.Set();
                    }
                    catch
                    {
                        Prompt.Info(null, AppInfo.Title, L.T("main.alreadyRunning"), MessageBoxIcon.Information);
                    }
                    return 0;
                }
            }

            try
            {
                Process p = Process.GetCurrentProcess();
                if (p.PriorityClass == ProcessPriorityClass.BelowNormal || p.PriorityClass == ProcessPriorityClass.Idle)
                    p.PriorityClass = ProcessPriorityClass.Normal;
            }
            catch { }

            AppCore core = new AppCore();
            AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e)
            {
                Log.Error("Schwerer Fehler: " + e.ExceptionObject);
                // Regelschleife anhalten, damit sie nach der Rückgabe nicht wieder manuelle Werte schreibt
                if (core.GpuFan != null) core.GpuFan.EmergencyRestore();
                try { CompatScanner.AbortFanTest(true, 2000); } catch { }
                if (core.Fans != null) core.Fans.Shutdown(false);
            };
            Application.ThreadException += delegate(object s, ThreadExceptionEventArgs e)
            {
                Log.Error("Fehler in der Oberfläche: " + e.Exception);
                MainForm f = MainForm.Instance;
                if (f != null) f.ShowStatus(L.F("main.internalError", e.Exception.Message), Theme.Warn);
            };

            try
            {
                core.Start(opts);
                using (MainForm form = new MainForm(core, opts))
                {
                    Application.Run(form);
                }
            }
            catch (Exception ex)
            {
                Log.Error("Kritischer Fehler: " + ex);
                if (core.GpuFan != null) core.GpuFan.EmergencyRestore();
                if (core.Fans != null) core.Fans.EmergencyRestore();
                try { Prompt.Info(null, AppInfo.Title, L.F("main.crash", ex.Message, AppPaths.LogsDir), MessageBoxIcon.Error); }
                catch { MessageBox.Show(ex.Message, AppInfo.Title, MessageBoxButtons.OK, MessageBoxIcon.Error); }
            }
            finally
            {
                try { core.SaveSettings(); } catch { }
                try { CompatScanner.AbortFanTest(true, 3000); } catch { } // nach normalem Beenden schon erledigt (sofort zurück)
                if (core.GpuFan != null) core.GpuFan.Shutdown();
                if (core.Fans != null) core.Fans.Shutdown(false);
                core.Dispose();
                Log.Info("==== Beendet");
                GC.KeepAlive(instance);
            }
            return 0;
        }
    }
}
