using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using Microsoft.Win32;

namespace BaronFan
{
    /// <summary>Der PawnIO-Treiber ist nicht installiert (die Oberfläche bietet dann den Download an).</summary>
    public sealed class PawnIoMissingException : InvalidOperationException
    {
        public PawnIoMissingException(string message) : base(message) { }
    }

    /// <summary>
    /// Prozessweite Sperre für alles, was (direkt oder über ACPI) den Lüfterchip anspricht: unsere Port-Zugriffe und
    /// alle unsere Acer-WMI-Aufrufe (Sensoren und Licht – jeder ist ein Firmware-/SMI-Aufruf). Reihenfolge immer
    /// erst die WMI-Sperre, dann HwGate, dann die ISA-Sperre. Merkt sich außerdem, was gerade läuft – für die Hänger-Diagnose.
    /// </summary>
    public static class HwGate
    {
        public static readonly object Sync = new object();
        private static volatile string _holder;
        private static int _holderTick;
        private static volatile bool _wmiActive;
        private static int _wmiTick;
        private static volatile string _wmiWhat;

        internal static void Enter(string caller) { _holderTick = Environment.TickCount; _holder = caller; }
        internal static void Leave() { _holder = null; }
        /// <summary>Ein Acer-WMI-Aufruf (Sensor oder Licht) beginnt – Methodenname für die Hänger-Logzeile.</summary>
        public static void WmiBegin(string method) { _wmiTick = Environment.TickCount; _wmiWhat = method; _wmiActive = true; }
        public static void WmiEnd() { _wmiActive = false; }

        /// <summary>Was in diesem Moment läuft (für das Log), z. B. „Chipzugriff (Tick) seit 1840 ms“.</summary>
        public static string Describe()
        {
            int now = Environment.TickCount;
            List<string> parts = new List<string>();
            string h = _holder;
            if (h != null) parts.Add("Chipzugriff (" + (h.Length > 0 ? h : "?") + ") seit " + (now - _holderTick) + " ms");
            if (_wmiActive) parts.Add("Acer-WMI-Aufruf " + (_wmiWhat ?? "?") + " seit " + (now - _wmiTick) + " ms");
            return parts.Count == 0 ? "kein Hardwarezugriff von BaronFan aktiv" : string.Join(", ", parts.ToArray());
        }
    }

    /// <summary>
    /// Erkennt Systemhänger: Ein Thread mit höchster Priorität schläft 100 ms; dauert es deutlich länger, stand das
    /// ganze System (z. B. lange SMI-Unterbrechung des BIOS). Ins Log kommt, ob die Lüftersteuerung aktiv war und
    /// welcher Hardwarezugriff von BaronFan gerade lief – so lassen sich gemeldete Freezes zuordnen.
    /// </summary>
    public static class StallWatch
    {
        public const int ThresholdMs = 1500;
        private static int _count, _countControlled, _maxMs, _logged;
        private static int _lastPowerTick = Environment.TickCount;
        private static Thread _thread;

        /// <summary>Liefert true, solange BaronFan Lüfter selbst regelt.</summary>
        public static Func<bool> FansControlled;

        public static int Count { get { return _count; } }
        public static int CountWhileControlled { get { return _countControlled; } }
        public static int MaxMs { get { return _maxMs; } }

        /// <summary>Standby/Ruhezustand/Abmelden: Lücken kurz danach sind keine Hänger.</summary>
        public static void NotePowerEvent() { _lastPowerTick = Environment.TickCount; }

        public static void Start()
        {
            if (_thread != null) return;
            _thread = new Thread(Loop);
            _thread.IsBackground = true;
            _thread.Name = "Hänger-Erkennung";
            _thread.Priority = ThreadPriority.Highest;
            _thread.Start();
        }

        private static void Loop()
        {
            while (true)
            {
                int before = Environment.TickCount;
                Thread.Sleep(100);
                int after = Environment.TickCount;
                int gap = after - before - 100;
                if (gap < ThresholdMs || gap > 120000) continue;         // > 2 min: Standby/Ruhezustand
                // Standby/Abmelden während oder bis 60 s vor dieser Lücke: kein Hänger. Die Tick-Zählung läuft im Standby
                // weiter – ein Standby von 60–120 s wurde früher als „Systemhänger“ gezählt (Suspend-Zeitpunkt lag dann
                // mehr als 60 s vor dem Aufwachen).
                if (after - _lastPowerTick < gap + 100 + 60000) continue;
                Record(gap);
            }
        }

        private static void Record(int gap)
        {
            bool controlled = false;
            try { Func<bool> f = FansControlled; controlled = f != null && f(); } catch { }
            Interlocked.Increment(ref _count);
            if (controlled) Interlocked.Increment(ref _countControlled);
            if (gap > _maxMs) _maxMs = gap;
            if (_logged >= 50) return; // Log nicht fluten
            _logged++;
            Log.Warn("Systemhänger erkannt: ca. " + gap + " ms stand das ganze System. Lüftersteuerung aktiv: " +
                     (controlled ? "ja" : "nein") + ". Dabei: " + HwGate.Describe() + ".");
        }
    }

    /// <summary>
    /// Kapselt den PawnIO-LPC-Zugriff aus LibreHardwareMonitorLib (Typ LibreHardwareMonitor.PawnIo.LpcIo, intern)
    /// per Reflection. PawnIO ist ein signierter Treiber, der nur Zugriff auf Super-I/O-Ports erlaubt.
    /// </summary>
    internal sealed class PawnIoBridge : IDisposable
    {
        private object _lpc;
        private readonly MethodInfo _selectSlot, _writePort, _readPort, _readByte, _writeByte, _findBars, _close;

        public PawnIoBridge(string dllPath)
        {
            Assembly asm = Assembly.LoadFrom(dllPath);
            Type t = asm.GetType("LibreHardwareMonitor.PawnIo.LpcIo", true);
            _lpc = Activator.CreateInstance(t, true);
            BindingFlags bf = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            _selectSlot = t.GetMethod("SelectSlot", bf);
            _writePort = t.GetMethod("WritePort", bf);
            _readPort = t.GetMethod("ReadPort", bf);
            _readByte = t.GetMethod("ReadByte", bf);
            _writeByte = t.GetMethod("WriteByte", bf);
            _findBars = t.GetMethod("FindBars", bf);
            _close = t.GetMethod("Close", bf);
            if (_selectSlot == null || _writePort == null || _readPort == null || _readByte == null || _writeByte == null || _findBars == null)
                throw new InvalidOperationException(L.T("io.err.libVersion"));
        }

        private object Call(MethodInfo mi, params object[] args)
        {
            try { return mi.Invoke(_lpc, args); }
            catch (TargetInvocationException ex)
            {
                if (ex.InnerException != null) throw new IOException("PawnIO: " + ex.InnerException.Message, ex.InnerException);
                throw;
            }
        }

        public void SelectSlot(int slot) { Call(_selectSlot, slot); }
        public void WritePort(ushort port, byte value) { Call(_writePort, port, value); }
        public byte ReadPort(ushort port) { return (byte)Call(_readPort, port); }
        public byte ReadByte(byte reg) { return (byte)Call(_readByte, reg); }
        public void WriteByte(byte reg, byte value) { Call(_writeByte, reg, value); }
        public void FindBars() { Call(_findBars); }

        public void Dispose()
        {
            try { if (_close != null && _lpc != null) _close.Invoke(_lpc, null); } catch { }
            _lpc = null;
        }
    }

    /// <summary>
    /// PWM-Steuerung des ITE-Super-I/O-Chips (ID 0x8637) im Predator PO3-655 – Logik aus der bewährten FanTool-Version:
    ///   0x13        Lüfter-Hauptsteuerung (Bit 0–2 = PWM-Modus Lüfter 1–3, Bit 4–6 = Drehzahlmessung Lüfter 1–3)
    ///   0x15..0x17  Steuerregister Lüfter 1..3 (Bit 7 = BIOS-Automatik)
    ///   0x63/6B/73  PWM-Tastgrad 0..255
    ///   0x0D..0x0F / 0x18..0x1A  Tacho low/high
    /// Originalwerte werden vor dem ersten Schreibzugriff gesichert (auch in eine Datei, falls das Programm abstürzt)
    /// und beim Beenden, im Notfall und vor dem Standby wiederhergestellt.
    /// </summary>
    public sealed class ItePwmController : IDisposable
    {
        public const int ChipId = 0x8637;
        private static readonly byte[] CtrlRegs = new byte[] { 0x15, 0x16, 0x17 };
        private static readonly byte[] DutyRegs = new byte[] { 0x63, 0x6B, 0x73 };
        private static readonly byte[] TachLo = new byte[] { 0x0D, 0x0E, 0x0F };
        private static readonly byte[] TachHi = new byte[] { 0x18, 0x19, 0x1A };

        /// <summary>Gesicherte Originalregister liegen in HKLM (nur Administratoren können sie ändern).</summary>
        private const string RecoveryKey = @"SOFTWARE\BaronLabs\BaronFan";

        /// <summary>SHA-256 der mitgelieferten, signierten LibreHardwareMonitorLib.dll 0.9.6 – andere Dateien werden nicht geladen.</summary>
        public const string LibrarySha256 = "3FA7B16BC8CC0D411B2008FD6C2DDCC0C534B05DB84F5B2DFC6A090B2D5BD250";

        private readonly string _recoveryValue;
        private bool _recoveryStored;
        private PawnIoBridge _io;
        private Mutex _isaMutex;
        private ushort _addrPort, _dataPort;

        private byte _orig13;
        private readonly byte[] _origCtrl = new byte[3];
        private readonly byte[] _origDuty = new byte[3];
        private bool _originalsCaptured;
        private readonly bool[] _touched = new bool[3];

        public bool Ready { get; private set; }
        public ushort BaseAddress { get; private set; }
        public string LibraryPath { get; private set; }

        private const string RecoveryPrefix = "IteOriginalRegisters_";

        /// <param name="recoverySlot">Name des Sicherungseintrags (z. B. "main" oder "selftest").</param>
        public ItePwmController(string recoverySlot)
        {
            _recoveryValue = RecoveryPrefix + recoverySlot;
        }

        public static string FindLibrary()
        {
            // Nur aus dem Programmordner laden (der Installationsordner ist für Nicht-Admins schreibgeschützt).
            string p = Path.Combine(AppPaths.InstallDir, "LibreHardwareMonitorLib.dll");
            if (File.Exists(p)) return p;
            p = Path.Combine(Path.Combine(AppPaths.InstallDir, "lib"), "LibreHardwareMonitorLib.dll");
            if (File.Exists(p)) return p;
            return null;
        }

        /// <summary>Prüft die Bibliothek per Prüfsumme (schützt das mit Adminrechten laufende Programm vor untergeschobenen DLLs).</summary>
        public static bool VerifyLibrary(string path, out string error)
        {
            error = "";
            try
            {
                using (SHA256 sha = SHA256.Create())
                using (FileStream fs = File.OpenRead(path))
                {
                    string hash = BitConverter.ToString(sha.ComputeHash(fs)).Replace("-", "");
                    if (string.Equals(hash, LibrarySha256, StringComparison.OrdinalIgnoreCase)) return true;
                    error = L.F("io.err.libHash", hash.Substring(0, 12));
                    return false;
                }
            }
            catch (Exception ex)
            {
                error = L.F("io.err.libUnreadable", ex.Message);
                return false;
            }
        }

        public void Initialize()
        {
            string dll = FindLibrary();
            if (dll == null) throw new FileNotFoundException(L.F("io.err.libMissing", AppPaths.InstallDir));
            string libError;
            if (!VerifyLibrary(dll, out libError)) throw new InvalidOperationException(libError);
            if (!File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"PawnIO\PawnIOLib.dll")))
                throw new PawnIoMissingException(L.T("io.err.pawnio"));
            LibraryPath = dll;

            // Heruntergeladene DLL (Internet-Markierung) würde .NET nicht laden -> Markierung vorher entfernen
            InternetMark.Remove(dll);
            _io = new PawnIoBridge(dll);
            _isaMutex = new Mutex(false, "Global\\Access_ISABUS.HTP.Method");

            using (Lock(2000))
            {
                _io.SelectSlot(0);
                _io.WritePort(0x2E, 0x87);
                _io.WritePort(0x2E, 0x01);
                _io.WritePort(0x2E, 0x55);
                _io.WritePort(0x2E, 0x55);

                int id = (_io.ReadByte(0x20) << 8) | _io.ReadByte(0x21);
                if (id != ChipId)
                {
                    // Wie LibreHardwareMonitor: nur abmelden, wenn überhaupt ein Chip geantwortet hat.
                    // Bei 0x0000/0xFFFF ist kein ITE im Konfigurationsmodus – dann nichts weiter an die Ports schreiben.
                    if (id != 0 && id != 0xFFFF) ExitConfig();
                    throw new InvalidOperationException(L.F("io.err.chip", id.ToString("X4", CultureInfo.InvariantCulture)));
                }

                _io.FindBars();
                _io.WriteByte(0x07, 0x04); // logisches Gerät 4: Environment Controller
                BaseAddress = (ushort)((_io.ReadByte(0x60) << 8) | _io.ReadByte(0x61));
                ExitConfig();

                if (BaseAddress == 0 || BaseAddress == 0xFFFF)
                    throw new InvalidOperationException(L.F("io.err.base", BaseAddress.ToString("X4")));

                _addrPort = (ushort)(BaseAddress + 5);
                _dataPort = (ushort)(BaseAddress + 6);

                int vendor = Get(0x58);
                if (vendor != 0x90)
                    throw new InvalidOperationException(L.F("io.err.vendor", vendor.ToString("X2", CultureInfo.InvariantCulture)));

                // Abgebrochener Lüftertest/Selbsttest (eigene Sicherung „scan“/„selftest“): beim normalen Start mit auswerten,
                // sonst bliebe ein Lüfter bis zum nächsten „Gerät prüfen“ auf dem Testwert. Es werden nur die dort gesicherten
                // Originalwerte über die normale Rückgabe zurückgeschrieben (dieselben Register, dieselben Untergrenzen).
                if (_recoveryValue == RecoveryPrefix + "main")
                {
                    foreach (string other in new string[] { "scan", "selftest" })
                    {
                        string name = RecoveryPrefix + other;
                        if (!LoadRecovery(name)) continue;
                        Log.Warn("Gesicherte Originalregister eines abgebrochenen Tests („" + other + "“) gefunden – werden zurückgeschrieben.");
                        for (int i = 0; i < 3; i++) _touched[i] = true;
                        RestoreAllUnlocked();
                        DeleteRecovery(name);
                        _originalsCaptured = false;
                    }
                }

                // Nach einem Absturz: die gesicherten echten Originalwerte zurückschreiben.
                if (LoadRecovery())
                {
                    Log.Warn("Gesicherte Originalregister aus einem nicht sauber beendeten Lauf gefunden – werden zurückgeschrieben.");
                    for (int i = 0; i < 3; i++) _touched[i] = true;
                    RestoreAllUnlocked();
                    DeleteRecovery();
                    _originalsCaptured = false;
                }
            }
            Ready = true;
            Log.Info(string.Format(CultureInfo.InvariantCulture, "ITE 0x8637 bereit (Basis 0x{0:X4}).", BaseAddress));
        }

        private void ExitConfig()
        {
            _io.WritePort(0x2E, 0x02);
            _io.WritePort(0x2F, 0x02);
        }

        // ---------------- Sperre (mit anderen Tools wie LibreHardwareMonitor / FanControl geteilt) ----------------

        /// <summary>Längste erlaubte Haltedauer der geteilten ISA-Sperre, bevor protokolliert wird. HWiNFO warnt ab ca. 1 s.</summary>
        private const int LockWarnMs = 100;
        private static DateTime _lastLockWarn = DateTime.MinValue;
        private static long _maxLockMs;

        /// <summary>Längste gemessene Haltedauer der ISA-Sperre seit Programmstart (ms) – für den Diagnosebericht.</summary>
        public static long MaxLockMs { get { return System.Threading.Interlocked.Read(ref _maxLockMs); } }

        private sealed class IsaLock : IDisposable
        {
            private Mutex _m;
            private readonly bool _gate;
            private readonly System.Diagnostics.Stopwatch _sw = System.Diagnostics.Stopwatch.StartNew();
            private readonly string _caller;
            public IsaLock(Mutex m, bool gate, string caller) { _m = m; _gate = gate; _caller = caller; HwGate.Enter(caller); }
            public void Dispose()
            {
                if (_m == null) return;
                try { _m.ReleaseMutex(); } catch { }
                _m = null;
                HwGate.Leave();
                if (_gate) Monitor.Exit(HwGate.Sync);
                long ms = _sw.ElapsedMilliseconds;
                long prev;
                do { prev = System.Threading.Interlocked.Read(ref _maxLockMs); }
                while (ms > prev && System.Threading.Interlocked.CompareExchange(ref _maxLockMs, ms, prev) != prev);
                if (ms > LockWarnMs && (DateTime.UtcNow - _lastLockWarn).TotalSeconds > 30)
                {
                    _lastLockWarn = DateTime.UtcNow;
                    Log.Warn("ISA-Sperre " + ms + " ms gehalten (" + _caller + ") – andere Tools wie HWiNFO müssen so lange warten.");
                }
            }
        }

        public IDisposable Lock(int timeoutMs, [System.Runtime.CompilerServices.CallerMemberName] string caller = "")
        {
            return LockCore(timeoutMs, false, caller);
        }

        /// <summary>Wie Lock, aber für die Rückgabe an das BIOS: Hängt ein eigener WMI-Aufruf, wird nach Ablauf der Zeit
        /// trotzdem (nur mit der ISA-Sperre) geschrieben – die Rückgabe darf nie an einem hängenden Sensor scheitern.</summary>
        public IDisposable LockEssential(int timeoutMs, [System.Runtime.CompilerServices.CallerMemberName] string caller = "")
        {
            return LockCore(timeoutMs, true, caller);
        }

        private IDisposable LockCore(int timeoutMs, bool essential, string caller)
        {
            // 1. Prozessinterne Sperre: Unsere eigenen Acer-WMI-Sensorabfragen (ACPI greift dabei vermutlich auf denselben
            //    Chip zu) und unsere Port-Zugriffe sollen sich nie überschneiden.
            bool gate = Monitor.TryEnter(HwGate.Sync, timeoutMs);
            if (!gate && !essential) throw new TimeoutException(L.T("io.err.busy"));
            // 2. Systemweite ISA-Sperre (geteilt mit HWiNFO, LibreHardwareMonitor, FanControl …)
            bool got;
            try
            {
                got = _isaMutex.WaitOne(timeoutMs);
            }
            catch (AbandonedMutexException)
            {
                Log.Warn("ISA-Bus-Sperre war verwaist (anderes Tool beendet) – übernommen.");
                got = true;
            }
            catch
            {
                if (gate) Monitor.Exit(HwGate.Sync);
                throw;
            }
            if (!got)
            {
                if (gate) Monitor.Exit(HwGate.Sync);
                throw new TimeoutException(L.T("io.err.busy"));
            }
            return new IsaLock(_isaMutex, gate, caller);
        }

        private int Get(byte reg)
        {
            _io.WritePort(_addrPort, reg);
            return _io.ReadPort(_dataPort);
        }

        private void Set(byte reg, byte val)
        {
            _io.WritePort(_addrPort, reg);
            _io.WritePort(_dataPort, val);
        }

        // ---------------- Lesen (Aufrufer hält die Sperre) ----------------

        /// <summary>
        /// Drehzahl in U/min, 0 = steht/kein Signal, -1 = kein verlässlicher Messwert.
        /// Gelesen wird erst das untere, dann das obere Byte (Reihenfolge wie im Linux-Treiber it87), und zwar zweimal:
        /// Nur zwei übereinstimmende Zählerstände (±3 %) gelten. Fällt ein BIOS-Zugriff zwischen Adresse und Daten,
        /// stammt ein Byte aus einem fremden Register – gemessen z. B. 14000 U/min für einen Lüfter mit 1080 U/min.
        /// </summary>
        public int ReadRpmUnlocked(int fan)
        {
            return ReadTachRpmUnlocked(TachLo[fan], TachHi[fan]);
        }

        /// <summary>Wie ReadRpmUnlocked, aber für ein beliebiges Tacho-Registerpaar (z. B. Lüfter 4–6: 0x80/0x81, 0x82/0x83, 0x4C/0x4D).</summary>
        public int ReadTachRpmUnlocked(byte lo, byte hi)
        {
            int prev = ReadTachCount(lo, hi);
            for (int k = 0; k < 4; k++)
            {
                int cnt = ReadTachCount(lo, hi);
                if (Math.Abs(cnt - prev) <= Math.Max(2, prev * 3 / 100))
                {
                    if (cnt > 0 && cnt < 0xFFFF) return 1350000 / (cnt * 2);
                    return 0;
                }
                prev = cnt;
            }
            return -1;
        }

        private int ReadTachCount(byte loReg, byte hiReg)
        {
            int lo = Get(loReg);
            int hi = Get(hiReg);
            return (hi << 8) | lo;
        }

        /// <summary>Einzelnes Register lesen (nur für die Zuordnung beim Start; ab 0x0C – 0x00–0x0B enthalten Status-Bits).</summary>
        public int ReadRegUnlocked(byte reg)
        {
            if (reg < 0x0C) throw new ArgumentOutOfRangeException("reg");
            return Get(reg);
        }

        /// <summary>Temperatureingang (°C, 0x29–0x2E), zweimal gelesen; -1 = unplausibel oder uneinig.</summary>
        public int ReadTempUnlocked(byte reg)
        {
            int a = Get(reg), b = Get(reg);
            if (Math.Abs(a - b) > 1 || a <= 0 || a >= 125) return -1;
            return b;
        }

        public int ReadDutyUnlocked(int fan) { return Get(DutyRegs[fan]); }


        public bool IsAutoUnlocked(int fan) { return (Get(CtrlRegs[fan]) & 0x80) != 0; }

        public string DumpRegistersUnlocked()
        {
            List<string> parts = new List<string>();
            parts.Add("0x13=0x" + Get(0x13).ToString("X2"));
            for (int i = 0; i < 3; i++)
            {
                parts.Add(string.Format(CultureInfo.InvariantCulture, "L{0}: Strg 0x{1:X2}=0x{2:X2} Duty 0x{3:X2}=0x{4:X2}",
                    i + 1, CtrlRegs[i], Get(CtrlRegs[i]), DutyRegs[i], Get(DutyRegs[i])));
            }
            return string.Join(" | ", parts.ToArray());
        }

        // ---------------- Schreiben (Aufrufer hält die Sperre) ----------------

        // ---------------- Schutz vor verstellten Steuerregistern ----------------
        //
        // Das BIOS greift ohne die gemeinsame ISA-Sperre auf dieselben Index/Daten-Ports zu. Fällt sein Zugriff zwischen
        // unser „Adresse schreiben“ und „Daten lesen/schreiben“, landet ein Wert im falschen Register. Gemessen am PO3-655:
        // 0x13 stand danach auf 0x1F statt 0xF7 – die Bits 4–6 (Drehzahlmessung Lüfter 1–3) waren gelöscht und die
        // Tacho-Register von Front- und Heck-Lüfter froren ein (bis zum Neustart). Deshalb:
        //   * 0x13 und die Steuerregister werden nur bei der Übernahme eines Lüfters geschrieben (nicht mehr in jedem Takt),
        //     und zwar mit dem aus den Originalwerten berechneten Sollwert statt Lesen-Ändern-Schreiben,
        //   * gelesen wird mehrfach, bis zwei Werte übereinstimmen, geschrieben wird mit Kontrolle,
        //   * CheckIntegrityUnlocked() prüft regelmäßig und repariert verstellte Bits sofort.

        /// <summary>Bits 4–6 von 0x13: Drehzahlmessung (Tacho) der Lüfter 1–3 eingeschaltet.</summary>
        public const int TachEnableMask = 0x70;
        /// <summary>Bits von 0x13, die immer gesetzt sein müssen. Standard: Drehzahlmessung (0x70). Auf dem geprüften
        /// PO3-655 setzt das BIOS 0xF7 – dort wird auch Bit 7 wie vom BIOS vorgegeben gehalten (0xF0).</summary>
        public int RequiredBits13 = TachEnableMask;
        private long _repairs;

        /// <summary>Anzahl der reparierten Steuerregister seit Programmstart.</summary>
        public long Repairs { get { return System.Threading.Interlocked.Read(ref _repairs); } }

        /// <summary>Liest ein Register, bis zwei aufeinanderfolgende Werte übereinstimmen (-1 = kein stabiler Wert).</summary>
        private int ReadStable(byte reg)
        {
            int prev = Get(reg);
            for (int k = 0; k < 4; k++)
            {
                int v = Get(reg);
                if (v == prev) return v;
                prev = v;
            }
            return -1;
        }

        private bool WriteVerified(byte reg, byte val)
        {
            for (int k = 0; k < 3; k++)
            {
                Set(reg, val);
                if (ReadStable(reg) == val) return true;
            }
            return false;
        }

        /// <summary>Sollwert für 0x13: Original mit eingeschalteter Drehzahlmessung, PWM-Bit für jeden übernommenen Lüfter.</summary>
        private byte Expected13(int releasingFan)
        {
            int v = _orig13 | RequiredBits13;
            for (int i = 0; i < 3; i++)
            {
                if (_touched[i] && i != releasingFan) v |= 1 << i;
                else if (i == releasingFan) v = (v & ~(1 << i)) | (_orig13 & (1 << i));
            }
            return (byte)v;
        }

        /// <summary>
        /// Prüft 0x13 und die Steuerregister der übernommenen Lüfter und stellt verstellte Werte wieder her.
        /// Ohne übernommene Lüfter wird nur die Drehzahlmessung (Bits 4–6) wieder eingeschaltet.
        /// Rückgabe: Beschreibung der Reparatur oder null. Aufrufer hält die Sperre.
        /// </summary>
        public string CheckIntegrityUnlocked()
        {
            List<string> fixes = new List<string>();
            int v = ReadStable(0x13);
            if (v >= 0)
            {
                int want = _originalsCaptured && AnyTouched ? Expected13(-1) : (v | RequiredBits13);
                if (v != want)
                {
                    bool ok = WriteVerified(0x13, (byte)want);
                    fixes.Add(string.Format(CultureInfo.InvariantCulture, "0x13 0x{0:X2} → 0x{1:X2}{2}", v, want, ok ? "" : " (nicht bestätigt)"));
                }
            }
            if (_originalsCaptured)
            {
                for (int i = 0; i < 3; i++)
                {
                    if (!_touched[i]) continue;
                    int c = ReadStable(CtrlRegs[i]);
                    int wantC = _origCtrl[i] & 0x7F;
                    if (c >= 0 && c != wantC)
                    {
                        bool ok = WriteVerified(CtrlRegs[i], (byte)wantC);
                        fixes.Add(string.Format(CultureInfo.InvariantCulture, "Strg 0x{0:X2}: 0x{1:X2} → 0x{2:X2}{3}", CtrlRegs[i], c, wantC, ok ? "" : " (nicht bestätigt)"));
                    }
                }
            }
            if (fixes.Count == 0) return null;
            System.Threading.Interlocked.Add(ref _repairs, fixes.Count);
            return string.Join(", ", fixes.ToArray());
        }

        /// <summary>
        /// Untergrenze für den Tastgrad, der beim Beenden an das BIOS zurückgegeben wird (0..255).
        /// Gemessen am PO3-655: Das BIOS hat keine eigene Zielvorgabe für die Gehäuselüfter, es pendelt nur ±4 um den Wert,
        /// der gerade im Register steht. Wurde das „Original“ in einer Pendel-Tiefphase gesichert, sank der Wert von Start
        /// zu Start um 4 – bis der Front-Lüfter mit 0x05 (2 %) nach dem Beenden stehen blieb. Deshalb nie darunter.
        /// Standard: CPU 30 %, Gehäuselüfter 8 %. Auf dem PO3-655 die gemessenen BIOS-Mittelwerte (0x72/0x15/0x14).
        /// </summary>
        public readonly int[] RestoreFloor = new int[] { 128, 51, 51 }; // 50 % / 20 % / 20 % – sicher über der Anlaufschwelle

        private readonly int[] _peakDuty = new int[] { -1, -1, -1 };

        /// <summary>
        /// Misst den BIOS-Tastgrad über ~1 s (6 Proben) und merkt sich den höchsten Wert je Lüfter (das BIOS pendelt ±4).
        /// Die Sperre wird nur für jede einzelne Probe kurz gehalten, gewartet wird außerhalb. Vor der ersten Übernahme aufrufen.
        /// </summary>
        public void SampleBiosDuty()
        {
            if (!Ready) return;
            for (int k = 0; k < 6; k++)
            {
                try
                {
                    using (Lock(500))
                        for (int i = 0; i < 3; i++)
                        {
                            if (_touched[i]) continue;
                            int s = ReadStable(DutyRegs[i]);
                            if (s > _peakDuty[i]) _peakDuty[i] = s;
                        }
                }
                catch (TimeoutException) { }
                if (k < 5) Thread.Sleep(180);
            }
        }

        private byte RestoreDuty(int fan)
        {
            return (byte)Math.Max(_origDuty[fan], Math.Max(0, Math.Min(250, RestoreFloor[fan])));
        }

        private void CaptureOriginalsUnlocked()
        {
            if (_originalsCaptured) return;
            int v13 = ReadStable(0x13);
            _orig13 = (byte)(v13 >= 0 ? v13 : Get(0x13));
            for (int i = 0; i < 3; i++)
            {
                int c = ReadStable(CtrlRegs[i]);
                // Tastgrad: höchster Wert aus SampleBiosDuty (außerhalb der Sperre über ~1 s gemessen) bzw. aktueller Wert.
                // Hier wird NICHT gewartet – die ISA-Sperre wird mit HWiNFO, LibreHardwareMonitor usw. geteilt.
                int d = Math.Max(ReadStable(DutyRegs[i]), _peakDuty[i]);
                _origCtrl[i] = (byte)(c >= 0 ? c : Get(CtrlRegs[i]));
                _origDuty[i] = (byte)(d >= 0 ? d : Get(DutyRegs[i]));
                if (_origDuty[i] < RestoreFloor[i])
                {
                    Log.Info(string.Format(CultureInfo.InvariantCulture, "Lüfter {0}: BIOS-Tastgrad 0x{1:X2} liegt unter der sicheren Untergrenze – zurückgegeben wird mindestens 0x{2:X2}.",
                        i + 1, _origDuty[i], RestoreFloor[i]));
                    _origDuty[i] = (byte)RestoreFloor[i];
                }
            }
            if ((_orig13 & RequiredBits13) != RequiredBits13)
            {
                Log.Warn(string.Format(CultureInfo.InvariantCulture,
                    "0x13 = 0x{0:X2}: Drehzahlmessung war teilweise aus (Messwerte eingefroren) – wird korrigiert.", _orig13));
                _orig13 = (byte)(_orig13 | RequiredBits13);
            }
            _originalsCaptured = true;
            SaveRecovery();
            Log.Info(string.Format(CultureInfo.InvariantCulture, "Originalregister gesichert: 0x13=0x{0:X2}, Strg {1:X2}/{2:X2}/{3:X2}, Duty {4:X2}/{5:X2}/{6:X2}",
                _orig13, _origCtrl[0], _origCtrl[1], _origCtrl[2], _origDuty[0], _origDuty[1], _origDuty[2]));
            if ((_origCtrl[0] & 0x80) == 0 && (_origCtrl[1] & 0x80) == 0 && (_origCtrl[2] & 0x80) == 0)
                Log.Info("Chip-Automatik ist aus (Bit 7 = 0) – das BIOS regelt die Lüfter selbst per Tastgrad (normal beim PO3-655).");
        }

        /// <summary>Setzt einen festen Tastgrad. Max. 250/255, damit das Tachosignal eine saubere Flanke behält.</summary>
        public void SetManualUnlocked(int fan, int percent, int minPercent)
        {
            CaptureOriginalsUnlocked();
            if (!_recoveryStored) SaveRecovery(); // Sicherung muss während jeder manuellen Phase vorhanden sein
            percent = Math.Max(minPercent, Math.Min(100, percent));
            byte duty = (byte)Math.Min(250, Math.Round(percent * 255.0 / 100.0));
            if (!_touched[fan])
            {
                // Übernahme: Steuerregister einmalig auf den berechneten Sollwert (kein Lesen-Ändern-Schreiben im Takt)
                _touched[fan] = true;
                byte want13 = Expected13(-1);
                if (ReadStable(0x13) != want13) WriteVerified(0x13, want13);
                byte wantCtrl = (byte)(_origCtrl[fan] & 0x7F);
                if (ReadStable(CtrlRegs[fan]) != wantCtrl) WriteVerified(CtrlRegs[fan], wantCtrl);
            }
            Set(DutyRegs[fan], duty);
            _held[fan] = duty;
        }

        // Zuletzt gesetzter Tastgrad je Lüfter (-1 = BIOS regelt). Das BIOS des PO3-655 schreibt etwa jede Sekunde
        // eigene, wackelnde Werte (z. B. 17/21/25) in dieselben Register – der Halte-Wächter setzt sie sofort zurück.
        private readonly int[] _held = new int[] { -1, -1, -1 };
        private long _corrections;

        /// <summary>Anzahl der vom BIOS überschriebenen und wieder korrigierten Werte seit Programmstart.</summary>
        public long Corrections { get { return System.Threading.Interlocked.Read(ref _corrections); } }

        /// <summary>Prüft nur die Tastgrad-Register der gehaltenen Lüfter und stellt sie bei Abweichung wieder her
        /// (1 Lesezugriff je Lüfter, geschrieben wird nur bei einem BIOS-Eingriff). Aufrufer hält die Sperre.</summary>
        public int RefreshHeldUnlocked()
        {
            int fixedCount = 0;
            for (int i = 0; i < 3; i++)
            {
                int h = _held[i];
                if (h < 0) continue;
                if (Get(DutyRegs[i]) != h)
                {
                    Set(DutyRegs[i], (byte)h);
                    fixedCount++;
                }
            }
            if (fixedCount > 0) System.Threading.Interlocked.Add(ref _corrections, fixedCount);
            return fixedCount;
        }

        public bool AnyHeld { get { return _held[0] >= 0 || _held[1] >= 0 || _held[2] >= 0; } }

        public void RestoreFanUnlocked(int fan)
        {
            _held[fan] = -1;
            if (!_originalsCaptured || !_touched[fan]) return;
            if (ReadStable(CtrlRegs[fan]) != _origCtrl[fan]) WriteVerified(CtrlRegs[fan], _origCtrl[fan]);
            byte want13 = Expected13(fan);
            if (ReadStable(0x13) != want13) WriteVerified(0x13, want13);
            byte duty = RestoreDuty(fan);
            if (!WriteVerified(DutyRegs[fan], duty)) Set(DutyRegs[fan], duty);
            _touched[fan] = false;
        }

        public void RestoreAllUnlocked()
        {
            for (int i = 0; i < 3; i++) RestoreFanUnlocked(i);
        }

        public bool AnyTouched
        {
            get { return _touched[0] || _touched[1] || _touched[2]; }
        }

        public bool IsTouched(int fan) { return _touched[fan]; }

        /// <summary>Stellt alle Originalwerte wieder her (thread-sicher, auch aus Notfall-Pfaden).
        /// Die Sicherung in der Registry bleibt bestehen, solange das Programm läuft.</summary>
        public void RestoreAll()
        {
            if (!Ready) return;
            using (LockEssential(1500))
            {
                RestoreAllUnlocked();
            }
        }

        /// <summary>Endgültige Rückgabe beim Beenden: wiederherstellen und die Sicherung löschen.</summary>
        public void RestoreAllAndForget()
        {
            if (!Ready) return;
            RestoreAll();
            if (!AnyTouched) DeleteRecovery();
        }

        // ---------------- Sicherung der Originalregister (HKLM) ----------------

        private void SaveRecovery()
        {
            try
            {
                string content = string.Format(CultureInfo.InvariantCulture,
                    "{{\"base\":{0},\"orig13\":{1},\"c0\":{2},\"c1\":{3},\"c2\":{4},\"d0\":{5},\"d1\":{6},\"d2\":{7}}}",
                    BaseAddress, _orig13, _origCtrl[0], _origCtrl[1], _origCtrl[2], _origDuty[0], _origDuty[1], _origDuty[2]);
                using (RegistryKey k = Registry.LocalMachine.CreateSubKey(RecoveryKey))
                {
                    if (k != null) { k.SetValue(_recoveryValue, content); _recoveryStored = true; }
                }
            }
            catch (Exception ex)
            {
                Log.Warn("Sicherung der Originalregister konnte nicht geschrieben werden: " + ex.Message);
            }
        }

        private static string ReadRecoveryValue(string name)
        {
            using (RegistryKey k = Registry.LocalMachine.OpenSubKey(RecoveryKey, false))
            {
                return k == null ? null : k.GetValue(name) as string;
            }
        }

        private bool LoadRecovery() { return LoadRecovery(_recoveryValue); }

        /// <summary>Lädt eine Sicherung (eigene oder – nur beim normalen Start – die eines abgebrochenen Tests).</summary>
        private bool LoadRecovery(string name)
        {
            try
            {
                string raw = ReadRecoveryValue(name);
                if (string.IsNullOrEmpty(raw)) return false;
                Dictionary<string, object> d = Json.Deserialize<Dictionary<string, object>>(raw);
                if (d == null || !d.ContainsKey("orig13") || !d.ContainsKey("base")) { DeleteRecovery(name); return false; }
                _orig13 = Convert.ToByte(d["orig13"], CultureInfo.InvariantCulture);
                _origCtrl[0] = Convert.ToByte(d["c0"], CultureInfo.InvariantCulture);
                _origCtrl[1] = Convert.ToByte(d["c1"], CultureInfo.InvariantCulture);
                _origCtrl[2] = Convert.ToByte(d["c2"], CultureInfo.InvariantCulture);
                _origDuty[0] = Convert.ToByte(d["d0"], CultureInfo.InvariantCulture);
                _origDuty[1] = Convert.ToByte(d["d1"], CultureInfo.InvariantCulture);
                _origDuty[2] = Convert.ToByte(d["d2"], CultureInfo.InvariantCulture);
                if (Convert.ToInt32(d["base"], CultureInfo.InvariantCulture) != BaseAddress)
                {
                    Log.Warn("Gesicherte Register gehören zu einer anderen Basisadresse – ignoriert.");
                    DeleteRecovery(name);
                    return false;
                }
                _originalsCaptured = true;
                return true;
            }
            catch (Exception ex)
            {
                Log.Warn("Gesicherte Register unlesbar: " + ex.Message);
                DeleteRecovery(name);
                return false;
            }
        }

        private void DeleteRecovery() { DeleteRecovery(_recoveryValue); }

        private void DeleteRecovery(string name)
        {
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(RecoveryKey, true))
                {
                    if (k != null) k.DeleteValue(name, false);
                }
            }
            catch { }
            if (name == _recoveryValue) _recoveryStored = false;
        }

        public void Dispose()
        {
            Ready = false;
            try { if (_io != null) _io.Dispose(); } catch { }
            try { if (_isaMutex != null) _isaMutex.Dispose(); } catch { }
            _io = null;
            _isaMutex = null;
        }
    }
}
