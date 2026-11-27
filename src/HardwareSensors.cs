using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace BaronFan
{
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
                    string txt = p.StandardOutput.ReadToEnd();
                    p.WaitForExit(1500);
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
            PollFast();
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
                    PollFast();
                    PollSlow(SlowSensors[tick % SlowSensors.Length]);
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

        private void PollFast()
        {
            int cpu;
            bool cpuOk = _wmi.TryReadSensor(AcerGamingWmi.SensorCpuTemp, out cpu) && cpu > 5 && cpu < 125;
            int gpu = _gpu.ReadTemp();
            lock (_sync)
            {
                if (cpuOk) { _snap.CpuTemp = cpu; _snap.CpuTempTime = DateTime.UtcNow; }
                if (gpu > 0) { _snap.GpuTemp = gpu; _snap.GpuTempTime = DateTime.UtcNow; }
            }
        }

        private void PollSlow(int id)
        {
            int v;
            bool ok = _wmi.TryReadSensor(id, out v);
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
        }
    }
}
