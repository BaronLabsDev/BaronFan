using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;

namespace BaronFan
{
    /// <summary>
    /// CPU-Pakettemperatur direkt aus der Intel-CPU (MSR 0x1A2 TjMax, MSR 0x1B1 Paket-Thermalstatus) über PawnIO –
    /// Modul IntelMSR aus der per Prüfsumme geprüften LibreHardwareMonitorLib. Nur lesend. Anders als die Acer-WMI-Abfrage
    /// löst das keinen Firmware-Aufruf (SMI) aus: Auf dem PO3-630 hing eine solche Abfrage bei aktiver Lüftersteuerung
    /// gelegentlich 2,6 s – und mit ihr das ganze System.
    /// </summary>
    public sealed class CpuMsrTemp : IDisposable
    {
        private const uint MsrTemperatureTarget = 0x1A2;
        private const uint MsrPackageThermStatus = 0x1B1;

        private object _msr;
        private readonly MethodInfo _read, _close;
        public int TjMax { get; private set; }

        private CpuMsrTemp(object msr, MethodInfo read, MethodInfo close)
        {
            _msr = msr;
            _read = read;
            _close = close;
        }

        public static CpuMsrTemp TryCreate(out string error)
        {
            error = "";
            CpuMsrTemp r = null;
            try
            {
                string vendor = null;
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0"))
                    if (k != null) vendor = k.GetValue("VendorIdentifier") as string;
                if (!string.Equals(vendor, "GenuineIntel", StringComparison.Ordinal)) { error = "keine Intel-CPU (" + vendor + ")"; return null; }

                string path = ItePwmController.FindLibrary();
                if (path == null) { error = "LibreHardwareMonitorLib.dll fehlt"; return null; }
                if (!ItePwmController.VerifyLibrary(path, out error)) return null;

                // Wie beim Lüfterchip: Internet-Markierung entfernen, sonst verweigert .NET LoadFrom (0x80131515) – z. B. wenn
                // die Lüftersteuerung auf diesem Modell nicht freigegeben ist und ItePwmController.Initialize nie lief.
                InternetMark.Remove(path);
                Assembly asm = Assembly.LoadFrom(path);
                Type t = asm.GetType("LibreHardwareMonitor.PawnIo.IntelMsr", true);
                BindingFlags bf = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                MethodInfo read = t.GetMethod("ReadMsr", bf, null,
                    new Type[] { typeof(uint), typeof(uint).MakeByRefType(), typeof(uint).MakeByRefType() }, null);
                if (read == null) { error = "IntelMsr.ReadMsr fehlt"; return null; }
                r = new CpuMsrTemp(Activator.CreateInstance(t, true), read, t.GetMethod("Close", bf));

                uint eax, edx;
                if (!r.ReadMsr(MsrTemperatureTarget, out eax, out edx)) { error = "MSR 0x1A2 nicht lesbar (PawnIO?)"; r.Dispose(); return null; }
                int tj = (int)((eax >> 16) & 0xFF);
                r.TjMax = (tj >= 70 && tj <= 120) ? tj : 100;
                if (r.Read() < 0) { error = "MSR 0x1B1 nicht lesbar oder unplausibel"; r.Dispose(); return null; }
                return r;
            }
            catch (Exception ex)
            {
                error = (ex is TargetInvocationException && ex.InnerException != null) ? ex.InnerException.Message : ex.Message;
                if (r != null) r.Dispose();
                return null;
            }
        }

        private bool ReadMsr(uint index, out uint eax, out uint edx)
        {
            eax = 0; edx = 0;
            object m = _msr;
            if (m == null) return false;
            object[] args = new object[] { index, 0u, 0u };
            if (!(bool)_read.Invoke(m, args)) return false;
            eax = (uint)args[1];
            edx = (uint)args[2];
            return true;
        }

        /// <summary>Pakettemperatur in °C oder -1.</summary>
        public int Read()
        {
            try
            {
                uint eax, edx;
                if (!ReadMsr(MsrPackageThermStatus, out eax, out edx)) return -1;
                int t = TjMax - (int)((eax >> 16) & 0x7F);
                return (t > 5 && t < 125) ? t : -1;
            }
            catch { return -1; }
        }

        public void Dispose()
        {
            try { if (_close != null && _msr != null) _close.Invoke(_msr, null); } catch { }
            _msr = null;
        }
    }

    /// <summary>
    /// Ordnet beim Start – BEVOR BaronFan die Lüfter übernimmt – die Werte, die es sonst nur per Acer-WMI gibt
    /// (Systemtemperatur, 4. Lüfter), einem Register des Lüfterchips zu (Belegung wie Linux it87 / LibreHardwareMonitor:
    /// Temperatur 0x29–0x2E, Tacho Lüfter 4–6 = 0x80/0x81, 0x82/0x83, 0x4C/0x4D). Nur lesend. Danach braucht die Anzeige
    /// während der Lüftersteuerung keinen einzigen Firmware-Aufruf mehr.
    /// </summary>
    public sealed class ChipSensorMap
    {
        private static readonly byte[] TempRegs = new byte[] { 0x29, 0x2A, 0x2B, 0x2C, 0x2D, 0x2E };
        private static readonly byte[] TachLo = new byte[] { 0x80, 0x82, 0x4C };
        private static readonly byte[] TachHi = new byte[] { 0x81, 0x83, 0x4D };

        /// <summary>Register der Systemtemperatur oder -1.</summary>
        public int SysTempReg = -1;
        /// <summary>Register, aus dem die Firmware die CPU-Temperatur nimmt (PO3-655: 0x2C), oder -1. Damit bleiben die
        /// Lüfterkurven exakt wie mit dem Firmware-Wert (die MSR-Pakettemperatur liegt einige Grad höher).</summary>
        public int CpuTempReg = -1;

        public int ReadCpuTemp(ItePwmController chip)
        {
            if (CpuTempReg < 0) return -1;
            using (chip.Lock(300)) return chip.ReadTempUnlocked((byte)CpuTempReg);
        }
        /// <summary>Tacho-Index (0..2) des 4. Lüfters oder -1.</summary>
        public int Fan4Index = -1;
        /// <summary>Liefert die Firmware diese Werte überhaupt?</summary>
        public bool FirmwareSys, FirmwareFan4;

        public int ReadSysTemp(ItePwmController chip)
        {
            if (SysTempReg < 0) return -1;
            using (chip.Lock(300)) return chip.ReadTempUnlocked((byte)SysTempReg);
        }

        public int ReadFan4(ItePwmController chip)
        {
            if (Fan4Index < 0) return -1;
            using (chip.Lock(300)) return chip.ReadTachRpmUnlocked(TachLo[Fan4Index], TachHi[Fan4Index]);
        }

        /// <summary>Kein bekanntes Tacho-Register passt zum 4. Lüfter der Firmware (PO3: Netzteil-Lüfter): Register 0x0C–0xFF
        /// einmal (zweimal hintereinander) nur lesend ins Log schreiben und Registerpaare nennen, die als Tacho-Zähler passen.</summary>
        private static void LogRegisterSearch(ItePwmController chip, int fwRpm)
        {
            int[] a = new int[256], b = new int[256];
            using (chip.Lock(1000))
            {
                for (int r = 0x0C; r < 256; r++) a[r] = chip.ReadRegUnlocked((byte)r);
                for (int r = 0x0C; r < 256; r++) b[r] = chip.ReadRegUnlocked((byte)r);
            }
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            for (int row = 0; row < 256; row += 16)
            {
                sb.Append("\r\n    ").Append(row.ToString("X2")).Append(':');
                for (int c = 0; c < 16; c++)
                {
                    int r = row + c;
                    sb.Append(' ').Append(r < 0x0C ? "--" : a[r].ToString("X2"));
                }
            }
            // Kandidaten: Zähler (lo, hi) mit 1350000 / (2 · Zähler) im Bereich ±15 % um den Firmware-Wert
            int minCnt = 1350000 / (2 * (fwRpm * 115 / 100)), maxCnt = 1350000 / (2 * Math.Max(1, fwRpm * 85 / 100));
            System.Collections.Generic.List<string> cand = new System.Collections.Generic.List<string>();
            for (int lo = 0x0C; lo < 256 && cand.Count < 20; lo++)
                for (int hi = 0x0C; hi < 256 && cand.Count < 20; hi++)
                {
                    if (hi == lo || a[hi] == 0 || a[hi] > 0x0F) continue;
                    int cnt = (a[hi] << 8) | a[lo], cnt2 = (b[hi] << 8) | b[lo];
                    if (cnt >= minCnt && cnt <= maxCnt && Math.Abs(cnt - cnt2) <= Math.Max(2, cnt / 20))
                        cand.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:X2}/{1:X2}={2}", lo, hi, 1350000 / (2 * cnt)));
                }
            Log.Info("Registersuche 4. Lüfter (Firmware " + fwRpm + " U/min) – Kandidaten lo/hi: " +
                     (cand.Count == 0 ? "keine" : string.Join(", ", cand.ToArray())) + ". Registerabbild:" + sb);
        }

        /// <summary>Abgleich-Runden (Firmware- und Chip-Werte, ~300 ms Abstand). Ein Register zählt nur, wenn es in jeder
        /// gültigen Runde passt – ein zufälliger Gleichstand in einer einzelnen Momentaufnahme reicht nicht.</summary>
        private const int LearnRounds = 3;
        /// <summary>Höchstabstand CPU-Register zur Firmware (°C) – die CPU-Temperatur steuert Kurven und Notfallgrenze.</summary>
        private const int CpuTolC = 1;
        /// <summary>Höchstabstand System-Register zur Firmware (°C) – nur Anzeige.</summary>
        private const int SysTolC = 2;

        public static ChipSensorMap Learn(AcerGamingWmi wmi, ItePwmController chip, CpuMsrTemp msr)
        {
            ChipSensorMap m = new ChipSensorMap();
            int n = TempRegs.Length;
            // Je Register: passte es in JEDER gültigen Runde (CPU ±1 °C, System ±2 °C)? Dazu die Summe der Abweichungen.
            bool[] cpuHit = new bool[n], sysHit = new bool[n];
            int[] dCpu = new int[n], dSys = new int[n];
            for (int i = 0; i < n; i++) { cpuHit[i] = true; sysHit[i] = true; }
            int cpuRounds = 0, sysRounds = 0;
            int fwCpu = -1, fwSys = -1, fwFan4;
            int[] temps = new int[n];
            int[] rpms = new int[TachLo.Length];
            bool okFan4 = wmi.TryReadSensor(AcerGamingWmi.SensorSysFan3, out fwFan4) && fwFan4 > 0;
            for (int round = 0; round < LearnRounds; round++)
            {
                if (round > 0) Thread.Sleep(300);
                int c, s;
                bool okC = wmi.TryReadSensor(AcerGamingWmi.SensorCpuTemp, out c) && c > 5 && c < 125;
                bool okS = wmi.TryReadSensor(AcerGamingWmi.SensorSysTemp, out s) && s > 0 && s < 125;
                using (chip.Lock(1000))
                {
                    for (int i = 0; i < n; i++) temps[i] = chip.ReadTempUnlocked(TempRegs[i]);
                    if (round == 0) for (int i = 0; i < rpms.Length; i++) rpms[i] = chip.ReadTachRpmUnlocked(TachLo[i], TachHi[i]);
                }
                for (int i = 0; i < n; i++)
                {
                    if (okC)
                    {
                        int d = temps[i] > 0 ? Math.Abs(temps[i] - c) : 99;
                        if (d > CpuTolC) cpuHit[i] = false;
                        dCpu[i] += d;
                    }
                    if (okS)
                    {
                        int d = temps[i] > 0 ? Math.Abs(temps[i] - s) : 99;
                        if (d > SysTolC) sysHit[i] = false;
                        dSys[i] += d;
                    }
                }
                if (okC) { cpuRounds++; fwCpu = c; }
                if (okS) { sysRounds++; fwSys = s; }
            }
            bool okCpu = cpuRounds >= 2; // die CPU-Zuordnung steuert die Lüfter: mindestens zwei übereinstimmende Runden
            bool okSys = sysRounds >= 1;
            int msrCpu = msr != null ? msr.Read() : -1;
            m.FirmwareSys = okSys;
            m.FirmwareFan4 = okFan4;

            // ---- CPU zuerst: nur ein eindeutiges Register, sonst CPU (MSR) ----
            string cpuNote = "";
            int cpuIdx = -1;
            if (okCpu)
            {
                System.Collections.Generic.List<int> cand = new System.Collections.Generic.List<int>();
                for (int i = 0; i < n; i++) if (cpuHit[i]) cand.Add(i);
                // Ein Register, das (im Mittel) besser zur Systemtemperatur der Firmware passt, ist kein CPU-Kandidat
                if (okSys)
                    cand.RemoveAll(delegate(int i) { return sysHit[i] && dSys[i] * cpuRounds < dCpu[i] * sysRounds; });
                if (cand.Count == 1) cpuIdx = cand[0];
                else if (cand.Count > 1)
                {
                    // Mehrere Register im ±1-°C-Fenster (PO3-655 im Leerlauf: 0x2C = Firmware-Wert, 0x2A/0x2B nur 1 °C daneben).
                    // Die Firmware liest dasselbe Register – das richtige stimmt also (fast) immer exakt. Eindeutig nur, wenn genau
                    // ein Kandidat die kleinste Gesamtabweichung hat und dabei höchstens in jeder zweiten Runde um 1 °C abweicht.
                    cand.Sort(delegate(int a, int b) { return dCpu[a].CompareTo(dCpu[b]); });
                    if (dCpu[cand[0]] < dCpu[cand[1]] && dCpu[cand[0]] * 2 <= cpuRounds) cpuIdx = cand[0];
                    System.Collections.Generic.List<string> parts = new System.Collections.Generic.List<string>();
                    foreach (int i in cand) parts.Add("0x" + TempRegs[i].ToString("X2") + " Abweichung " + dCpu[i]);
                    cpuNote = " (Kandidaten " + string.Join(", ", parts.ToArray()) + (cpuIdx >= 0 ? " – eindeutig)" : " – mehrdeutig)");
                }
                // Gegenprobe gegen das gewählte Register: Ist die CPU selbst viel wärmer, ist es der falsche Sensor
                if (cpuIdx >= 0 && msrCpu > 0 && temps[cpuIdx] > 0 && msrCpu - temps[cpuIdx] > 15)
                {
                    cpuNote = " (0x" + TempRegs[cpuIdx].ToString("X2") + " verworfen: MSR " + msrCpu + " °C)";
                    cpuIdx = -1;
                }
                if (cpuIdx >= 0) m.CpuTempReg = TempRegs[cpuIdx];
            }

            // ---- Systemtemperatur (nur Anzeige): ohne das CPU-Register und ohne Register, die besser zur CPU passen ----
            if (okSys)
            {
                int best = -1;
                for (int i = 0; i < n; i++)
                {
                    if (!sysHit[i] || i == cpuIdx) continue;
                    if (okCpu && cpuHit[i] && dCpu[i] * sysRounds < dSys[i] * cpuRounds) continue;
                    if (best < 0 || dSys[i] < dSys[best]) best = i;
                }
                if (best >= 0) m.SysTempReg = TempRegs[best];
            }
            if (okFan4)
            {
                int bestD = fwFan4 * 15 / 100 + 1; // höchstens ±15 % (Drehzahl schwankt zwischen zwei Messungen)
                for (int i = 0; i < rpms.Length; i++)
                {
                    if (rpms[i] <= 0) continue;
                    int d = Math.Abs(rpms[i] - fwFan4);
                    if (d < bestD) { bestD = d; m.Fan4Index = i; }
                }
            }

            if (okFan4 && m.Fan4Index < 0) LogRegisterSearch(chip, fwFan4);

            string[] t = new string[temps.Length];
            for (int i = 0; i < t.Length; i++) t[i] = temps[i].ToString(System.Globalization.CultureInfo.InvariantCulture);
            string[] r = new string[rpms.Length];
            for (int i = 0; i < r.Length; i++) r[i] = rpms[i].ToString(System.Globalization.CultureInfo.InvariantCulture);
            Log.Info("Sensorabgleich vor der Übernahme (" + LearnRounds + " Runden, gültig CPU " + cpuRounds + "/System " + sysRounds +
                     ") – Firmware zuletzt: CPU " + (fwCpu > 0 ? fwCpu + " °C" : "–") +
                     ", System " + (fwSys > 0 ? fwSys + " °C" : "–") + ", 4. Lüfter " + (okFan4 ? fwFan4 + " U/min" : "–") +
                     " | CPU (MSR): " + (msrCpu > 0 ? msrCpu + " °C" : "–") +
                     " | Chip Temp 0x29–0x2E: " + string.Join("/", t) + " | Chip Tacho 4–6: " + string.Join("/", r) +
                     " → CPU-Temperatur: " + (m.CpuTempReg >= 0 ? "Chip 0x" + m.CpuTempReg.ToString("X2") : (msrCpu > 0 ? "CPU (MSR)" : "Firmware")) + cpuNote +
                     ", Systemtemperatur: " + (m.SysTempReg >= 0 ? "Chip 0x" + m.SysTempReg.ToString("X2") : (okSys ? "kein passendes Register" : "keine")) +
                     ", 4. Lüfter: " + (m.Fan4Index >= 0 ? "Chip " + TachLo[m.Fan4Index].ToString("X2") + "/" + TachHi[m.Fan4Index].ToString("X2") : (okFan4 ? "kein passendes Register" : "keiner")));
            return m;
        }
    }

    /// <summary>GPU-Temperatur direkt über NVIDIA NVML (nvml.dll), Rückfall auf nvidia-smi (max. alle 10 s).</summary>
    public sealed class GpuSensor : IDisposable
    {
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr LoadLibrary(string path);
        [DllImport("kernel32.dll", CharSet = CharSet.Ansi, ExactSpelling = true)]
        private static extern IntPtr GetProcAddress(IntPtr module, string name);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool FreeLibrary(IntPtr module);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int NvmlInit();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int NvmlShutdown();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int NvmlGetHandle(uint index, out IntPtr device);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int NvmlGetTemp(IntPtr device, int sensor, out uint temp);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int NvmlGetName(IntPtr device, [MarshalAs(UnmanagedType.LPArray)] byte[] name, uint length);

        private IntPtr _dll = IntPtr.Zero;
        private IntPtr _device = IntPtr.Zero;
        private NvmlShutdown _shutdown;
        private NvmlGetTemp _getTemp;
        private DateTime _lastSmi = DateTime.MinValue;
        private int _lastSmiValue = -1;

        private string _statusKey = "gpusensor.none", _statusArg = "";
        /// <summary>Zustand in der aktuellen Sprache.</summary>
        public string Status { get { return L.F(_statusKey, _statusArg); } }
        private void SetStatus(string key, string arg) { _statusKey = key; _statusArg = arg ?? ""; }
        public string GpuName { get; private set; }

        /// <summary>Geladene nvml.dll (aus dem Grafiktreiber) und Gerät 0 – für die GPU-Lüftersteuerung.</summary>
        internal IntPtr NvmlModule { get { return _dll; } }
        internal IntPtr NvmlDevice { get { return _device; } }

        public GpuSensor()
        {
            GpuName = "";
            try
            {
                string[] candidates = new string[]
                {
                    Path.Combine(Environment.SystemDirectory, "nvml.dll"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"NVIDIA Corporation\NVSMI\nvml.dll")
                };
                foreach (string c in candidates)
                {
                    if (!File.Exists(c)) continue;
                    _dll = LoadLibrary(c);
                    if (_dll != IntPtr.Zero) break;
                }
                if (_dll == IntPtr.Zero) return;

                IntPtr pInit = GetProcAddress(_dll, "nvmlInit_v2");
                if (pInit == IntPtr.Zero) pInit = GetProcAddress(_dll, "nvmlInit");
                IntPtr pShutdown = GetProcAddress(_dll, "nvmlShutdown");
                IntPtr pHandle = GetProcAddress(_dll, "nvmlDeviceGetHandleByIndex_v2");
                if (pHandle == IntPtr.Zero) pHandle = GetProcAddress(_dll, "nvmlDeviceGetHandleByIndex");
                IntPtr pTemp = GetProcAddress(_dll, "nvmlDeviceGetTemperature");
                IntPtr pName = GetProcAddress(_dll, "nvmlDeviceGetName");
                if (pInit == IntPtr.Zero || pHandle == IntPtr.Zero || pTemp == IntPtr.Zero) return;

                NvmlInit init = (NvmlInit)Marshal.GetDelegateForFunctionPointer(pInit, typeof(NvmlInit));
                NvmlGetHandle getHandle = (NvmlGetHandle)Marshal.GetDelegateForFunctionPointer(pHandle, typeof(NvmlGetHandle));
                _getTemp = (NvmlGetTemp)Marshal.GetDelegateForFunctionPointer(pTemp, typeof(NvmlGetTemp));
                if (pShutdown != IntPtr.Zero) _shutdown = (NvmlShutdown)Marshal.GetDelegateForFunctionPointer(pShutdown, typeof(NvmlShutdown));

                if (init() != 0) { SetStatus("gpusensor.initFailed", ""); return; }
                IntPtr dev;
                if (getHandle(0, out dev) != 0) { SetStatus("gpusensor.notFound", ""); return; }
                _device = dev;
                if (pName != IntPtr.Zero)
                {
                    NvmlGetName getName = (NvmlGetName)Marshal.GetDelegateForFunctionPointer(pName, typeof(NvmlGetName));
                    byte[] buf = new byte[96];
                    if (getName(_device, buf, (uint)buf.Length) == 0)
                    {
                        int len = Array.IndexOf(buf, (byte)0);
                        GpuName = System.Text.Encoding.ASCII.GetString(buf, 0, len < 0 ? buf.Length : len);
                    }
                }
                SetStatus(GpuName.Length > 0 ? "gpusensor.readyName" : "gpusensor.ready", GpuName);
                Log.Info("GPU: NVML bereit (" + GpuName + ")");
            }
            catch (Exception ex)
            {
                SetStatus("gpusensor.error", ex.Message);
                Log.Warn("GPU: " + Status);
            }
        }

        public int ReadTemp()
        {
            if (_device != IntPtr.Zero && _getTemp != null)
            {
                try
                {
                    uint t;
                    if (_getTemp(_device, 0, out t) == 0 && t > 0 && t < 130) return (int)t;
                }
                catch { }
            }
            return ReadTempViaSmi();
        }

        private int ReadTempViaSmi()
        {
            if ((DateTime.UtcNow - _lastSmi).TotalSeconds < 10) return _lastSmiValue;
            _lastSmi = DateTime.UtcNow;
            try
            {
                string smi = Path.Combine(Environment.SystemDirectory, "nvidia-smi.exe");
                if (!File.Exists(smi)) return _lastSmiValue = -1;
                ProcessStartInfo psi = new ProcessStartInfo(smi, "--query-gpu=temperature.gpu --format=csv,noheader,nounits");
                psi.CreateNoWindow = true;
                psi.UseShellExecute = false;
                psi.RedirectStandardOutput = true;
                using (Process p = Process.Start(psi))
                {
                    // Mit Zeitgrenze lesen: Ein hängendes nvidia-smi darf den Sensor-Thread (und damit die CPU-Temperatur
                    // für die Regelung) nicht dauerhaft blockieren – ReadToEnd allein wartet unbegrenzt.
                    System.Threading.Tasks.Task<string> read = p.StandardOutput.ReadToEndAsync();
                    if (!p.WaitForExit(2000) || !read.Wait(500))
                    {
                        try { p.Kill(); } catch { }
                        return _lastSmiValue = -1;
                    }
                    string txt = read.Result;
                    int v;
                    if (int.TryParse((txt ?? "").Trim(), out v) && v > 0 && v < 130) return _lastSmiValue = v;
                }
            }
            catch { }
            return _lastSmiValue = -1;
        }

        public void Dispose()
        {
            try { if (_shutdown != null && _device != IntPtr.Zero) _shutdown(); } catch { }
            try { if (_dll != IntPtr.Zero) FreeLibrary(_dll); } catch { }
            _dll = IntPtr.Zero;
            _device = IntPtr.Zero;
        }
    }

    public sealed class SensorSnapshot
    {
        public int CpuTemp = -1;
        public int GpuTemp = -1;
        public int SysTemp = -1;
        public int CpuFanRpm = -1;
        public int SysFan1Rpm = -1;
        public int SysFan2Rpm = -1;
        public int SysFan3Rpm = -1;
        public DateTime CpuTempTime = DateTime.MinValue;
        public DateTime GpuTempTime = DateTime.MinValue;
        /// <summary>CPU-Pakettemperatur direkt aus der CPU (MSR), auch wenn die Regelung den Chip-/Firmware-Wert nutzt
        /// (-1 = keine). Dient der Notfallprüfung als zweite, von der Register-Zuordnung unabhängige Quelle.</summary>
        public int CpuMsr = -1;
        public DateTime CpuMsrTime = DateTime.MinValue;
        /// <summary>Drosselgrenze (TjMax) der CPU laut MSR 0x1A2, -1 = unbekannt. Hängt vom CPU-Modell ab.</summary>
        public int CpuTjMax = -1;

        /// <summary>Kerntemperatur der CPU (MSR) zur Anzeige, wenn aktuell (höchstens 5 s alt), sonst -1.
        /// Nur Anzeige – Kurven und Notfallgrenze nutzen weiter CpuTemp (Mainboard-Sensor wie die Acer-Firmware).</summary>
        public int CpuCoreNow
        {
            get { return CpuMsr > 0 && (DateTime.UtcNow - CpuMsrTime).TotalSeconds <= 5 ? CpuMsr : -1; }
        }

        /// <summary>Angezeigte CPU-Temperatur (Live, Monitor, Diagramm, Tray): Kerntemperatur, sonst der Regelwert.</summary>
        public int CpuShown
        {
            get { int c = CpuCoreNow; return c > 0 ? c : CpuTemp; }
        }

        public SensorSnapshot Clone() { return (SensorSnapshot)MemberwiseClone(); }
    }

    /// <summary>Eigener Thread für alle Sensorabfragen (WMI + NVML), damit ein hängender WMI-Aufruf
    /// niemals die Lüfterregelung blockiert. Die Regelung prüft das Alter der Werte (Watchdog).</summary>
    public sealed class SensorHub : IDisposable
    {
        private static readonly int[] SlowSensors = new int[]
        {
            AcerGamingWmi.SensorCpuFan, AcerGamingWmi.SensorSysTemp, AcerGamingWmi.SensorSysFan1,
            AcerGamingWmi.SensorSysFan2, AcerGamingWmi.SensorSysFan3
        };

        private readonly AcerGamingWmi _wmi;
        private readonly GpuSensor _gpu;
        private readonly object _sync = new object();
        private SensorSnapshot _snap = new SensorSnapshot();
        private Thread _thread;
        private volatile bool _running;
        private readonly ManualResetEvent _wake = new ManualResetEvent(false);

        public SensorHub(AcerGamingWmi wmi, GpuSensor gpu)
        {
            _wmi = wmi;
            _gpu = gpu;
        }

        public SensorSnapshot Get()
        {
            lock (_sync) { return _snap.Clone(); }
        }

        // Acer-WMI meiden, solange BaronFan den Lüfterchip steuert: Auf dem PO3-630 hing GetGamingSysInfo dann gelegentlich
        // 2,6 s (ganzes System stand, Log 1.1.2). Ohne Lüftersteuerung lief dieselbe Abfrage unter 1.1.0 ohne Hänger.
        private volatile CpuMsrTemp _msr;
        private int _msrFails;

        /// <summary>true, solange BaronFan den Lüfterchip steuert – dann fragt der SensorHub die Acer-Firmware nicht ab
        /// (Ausnahme: CPU-Temperatur, falls die CPU selbst sie nicht liefert – ohne sie keine Regelung).</summary>
        public Func<bool> ChipInUse;
        /// <summary>Systemtemperatur / 4. Lüfter vom Lüfterchip (siehe ChipSensorMap); null = Wert gibt es nur per Firmware.</summary>
        public Func<int> ChipSysTemp, ChipFan4;
        /// <summary>Liefert die Firmware Systemtemperatur / 4. Lüfter (sonst gibt es nichts zu pausieren)?</summary>
        public bool FirmwareHasSysTemp = true, FirmwareHasFan4 = true;
        /// <summary>CPU-Temperatur aus dem Chip-Register, das auch die Firmware nutzt (Kurven bleiben gleich). Vorrang vor MSR.</summary>
        public volatile Func<int> ChipCpuTemp;
        private int _chipCpuBad;
        /// <summary>Gegenprobe Chip-Register gegen MSR: ab diesem Abstand (°C) gilt ein Wert als verdächtig …</summary>
        private const int ChipGapLimitC = 25;
        /// <summary>… und nach so vielen Abfragen am Stück (1 je Sekunde) wird dauerhaft auf MSR umgestellt.</summary>
        private const int ChipGapPolls = 30;

        /// <summary>true, solange Firmware-Werte ohne Chip-Ersatz pausiert sind (Anzeige „pausiert“).</summary>
        public bool SysTempPaused { get; private set; }
        public bool Fan4Paused { get; private set; }

        /// <summary>Quelle der CPU-Temperatur für den Diagnosebericht (in der Sprache der Oberfläche).</summary>
        public string CpuTempSource
        {
            get
            {
                CpuMsrTemp m = _msr;
                string msr = m != null ? L.F("sensor.src.msr", m.TjMax) : L.T("sensor.src.wmi");
                return ChipCpuTemp != null ? L.F("sensor.src.chip", msr) : msr;
            }
        }

        public bool CpuFromMsr { get { return _msr != null || ChipCpuTemp != null; } }

        /// <summary>Wie oft eine Acer-WMI-Abfrage länger als 1,5 s brauchte.</summary>
        public int WmiSlowCount { get; private set; }

        public void UseCpuMsr(CpuMsrTemp msr)
        {
            _msr = msr;
        }

        // Nur Diagnose: Wie weit liegt die CPU-Pakettemperatur (MSR) unter Last über dem Regelwert vom Lüfterchip?
        // Zeigt, wie weit Kern- und Mainboard-Wert auf dieser Hardware auseinanderliegen (Gegenprobe/Notfall prüfen).
        private int _maxMsr = -1, _maxMsrGap = int.MinValue;
        /// <summary>Höchste CPU-Pakettemperatur (MSR) seit dem Start, -1 = keine.</summary>
        public int MaxCpuMsr { get { return _maxMsr; } }
        /// <summary>Größter Abstand MSR − Chip-Regelwert seit dem Start (°C), int.MinValue = nie beide gleichzeitig gültig.</summary>
        public int MaxMsrGap { get { return _maxMsrGap; } }

        private bool AvoidWmi()
        {
            Func<bool> f = ChipInUse;
            if (f == null) return false;
            try { return f(); } catch { return false; }
        }

        private bool ReadWmi(int id, out int v)
        {
            bool ok = _wmi.TryReadSensor(id, out v);
            if (_wmi.LastSensorMs > 1500) WmiSlowCount++;
            return ok;
        }

        public void Start()
        {
            if (_running) return;
            _running = true;
            _thread = new Thread(Loop);
            _thread.IsBackground = true;
            _thread.Name = "Sensoren";
            _thread.Priority = ThreadPriority.AboveNormal;
            _thread.Start();
        }

        /// <summary>Einmalige synchrone Abfrage aller Sensoren (für den Selbsttest).</summary>
        public void PollAllOnce()
        {
            PollFast(false);
            foreach (int id in SlowSensors) PollSlow(id);
        }

        private void Loop()
        {
            int tick = 0;
            while (_running)
            {
                Stopwatch sw = Stopwatch.StartNew();
                try
                {
                    bool avoid = AvoidWmi();
                    PollFast(avoid);
                    if (!avoid)
                    {
                        SysTempPaused = Fan4Paused = false;
                        PollSlow(SlowSensors[tick % SlowSensors.Length]);
                    }
                    else PollChip(tick);
                }
                catch (Exception ex)
                {
                    Log.Warn("Sensorabfrage: " + ex.Message);
                }
                tick++;
                int wait = Math.Max(100, 1000 - (int)sw.ElapsedMilliseconds);
                _wake.WaitOne(wait);
            }
        }

        /// <summary>Bei aktiver Lüftersteuerung: Systemtemperatur und 4. Lüfter vom Chip statt von der Firmware.
        /// Drehzahl Lüfter 1–3 zeigt die Oberfläche dann ohnehin vom Chip an.</summary>
        private void PollChip(int tick)
        {
            bool sys = tick % 2 == 0;
            Func<int> f = sys ? ChipSysTemp : ChipFan4;
            if (sys) SysTempPaused = f == null && FirmwareHasSysTemp; else Fan4Paused = f == null && FirmwareHasFan4;
            int v = -1;
            if (f != null)
            {
                try { v = f(); } catch { return; } // Chip gerade belegt: alten Wert behalten
                if (v < 0) return;                  // Messung uneinig: alten Wert behalten
            }
            lock (_sync)
            {
                if (sys) _snap.SysTemp = v; else _snap.SysFan3Rpm = v;
                _snap.CpuFanRpm = _snap.SysFan1Rpm = _snap.SysFan2Rpm = -1; // Firmware-Drehzahlen: Anzeige nimmt den Chip
            }
        }

        private void PollFast(bool avoidWmi)
        {
            int cpu = -1;
            bool cpuOk = false;
            CpuMsrTemp msr = _msr;
            if (msr != null)
            {
                cpu = msr.Read();
                cpuOk = cpu > 0;
                if (cpuOk) _msrFails = 0;
                else if (++_msrFails >= 5)
                {
                    Log.Warn("CPU-Temperatur aus der CPU (MSR) nicht mehr lesbar – Rückfall auf Acer-WMI.");
                    _msr = null;
                    msr.Dispose();
                }
            }
            int msrValue = cpuOk ? cpu : -1; // vor dem Ersetzen durch den Chip-Wert merken (Notfallprüfung)
            int tjMax = msr != null ? msr.TjMax : -1;
            if (msrValue > _maxMsr) _maxMsr = msrValue;
            Func<int> chipCpu = ChipCpuTemp;
            if (chipCpu != null)
            {
                int c = -1;
                try { c = chipCpu(); } catch { /* Chip kurz belegt – diesmal MSR-Wert */ }
                if (c > 5 && c < 125)
                {
                    if (msrValue > 0 && msrValue - c > _maxMsrGap) _maxMsrGap = msrValue - c;
                    // Gegenprobe: Ist die CPU laut MSR deutlich wärmer, stimmt das Register nicht (mehr) – dann MSR verwenden.
                    // Gemessen am PO3-655 (richtiges Register 0x2C): Abstand im Leerlauf 5–7 °C, unter Last bis 17 °C (bei 66 °C).
                    // Deshalb erst ab 25 °C und dauerhaft erst nach 30 s am Stück – vorher (20 °C / 10 s) hätte BaronFan unter
                    // höherer Last die Quelle auf die heißere Kerntemperatur umgestellt; die CPU-Notfallgrenze (gedacht für den
                    // Mainboard-Wert) hätte dann schon bei ~60 °C Mainboard-Wert ausgelöst.
                    if (cpuOk && cpu - c > ChipGapLimitC)
                    {
                        if (++_chipCpuBad >= ChipGapPolls)
                        {
                            Log.Warn("CPU-Temperatur vom Lüfterchip (" + c + " °C) weicht dauerhaft von der CPU (" + cpu + " °C) ab – Quelle jetzt MSR.");
                            ChipCpuTemp = null;
                        }
                    }
                    else
                    {
                        _chipCpuBad = 0;
                        cpu = c;
                        cpuOk = true;
                    }
                }
            }
            if (_msr == null && ChipCpuTemp == null)
                cpuOk = ReadWmi(AcerGamingWmi.SensorCpuTemp, out cpu) && cpu > 5 && cpu < 125;
            int gpu = _gpu.ReadTemp();
            lock (_sync)
            {
                if (cpuOk) { _snap.CpuTemp = cpu; _snap.CpuTempTime = DateTime.UtcNow; }
                if (msrValue > 0) { _snap.CpuMsr = msrValue; _snap.CpuMsrTime = DateTime.UtcNow; _snap.CpuTjMax = tjMax; }
                if (gpu > 0) { _snap.GpuTemp = gpu; _snap.GpuTempTime = DateTime.UtcNow; }
            }
        }

        private void PollSlow(int id)
        {
            int v;
            bool ok = ReadWmi(id, out v);
            lock (_sync)
            {
                int value = ok ? v : -1;
                switch (id)
                {
                    case AcerGamingWmi.SensorCpuFan: _snap.CpuFanRpm = value; break;
                    case AcerGamingWmi.SensorSysTemp: _snap.SysTemp = (ok && v > 0 && v < 125) ? v : -1; break;
                    case AcerGamingWmi.SensorSysFan1: _snap.SysFan1Rpm = value; break;
                    case AcerGamingWmi.SensorSysFan2: _snap.SysFan2Rpm = value; break;
                    case AcerGamingWmi.SensorSysFan3: _snap.SysFan3Rpm = value; break;
                }
            }
        }

        public void Dispose()
        {
            _running = false;
            _wake.Set();
            if (_thread != null) { try { _thread.Join(2500); } catch { } }
            if (_maxMsr > 0)
                Log.Info("Sitzung: CPU-Pakettemperatur (MSR) höchstens " + _maxMsr + " °C, größter Abstand MSR − Regelwert vom Lüfterchip: " +
                         (_maxMsrGap != int.MinValue ? _maxMsrGap + " °C" : "–") + " (Notfall über MSR ab TjMax − " + FanEngine.MsrEmergencyBelowTjMaxC + " °C, 5 s am Stück).");
            CpuMsrTemp m = _msr;
            _msr = null;
            if (m != null) m.Dispose();
        }
    }
}
