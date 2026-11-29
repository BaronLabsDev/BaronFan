using System;
using System.Collections.Generic;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading;

namespace BaronFan
{
    /// <summary>Was die Grafikkarte kann – ausschließlich lesend ermittelt.</summary>
    public sealed class GpuFanCaps
    {
        public string Vendor = "";       // "NVIDIA", "AMD", "Intel", ""
        public string Name = "";
        public string Driver = "";
        public int FanCount;
        public bool CanRead;
        public bool RpmAvailable;
        public int MinPercent = -1, MaxPercent = -1;
        public bool SetApiPresent;
        public bool IsAdmin;
        /// <summary>Alle Bedingungen erfüllt: NVIDIA über NVML, Lüfter lesbar, Bereich bekannt, Set-Funktionen vorhanden, Adminrechte.</summary>
        public bool CanWrite;
        /// <summary>Warum nicht geschrieben wird (sprachneutraler Schlüssel + Wert für die Anzeige).</summary>
        public string ReasonKey = "";
        public string ReasonArg = "";

        public string Reason { get { return ReasonKey.Length == 0 ? "" : L.F(ReasonKey, ReasonArg); } }
    }

    public sealed class GpuFanTelemetry
    {
        public int Temp = -1;
        public int[] Percent = new int[0];
        public int[] Rpm = new int[0];
        /// <summary>Nur Anzeige: Drehzahl gemittelt über die letzten 5 Messungen (~5 s). Die Karte regelt ihre Drehzahl selbst
        /// nach; der Tacho schwankt dabei auch bei konstantem Sollwert um einige Dutzend U/min.</summary>
        public int[] RpmShown = new int[0];
        public FanMode Mode = FanMode.Auto;
        public bool Controlled;
        public bool Emergency;
        public bool Suspended;
        public bool WriteFailed;
        public int TargetPercent = -1;
    }

    /// <summary>
    /// GPU-Lüfter über NVIDIA NVML (nvml.dll aus dem Grafiktreiber – nichts wird mitgeliefert).
    /// Sicherheitsregeln:
    ///  * geschrieben wird nur, wenn alle Fähigkeiten lesend bestätigt sind (sonst nie),
    ///  * manuell nie unter 30 % (bzw. dem vom Treiber gemeldeten Minimum, falls höher),
    ///  * ab 85 °C sofort 100 %; zurück erst nach 30 s unter 75 °C,
    ///  * keine Temperatur, Schreibfehler, Beenden, Standby, Abmelden, Absturz, Modus „Automatisch“ -> SetDefaultFanSpeed
    ///    (Treiber-Automatik). Nach einem harten Abbruch stellt der nächste Start die Automatik her (Merkerdatei).
    /// </summary>
    public sealed class GpuFanController : IDisposable
    {
        public const int MinManualPercent = 30;
        public const int EmergencyC = 85;
        public const int ResumeBelowC = 75;
        private const int ResumeAfterSeconds = 30;
        private const int TickMs = 1000;

        [DllImport("kernel32.dll", CharSet = CharSet.Ansi, ExactSpelling = true)]
        private static extern IntPtr GetProcAddress(IntPtr module, string name);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int FnUIntOut(IntPtr dev, out uint v);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int FnFanOut(IntPtr dev, uint fan, out uint v);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int FnMinMax(IntPtr dev, out uint min, out uint max);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int FnTemp(IntPtr dev, int sensor, out uint t);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int FnSetSpeed(IntPtr dev, uint fan, uint speed);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int FnSetDefault(IntPtr dev, uint fan);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int FnRpm(IntPtr dev, ref NvmlFanSpeedInfo info);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int FnPolicy(IntPtr dev, uint fan, out uint policy);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int FnDriver([MarshalAs(UnmanagedType.LPArray)] byte[] buf, uint len);

        [StructLayout(LayoutKind.Sequential)]
        private struct NvmlFanSpeedInfo { public uint Version; public uint Fan; public uint Speed; }

        private readonly IntPtr _dev;
        private FnUIntOut _numFans;
        private FnFanOut _speed;
        private FnMinMax _minMax;
        private FnTemp _temp;
        private FnSetSpeed _set;
        private FnSetDefault _setDefault;
        private FnRpm _rpm;
        private FnPolicy _policy;

        public readonly GpuFanCaps Caps = new GpuFanCaps();
        /// <summary>Vorschau-/Screenshotmodus: nur lesen, niemals schreiben (auch keine Rückgabe-Aufrufe).</summary>
        public bool ReadOnly;
        private volatile bool _allowed;
        /// <summary>Experimentelle Steuerung vom Nutzer eingeschaltet. Aus = niemals schreiben, nur Rückgabe an den Treiber.</summary>
        public bool Allowed { get { return _allowed; } set { _allowed = value; _wake.Set(); } }
        /// <summary>Darf geschrieben werden? (Fähigkeiten bestätigt, kein Vorschaumodus, vom Nutzer eingeschaltet)</summary>
        private bool Writable { get { return Caps.CanWrite && !ReadOnly && _allowed; } }

        private readonly object _sync = new object();
        private FanConfig _cfg = new FanConfig();
        private GpuFanTelemetry _latest = new GpuFanTelemetry();
        private Thread _thread;
        private volatile bool _running, _suspended;
        private readonly ManualResetEvent _wake = new ManualResetEvent(false);

        private bool _controlled, _emergency, _writeFailed;
        private int _lastWritten = -1, _badTemp, _writeErrors;
        private DateTime _lastWrite = DateTime.MinValue, _coolSince = DateTime.MinValue;

        // Kennlinie glätten wie bei den Gehäuselüftern (nur die Sollwert-Berechnung – Grenzen und Notfall unverändert):
        // Temperatur gleitend mitteln, Hysterese beim Abkühlen, „Ruhige Regelung“ (Totband + Haltezeit), Rampe hoch/runter.
        private const double BaseSmoothSeconds = 4;
        public volatile bool QuietMode;
        public volatile int QuietSmoothingSeconds = 15, QuietDeadBandPercent = 4, QuietHoldSeconds = 19;
        private double _smoothed = -1, _tempEma = -1;
        private int _lastEffTemp = -1, _held = -1;
        private bool _cfgChanged;
        private DateTime _heldSince = DateTime.MinValue, _lastTick = DateTime.MinValue;

        // Anzeige-Mittelwert der Drehzahl (nur aus den ohnehin gelesenen Werten)
        private const int RpmAvgSamples = 5;
        private readonly List<int>[] _rpmHist = new List<int>[8];

        // Diagnose (nur Log): Sollwert, Ist-% und U/min-Spanne je Abschnitt, solange BaronFan den GPU-Lüfter steuert.
        // Alle 30 s in den ersten 10 min nach Übernahme/Änderung, danach alle 5 min – kein Log-Spam.
        private DateTime _diagSince = DateTime.MinValue, _diagWindowStart = DateTime.MinValue;
        private int _dPctMin, _dPctMax, _dRpmMin, _dRpmMax, _dTempMin, _dTempMax, _dWrites, _dChanges, _dTargetMin, _dTargetMax;

        /// <summary>Notfall beginnt (true) oder endet (false). Wird im Regel-Thread ausgelöst.</summary>
        public event Action<bool> EmergencyChanged;

        private static string MarkerFile { get { return Path.Combine(AppPaths.DataDir, "gpu_fan_manual.flag"); } }

        public GpuFanController(GpuSensor gpu)
        {
            _cfg.Mode = FanMode.Auto;
            _cfg.Normalize(MinManualPercent);
            try { Caps.IsAdmin = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator); } catch { }
            DetectVendor();
            IntPtr dll = gpu != null ? gpu.NvmlModule : IntPtr.Zero;
            _dev = gpu != null ? gpu.NvmlDevice : IntPtr.Zero;
            if (dll == IntPtr.Zero || _dev == IntPtr.Zero)
            {
                if (Caps.Vendor == "AMD") Fail("gpu.reason.amd", "");
                else if (Caps.Vendor == "NVIDIA") Fail("gpu.reason.nonvml", "");
                else Fail("gpu.reason.nogpu", "");
                return;
            }
            Caps.Vendor = "NVIDIA";
            Caps.Name = gpu.GpuName;
            try { Probe(dll); }
            catch (Exception ex) { Fail("gpu.reason.error", ex.Message); }
            Log.Info("GPU-Lüfter: " + Caps.Name + ", Lüfter " + Caps.FanCount + ", lesen " + Caps.CanRead + ", RPM " + Caps.RpmAvailable +
                     ", Bereich " + Caps.MinPercent + "–" + Caps.MaxPercent + " %, Set-API " + Caps.SetApiPresent + ", Admin " + Caps.IsAdmin +
                     " -> schreiben " + (Caps.CanWrite ? "erlaubt" : "gesperrt (" + Caps.ReasonKey + ")"));
        }

        private void Fail(string key, string arg)
        {
            Caps.CanWrite = false;
            if (Caps.ReasonKey.Length == 0) { Caps.ReasonKey = key; Caps.ReasonArg = arg ?? ""; }
        }

        /// <summary>Hersteller der Grafikkarte(n) aus Windows (für AMD/Intel-Hinweise, ohne Treiber-DLLs zu laden).</summary>
        private void DetectVendor()
        {
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Name, AdapterCompatibility, DriverVersion FROM Win32_VideoController"))
                    foreach (ManagementObject mo in s.Get())
                    {
                        string comp = Convert.ToString(mo["AdapterCompatibility"]) ?? "";
                        string name = Convert.ToString(mo["Name"]) ?? "";
                        string v = comp.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) >= 0 ? "NVIDIA"
                                 : (comp.IndexOf("Advanced Micro", StringComparison.OrdinalIgnoreCase) >= 0 || comp.IndexOf("AMD", StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf("Radeon", StringComparison.OrdinalIgnoreCase) >= 0) ? "AMD"
                                 : comp.IndexOf("Intel", StringComparison.OrdinalIgnoreCase) >= 0 ? "Intel" : "";
                        // Dedizierte Karte bevorzugen (NVIDIA/AMD vor Intel-Grafik)
                        if (v == "NVIDIA" || (v == "AMD" && Caps.Vendor != "NVIDIA") || Caps.Vendor.Length == 0)
                        {
                            Caps.Vendor = v;
                            Caps.Name = name;
                            Caps.Driver = Convert.ToString(mo["DriverVersion"]) ?? "";
                        }
                    }
            }
            catch (Exception ex) { Log.Warn("Grafikkarte nicht ermittelbar: " + ex.Message); }
        }

        private T Fn<T>(IntPtr dll, string name) where T : class
        {
            IntPtr p = GetProcAddress(dll, name);
            return p == IntPtr.Zero ? null : (T)(object)Marshal.GetDelegateForFunctionPointer(p, typeof(T));
        }

        /// <summary>Nur lesende Prüfung – kein einziger Set-Aufruf.</summary>
        private void Probe(IntPtr dll)
        {
            _numFans = Fn<FnUIntOut>(dll, "nvmlDeviceGetNumFans");
            _speed = Fn<FnFanOut>(dll, "nvmlDeviceGetFanSpeed_v2");
            _minMax = Fn<FnMinMax>(dll, "nvmlDeviceGetMinMaxFanSpeed");
            _temp = Fn<FnTemp>(dll, "nvmlDeviceGetTemperature");
            _set = Fn<FnSetSpeed>(dll, "nvmlDeviceSetFanSpeed_v2");
            _setDefault = Fn<FnSetDefault>(dll, "nvmlDeviceSetDefaultFanSpeed_v2");
            _rpm = Fn<FnRpm>(dll, "nvmlDeviceGetFanSpeedRPM");
            _policy = Fn<FnPolicy>(dll, "nvmlDeviceGetFanControlPolicy_v2");
            FnDriver drv = Fn<FnDriver>(dll, "nvmlSystemGetDriverVersion");
            if (drv != null)
            {
                byte[] b = new byte[80];
                if (drv(b, (uint)b.Length) == 0)
                {
                    int n = Array.IndexOf(b, (byte)0);
                    Caps.Driver = System.Text.Encoding.ASCII.GetString(b, 0, n < 0 ? b.Length : n);
                }
            }

            if (_numFans == null || _speed == null || _temp == null) { Fail("gpu.reason.olddriver", Caps.Driver); return; }
            uint count;
            if (_numFans(_dev, out count) != 0 || count == 0) { Fail("gpu.reason.nofans", ""); return; }
            Caps.FanCount = (int)Math.Min(count, 8u);
            Caps.CanRead = true;
            for (int i = 0; i < Caps.FanCount; i++)
            {
                uint s;
                if (_speed(_dev, (uint)i, out s) != 0 || s > 100) { Caps.CanRead = false; break; }
            }
            if (!Caps.CanRead) { Fail("gpu.reason.noread", ""); return; }
            if (_rpm != null)
            {
                try
                {
                    NvmlFanSpeedInfo info = NewRpmInfo(0);
                    Caps.RpmAvailable = _rpm(_dev, ref info) == 0 && info.Speed < 10000;
                }
                catch { Caps.RpmAvailable = false; }
            }
            uint mn, mx;
            if (_minMax != null && _minMax(_dev, out mn, out mx) == 0 && mx > mn && mx <= 100)
            {
                Caps.MinPercent = (int)mn;
                Caps.MaxPercent = (int)mx;
            }
            Caps.SetApiPresent = _set != null && _setDefault != null;

            if (Caps.MinPercent < 0) { Fail("gpu.reason.norange", ""); return; }
            if (!Caps.SetApiPresent) { Fail("gpu.reason.olddriver", Caps.Driver); return; }
            if (!Caps.IsAdmin) { Fail("gpu.reason.noadmin", ""); return; }
            Caps.CanWrite = true;
            Caps.ReasonKey = "";
        }

        private static NvmlFanSpeedInfo NewRpmInfo(int fan)
        {
            NvmlFanSpeedInfo info = new NvmlFanSpeedInfo();
            info.Version = (uint)(Marshal.SizeOf(typeof(NvmlFanSpeedInfo)) | (1 << 24)); // NVML_STRUCT_VERSION(FanSpeedInfo, 1)
            info.Fan = (uint)fan;
            return info;
        }

        /// <summary>Kleinster erlaubter manueller Wert: 30 % bzw. das Treiber-Minimum, falls höher.</summary>
        public int MinPercent { get { return Math.Max(MinManualPercent, Caps.MinPercent); } }
        public int MaxPercent { get { return Caps.MaxPercent > 0 ? Math.Min(100, Caps.MaxPercent) : 100; } }

        /// <summary>Lüfter-Regelart laut Treiber (nur lesend): 0 = Treiber-Automatik, 1 = manuell, -1 = unbekannt.</summary>
        public int ReadPolicy(int fan)
        {
            uint p;
            try { return _policy != null && _dev != IntPtr.Zero && _policy(_dev, (uint)fan, out p) == 0 ? (int)p : -1; }
            catch { return -1; }
        }

        /// <summary>Merkerdatei vorhanden (Steuerung lief und wurde noch nicht an den Treiber zurückgegeben)?</summary>
        public static bool MarkerExists { get { return File.Exists(MarkerFile); } }

        // ---------------- Steuerung von außen ----------------

        public void Start()
        {
            if (_running || !Caps.CanRead) return;
            // Vorheriger Lauf wurde hart beendet, während die GPU manuell lief -> zuerst Treiber-Automatik herstellen
            // (auch wenn die experimentelle Steuerung inzwischen aus ist – die Rückgabe ist immer erlaubt)
            if (Caps.CanWrite && !ReadOnly && File.Exists(MarkerFile))
            {
                Log.Warn("GPU-Lüfter: Vorheriger Lauf endete im manuellen Modus – Treiber-Automatik wird wiederhergestellt.");
                lock (_sync) { _controlled = true; RestoreDefaultLocked("Wiederherstellung nach Abbruch"); }
            }
            _running = true;
            _thread = new Thread(Loop);
            _thread.IsBackground = true;
            _thread.Name = "GPU-Lüfter";
            _thread.Priority = ThreadPriority.AboveNormal;
            _thread.Start();
        }

        public void Apply(FanConfig cfg)
        {
            FanConfig c = cfg != null ? cfg.Clone() : new FanConfig();
            c.Normalize(MinPercent);
            lock (_sync)
            {
                _cfg = c;
                _cfgChanged = true;
                _writeFailed = false;
                _writeErrors = 0;
            }
            _wake.Set();
        }

        public GpuFanTelemetry GetTelemetry()
        {
            lock (_sync) { return _latest; }
        }

        public void Suspend()
        {
            _suspended = true;
            lock (_sync) RestoreDefaultLocked("Standby/Abmelden");
        }

        public void Resume()
        {
            if (!_suspended) return;
            _suspended = false;
            _wake.Set();
        }

        /// <summary>Sofort an den Treiber zurückgeben (Absturz-Handler). Darf aus jedem Thread kommen.</summary>
        public void EmergencyRestore()
        {
            _running = false;
            _wake.Set();
            if (Monitor.TryEnter(_sync, 1500))
            {
                try { RestoreDefaultLocked("Notfall-Rückgabe"); } finally { Monitor.Exit(_sync); }
            }
            else RestoreDefaultUnsafe();
        }

        public void Shutdown()
        {
            _running = false;
            _wake.Set();
            if (_thread != null && _thread.IsAlive && Thread.CurrentThread != _thread) { try { _thread.Join(3000); } catch { } }
            lock (_sync) RestoreDefaultLocked("Beenden");
        }

        public void Dispose() { Shutdown(); }

        // ---------------- Regelung ----------------

        private void Loop()
        {
            while (_running)
            {
                try { Tick(); }
                catch (Exception ex) { Log.Warn("GPU-Lüfter: " + ex.Message); }
                _wake.WaitOne(TickMs);
                _wake.Reset();
            }
        }

        private void Tick()
        {
            int temp = ReadTemp();
            int n = Caps.FanCount;
            int[] pct = new int[n], rpm = new int[n];
            for (int i = 0; i < n; i++)
            {
                uint s;
                pct[i] = _speed(_dev, (uint)i, out s) == 0 && s <= 100 ? (int)s : -1;
                rpm[i] = -1;
                if (Caps.RpmAvailable)
                {
                    try
                    {
                        NvmlFanSpeedInfo info = NewRpmInfo(i);
                        if (_rpm(_dev, ref info) == 0 && info.Speed < 10000) rpm[i] = (int)info.Speed;
                    }
                    catch { }
                }
            }

            bool raiseOn = false, raiseOff = false;
            lock (_sync)
            {
                FanMode mode = _cfg.Mode;
                int target = -1;
                DateTime now = DateTime.UtcNow;
                // Tatsächlich vergangene Zeit (Apply() weckt den Thread früher) – Glättung und Rampe rechnen pro Sekunde
                double dt = _lastTick == DateTime.MinValue ? TickMs / 1000.0 : Math.Max(0.05, Math.Min(2.0, (now - _lastTick).TotalSeconds));
                _lastTick = now;
                if (_cfgChanged) { _cfgChanged = false; _lastEffTemp = -1; _held = -1; ResetDiag(); }
                if (!_running || _suspended || !Writable || _writeFailed || mode == FanMode.Auto)
                {
                    if (_controlled) RestoreDefaultLocked(mode == FanMode.Auto ? "Automatik gewählt" : "Steuerung aus");
                    if (_emergency) { _emergency = false; raiseOff = true; }
                    _smoothed = -1;
                    _tempEma = -1;
                    _lastEffTemp = -1;
                    _held = -1;
                }
                else if (temp <= 0)
                {
                    // Ohne Temperatur nicht blind weiterregeln: nach 5 s an den Treiber zurückgeben
                    if (++_badTemp >= 5 && _controlled) RestoreDefaultLocked("keine GPU-Temperatur");
                }
                else
                {
                    _badTemp = 0;
                    // Geglättete Temperatur nur für die Kennlinie – der Notfall unten prüft weiter den Rohwert
                    double tau = QuietMode ? Math.Max(BaseSmoothSeconds, QuietSmoothingSeconds) : BaseSmoothSeconds;
                    _tempEma = _tempEma < 0 ? temp : _tempEma + (temp - _tempEma) * Math.Min(1.0, dt / tau);
                    if (temp >= EmergencyC)
                    {
                        if (!_emergency) { _emergency = true; raiseOn = true; Log.Warn("GPU-Lüfter: " + temp + " °C ≥ " + EmergencyC + " °C – Notfall, 100 %."); }
                        _coolSince = DateTime.MinValue;
                        target = MaxPercent;
                    }
                    else if (_emergency)
                    {
                        target = MaxPercent;
                        if (temp <= ResumeBelowC)
                        {
                            if (_coolSince == DateTime.MinValue) _coolSince = DateTime.UtcNow;
                            else if ((DateTime.UtcNow - _coolSince).TotalSeconds >= ResumeAfterSeconds)
                            {
                                _emergency = false;
                                raiseOff = true;
                                _smoothed = MaxPercent; // von 100 % aus langsam auf den Sollwert
                                _lastEffTemp = -1;
                                _held = -1;
                                Log.Info("GPU-Lüfter: abgekühlt (" + temp + " °C) – Notfall beendet.");
                            }
                        }
                        else _coolSince = DateTime.MinValue;
                    }
                    if (!_emergency)
                    {
                        int want;
                        if (mode == FanMode.Manual)
                        {
                            want = Math.Max(MinPercent, Math.Min(MaxPercent, _cfg.ManualPercent));
                            _smoothed = want;
                        }
                        else want = CurveTargetLocked(pct, now, dt);
                        target = want;
                    }
                    if (target >= 0) WriteLocked(target);
                }

                // Diagnose nur, solange BaronFan selbst regelt (kein Notfall) – reines Mitschreiben vorhandener Werte
                if (_controlled && !_emergency && (mode == FanMode.Curve || mode == FanMode.Manual)) DiagSample(mode, temp, pct, rpm, now);
                else ResetDiag();

                GpuFanTelemetry t = new GpuFanTelemetry();
                t.Temp = temp;
                t.Percent = pct;
                t.Rpm = rpm;
                t.RpmShown = AverageRpm(rpm);
                t.Mode = mode;
                t.Controlled = _controlled;
                t.Emergency = _emergency;
                t.Suspended = _suspended;
                t.WriteFailed = _writeFailed;
                t.TargetPercent = _controlled ? _lastWritten : -1;
                _latest = t;
            }
            Action<bool> h = EmergencyChanged;
            if (h != null && (raiseOn || raiseOff)) { try { h(raiseOn); } catch { } }
        }

        /// <summary>
        /// Sollwert der Kennlinie, geglättet wie bei den Gehäuselüftern (FanEngine): geglättete Temperatur, Hysterese nur
        /// beim Abkühlen, bei „Ruhige Regelung“ Totband + Mindesthaltezeit, dann Rampe (hoch doppelt so schnell wie runter).
        /// Ergebnis immer in [MinPercent, MaxPercent]; der Notfall ab 85 °C wird vorher und unabhängig davon geprüft.
        /// </summary>
        private int CurveTargetLocked(int[] pct, DateTime now, double dt)
        {
            int t0 = (int)Math.Round(_tempEma);
            if (_lastEffTemp < 0 || t0 > _lastEffTemp || _lastEffTemp - t0 >= Math.Max(1, _cfg.HysteresisC)) _lastEffTemp = t0;
            int raw = Math.Max(MinPercent, Math.Min(MaxPercent, _cfg.Evaluate(_lastEffTemp, MinPercent)));
            int desired = raw;
            if (QuietMode)
            {
                if (_held < 0) { _held = raw; _heldSince = now; }
                else
                {
                    int diff = raw - _held;
                    bool bigUp = diff >= 15; // deutlicher Anstieg: sofort reagieren
                    bool holdOver = (now - _heldSince).TotalSeconds >= QuietHoldSeconds;
                    if (bigUp || (Math.Abs(diff) >= QuietDeadBandPercent && holdOver)) { _held = raw; _heldSince = now; }
                }
                desired = _held;
            }
            // Beim Übernehmen vom Treiber dort weitermachen, wo er gerade steht – kein Drehzahlsprung
            if (_smoothed < 0)
                _smoothed = pct.Length > 0 && pct[0] >= 0 ? Math.Max(MinPercent, Math.Min(MaxPercent, pct[0])) : desired;
            double step = Math.Max(1, _cfg.RampPercent) * dt;
            bool fastUp = !QuietMode || desired - _smoothed >= 15;
            if (desired > _smoothed) _smoothed = Math.Min(desired, _smoothed + step * (fastUp ? 2 : 1));
            else if (desired < _smoothed) _smoothed = Math.Max(desired, _smoothed - step);
            return Math.Max(MinPercent, Math.Min(MaxPercent, (int)Math.Round(_smoothed)));
        }

        /// <summary>Anzeige-Mittelwert je Lüfter über die letzten RpmAvgSamples gültigen Messungen (-1 = kein Wert).</summary>
        private int[] AverageRpm(int[] rpm)
        {
            int[] avg = new int[rpm.Length];
            for (int i = 0; i < rpm.Length; i++)
            {
                if (i >= _rpmHist.Length) { avg[i] = rpm[i]; continue; }
                if (_rpmHist[i] == null) _rpmHist[i] = new List<int>();
                List<int> h = _rpmHist[i];
                if (rpm[i] < 0) { h.Clear(); avg[i] = -1; continue; }
                h.Add(rpm[i]);
                while (h.Count > RpmAvgSamples) h.RemoveAt(0);
                long sum = 0;
                foreach (int v in h) sum += v;
                avg[i] = (int)Math.Round(sum / (double)h.Count);
            }
            return avg;
        }

        private void ResetDiag()
        {
            _diagSince = DateTime.MinValue;
            _diagWindowStart = DateTime.MinValue;
        }

        private void StartDiagWindow(DateTime now)
        {
            _diagWindowStart = now;
            _dPctMin = _dRpmMin = _dTempMin = _dTargetMin = int.MaxValue;
            _dPctMax = _dRpmMax = _dTempMax = _dTargetMax = -1;
            _dWrites = 0;
            _dChanges = 0;
        }

        /// <summary>Sammelt Sollwert, Ist-% , U/min und Temperatur und schreibt je Abschnitt eine Logzeile:
        /// alle 30 s in den ersten 10 min nach Übernahme/Änderung, danach alle 5 min.</summary>
        private void DiagSample(FanMode mode, int temp, int[] pct, int[] rpm, DateTime now)
        {
            if (_diagSince == DateTime.MinValue) _diagSince = now;
            if (_diagWindowStart == DateTime.MinValue) StartDiagWindow(now);
            int p = pct.Length > 0 ? pct[0] : -1, r = rpm.Length > 0 ? rpm[0] : -1;
            if (p >= 0) { _dPctMin = Math.Min(_dPctMin, p); _dPctMax = Math.Max(_dPctMax, p); }
            if (r >= 0) { _dRpmMin = Math.Min(_dRpmMin, r); _dRpmMax = Math.Max(_dRpmMax, r); }
            if (temp > 0) { _dTempMin = Math.Min(_dTempMin, temp); _dTempMax = Math.Max(_dTempMax, temp); }
            if (_lastWritten >= 0) { _dTargetMin = Math.Min(_dTargetMin, _lastWritten); _dTargetMax = Math.Max(_dTargetMax, _lastWritten); }
            double period = (now - _diagSince).TotalMinutes < 10 ? 30 : 300;
            double secs = (now - _diagWindowStart).TotalSeconds;
            if (secs < period) return;
            System.Globalization.CultureInfo ci = System.Globalization.CultureInfo.InvariantCulture;
            Log.Info(string.Format(ci,
                "GPU-Lüfter-Diagnose ({0:0} s, {1}): Sollwert {2} ({3} Schreibbefehle, davon {4} Wertwechsel), Ist {5}, {6}, GPU {7}{8}",
                secs, mode == FanMode.Curve ? "Kennlinie" : "Fest",
                Span(_dTargetMin, _dTargetMax, " %"), _dWrites, _dChanges,
                Span(_dPctMin, _dPctMax, " %"), Span(_dRpmMin, _dRpmMax, " U/min"), Span(_dTempMin, _dTempMax, " °C"),
                mode == FanMode.Curve && _tempEma > 0 ? string.Format(ci, " (geglättet {0:0.0} °C)", _tempEma) : ""));
            StartDiagWindow(now);
        }

        private static string Span(int min, int max, string unit)
        {
            if (max < 0) return "–";
            return (min == max ? min.ToString() : min + "–" + max) + unit;
        }

        private int ReadTemp()
        {
            uint t;
            try { return _temp != null && _temp(_dev, 0, out t) == 0 && t > 0 && t < 130 ? (int)t : -1; }
            catch { return -1; }
        }

        private void WriteLocked(int percent)
        {
            if (!Writable) return; // unbekannte/nicht unterstützte GPU oder Vorschau: niemals schreiben
            percent = Math.Max(MinPercent, Math.Min(MaxPercent, percent));
            if (percent == _lastWritten && _controlled && (DateTime.UtcNow - _lastWrite).TotalSeconds < 15) return;
            if (!_controlled)
            {
                try { File.WriteAllText(MarkerFile, DateTime.Now.ToString("o")); } catch { }
            }
            bool ok = true;
            for (int i = 0; i < Caps.FanCount; i++)
            {
                int rc = _set(_dev, (uint)i, (uint)percent);
                if (rc != 0) { ok = false; Log.Warn("GPU-Lüfter " + i + ": Setzen auf " + percent + " % fehlgeschlagen (NVML " + rc + ")."); }
            }
            _controlled = true; // auch bei Teilerfolg: Rückgabe ist nötig
            if (ok)
            {
                _dWrites++; // nur Diagnose-Zähler
                if (_lastWritten != percent) { _dChanges++; Log.Info("GPU-Lüfter: " + percent + " %."); }
                _lastWritten = percent;
                _lastWrite = DateTime.UtcNow;
                _writeErrors = 0;
            }
            else if (++_writeErrors >= 3)
            {
                _writeFailed = true;
                RestoreDefaultLocked("wiederholte Schreibfehler");
            }
        }

        private void RestoreDefaultLocked(string reason)
        {
            if (!_controlled || ReadOnly || _setDefault == null || _dev == IntPtr.Zero) return;
            bool ok = true;
            for (int i = 0; i < Caps.FanCount; i++)
            {
                int rc;
                try { rc = _setDefault(_dev, (uint)i); } catch { rc = -1; }
                if (rc != 0) { ok = false; Log.Warn("GPU-Lüfter " + i + ": Rückgabe an den Treiber fehlgeschlagen (NVML " + rc + ")."); }
            }
            if (ok)
            {
                _controlled = false;
                _lastWritten = -1;
                try { File.Delete(MarkerFile); } catch { }
                Log.Info("GPU-Lüfter an die Treiber-Automatik zurückgegeben (" + reason + ").");
            }
        }

        private void RestoreDefaultUnsafe()
        {
            if (ReadOnly || _setDefault == null || _dev == IntPtr.Zero) return;
            for (int i = 0; i < Caps.FanCount; i++) { try { _setDefault(_dev, (uint)i); } catch { } }
        }
    }
}
