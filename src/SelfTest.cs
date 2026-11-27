using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Principal;
using System.Text;
using System.Threading;

namespace BaronFan
{
    /// <summary>
    /// Selbsttest ohne Oberfläche:  BaronFan.exe --selftest [Berichtsdatei] [--ledtest] [--fantest]
    ///   ohne Zusatzoptionen: nur lesend
    ///   --ledtest : setzt kurz Testfarben und stellt danach den vorherigen Firmware-Zustand wieder her
    ///   --fantest : dreht den Front-Lüfter 4 s höher und gibt ihn danach an das BIOS zurück
    ///   --gputest : dreht den GPU-Lüfter 8 s höher (nur unterstützte NVIDIA-Karten, GPU unter 75 °C) und gibt ihn
    ///               danach an die Treiber-Automatik zurück
    /// </summary>
    public static class SelfTest
    {
        private static StringBuilder _sb;

        private static void W(string line)
        {
            _sb.AppendLine(line);
            try { Console.WriteLine(line); } catch { }
        }

        public static int Run(StartupOptions opts)
        {
            _sb = new StringBuilder();
            string file = opts.ReportFile ?? Path.Combine(AppPaths.DataDir, "selbsttest.txt");
            int rc = 0;
            W("=== BaronFan " + AppInfo.Version + " – Selbsttest " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + " ===");
            bool admin = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);
            W("Admin: " + admin + " | 64-Bit-Prozess: " + Environment.Is64BitProcess + " | OS: " + Environment.OSVersion.VersionString);
            W("Programmordner: " + AppPaths.InstallDir);
            W("PawnIO installiert: " + File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"PawnIO\PawnIOLib.dll")));
            W("LibreHardwareMonitorLib: " + (ItePwmController.FindLibrary() ?? "FEHLT"));

            bool otherInstance = false;
            try
            {
                Mutex m;
                otherInstance = Mutex.TryOpenExisting(AppInfo.InstanceMutexName, out m);
                if (m != null) m.Dispose();
            }
            catch { }
            if (otherInstance) W("HINWEIS: BaronFan läuft bereits – Schreibtests werden übersprungen.");

            AcerGamingWmi wmi = null;
            GpuSensor gpu = null;
            ItePwmController ite = null;
            try
            {
                // ---------- Acer-WMI ----------
                ModelInfo model = ModelInfo.Detect();
                W("Gerät: " + model.Describe());
                wmi = new AcerGamingWmi();
                LightZones.Configure(model.Family, wmi.Available ? wmi.ProbeAreas() : null);
                W("");
                W("[Acer-WMI] " + wmi.Status + " | LED-Befehlsform: " + (wmi.LedLongForm ? "16 Byte" : "8 Byte") + " | Zonen: " + string.Join(", ", LightZones.Names));
                if (wmi.Available)
                {
                    int[] ids = new int[] { 1, 2, 3, 4, 5, 6, 7 };
                    string[] names = new string[] { "CPU-Temperatur", "CPU-Lüfter", "Systemtemperatur", "Systemlüfter 1", "Systemlüfter 2", "(6)", "Systemlüfter 3" };
                    for (int i = 0; i < ids.Length; i++)
                    {
                        int v;
                        bool ok = wmi.TryReadSensor(ids[i], out v);
                        W(string.Format(CultureInfo.InvariantCulture, "  Sensor {0} {1,-18}: {2}", ids[i], names[i], ok ? v.ToString(CultureInfo.InvariantCulture) : "nicht verfügbar"));
                    }
                    W("  Beleuchtung:");
                    _sb.Append(wmi.DescribeLighting());
                }

                // ---------- GPU ----------
                gpu = new GpuSensor();
                W("");
                W("[GPU] " + gpu.Status + " | Temperatur: " + gpu.ReadTemp() + " °C");
                if (opts.GpuTest)
                {
                    if (otherInstance) W("[GPU-Lüfter-Test] übersprungen – BaronFan läuft bereits.");
                    else if (!GpuFanTest(gpu)) rc = 4;
                }

                // ---------- ITE (nur auf Acer-Geräten prüfen) ----------
                W("");
                // Läuft das Programm parallel, eine eigene Sicherungsdatei verwenden, um dessen Sicherung nicht anzufassen.
                ite = new ItePwmController(otherInstance ? "selftest" : "main");
                try
                {
                    if (!model.IsAcer) throw new InvalidOperationException("kein Acer-Gerät – Super-I/O wird nicht angesprochen");
                    W("[ITE] Lüftersteuerung für dieses Modell " + (model.FanControlVerified ? "GEPRÜFT" : "nicht geprüft (nur experimentell)"));
                    ite.Initialize();
                    W(string.Format(CultureInfo.InvariantCulture, "[ITE] Chip 0x8637 erkannt, Basisadresse 0x{0:X4}", ite.BaseAddress));
                    for (int round = 1; round <= 3; round++)
                    {
                        using (ite.Lock(1000))
                        {
                            W(string.Format(CultureInfo.InvariantCulture, "  Lauf {0}: U/min {1} / {2} / {3} | {4}", round,
                                ite.ReadRpmUnlocked(0), ite.ReadRpmUnlocked(1), ite.ReadRpmUnlocked(2), ite.DumpRegistersUnlocked()));
                        }
                        Thread.Sleep(600);
                    }
                }
                catch (Exception ex)
                {
                    W("[ITE] FEHLER: " + ex.Message);
                    rc = 2;
                    ite.Dispose();
                    ite = null;
                }

                if (opts.LedTest && !otherInstance && wmi != null && wmi.Available) LedTest(wmi);
                if (opts.FanTest && !otherInstance && ite != null)
                {
                    if (model.FanControlVerified) FanTest(ite);
                    else W("[Lüfter-Test] übersprungen – Modell nicht geprüft.");
                }
            }
            catch (Exception ex)
            {
                W("UNERWARTETER FEHLER: " + ex);
                rc = 3;
            }
            finally
            {
                if (ite != null) { try { ite.RestoreAllAndForget(); } catch { } ite.Dispose(); }
                if (gpu != null) gpu.Dispose();
                if (wmi != null) wmi.Dispose();
            }

            W("");
            W(rc == 0 ? "Selbsttest abgeschlossen." : "Selbsttest mit Fehlern abgeschlossen (Code " + rc + ").");
            try { File.WriteAllText(file, Privacy.Scrub(_sb.ToString()), new UTF8Encoding(true)); } catch { }
            Log.Info("Selbsttest beendet (Code " + rc + "), Bericht: " + file);
            return rc;
        }

        private static string GpuLine(GpuFanController c)
        {
            GpuFanTelemetry t = c.GetTelemetry();
            return string.Format(CultureInfo.InvariantCulture, "{0} °C | {1} % | {2} U/min | Regelart {3} | gesteuert {4}",
                t.Temp, t.Percent.Length > 0 ? t.Percent[0] : -1, t.Rpm.Length > 0 ? t.Rpm[0] : -1,
                c.ReadPolicy(0) == 0 ? "Treiber" : c.ReadPolicy(0) == 1 ? "manuell" : "?", t.Controlled);
        }

        /// <summary>GPU-Lüfter kurz höher drehen und an den Treiber zurückgeben. Liefert false bei einem Fehler.</summary>
        private static bool GpuFanTest(GpuSensor gpu)
        {
            W("");
            W("[GPU-Lüfter-Test]");
            GpuFanController c = new GpuFanController(gpu);
            bool ok = true;
            try
            {
                GpuFanCaps caps = c.Caps;
                W("  " + caps.Name + " | Lüfter " + caps.FanCount + " | Bereich " + caps.MinPercent + "–" + caps.MaxPercent + " % | Treiber " + caps.Driver);
                if (!caps.CanWrite) { W("  übersprungen – " + caps.Reason); return true; }
                FanConfig cfg = new FanConfig();
                cfg.Mode = FanMode.Auto;
                c.Allowed = true;
                c.Apply(cfg);
                c.Start();
                Thread.Sleep(2500);
                GpuFanTelemetry t0 = c.GetTelemetry();
                W("  vorher:        " + GpuLine(c));
                if (t0.Temp <= 0 || t0.Temp >= GpuFanController.ResumeBelowC) { W("  übersprungen – GPU-Temperatur " + t0.Temp + " °C"); return true; }
                int now = t0.Percent.Length > 0 ? t0.Percent[0] : c.MinPercent;
                int target = Math.Max(c.MinPercent, Math.Min(c.MaxPercent, Math.Max(50, now + 20)));
                W("  Test: fest " + target + " % für 8 s");
                cfg.Mode = FanMode.Manual;
                cfg.ManualPercent = target;
                c.Apply(cfg);
                int reached = -1;
                for (int s = 1; s <= 8; s++)
                {
                    Thread.Sleep(1000);
                    GpuFanTelemetry t = c.GetTelemetry();
                    if (t.Percent.Length > 0) reached = t.Percent[0];
                    W("  nach " + s + " s:      " + GpuLine(c));
                    if (t.Temp >= GpuFanController.EmergencyC) break;
                }
                bool raised = reached >= target - 5;
                W("  Sollwert erreicht: " + (raised ? "ja" : "NEIN"));
                cfg.Mode = FanMode.Auto;
                c.Apply(cfg);
                Thread.Sleep(3000);
                W("  zurück:        " + GpuLine(c));
                bool back = !c.GetTelemetry().Controlled && c.ReadPolicy(0) != 1 && !GpuFanController.MarkerExists;
                W("  Treiber-Automatik wiederhergestellt: " + (back ? "ja" : "NEIN"));
                ok = raised && back;
            }
            catch (Exception ex)
            {
                W("  FEHLER: " + ex.Message);
                ok = false;
            }
            finally
            {
                c.Dispose(); // gibt in jedem Fall an den Treiber zurück
                W("  nach Beenden:  Regelart " + (c.ReadPolicy(0) == 0 ? "Treiber" : c.ReadPolicy(0) == 1 ? "manuell" : "?") + " | Merkerdatei " + (GpuFanController.MarkerExists ? "VORHANDEN" : "entfernt"));
            }
            return ok;
        }

        private static void LedTest(AcerGamingWmi wmi)
        {
            W("");
            W("[LED-Test] Sichere aktuellen Zustand …");
            List<int> areas = new List<int>();
            areas.Add(0);
            for (int z = 0; z < LightZones.Count; z++) areas.Add(LightZones.Area(z));
            List<ZoneEffect> original = new List<ZoneEffect>();
            foreach (int area in areas)
            {
                ZoneEffect fx;
                if (!wmi.TryReadZone(area, out fx)) { W("  Bereich " + area + " nicht lesbar – LED-Test abgebrochen."); return; }
                original.Add(fx);
                W("  Bereich " + area + ": " + fx.Effect + " " + fx.Color + " Hell " + fx.Brightness + " Tempo " + fx.Speed + " Dauer " + fx.Duration);
            }

            Step(wmi, 0, ZoneEffect.Make(LightEffect.Static, "#00AEC7", 100, 3, 3, false), "Global statisch Cyan");
            Thread.Sleep(1500);
            Step(wmi, 0, ZoneEffect.Make(LightEffect.Static, "#FFFFFF", 30, 3, 3, false), "Global statisch Weiß 30 % (Helligkeitstest)");
            LedColorReadback c;
            if (wmi.TryGetColor(0, out c)) W("    Firmware meldet Helligkeit: " + c.Brightness);
            Thread.Sleep(1500);
            if (LightZones.Count >= 2)
            {
                Step(wmi, LightZones.Area(1), ZoneEffect.Make(LightEffect.Breathing, "#FF0000", 100, 4, 3, false), LightZones.Name(1) + " pulsierend Rot");
                Thread.Sleep(1500);
            }
            int last = LightZones.Count - 1;
            Step(wmi, LightZones.Area(last), ZoneEffect.Make(LightEffect.Static, "#A000FF", 100, 3, 3, false), LightZones.Name(last) + " statisch Lila");
            Thread.Sleep(1500);
            Step(wmi, 0, ZoneEffect.Make(LightEffect.Rainbow, "#00AEC7", 100, 5, 3, false), "Global Regenbogen");
            Thread.Sleep(2000);

            W("[LED-Test] Stelle ursprünglichen Zustand wieder her …");
            for (int k = 0; k < areas.Count; k++)
                Step(wmi, areas[k], original[k], "  Bereich " + areas[k] + " zurück");
            W("  Ergebnis:");
            _sb.Append(wmi.DescribeLighting());
        }

        private static void Step(AcerGamingWmi wmi, int area, ZoneEffect fx, string label)
        {
            bool ok = false;
            string detail = "";
            for (int attempt = 1; attempt <= 3 && !ok; attempt++)
            {
                if (!wmi.SetEffect(area, fx, out detail)) { Thread.Sleep(60); continue; }
                Thread.Sleep(60);
                string v;
                ok = wmi.Verify(area, fx, out v);
                if (!ok) detail += " | Prüfung: " + v;
            }
            W("  " + label + ": " + (ok ? "OK" : "NICHT BESTÄTIGT") + " – " + detail);
        }

        private static void FanTest(ItePwmController ite)
        {
            W("");
            W("[Lüfter-Test] Front-Lüfter (Lüfter 2) für 4 s höher drehen …");
            int before, dutyBefore;
            using (ite.Lock(1000))
            {
                before = ite.ReadRpmUnlocked(1);
                dutyBefore = ite.ReadDutyUnlocked(1);
            }
            int target = (int)Math.Round(dutyBefore * 100.0 / 255.0) >= 60 ? 100 : 75;
            W(string.Format(CultureInfo.InvariantCulture, "  vorher: {0} U/min, Duty 0x{1:X2} ({2} %) -> Test mit {3} %", before, dutyBefore, (int)Math.Round(dutyBefore * 100.0 / 255.0), target));
            try
            {
                for (int s = 1; s <= 4; s++)
                {
                    using (ite.Lock(1000))
                    {
                        ite.SetManualUnlocked(1, target, FanEngine.MinPercent[1]);
                    }
                    Thread.Sleep(1000);
                    using (ite.Lock(1000))
                    {
                        W(string.Format(CultureInfo.InvariantCulture, "  nach {0} s: {1} U/min, Duty 0x{2:X2}", s, ite.ReadRpmUnlocked(1), ite.ReadDutyUnlocked(1)));
                    }
                }
            }
            finally
            {
                ite.RestoreAll();
            }
            Thread.Sleep(3000);
            using (ite.Lock(1000))
            {
                W(string.Format(CultureInfo.InvariantCulture, "  zurück an BIOS: {0} U/min | {1}", ite.ReadRpmUnlocked(1), ite.DumpRegistersUnlocked()));
            }
        }
    }
}
