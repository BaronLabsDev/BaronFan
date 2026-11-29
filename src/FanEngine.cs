using System;
using System.Diagnostics;
using System.Globalization;
using System.Threading;

namespace BaronFan
{
    public sealed class FanTelemetry
    {
        public int[] Rpm = new int[3];
        public int[] Duty = new int[3];
        public int[] TargetPercent = new int[3];
        public int[] EffectiveTemp = new int[3];
        public double[] AutoPercent = new double[3];
        public bool[] Releasing = new bool[3];
        public bool[] Controlled = new bool[3];
        public FanMode[] Modes = new FanMode[3];
        /// <summary>Tatsächlich gültige Höchstgrenze je Lüfter (Einstellung bzw. in dieser Sitzung gelernte Grenze).</summary>
        public int[] MaxPercent = new int[] { 98, 98, 98 };
        public bool[] MaxLearned = new bool[3];
        public SensorSnapshot Sensors = new SensorSnapshot();
        public bool HardwareReady;
        public bool Suspended;
        /// <summary>Vom BIOS überschriebene und sofort korrigierte Tastgrade seit Programmstart.</summary>
        public long BiosCorrections;
        /// <summary>Drehzahl-Messwert seit längerer Zeit exakt unverändert (Tacho-Register eingefroren?).</summary>
        public bool[] RpmStale = new bool[3];
        /// <summary>Reparierte, von außen verstellte Steuerregister seit Programmstart.</summary>
        public long RegisterRepairs;
        public bool SafetyActive;
        public string SafetyReason = "";
        public string LastError = "";
        public DateTime Timestamp = DateTime.UtcNow;
    }

    /// <summary>
    /// Regelschleife der drei Lüfter. Alle Zeitmessungen laufen in UTC (Sommer-/Winterzeit darf weder den
    /// Sensor-Watchdog auslösen noch Übergänge verlängern).
    /// </summary>
    public sealed class FanEngine : IDisposable
    {
        /// <summary>Anzeigenamen der drei Lüfter in der aktuellen Sprache.</summary>
        public static string[] FanNames { get { return new string[] { L.T("fan.name.0"), L.T("fan.name.1"), L.T("fan.name.2") }; } }
        /// <summary>Untergrenzen wie in der bewährten Version: CPU 15 %, Gehäuselüfter 5 % (so tief regelt auch das BIOS).</summary>
        public static readonly int[] MinPercent = new int[] { 15, 5, 5 };
        /// <summary>98 % entspricht Register 250/255 – das Maximum, das die bewährte Version je geschrieben hat.</summary>
        public const int DefaultMaxPercent = 98;
        /// <summary>Vorsichtige Standard-Höchstgrenze, solange nichts vermessen/eingestellt ist (deutlich unter Vollgas).</summary>
        public const int SafeDefaultMaxPercent = 85;
        private const int TickMs = 500;

        /// <summary>Höchstgrenzen aus den Einstellungen (pro Lüfter).</summary>
        public int[] MaxPercent = new int[] { SafeDefaultMaxPercent, SafeDefaultMaxPercent, SafeDefaultMaxPercent };
        // In dieser Sitzung gelernte Grenze (z. B. Lüfter lieferte bei hoher Ansteuerung kein Tachosignal mehr)
        private readonly int[] _learnedMax = new int[] { 100, 100, 100 };
        private readonly int[] _zeroTicks = new int[3];
        private readonly int[] _lastGoodRpm = new int[3];

        /// <summary>Drehzahl-Obergrenze je Lüfter (0 = keine). Standard: Gehäuselüfter 2500 U/min.</summary>
        public int[] MaxRpm = new int[] { 0, 2500, 2500 };
        private readonly int[] _overRpmTicks = new int[3];
        // Nachlauf: Nach Übernahme oder Absenkung braucht ein schneller Lüfter einige Sekunden, bis er langsamer dreht.
        // In dieser Zeit wird die Drehzahl-Obergrenze nicht geprüft – sonst hing die Höchstgrenze davon ab, wie schnell
        // das BIOS den Lüfter beim Start der App gerade drehen ließ (gemeldet am PO3-630).
        private readonly int[] _lastWritten = new int[] { -1, -1, -1 };
        private readonly DateTime[] _spinDownUntil = new DateTime[] { DateTime.MinValue, DateTime.MinValue, DateTime.MinValue };
        private const int SpinDownSeconds = 8;

        /// <summary>Takt des Halte-Wächters. 50 ms nur auf dem gemessenen PO3-655 (dort ohne Hänger geprüft);
        /// auf anderen Modellen seltener, damit weniger Zugriffe mit denen des BIOS zusammenfallen.</summary>
        public int HoldIntervalMs = 250;
        private readonly DateTime[] _lastRpmCapLog = new DateTime[] { DateTime.MinValue, DateTime.MinValue, DateTime.MinValue };

        // Eingefrorene Drehzahlmessung: Ein echter Lüfter schwankt immer um einige U/min. Ist der Wert 20 s lang exakt
        // gleich, werden sofort die Steuerregister geprüft; bleibt er weitere 20 s gleich, gilt der Messwert als ungültig.
        private const int FrozenTicks = 40;
        private readonly int[] _prevRpm = new int[3];
        private readonly int[] _sameRpmTicks = new int[3];
        private readonly bool[] _rpmStale = new bool[3];
        private DateTime _lastIntegrity = DateTime.MinValue;
        private DateTime _lastRepairLog = DateTime.MinValue;

        // Ruhige Regelung (Werte aus den Einstellungen)
        public bool QuietMode = true;
        public int QuietSmoothingSeconds = 15;
        public int QuietDeadBandPercent = 5;
        public int QuietHoldSeconds = 20;
        private readonly double[] _tempEma = new double[] { -1, -1, -1 };
        private readonly int[] _held = new int[] { -1, -1, -1 };
        private readonly DateTime[] _heldSince = new DateTime[] { DateTime.MinValue, DateTime.MinValue, DateTime.MinValue };

        private int EffMax(int i)
        {
            int m = Math.Min(MaxPercent[i], _learnedMax[i]);
            return Math.Max(MinPercent[i] + 5, Math.Min(DefaultMaxPercent, m));
        }

        private readonly SensorHub _sensors;
        private ItePwmController _ite;
        private readonly object _sync = new object();
        private readonly object _tickLock = new object();

        private FanProfile _requested = null;
        // Neue Einstellung für einen Lüfter (Profilwechsel/Kurve geändert): Ruhemodus-Haltewert verwerfen und für
        // kurze Zeit schneller auf den neuen Sollwert fahren – sonst blieb die alte Drehzahl bis zu 20 s stehen.
        private readonly bool[] _cfgChanged = new bool[3];
        private readonly DateTime[] _settleUntil = new DateTime[] { DateTime.MinValue, DateTime.MinValue, DateTime.MinValue };
        private const int SettleSeconds = 10;
        private const int SettleStepPercent = 5;
        private readonly double[] _avgDuty = new double[] { -1, -1, -1 };
        private readonly double[] _smoothed = new double[] { -1, -1, -1 };
        private readonly int[] _lastEffTemp = new int[] { -1, -1, -1 };
        private readonly bool[] _controlled = new bool[3];
        private readonly DateTime[] _releaseUntil = new DateTime[] { DateTime.MinValue, DateTime.MinValue, DateTime.MinValue };
        private readonly FanMode[] _lastModes = new FanMode[] { FanMode.Auto, FanMode.Auto, FanMode.Auto };
        private readonly DateTime[] _lastKick = new DateTime[] { DateTime.MinValue, DateTime.MinValue, DateTime.MinValue };
        private readonly DateTime[] _lastKickLog = new DateTime[] { DateTime.MinValue, DateTime.MinValue, DateTime.MinValue };

        private bool _safetyActive;
        private string _safetyReason = "";
        private DateTime _coolSince = DateTime.MinValue;
        private DateTime _graceStart = DateTime.UtcNow;
        private string _lastLoggedError = "";
        private DateTime _lastErrorLog = DateTime.MinValue;

        private FanTelemetry _latest = new FanTelemetry();
        private Thread _worker;
        private volatile bool _running;
        private volatile bool _suspended;
        private readonly ManualResetEvent _wake = new ManualResetEvent(false);

        public int CpuLimitC = 75;
        public int GpuLimitC = 80;

        /// <summary>
        /// Zweite, von der Register-Zuordnung unabhängige Notfallprüfung über die Pakettemperatur aus der CPU (MSR): Notfall,
        /// wenn sie die Drosselgrenze der CPU (TjMax, je nach CPU-Modell, aus MSR 0x1A2) minus diesen Abstand erreicht –
        /// und zwar MsrEmergencyHoldTicks Regeltakte am Stück (kurze Lastspitzen lösen nicht aus).
        /// Bewusst NICHT „CpuLimitC + fester Abstand“: Gemessen am PO3-655 liegt MSR unter Last bis zu 17 °C über dem
        /// Mainboard-Wert, gegen den CpuLimitC gilt (je nach CPU/Kühler/Board verschieden) – ein fester Abstand von 10 °C
        /// hätte schon vor der eingestellten Grenze ausgelöst. Rückfallnetz für eine falsche Sensorzuordnung.
        /// </summary>
        public const int MsrEmergencyBelowTjMaxC = 5;
        private const int MsrEmergencyHoldTicks = 10; // 5 s bei 500-ms-Takt
        private int _msrHotTicks;

        /// <summary>MSR-Notfallgrenze (°C) für diese CPU: TjMax − 5 (TjMax unbekannt: 100 °C angenommen).</summary>
        public static int MsrEmergencyC(SensorSnapshot s)
        {
            int tj = s != null && s.CpuTjMax >= 70 && s.CpuTjMax <= 120 ? s.CpuTjMax : 100;
            return tj - MsrEmergencyBelowTjMaxC;
        }
        public int WatchdogSeconds = 5;
        public bool AutoResume = true;

        public string InitError { get; private set; }
        /// <summary>Art des Fehlers (sprachunabhängig): "unverified", "notacer", "pawnio", "preview" oder "".</summary>
        public string InitErrorKind { get; private set; }
        public bool HardwareReady { get { return _ite != null && _ite.Ready; } }
        public ItePwmController Chip { get { return _ite; } }

        /// <summary>Wird (im Worker-Thread) ausgelöst, wenn die Sicherheitsabschaltung greift oder endet.</summary>
        public event Action<bool, string> SafetyChanged;

        public FanEngine(SensorHub sensors)
        {
            _sensors = sensors;
        }

        /// <summary>Hardware bewusst nicht anfassen (Screenshot-/Vorschaumodus): keine Port-Zugriffe, keine Regelung.</summary>
        public void DisableHardware(string reason)
        {
            InitError = reason;
            InitErrorKind = "preview";
            _ite = null;
            Log.Info("Lüftersteuerung deaktiviert: " + reason);
        }

        public void Initialize(ModelInfo model, bool allowExperimental)
        {
            // Der Lüfter-Chip wird nur auf Acer-Geräten angesprochen – auf fremden Mainboards nie
            if (model != null && !model.IsAcer && !model.FanControlVerified)
            {
                InitError = L.T("fan.err.notAcer");
                InitErrorKind = "notacer";
                Log.Info(InitError);
                return;
            }
            if (model != null && !model.FanControlVerified && !allowExperimental)
            {
                InitError = L.F("fan.err.unverified", string.Join(", ", ModelInfo.VerifiedFanModels),
                            model.Model.Length > 0 ? model.Model : L.T("common.unknown"));
                InitErrorKind = "unverified";
                Log.Info(InitError);
                return;
            }
            if (model != null && !model.FanControlVerified)
                Log.Warn("Experimentelle Lüftersteuerung auf nicht geprüftem Modell " + model.Model + " aktiviert (nur ITE 0x8637).");

            // Ein anderes Hardware-Tool kann den ISA-Bus kurz belegen -> bis zu 3 Versuche
            for (int attempt = 1; attempt <= 3; attempt++)
            {
                ItePwmController ite = new ItePwmController("main");
                try
                {
                    // Gemessener BIOS-Wert von 0x13 auf dem PO3-655: 0xF7 -> Bits 4–7 immer gesetzt halten
                    if (model != null && ModelInfo.IsBuiltInVerified(model.Model)) // gemessene PO3-655-Werte, nicht für andere Modelle
                    {
                        ite.RequiredBits13 = 0xF0;
                        // gemessene BIOS-Mittelwerte im Leerlauf: CPU 110/114/118, Front 17/21/25, Heck 16/20/24
                        // Rückgabe deutlich über der Anlaufschwelle: bei ~8 % (0x15) pendelte das BIOS ±4 um die
                        // Stillstandsgrenze -> Gehäuselüfter liefen an und blieben wieder stehen. Jetzt 50 % / 20 % / 20 %.
                        ite.RestoreFloor[0] = 0x80; ite.RestoreFloor[1] = 0x33; ite.RestoreFloor[2] = 0x33;
                        HoldIntervalMs = 50;
                    }
                    else HoldIntervalMs = 250;
                    ite.Initialize();
                    ite.SampleBiosDuty(); // BIOS-Tastgrad über ~1 s messen – außerhalb der ISA-Sperre
                    _ite = ite;
                    InitError = null;
                    return;
                }
                catch (TimeoutException ex)
                {
                    ite.Dispose();
                    InitError = ex.Message;
                    Log.Warn("Lüftersteuerung: " + ex.Message + " (Versuch " + attempt + "/3)");
                    Thread.Sleep(1500);
                }
                catch (Exception ex)
                {
                    InitError = ex.Message;
                    if (ex is PawnIoMissingException) InitErrorKind = "pawnio";
                    Log.Error("Lüftersteuerung nicht verfügbar: " + ex.Message);
                    ite.Dispose();
                    _ite = null;
                    return;
                }
            }
            _ite = null;
        }

        public void Start()
        {
            if (_running || !HardwareReady) return;
            _running = true;
            _graceStart = DateTime.UtcNow;
            _worker = new Thread(WorkerLoop);
            _worker.IsBackground = true;
            _worker.Name = "Lüfterregelung";
            _worker.Priority = ThreadPriority.AboveNormal;
            _worker.Start();

            _holder = new Thread(HoldLoop);
            _holder.IsBackground = true;
            _holder.Name = "Halte-Wächter";
            _holder.Priority = ThreadPriority.AboveNormal;
            _holder.Start();
        }

        private Thread _holder;

        /// <summary>
        /// Das BIOS schreibt etwa jede Sekunde eigene, wackelnde Tastgrade in die Lüfterregister (gemessen: 17→21→25→21…).
        /// Alle 50 ms wird deshalb geprüft, ob ein gehaltener Wert verändert wurde, und er wird sofort wiederhergestellt.
        /// Ausreißer dauern so höchstens ~50 ms – zu kurz, als dass ein Lüfter seine Drehzahl hörbar ändern könnte.
        /// </summary>
        private void HoldLoop()
        {
            while (_running)
            {
                ItePwmController ite = _ite;
                if (!_suspended && ite != null && ite.Ready && ite.AnyHeld)
                {
                    try
                    {
                        using (ite.Lock(40)) ite.RefreshHeldUnlocked();
                    }
                    catch { /* Bus kurz belegt – nächster Durchlauf */ }
                }
                Thread.Sleep(Math.Max(50, HoldIntervalMs));
            }
        }

        // ---------------- Steuerung von außen ----------------

        /// <summary>Übernimmt ein Profil (Kopie). Gibt false zurück, wenn die Notfall-Sperre noch aktiv ist.</summary>
        public bool ApplyProfile(FanProfile profile)
        {
            FanProfile copy = profile.Clone();
            copy.Normalize();
            lock (_sync)
            {
                for (int i = 0; i < 3; i++)
                {
                    FanMode prev = _requested != null ? _requested.Fans[i].Mode : FanMode.Auto;
                    FanMode next = copy.Fans[i].Mode;
                    if (next == FanMode.Auto && prev != FanMode.Auto && _controlled[i])
                        _releaseUntil[i] = DateTime.UtcNow.AddMilliseconds(2500); // sanft an das BIOS übergeben
                    else if (next != FanMode.Auto)
                        _releaseUntil[i] = DateTime.MinValue;
                    if (_requested == null || Json.Serialize(_requested.Fans[i]) != Json.Serialize(copy.Fans[i]))
                        _cfgChanged[i] = true;
                }
                _requested = copy;
                return !_safetyActive;
            }
        }

        /// <summary>Hebt die Notfall-Sperre auf, wenn die Temperaturen wieder unter den Grenzen liegen.</summary>
        public bool TryClearSafety(out string message)
        {
            SensorSnapshot s = _sensors.Get();
            lock (_sync)
            {
                if (!_safetyActive) { message = L.T("fan.msg.active"); return true; }
                if ((s.CpuTemp > 0 && s.CpuTemp >= CpuLimitC - 3) || (s.GpuTemp > 0 && s.GpuTemp >= GpuLimitC - 3))
                {
                    message = L.F("fan.msg.tooWarm", s.CpuTemp, s.GpuTemp);
                    return false;
                }
                int msrLimit = MsrEmergencyC(s) - 3;
                if (s.CpuMsr > 0 && (DateTime.UtcNow - s.CpuMsrTime).TotalSeconds <= WatchdogSeconds && s.CpuMsr >= msrLimit)
                {
                    message = L.F("fan.msg.tooWarmMsr", s.CpuMsr, msrLimit);
                    return false;
                }
                _safetyActive = false;
                _safetyReason = "";
                message = L.T("fan.msg.resumed");
            }
            Log.Info("Notfall-Sperre manuell aufgehoben.");
            RaiseSafety(false, "");
            return true;
        }

        /// <summary>Aktuelle Werte. Läuft keine Regelung (Monitor-Modus, beendet), kommen die Sensorwerte direkt vom SensorHub.</summary>
        public FanTelemetry GetTelemetry()
        {
            if (!_running) return BuildIdleTelemetry(false);
            lock (_sync) { return _latest; }
        }

        public bool SafetyActive { get { lock (_sync) { return _safetyActive; } } }

        public void Suspend()
        {
            if (_suspended) return;
            StallWatch.NotePowerEvent();
            _suspended = true;
            Log.Info("Standby/Abmelden: Lüfter werden an das BIOS übergeben.");
            lock (_tickLock) // wartet, bis ein laufender Regeltakt fertig ist
            {
                bool ok = EmergencyRestore();
                lock (_sync)
                {
                    for (int i = 0; i < 3; i++)
                    {
                        // Nur als zurückgegeben markieren, was wirklich zurückgegeben wurde – sonst wiederholt Tick() es
                        if (ok) _controlled[i] = false;
                        _smoothed[i] = -1;
                        _releaseUntil[i] = DateTime.MinValue;
                    }
                }
            }
        }

        public void Resume()
        {
            if (!_suspended) return;
            StallWatch.NotePowerEvent();
            _graceStart = DateTime.UtcNow;
            _suspended = false;
            _wake.Set();
            Log.Info("Lüftersteuerung läuft wieder.");
        }

        /// <summary>Gibt alle Lüfter sofort an das BIOS zurück. false = fehlgeschlagen (wird im nächsten Takt wiederholt).</summary>
        public bool EmergencyRestore()
        {
            ItePwmController ite = _ite;
            if (ite == null) return true;
            try
            {
                ite.RestoreAll();
                return !ite.AnyTouched;
            }
            catch (Exception ex)
            {
                Log.Error("Notfall-Wiederherstellung fehlgeschlagen (wird wiederholt): " + ex.Message);
                return false;
            }
        }

        /// <summary>Beendet die Regelung. smooth = 2,5 s auf dem Auto-Mittelwert halten, damit kein Drehzahlsprung entsteht.</summary>
        public void Shutdown(bool smooth)
        {
            bool wasRunning = _running;
            _running = false;
            _wake.Set();
            if (_worker != null && _worker.IsAlive && Thread.CurrentThread != _worker)
            {
                try { _worker.Join(2000); } catch { }
            }
            if (_holder != null && _holder.IsAlive && Thread.CurrentThread != _holder)
            {
                try { _holder.Join(500); } catch { }
            }
            ItePwmController ite = _ite;
            if (ite == null || !ite.Ready) return;

            // Eine laufende Vermessung bemerkt _running = false, bricht ab und gibt ihren Lüfter selbst zurück. Darauf kurz
            // warten, damit nach der Rückgabe unten niemand mehr schreibt (höchstens 3 s, danach trotzdem zurückgeben).
            bool tickLocked = Monitor.TryEnter(_tickLock, 3000);
            if (!tickLocked) Log.Warn("Beenden: Regeltakt/Vermessung reagiert nicht innerhalb von 3 s – Lüfter werden trotzdem zurückgegeben.");
            try
            {
                ShutdownRestore(ite, smooth && wasRunning);
            }
            finally
            {
                if (tickLocked) Monitor.Exit(_tickLock);
            }
        }

        private void ShutdownRestore(ItePwmController ite, bool smooth)
        {
            if (smooth && ite.AnyTouched)
            {
                for (int step = 0; step < 5; step++)
                {
                    try
                    {
                        using (ite.Lock(500))
                        {
                            for (int i = 0; i < 3; i++)
                            {
                                if (!_controlled[i]) continue;
                                int pct = Math.Min(EffMax(i), _avgDuty[i] >= 0 ? (int)Math.Round(_avgDuty[i] * 100.0 / 255.0) : 50);
                                ite.SetManualUnlocked(i, pct, MinPercent[i]);
                            }
                        }
                    }
                    catch { }
                    Thread.Sleep(500);
                }
            }
            for (int attempt = 1; attempt <= 3; attempt++)
            {
                try
                {
                    ite.RestoreAllAndForget();
                    if (!ite.AnyTouched) break;
                }
                catch (Exception ex)
                {
                    Log.Error("Rückgabe beim Beenden fehlgeschlagen (Versuch " + attempt + "/3): " + ex.Message);
                    Thread.Sleep(300);
                }
            }
            Log.Info(ite.AnyTouched
                ? "Lüftersteuerung beendet – Rückgabe NICHT bestätigt; der nächste Start stellt die gesicherten Register wieder her."
                : "Lüftersteuerung beendet – Originalregister wiederhergestellt.");
        }

        // ---------------- Regelschleife ----------------

        private static int SourceTemp(TempSource src, int cpu, int gpu)
        {
            if (src == TempSource.Cpu) return cpu;
            if (src == TempSource.Gpu) return gpu > 0 ? gpu : cpu;
            if (cpu > 0 && gpu > 0) return Math.Max(cpu, gpu);
            return cpu > 0 ? cpu : gpu;
        }

        private void RaiseSafety(bool active, string reason)
        {
            Action<bool, string> h = SafetyChanged;
            if (h != null) { try { h(active, reason); } catch { } }
        }

        private void WorkerLoop()
        {
            while (_running)
            {
                Stopwatch sw = Stopwatch.StartNew();
                try
                {
                    lock (_tickLock)
                    {
                        if (_suspended) Publish(BuildIdleTelemetry(true));
                        else if (_running) Tick();
                    }
                }
                catch (Exception ex)
                {
                    LogErrorLimited("Regelschleife: " + ex.Message);
                }
                int wait = Math.Max(50, TickMs - (int)sw.ElapsedMilliseconds);
                _wake.WaitOne(wait);
                _wake.Reset();
            }
        }

        /// <summary>Obergrenze für glaubwürdige Messwerte (die Lüfter des PO3-655 und der Peerless Assassin drehen max. ~1650 U/min).</summary>
        public const int MaxPlausibleRpm = 6000;
        private readonly int[] _implausible = new int[3];
        private readonly int[] _lastShownRpm = new int[3];

        /// <summary>Einzelne Fehlmessungen (Kollision mit BIOS-Zugriffen) werden verworfen und der letzte gute Wert gezeigt.
        /// Erst wenn ein auffälliger Wert 3 Takte in Folge kommt, gilt er (bzw. „kein Signal“ = 0).</summary>
        private int FilterRpm(int i, int raw)
        {
            bool bad = raw < 0 || raw > MaxPlausibleRpm;
            if (bad)
            {
                _implausible[i]++;
                if (_implausible[i] < 3) return _lastShownRpm[i];
                if (_implausible[i] == 3)
                    Log.Warn("Lüfter " + (i + 1) + ": wiederholt unplausible Drehzahl (" + raw + ") – wird als „kein Signal“ angezeigt.");
                return _lastShownRpm[i] = raw < 0 ? 0 : raw;
            }
            _implausible[i] = 0;
            return _lastShownRpm[i] = raw;
        }

        private void TrackFrozen(int i, int rpm)
        {
            if (rpm > 0 && rpm == _prevRpm[i])
            {
                _sameRpmTicks[i]++;
                if (_sameRpmTicks[i] >= FrozenTicks * 2 && !_rpmStale[i])
                {
                    _rpmStale[i] = true;
                    Log.Warn("Lüfter " + (i + 1) + ": Drehzahl seit " + (_sameRpmTicks[i] * TickMs / 1000) + " s exakt " + rpm +
                             " U/min – Messwert vermutlich eingefroren. Temperaturgrenzen schützen weiter.");
                }
            }
            else
            {
                _sameRpmTicks[i] = 0;
                if (_rpmStale[i])
                {
                    _rpmStale[i] = false;
                    Log.Info("Lüfter " + (i + 1) + ": Drehzahlmessung läuft wieder.");
                }
            }
            _prevRpm[i] = rpm;
        }

        /// <summary>Gleiche Fehlermeldungen höchstens einmal pro Minute ins Log schreiben.</summary>
        private void LogErrorLimited(string msg)
        {
            DateTime now = DateTime.UtcNow;
            if (msg == _lastLoggedError && (now - _lastErrorLog).TotalSeconds < 60) return;
            _lastLoggedError = msg;
            _lastErrorLog = now;
            Log.Warn(msg);
        }

        private FanTelemetry BuildIdleTelemetry(bool suspended)
        {
            FanTelemetry t = new FanTelemetry();
            t.HardwareReady = HardwareReady;
            t.Suspended = suspended;
            t.Sensors = _sensors.Get();
            lock (_sync) { t.SafetyActive = _safetyActive; t.SafetyReason = _safetyReason; }
            return t;
        }

        private void Publish(FanTelemetry t)
        {
            lock (_sync) { _latest = t; }
        }

        private void Tick()
        {
            DateTime now = DateTime.UtcNow;
            SensorSnapshot s = _sensors.Get();
            bool cpuValid = s.CpuTemp > 0 && (now - s.CpuTempTime).TotalSeconds <= WatchdogSeconds;
            bool gpuValid = s.GpuTemp > 0 && (now - s.GpuTempTime).TotalSeconds <= WatchdogSeconds;
            int cpu = cpuValid ? s.CpuTemp : -1;
            int gpu = gpuValid ? s.GpuTemp : -1;

            FanProfile prof;
            bool safety;
            bool[] cfgChanged = new bool[3];
            lock (_sync)
            {
                prof = _requested;
                safety = _safetyActive;
                for (int i = 0; i < 3; i++) { cfgChanged[i] = _cfgChanged[i]; _cfgChanged[i] = false; }
            }
            if (prof == null) return;

            bool anyRequested = false;
            for (int i = 0; i < 3; i++) if (prof.Fans[i].Mode != FanMode.Auto || _controlled[i]) anyRequested = true;

            // ---- Sicherheit ----
            // Zusätzlich die CPU-Pakettemperatur (MSR) gegen die eigene Drosselgrenze der CPU prüfen (TjMax − 5, 5 s am Stück) –
            // unabhängig davon, welches Chip-Register beim Start der CPU zugeordnet wurde.
            bool msrValid = s.CpuMsr > 0 && (now - s.CpuMsrTime).TotalSeconds <= WatchdogSeconds;
            int msrT = msrValid ? s.CpuMsr : -1;
            int msrLimitC = MsrEmergencyC(s);
            if (msrValid && msrT >= msrLimitC) _msrHotTicks++; else _msrHotTicks = 0;
            bool msrHot = _msrHotTicks >= MsrEmergencyHoldTicks; // 5 s am Stück – kurze Lastspitzen zählen nicht
            bool chipHot = (cpuValid && cpu >= CpuLimitC) || (gpuValid && gpu >= GpuLimitC);
            bool overTemp = chipHot || msrHot;
            bool inGrace = (now - _graceStart).TotalSeconds <= WatchdogSeconds + 3;
            bool sensorLost = !cpuValid && !gpuValid && !inGrace;
            if (!safety && anyRequested && (overTemp || sensorLost))
            {
                string reason = chipHot
                    ? L.F("fan.safety.overTemp", cpu > 0 ? cpu.ToString() : "–", gpu > 0 ? gpu.ToString() : "–")
                    : msrHot
                    ? L.F("fan.safety.overTempMsr", msrT, msrLimitC, gpu > 0 ? gpu.ToString() : "–")
                    : L.F("fan.safety.noSensor", WatchdogSeconds);
                Log.Warn("NOTFALL: " + reason + " – alle Lüfter an die BIOS-Automatik übergeben.");
                bool ok = EmergencyRestore();
                lock (_sync)
                {
                    _safetyActive = true;
                    _safetyReason = reason;
                    for (int i = 0; i < 3; i++)
                    {
                        if (ok) _controlled[i] = false; // sonst wiederholt der Auto-Zweig unten die Rückgabe
                        _smoothed[i] = -1;
                        _releaseUntil[i] = DateTime.MinValue;
                    }
                }
                _coolSince = DateTime.MinValue;
                safety = true;
                RaiseSafety(true, reason);
            }
            else if (safety && AutoResume)
            {
                bool cool = (cpuValid || gpuValid)
                    && (!cpuValid || cpu <= CpuLimitC - 8)
                    && (!gpuValid || gpu <= GpuLimitC - 8)
                    && (!msrValid || msrT <= msrLimitC - 8);
                if (!cool) _coolSince = DateTime.MinValue;
                else if (_coolSince == DateTime.MinValue) _coolSince = now;
                else if ((now - _coolSince).TotalSeconds >= 60)
                {
                    lock (_sync) { _safetyActive = false; _safetyReason = ""; }
                    safety = false;
                    _coolSince = DateTime.MinValue;
                    Log.Info("Abgekühlt (seit 60 s mind. 8 °C unter den Grenzen) – Lüftersteuerung automatisch wieder aktiv.");
                    RaiseSafety(false, "");
                }
            }

            FanTelemetry t = new FanTelemetry();
            t.HardwareReady = true;
            t.Sensors = s;
            t.Timestamp = now;
            t.BiosCorrections = _ite.Corrections;
            string err = "";

            // ---- Steuerregister prüfen: BIOS-Zugriffe ohne Sperre können sie verstellen (z. B. eingefrorene Drehzahlmessung) ----
            bool suspectFrozen = false;
            for (int i = 0; i < 3; i++) if (_sameRpmTicks[i] == FrozenTicks) suspectFrozen = true;
            if (suspectFrozen || (now - _lastIntegrity).TotalSeconds >= (_ite.AnyTouched ? 5 : 30))
            {
                _lastIntegrity = now;
                try
                {
                    string fix;
                    using (_ite.Lock(400)) fix = _ite.CheckIntegrityUnlocked();
                    if (fix != null)
                    {
                        for (int i = 0; i < 3; i++) _sameRpmTicks[i] = 0;
                        if ((now - _lastRepairLog).TotalSeconds >= 60)
                        {
                            _lastRepairLog = now;
                            Log.Warn("Verstellte Lüfterregister repariert: " + fix + (suspectFrozen ? " – die Drehzahlanzeige war eingefroren." : "."));
                        }
                    }
                }
                catch (Exception ex)
                {
                    err = "Registerprüfung: " + ex.Message;
                }
            }
            t.RegisterRepairs = _ite.Repairs;

            for (int i = 0; i < 3; i++)
            {
                FanConfig fc = prof.Fans[i];
                FanMode mode = safety ? FanMode.Auto : fc.Mode;
                int desired = MinPercent[i];
                bool writeManual = false;
                bool restoreNow = false;
                bool releasing = false;
                int effTemp = -1;

                if (mode != _lastModes[i])
                {
                    if (mode == FanMode.Curve)
                    {
                        _lastEffTemp[i] = -1;
                        _tempEma[i] = -1;
                        _held[i] = -1;
                        // Aus Manuell kommend vom zuletzt gefahrenen Wert aus weiterregeln, aus Auto vom BIOS-Mittelwert
                        if (_lastModes[i] == FanMode.Auto) _smoothed[i] = -1;
                    }
                    _lastModes[i] = mode;
                }
                if (cfgChanged[i] && mode == FanMode.Curve)
                {
                    _held[i] = -1;        // Ruhemodus: sofort den Wert der neuen Kurve übernehmen
                    _lastEffTemp[i] = -1; // Hysterese neu beginnen
                    _settleUntil[i] = now.AddSeconds(SettleSeconds);
                }

                bool handToBios = false;
                if (mode == FanMode.Manual)
                {
                    desired = Math.Max(MinPercent[i], Math.Min(EffMax(i), fc.ManualPercent));
                    _smoothed[i] = desired;
                    writeManual = true;
                }
                else if (mode == FanMode.Curve)
                {
                    int src = SourceTemp(fc.Source, cpu, gpu);
                    if (src <= 0)
                    {
                        // Kein Wert für die gewählte Quelle: kurz nach dem Start sicherer Wert, danach das BIOS regeln lassen
                        if (inGrace) desired = Math.Max(MinPercent[i], 60);
                        else handToBios = true;
                    }
                    else
                    {
                        // Ruhige Regelung 1: Temperatur glätten – kurze Lastspitzen der CPU ändern die Drehzahl nicht
                        double temp = src;
                        if (QuietMode)
                        {
                            double alpha = Math.Min(1.0, (TickMs / 1000.0) / Math.Max(1, QuietSmoothingSeconds));
                            _tempEma[i] = _tempEma[i] < 0 ? src : _tempEma[i] + (src - _tempEma[i]) * alpha;
                            temp = _tempEma[i];
                        }
                        int t0 = (int)Math.Round(temp);
                        // Hysterese nur beim Abkühlen: steigende Temperatur wirkt sofort, sinkende erst nach X °C
                        if (_lastEffTemp[i] < 0 || t0 > _lastEffTemp[i] || _lastEffTemp[i] - t0 >= Math.Max(1, fc.HysteresisC))
                            _lastEffTemp[i] = t0;
                        effTemp = _lastEffTemp[i];
                        int raw = fc.Evaluate(effTemp, MinPercent[i]);

                        // Ruhige Regelung 2: Totband + Mindesthaltezeit – die Drehzahl bleibt stehen, bis sich wirklich etwas ändert
                        if (QuietMode)
                        {
                            if (_held[i] < 0) { _held[i] = raw; _heldSince[i] = now; }
                            else
                            {
                                int diff = raw - _held[i];
                                bool bigUp = diff >= 15; // deutlicher Anstieg: sofort reagieren
                                bool holdOver = (now - _heldSince[i]).TotalSeconds >= QuietHoldSeconds;
                                if (bigUp || (Math.Abs(diff) >= QuietDeadBandPercent && holdOver))
                                {
                                    _held[i] = raw;
                                    _heldSince[i] = now;
                                }
                            }
                            desired = _held[i];
                        }
                        else desired = raw;
                    }
                    if (!handToBios)
                    {
                        if (_smoothed[i] < 0) _smoothed[i] = _avgDuty[i] >= 0 ? Math.Max(MinPercent[i], _avgDuty[i] * 100.0 / 255.0) : desired;
                        double step = Math.Max(1, fc.RampPercent);
                        // Hochregeln schneller als Herunterregeln (Kühlung hat Vorrang) – im Ruhemodus nur bei großen Sprüngen
                        bool fastUp = !QuietMode || desired - _smoothed[i] >= 15;
                        // Nach einem Profilwechsel zügig (aber ohne harten Sprung) auf die neue Drehzahl fahren
                        bool settling = now < _settleUntil[i];
                        if (settling) { step = Math.Max(step, SettleStepPercent); fastUp = false; }
                        if (desired > _smoothed[i]) _smoothed[i] = Math.Min(desired, _smoothed[i] + step * (fastUp ? 2 : 1));
                        else if (desired < _smoothed[i]) _smoothed[i] = Math.Max(desired, _smoothed[i] - step);
                        _smoothed[i] = Math.Min(_smoothed[i], EffMax(i));
                        desired = (int)Math.Round(_smoothed[i]);
                        writeManual = true;
                    }
                }

                if (mode == FanMode.Auto || handToBios)
                {
                    if (!handToBios && _releaseUntil[i] > now)
                    {
                        releasing = true;
                        int autoPct = _avgDuty[i] >= 0 ? (int)Math.Round(_avgDuty[i] * 100.0 / 255.0) : MinPercent[i];
                        desired = Math.Max(MinPercent[i], Math.Min(EffMax(i), autoPct));
                        writeManual = true;
                    }
                    else if (_controlled[i] || _ite.IsTouched(i))
                    {
                        restoreNow = true; // auch Wiederholung einer fehlgeschlagenen Rückgabe
                    }
                }

                try
                {
                    using (_ite.Lock(400))
                    {
                        if (writeManual)
                        {
                            if (!_controlled[i] || _lastWritten[i] < 0 || desired < _lastWritten[i])
                                _spinDownUntil[i] = now.AddSeconds(SpinDownSeconds);
                            _ite.SetManualUnlocked(i, desired, MinPercent[i]);
                            _controlled[i] = true;
                            _lastWritten[i] = desired;
                        }
                        else
                        {
                            if (restoreNow)
                            {
                                _ite.RestoreFanUnlocked(i);
                                _controlled[i] = _ite.IsTouched(i);
                                _smoothed[i] = -1;
                                _lastWritten[i] = -1;
                            }
                            int d = _ite.ReadDutyUnlocked(i);
                            _avgDuty[i] = _avgDuty[i] < 0 ? d : 0.9 * _avgDuty[i] + 0.1 * d;
                        }

                        t.Duty[i] = _ite.ReadDutyUnlocked(i);
                        t.Rpm[i] = FilterRpm(i, _ite.ReadRpmUnlocked(i));
                        TrackFrozen(i, t.Rpm[i]);

                        // Drehzahl-Obergrenze: zu schnell -> Höchstgrenze in kleinen Schritten senken, bis sie passt
                        // (erst wenn der Lüfter nach Übernahme/Absenkung ausgelaufen ist – siehe _spinDownUntil)
                        if (writeManual && MaxRpm[i] > 0 && !_rpmStale[i] && t.Rpm[i] > MaxRpm[i] && now >= _spinDownUntil[i])
                        {
                            _overRpmTicks[i]++;
                            if (_overRpmTicks[i] >= 2)
                            {
                                _overRpmTicks[i] = 0;
                                int newMax = Math.Max(MinPercent[i] + 5, Math.Min(desired, EffMax(i)) - 3);
                                if (newMax < _learnedMax[i])
                                {
                                    _learnedMax[i] = newMax;
                                    if ((now - _lastRpmCapLog[i]).TotalMinutes >= 5)
                                    {
                                        _lastRpmCapLog[i] = now;
                                        Log.Info("Lüfter " + (i + 1) + ": " + t.Rpm[i] + " U/min über der Obergrenze " + MaxRpm[i] + " – Höchstgrenze auf " + newMax + " % gesenkt.");
                                    }
                                }
                                if (desired > EffMax(i))
                                {
                                    desired = EffMax(i);
                                    _smoothed[i] = desired;
                                    _ite.SetManualUnlocked(i, desired, MinPercent[i]);
                                }
                            }
                        }
                        else _overRpmTicks[i] = 0;

                        if (writeManual && t.Rpm[i] == 0) _zeroTicks[i]++;
                        else
                        {
                            _zeroTicks[i] = 0;
                            if (t.Rpm[i] > 0) _lastGoodRpm[i] = t.Rpm[i];
                        }

                        if (writeManual && t.Rpm[i] == 0 && desired >= 60 && _lastGoodRpm[i] > 0 && _zeroTicks[i] >= 2)
                        {
                            // Schutz: Der Lüfter lief bereits und meldet bei hoher Ansteuerung plötzlich 0 U/min
                            // (Abschaltung/Signalverlust bei zu hoher Drehzahl). Nicht hochdrehen, sondern Grenze senken.
                            int newMax = Math.Max(MinPercent[i] + 10, desired - 10);
                            if (newMax < _learnedMax[i])
                            {
                                _learnedMax[i] = newMax;
                                Log.Warn("Lüfter " + (i + 1) + " meldet bei " + desired + " % plötzlich 0 U/min (vorher " + _lastGoodRpm[i] +
                                         " U/min) – Höchstgrenze für diese Sitzung auf " + newMax + " % gesenkt. Tipp: Einstellungen › Lüfter vermessen.");
                            }
                            _ite.SetManualUnlocked(i, EffMax(i), MinPercent[i]);
                            _smoothed[i] = EffMax(i);
                            desired = EffMax(i);
                            _zeroTicks[i] = 0;
                            t.Duty[i] = _ite.ReadDutyUnlocked(i);
                        }
                        // Anlaufhilfe nur im unteren Bereich: Lüfter steht trotz Tastgrad -> kurzer Stoß (max. alle 10 s)
                        else if (writeManual && desired >= 25 && desired < 60 && t.Rpm[i] == 0 && (now - _lastKick[i]).TotalSeconds > 10)
                        {
                            int boost = Math.Min(EffMax(i), Math.Max(desired + 15, 55));
                            _ite.SetManualUnlocked(i, boost, MinPercent[i]);
                            _lastKick[i] = now;
                            if ((now - _lastKickLog[i]).TotalMinutes >= 5)
                            {
                                _lastKickLog[i] = now;
                                Log.Warn("Lüfter " + (i + 1) + " meldet 0 U/min bei " + desired + " % – Anlaufimpuls mit " + boost + " % (Anschluss leer oder Lüfter blockiert?).");
                            }
                            t.Duty[i] = _ite.ReadDutyUnlocked(i);
                        }
                    }
                }
                catch (Exception ex)
                {
                    err = "Lüfter " + (i + 1) + ": " + ex.Message;
                }

                t.RpmStale[i] = _rpmStale[i];
                t.Modes[i] = handToBios ? FanMode.Auto : mode;
                t.Controlled[i] = _controlled[i];
                t.Releasing[i] = releasing;
                t.EffectiveTemp[i] = effTemp > 0 ? effTemp : SourceTemp(fc.Source, cpu, gpu);
                t.TargetPercent[i] = writeManual ? desired : (int)Math.Round(t.Duty[i] * 100.0 / 255.0);
                t.AutoPercent[i] = _avgDuty[i] >= 0 ? _avgDuty[i] * 100.0 / 255.0 : 0;
                t.MaxPercent[i] = EffMax(i);
                t.MaxLearned[i] = _learnedMax[i] < MaxPercent[i];
            }

            if (err.Length > 0) LogErrorLimited(err);
            lock (_sync)
            {
                t.SafetyActive = _safetyActive;
                t.SafetyReason = _safetyReason;
                t.LastError = err;
                _latest = t;
            }
        }

        // ---------------- Vermessung ----------------

        /// <summary>Grund, eine laufende Vermessung abzubrechen (Beenden, Standby/Abmelden), oder null.</summary>
        private string CalibrationStopReason()
        {
            if (!_running) return L.T("cal.abortExit");
            if (_suspended) return L.T("cal.abortStandby");
            return null;
        }

        /// <summary>
        /// Fährt einen Lüfter stufenweise hoch (40 → 98 %, je 4 s), misst die Drehzahl und bestimmt die höchste stabile Stufe.
        /// Instabil = kein Tachosignal mehr oder Einbruch unter 60 % der vorherigen Stufe (typisch für Abschaltung bei zu hoher Drehzahl).
        /// Während der Messung ruht die Regelschleife; Abbruch, wenn sich CPU/GPU der Notfallgrenze nähern oder BaronFan beendet
        /// bzw. der PC in den Standby geht. Danach regelt wieder das Profil. Läuft blockierend – aus einem Hintergrund-Thread aufrufen.
        /// </summary>
        public FanCalibrationResult Calibrate(int fan, Action<string> progress)
        {
            FanCalibrationResult r = new FanCalibrationResult();
            r.Fan = fan;
            if (!HardwareReady) { r.Aborted = true; r.Message = L.T("cal.noHardware"); return r; }
            if (_suspended) { r.Aborted = true; r.Message = L.T("cal.standby"); return r; }
            // Nie über die eingestellte Höchstgrenze hinaus messen
            int ceiling = Math.Max(MinPercent[fan] + 10, Math.Min(DefaultMaxPercent, MaxPercent[fan]));
            System.Collections.Generic.List<int> stepList = new System.Collections.Generic.List<int>();
            foreach (int s0 in new int[] { 40, 55, 70, 85, 92 }) if (s0 < ceiling) stepList.Add(s0);
            stepList.Add(ceiling);
            int[] steps = stepList.ToArray();
            int stablePct = -1, stableRpm = -1, prevRpm = -1;
            lock (_tickLock)
            {
                try
                {
                    foreach (int pct in steps)
                    {
                        string stop = CalibrationStopReason();
                        if (stop != null) { r.Aborted = true; r.Message = stop; break; }
                        if (progress != null) progress(FanNames[fan] + ": " + pct + " % …");
                        int sum = 0, n = 0;
                        bool tooHot = false;
                        for (int k = 0; k < 8; k++)
                        {
                            // Beenden/Standby: sofort aufhören – das finally unten gibt den Lüfter an das BIOS zurück
                            stop = CalibrationStopReason();
                            if (stop != null) break;
                            using (_ite.Lock(1000))
                            {
                                _ite.SetManualUnlocked(fan, pct, MinPercent[fan]);
                                if (k >= 5)
                                {
                                    int sample = _ite.ReadRpmUnlocked(fan);
                                    if (sample >= 0 && sample <= MaxPlausibleRpm) { sum += sample; n++; }
                                }
                            }
                            Thread.Sleep(500);
                            SensorSnapshot s = _sensors.Get();
                            if ((s.CpuTemp > 0 && s.CpuTemp >= CpuLimitC - 5) || (s.GpuTemp > 0 && s.GpuTemp >= GpuLimitC - 5) ||
                                (s.CpuMsr > 0 && s.CpuMsr >= MsrEmergencyC(s) - 5)) { tooHot = true; break; }
                        }
                        if (stop != null) { r.Aborted = true; r.Message = stop; break; }
                        if (tooHot) { r.Aborted = true; r.Message = L.T("cal.tooHot"); break; }

                        int rpm = n > 0 ? sum / n : 0;
                        r.StepPercent.Add(pct);
                        r.StepRpm.Add(rpm);
                        if (stablePct < 0 && rpm == 0)
                        {
                            r.FanDetected = false;
                            r.Message = L.F("cal.noSignal", pct);
                            break;
                        }
                        r.FanDetected = true;
                        if (rpm == 0 || (prevRpm > 0 && rpm < prevRpm * 0.6))
                        {
                            r.Message = L.F("cal.unstable", pct, rpm, prevRpm, stablePct);
                            break;
                        }
                        if (MaxRpm[fan] > 0 && rpm > MaxRpm[fan])
                        {
                            r.Message = stablePct > 0 ? L.F("cal.overRpm", pct, rpm, MaxRpm[fan], stablePct)
                                                      : L.F("cal.overRpmBelow", pct, rpm, MaxRpm[fan]);
                            if (stablePct < 0) { stablePct = Math.Max(MinPercent[fan] + 10, pct - 10); stableRpm = rpm; }
                            break;
                        }
                        stablePct = pct;
                        stableRpm = rpm;
                        prevRpm = rpm;
                    }
                    if (r.FanDetected && stablePct > 0)
                    {
                        r.RecommendedMaxPercent = stablePct;
                        r.MaxRpm = stableRpm;
                        if (r.Message.Length == 0) r.Message = L.F("cal.stable", stablePct, stableRpm);
                    }
                }
                catch (Exception ex)
                {
                    r.Aborted = true;
                    r.Message = L.F("common.errorX", ex.Message);
                }
                finally
                {
                    try { using (_ite.Lock(1500)) _ite.RestoreFanUnlocked(fan); } catch { }
                    lock (_sync)
                    {
                        _controlled[fan] = _ite.IsTouched(fan);
                        _smoothed[fan] = -1;
                        _lastModes[fan] = FanMode.Auto;
                    }
                    _learnedMax[fan] = 100;
                    _zeroTicks[fan] = 0;
                }
            }
            Log.Info("Vermessung " + FanNames[fan] + ": " + r.Message + " Stufen: " + r.Describe());
            return r;
        }

        public void Dispose()
        {
            _running = false;
            _wake.Set();
            if (_ite != null) { _ite.Dispose(); }
        }
    }

    public sealed class FanCalibrationResult
    {
        public int Fan;
        public bool FanDetected;
        public bool Aborted;
        public string Message = "";
        public int RecommendedMaxPercent = FanEngine.DefaultMaxPercent;
        public int MaxRpm = -1;
        public System.Collections.Generic.List<int> StepPercent = new System.Collections.Generic.List<int>();
        public System.Collections.Generic.List<int> StepRpm = new System.Collections.Generic.List<int>();

        public string Describe()
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            for (int i = 0; i < StepPercent.Count; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append(StepPercent[i]).Append(" % → ").Append(L.F("unit.rpmN", StepRpm[i]));
            }
            return sb.ToString();
        }
    }
}
