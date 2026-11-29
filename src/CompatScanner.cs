using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

namespace BaronFan
{
    /// <summary>Ein per Lüftertest freigeschaltetes Modell (wird in den Einstellungen gespeichert).</summary>
    public sealed class CompatEntry
    {
        public string Model { get; set; }
        public string Board { get; set; }
        public string Bios { get; set; }
        public string Chip { get; set; }
        public int FansResponding { get; set; }
        public string Date { get; set; }
    }

    public sealed class CompatScanResult
    {
        public readonly List<string> Lines = new List<string>();
        /// <summary>ITE 0x8637 gefunden und mindestens ein Lüfter liefert ein Drehzahlsignal.</summary>
        public bool FanTestPossible;
        public bool AlreadySupported;
        public string ChipText = "–";
        public string Verdict = "";
        public readonly bool[] FanResponds = new bool[3];
        public int Responding;
        public bool TestDone;
        public bool TestAborted;

        public string Text
        {
            get
            {
                StringBuilder sb = new StringBuilder();
                foreach (string l in Lines) sb.AppendLine(l);
                if (Verdict.Length > 0) sb.AppendLine().AppendLine(L.F("scan.result", Verdict));
                return sb.ToString();
            }
        }
    }

    /// <summary>
    /// Automatische Geräteerkennung: prüft alle Schnittstellen (nur lesend) und kann auf Wunsch einen kurzen
    /// Lüftertest machen. Reagieren die Lüfter, wird das Modell lokal freigeschaltet – so wird BaronFan auf weiteren
    /// Predator-Modellen nutzbar, ohne dass jedes Modell vorher im Programm eingetragen sein muss.
    /// Sicherheitsregeln: Geschrieben wird nur auf einen ITE 0x8637 (gleicher Chip wie im geprüften PO3-655),
    /// nur +10 Prozentpunkte, nie über 40 %, nur 3 s, mit Drehzahl- und Temperaturwächter, und jeder Lüfter wird
    /// sofort an das BIOS zurückgegeben. Freigeschaltete Fremdmodelle starten mit vorsichtigen 70 % Höchstgrenze.
    /// </summary>
    public static class CompatScanner
    {
        private static void Add(CompatScanResult r, string label, string value)
        {
            r.Lines.Add(string.Format(CultureInfo.InvariantCulture, "{0,-22} {1}", label + ":", value));
        }

        /// <summary>Nur lesende Prüfung aller Schnittstellen.</summary>
        public static CompatScanResult Scan(AppCore core)
        {
            CompatScanResult r = new CompatScanResult();
            ModelInfo m = core.Model;
            Add(r, L.T("scan.device"), L.F("scan.deviceValue", (m.Manufacturer + " " + m.Model).Trim(), m.Board, m.Bios));
            Add(r, L.T("scan.family"), m.Family == ModelFamily.Unknown ? L.T("common.unknown") : m.Family.ToString());
            Add(r, L.T("scan.fanControl"), m.FanControlVerified ? (ModelInfo.IsBuiltInVerified(m.Model) ? L.T("scan.fanControl.verified")
                : ModelInfo.IsReported(m.Model) ? L.T("scan.fanControl.reported") : L.T("scan.fanControl.byTest")) : L.T("scan.fanControl.locked"));

            // Acer-Firmware (Sensoren + Licht)
            if (core.Wmi != null && core.Wmi.Available)
            {
                Add(r, L.T("scan.firmware"), L.F("scan.firmware.present", core.Wmi.LedLongForm ? "16" : "8"));
                // Während der Lüftersteuerung keine Firmware-Abfragen (Sensoren hingen auf dem PO3-630 gelegentlich 2,6 s):
                // Lichtzonen dann aus der Erkennung beim Start statt 8 neuer WMI-Aufrufe.
                bool fwPaused = core.Fans != null && core.Fans.HardwareReady && core.Fans.Chip.AnyTouched;
                List<int> areas = new List<int>();
                if (fwPaused) for (int z = 0; z < LightZones.Count; z++) areas.Add(LightZones.Area(z));
                else areas = core.Wmi.ProbeAreas();
                Add(r, L.T("scan.zones"), areas.Count == 0 ? L.T("scan.zones.none") : string.Join(", ", areas.ConvertAll(delegate(int a) { return L.F("scan.zones.area", a); }).ToArray()));
                List<string> sens = new List<string>();
                int v;
                if (fwPaused) sens.Add(L.T("scan.sensors.paused"));
                else
                {
                    if (core.Wmi.TryReadSensor(AcerGamingWmi.SensorCpuTemp, out v)) sens.Add("CPU " + v + " °C");
                    if (core.Wmi.TryReadSensor(AcerGamingWmi.SensorSysTemp, out v)) sens.Add(L.T("scan.sensor.system") + " " + v + " °C");
                    foreach (int id in new int[] { AcerGamingWmi.SensorCpuFan, AcerGamingWmi.SensorSysFan1, AcerGamingWmi.SensorSysFan2, AcerGamingWmi.SensorSysFan3 })
                        if (core.Wmi.TryReadSensor(id, out v)) sens.Add(L.F("scan.sensor.fan", id, v));
                }
                Add(r, L.T("scan.sensors"), sens.Count == 0 ? L.T("scan.none") : string.Join(", ", sens.ToArray()));
            }
            else Add(r, L.T("scan.firmware"), core.Wmi != null ? core.Wmi.Status : L.T("common.notAvailable"));

            Add(r, "GPU", core.Gpu != null ? core.Gpu.Status : "–");
            // GPU-Lüfter: Ergebnis der nur lesenden NVML-Prüfung beim Start (es wird hier nichts geschrieben)
            if (core.GpuFan != null)
            {
                GpuFanCaps gc = core.GpuFan.Caps;
                GpuFanTelemetry gt = core.GpuFan.GetTelemetry();
                string read = gc.CanRead
                    ? L.F("scan.gpuFans.read", gc.FanCount, gt.Percent.Length > 0 && gt.Percent[0] >= 0 ? gt.Percent[0] + " %" : "–",
                          gc.RpmAvailable ? (gt.Rpm.Length > 0 && gt.Rpm[0] >= 0 ? gt.Rpm[0] + " RPM" : "RPM") : L.T("scan.gpuFans.noRpm"),
                          gc.MinPercent >= 0 ? gc.MinPercent + "–" + gc.MaxPercent + " %" : "?")
                    : L.F("scan.gpuFans.unreadable", gc.Reason);
                Add(r, L.T("scan.gpuFans"), read);
                Add(r, L.T("scan.gpuWrite"), gc.CanWrite ? L.T("scan.gpuWrite.ok") : L.F("scan.gpuWrite.no", gc.Reason));
            }

            bool pawn = File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"PawnIO\PawnIOLib.dll"));
            Add(r, L.T("scan.pawnio"), pawn ? L.T("scan.pawnio.ok") : L.T("scan.pawnio.missing"));

            // Lüfter-Chip
            int[] rpm = new int[] { -1, -1, -1 };
            int[] duty = new int[] { -1, -1, -1 };
            if (core.Fans.HardwareReady)
            {
                r.ChipText = L.F("scan.chipValue", core.Fans.Chip.BaseAddress.ToString("X4"));
                FanTelemetry t = core.Fans.GetTelemetry();
                for (int i = 0; i < 3; i++) { rpm[i] = t.Rpm[i]; duty[i] = t.Duty[i]; }
                r.AlreadySupported = true;
            }
            else if (!m.IsAcer)
            {
                r.ChipText = L.T("scan.chip.notAcer"); // fremde Mainboards: Super-I/O wird nicht angesprochen
            }
            else if (pawn)
            {
                ItePwmController probe = new ItePwmController("scan");
                try
                {
                    probe.Initialize();
                    r.ChipText = L.F("scan.chipValue", probe.BaseAddress.ToString("X4"));
                    using (probe.Lock(1500))
                        for (int i = 0; i < 3; i++) { rpm[i] = probe.ReadRpmUnlocked(i); duty[i] = probe.ReadDutyUnlocked(i); }
                }
                catch (Exception ex)
                {
                    r.ChipText = L.F("scan.chip.unsupported", ex.Message);
                }
                finally { probe.Dispose(); }
            }
            Add(r, L.T("scan.chip"), r.ChipText);
            int withSignal = 0;
            for (int i = 0; i < 3; i++)
            {
                if (rpm[i] > 0 && rpm[i] <= FanEngine.MaxPlausibleRpm) withSignal++;
                if (rpm[i] >= 0 || duty[i] >= 0)
                    Add(r, "  " + FanEngine.FanNames[i], (rpm[i] >= 0 ? L.F("unit.rpmN", rpm[i]) : "–") + (duty[i] >= 0 ? " · PWM " + (int)Math.Round(duty[i] * 100.0 / 255.0) + " %" : ""));
            }

            bool chipOk = r.ChipText.StartsWith("ITE 0x8637", StringComparison.Ordinal);
            if (m.FanControlVerified && core.Fans.HardwareReady)
                r.Verdict = L.T("scan.verdict.full");
            else if (r.AlreadySupported)
                r.Verdict = L.T("scan.verdict.experimental");
            else if (chipOk && withSignal > 0)
            {
                r.FanTestPossible = true;
                r.Verdict = L.F("scan.verdict.testPossible", withSignal);
            }
            else if (chipOk)
                r.Verdict = L.T("scan.verdict.noSignal");
            else
                r.Verdict = L.T("scan.verdict.impossible") + " " +
                            (core.Wmi != null && core.Wmi.Available ? L.T("scan.verdict.lightWorks") : L.T("scan.verdict.monitorWorks"));
            if (core.GpuFan != null && core.GpuFan.Caps.CanWrite) r.Verdict += " " + L.T("scan.verdict.gpuFan");
            Log.Info("Kompatibilitäts-Scan: " + r.ChipText + " | " + r.Verdict);
            return r;
        }

        // ---- Sicherheitsgrenzen des Lüftertests auf unbekannten Geräten ----
        /// <summary>Um höchstens so viele Prozentpunkte über den BIOS-Wert anheben.</summary>
        public const int TestStepPercent = 10;
        /// <summary>Nie über diesen Tastgrad – auch wenn der BIOS-Wert + Schritt darüber läge.</summary>
        public const int TestCeilingPercent = 40;
        /// <summary>Haltezeit der erhöhten Stufe (ms).</summary>
        public const int TestHoldMs = 3000;
        /// <summary>Drehzahl-Notbremse für den CPU-Lüfter (Gehäuselüfter: Einstellung, Standard 2500 U/min).</summary>
        public const int TestCpuMaxRpm = 2000;
        /// <summary>Höchstgrenze, mit der ein per Test freigeschaltetes Fremdmodell startet.</summary>
        public const int UnknownModelMaxPercent = 70;

        // ---- Abbruch beim Beenden / Standby / Abmelden ----
        // Der Test nutzt einen eigenen ItePwmController, den FanEngine.Shutdown nicht kennt. Ohne Abbruch blieb ein Lüfter
        // nach dem Beenden auf dem Testwert stehen (der Thread-Pool-Thread endet beim Prozessende hart).
        private static volatile bool _exitRequested;
        private static int _abortGeneration;
        private static readonly ManualResetEvent _testIdle = new ManualResetEvent(true);

        /// <summary>Bricht einen laufenden Lüftertest ab und wartet, bis er alle Lüfter an das BIOS zurückgegeben hat.
        /// exiting = BaronFan wird beendet (danach startet kein Test mehr). false = nicht rechtzeitig fertig geworden.</summary>
        public static bool AbortFanTest(bool exiting, int waitMs)
        {
            if (exiting) _exitRequested = true;
            Interlocked.Increment(ref _abortGeneration);
            return _testIdle.WaitOne(waitMs);
        }

        private static bool TestCancelled(int generation)
        {
            return _exitRequested || Thread.VolatileRead(ref _abortGeneration) != generation;
        }

        /// <summary>Teststufe für einen Lüfter, der gerade mit pct0 % läuft: höchstens +10, nie über 40 %.
        /// Ergebnis &lt;= pct0 bedeutet: Lüfter wird nicht verändert.</summary>
        public static int TestTarget(int pct0)
        {
            return Math.Min(TestCeilingPercent, Math.Max(0, pct0) + TestStepPercent);
        }

        /// <summary>
        /// Aktiver Test, bewusst sehr vorsichtig (keine Schäden an fremder Hardware):
        ///  * jeder Lüfter nur um höchstens 10 Prozentpunkte über den BIOS-Wert, absolut nie über 40 %;
        ///    läuft er schon bei 40 % oder mehr, wird er nicht verändert,
        ///  * nur 3 s, danach sofort an das BIOS zurück,
        ///  * alle 0,5 s Drehzahl-Wächter: über der Obergrenze (Gehäuse 2500, CPU 2000 U/min), mehr als 70 % über dem
        ///    Ausgangswert oder plötzlich 0 U/min -> sofort zurückgeben und den ganzen Test abbrechen,
        ///  * Abbruch, wenn CPU/GPU sich der Notfallgrenze nähern.
        /// Nur wenn die Lüftersteuerung noch nicht läuft. progress wird aus dem Test-Thread aufgerufen.
        /// </summary>
        public static CompatScanResult FanTest(AppCore core, Action<string> progress)
        {
            CompatScanResult r = new CompatScanResult();
            r.TestDone = true;
            if (core.Fans.HardwareReady) { r.Verdict = L.T("test.alreadyRunning"); return r; }
            int generation = Thread.VolatileRead(ref _abortGeneration);
            _testIdle.Reset();
            ItePwmController ite = new ItePwmController("scan");
            try
            {
                ite.Initialize();
                ite.SampleBiosDuty();
                for (int i = 0; i < 3 && !r.TestAborted; i++)
                {
                    string name = FanEngine.FanNames[i];
                    if (TestCancelled(generation)) { r.TestAborted = true; r.Lines.Add(L.F("test.aborted", L.T("test.stop.cancelled"))); break; }
                    if (TooHot(core)) { r.TestAborted = true; r.Lines.Add(L.T("test.abortedHot")); break; }
                    int rpm0 = AverageRpm(ite, i, 3);
                    if (rpm0 <= 0) { r.Lines.Add(L.F("test.noSignal", name)); continue; }
                    int duty0;
                    using (ite.Lock(1500)) duty0 = ite.ReadDutyUnlocked(i);
                    int pct0 = (int)Math.Round(duty0 * 100.0 / 255.0);
                    int target = TestTarget(pct0);
                    if (target <= pct0)
                    {
                        r.Lines.Add(L.F("test.alreadyHigh", name, pct0, TestCeilingPercent));
                        continue;
                    }
                    int rpmLimit = i == 0 ? Math.Min(TestCpuMaxRpm, Math.Max(800, core.Settings.CpuFanMaxRpm)) : Math.Max(800, core.Settings.CaseFanMaxRpm);
                    int rpmRelLimit = (int)(rpm0 * 1.7) + 150;
                    if (progress != null) progress(L.F("test.progress", name, pct0, target));

                    int rpm1 = 0;
                    string stop = null;
                    try
                    {
                        using (ite.Lock(1500)) ite.SetManualUnlocked(i, target, FanEngine.MinPercent[i]);
                        for (int k = 1; k <= TestHoldMs / 50; k++)
                        {
                            Thread.Sleep(50);
                            // Beenden/Standby/Abmelden: sofort zurückgeben (finally unten), nicht erst nach 3 s
                            if (TestCancelled(generation)) { stop = L.T("test.stop.cancelled"); break; }
                            try { using (ite.Lock(40)) ite.RefreshHeldUnlocked(); } catch { }
                            if (k % 10 != 0) continue; // alle 0,5 s prüfen
                            int now;
                            using (ite.Lock(500)) now = ite.ReadRpmUnlocked(i);
                            if (now > FanEngine.MaxPlausibleRpm || now < 0) continue; // Fehlmessung (BIOS-Kollision) ignorieren
                            if (now > rpmLimit) stop = L.F("test.stop.overLimit", name, now, rpmLimit);
                            else if (now > rpmRelLimit) stop = L.F("test.stop.jump", name, rpm0, now);
                            else if (now == 0 && k >= 20) stop = L.F("test.stop.zero", name);
                            else if (TooHot(core)) stop = L.T("test.stop.hot");
                            if (stop != null) break;
                        }
                        if (stop == null) rpm1 = AverageRpm(ite, i, 2);
                    }
                    finally
                    {
                        using (ite.Lock(1500)) ite.RestoreFanUnlocked(i);
                    }
                    if (stop != null)
                    {
                        r.TestAborted = true;
                        r.Lines.Add(L.F("test.aborted", stop));
                        break;
                    }
                    bool ok = rpm1 > rpm0 * 1.05 && rpm1 - rpm0 >= 50;
                    r.FanResponds[i] = ok;
                    if (ok) r.Responding++;
                    r.Lines.Add(L.F("test.line", name, rpm0, pct0, rpm1, target, ok ? L.T("test.responds") : L.T("test.noResponse")));
                    Thread.Sleep(1500); // Lüfter kurz zur Ruhe kommen lassen
                }
            }
            catch (Exception ex)
            {
                r.TestAborted = true;
                r.Lines.Add(L.F("common.errorX", ex.Message));
            }
            finally
            {
                try { ite.RestoreAllAndForget(); } catch { }
                ite.Dispose();
                _testIdle.Set();
            }
            r.Verdict = r.Responding > 0 && !r.TestAborted
                ? L.F("test.verdict.ok", r.Responding)
                : L.T("test.verdict.fail");
            Log.Info("Lüftertest: " + string.Join(" | ", r.Lines.ToArray()) + " | " + r.Verdict);
            return r;
        }

        private static bool TooHot(AppCore core)
        {
            SensorSnapshot s = core.Sensors.Get();
            return (s.CpuTemp > 0 && s.CpuTemp >= core.Settings.CpuLimitC - 5) || (s.GpuTemp > 0 && s.GpuTemp >= core.Settings.GpuLimitC - 5);
        }

        private static int AverageRpm(ItePwmController ite, int fan, int samples)
        {
            int sum = 0, n = 0;
            for (int k = 0; k < samples; k++)
            {
                int v;
                using (ite.Lock(1500)) v = ite.ReadRpmUnlocked(fan);
                if (v >= 0 && v <= FanEngine.MaxPlausibleRpm) { sum += v; n++; }
                Thread.Sleep(400);
            }
            return n > 0 ? sum / n : 0;
        }

        /// <summary>
        /// Baut den Link für ein vorausgefülltes GitHub-Issue mit dem Scan-/Testergebnis. Es wird NICHTS automatisch
        /// gesendet: Der Nutzer sieht den Text im Browser und schickt ihn selbst ab. Keine Benutzer- oder PC-Namen.
        /// </summary>
        public static string BuildReportUrl(AppCore core, CompatScanResult scan, CompatScanResult test)
        {
            ModelInfo m = core.Model;
            StringBuilder body = new StringBuilder();
            body.AppendLine(L.F("report.header", AppInfo.Version));
            body.AppendLine(L.F("report.language", L.NativeName(L.Code)));
            body.AppendLine();
            body.AppendLine("```");
            if (scan != null) foreach (string l in scan.Lines) body.AppendLine(l);
            if (scan != null) body.AppendLine(L.F("scan.result", scan.Verdict));
            if (test != null && test.TestDone)
            {
                body.AppendLine();
                body.AppendLine(L.T("report.fanTest"));
                foreach (string l in test.Lines) body.AppendLine("  " + l);
                body.AppendLine("  " + test.Verdict);
            }
            body.AppendLine("```");
            body.AppendLine();
            body.AppendLine(L.T("report.footer"));
            string title = L.F("report.title", m.Model.Length > 0 ? m.Model : L.T("report.unknownModel"), scan != null ? scan.ChipText : "?");
            string text = Privacy.Scrub(body.ToString());
            if (text.Length > 3500) text = text.Substring(0, 3500) + "\n…"; // URL-Länge begrenzen (Browser/GitHub)
            return AppInfo.IssuesUrl + "/new?labels=" + Uri.EscapeDataString("device-report") +
                   "&title=" + Uri.EscapeDataString(Privacy.Scrub(title)) + "&body=" + Uri.EscapeDataString(text);
        }

        /// <summary>
        /// Gemeldetes Modell (ModelInfo.ReportedFanModels): beim ersten Start einmalig wie nach einem Lüftertest
        /// eintragen – damit gilt dieselbe vorsichtige 70-%-Höchstgrenze (in den Einstellungen änderbar).
        /// </summary>
        public static void RegisterReported(AppCore core)
        {
            ModelInfo m = core.Model;
            if (!ModelInfo.IsReported(m.Model)) return;
            foreach (CompatEntry e in core.Settings.CompatibleModels)
                if (string.Equals(e.Model, m.Model, StringComparison.OrdinalIgnoreCase)) return;
            CompatScanResult known = new CompatScanResult();
            known.Responding = 3;
            Register(core, known);
            Log.Info("Gemeldetes Modell " + m.Model + ": Lüftersteuerung ohne eigenen Test freigeschaltet (Höchstgrenze " + UnknownModelMaxPercent + " %).");
        }

        /// <summary>Speichert das Modell als freigeschaltet.</summary>
        public static void Register(AppCore core, CompatScanResult test)
        {
            ModelInfo m = core.Model;
            core.Settings.CompatibleModels.RemoveAll(delegate(CompatEntry e) { return string.Equals(e.Model, m.Model, StringComparison.OrdinalIgnoreCase); });
            CompatEntry ce = new CompatEntry();
            ce.Model = m.Model;
            ce.Board = m.Board;
            ce.Bios = m.Bios;
            ce.Chip = "ITE 0x8637";
            ce.FansResponding = test.Responding;
            ce.Date = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            core.Settings.CompatibleModels.Add(ce);
            // Fremdes Modell: vorsichtig starten – Höchstgrenze höchstens 70 % (in den Einstellungen änderbar)
            for (int i = 0; i < core.Settings.FanMaxPercent.Count; i++)
                core.Settings.FanMaxPercent[i] = Math.Min(core.Settings.FanMaxPercent[i], UnknownModelMaxPercent);
            core.SaveSettings();
            ModelInfo.SetLocallyVerified(core.Settings.CompatibleModels);
            Log.Info("Modell " + m.Model + " per Lüftertest freigeschaltet (" + test.Responding + " Lüfter).");
        }
    }
}
