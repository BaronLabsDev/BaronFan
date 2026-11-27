using System;
using System.Collections.Generic;
using System.Threading;

namespace BaronFan
{
    public sealed class LightingResult
    {
        public bool Success;
        public bool IsReadback;
        public string Message = "";
        public LightingConfig ReadConfig;
        public DateTime Time = DateTime.Now;
    }

    /// <summary>
    /// Arbeitet LED-Aufträge in einem eigenen Thread ab („der neueste Auftrag gewinnt“), damit die Oberfläche beim
    /// Ziehen eines Reglers nie hängt und die Firmware nicht mit Aufrufen überflutet wird.
    /// Jede Änderung wird zurückgelesen und bis zu 3x wiederholt.
    /// </summary>
    public sealed class LightingService : IDisposable
    {
        private readonly AcerGamingWmi _wmi;
        private readonly object _sync = new object();
        private readonly AutoResetEvent _signal = new AutoResetEvent(false);
        private Thread _thread;
        private volatile bool _running;

        private LightingConfig _pending;
        private DateTime _pendingNotBefore = DateTime.MinValue;
        private bool _readbackRequested;
        private bool _forceFull;

        // Zuletzt erfolgreich gesendeter Zustand je Firmware-Bereich (0 = global, 1..n = Zonen)
        private readonly Dictionary<int, ZoneEffect> _sent = new Dictionary<int, ZoneEffect>();

        private ZoneEffect SentFor(int area)
        {
            ZoneEffect fx;
            return _sent.TryGetValue(area, out fx) ? fx : null;
        }

        public event Action<LightingResult> Completed;

        public bool Available { get { return _wmi != null && _wmi.Available; } }

        /// <summary>Vorschau-/Screenshotmodus: nur lesen, niemals LEDs beschreiben.</summary>
        public bool ReadOnly;

        public LightingService(AcerGamingWmi wmi)
        {
            _wmi = wmi;
        }

        public void Start()
        {
            if (_running) return;
            _running = true;
            _thread = new Thread(Loop);
            _thread.IsBackground = true;
            _thread.Name = "Beleuchtung";
            _thread.Start();
        }

        public void Apply(LightingConfig cfg)
        {
            ApplyDelayed(cfg, 0, false);
        }

        /// <summary>Wendet die Konfiguration nach einer Verzögerung an (z. B. beim Autostart, damit der
        /// Acer-Lichtdienst seinen eigenen Startzustand nicht nachträglich darüber schreibt).</summary>
        public void ApplyDelayed(LightingConfig cfg, int delaySeconds, bool forceFull)
        {
            if (cfg == null) return;
            lock (_sync)
            {
                _pending = cfg.Clone();
                _pendingNotBefore = DateTime.Now.AddSeconds(Math.Max(0, delaySeconds));
                if (forceFull) _forceFull = true;
            }
            _signal.Set();
        }

        public void RequestReadback()
        {
            lock (_sync) { _readbackRequested = true; }
            _signal.Set();
        }

        private void Loop()
        {
            while (_running)
            {
                _signal.WaitOne(500);
                if (!_running) break;

                LightingConfig job = null;
                bool readback = false;
                bool full = false;
                lock (_sync)
                {
                    if (_pending != null && DateTime.Now >= _pendingNotBefore)
                    {
                        job = _pending;
                        _pending = null;
                        full = _forceFull;
                        _forceFull = false;
                    }
                    if (_readbackRequested && job == null)
                    {
                        readback = true;
                        _readbackRequested = false;
                    }
                }

                try
                {
                    if (job != null) Raise(DoApply(job, full));
                    else if (readback) Raise(DoReadback());
                }
                catch (Exception ex)
                {
                    LightingResult r = new LightingResult();
                    r.Success = false;
                    r.Message = L.F("common.errorX", ex.Message);
                    Log.Error("Beleuchtung: " + ex);
                    Raise(r);
                }
            }
        }

        private void Raise(LightingResult r)
        {
            Action<LightingResult> h = Completed;
            if (h != null) { try { h(r); } catch { } }
        }

        private LightingResult DoApply(LightingConfig cfg, bool full)
        {
            LightingResult res = new LightingResult();
            if (!Available)
            {
                res.Message = L.F("led.msg.unavailableX", _wmi != null ? _wmi.Status : "–");
                return res;
            }
            if (ReadOnly)
            {
                res.Success = true;
                res.Message = L.T("led.msg.preview");
                return res;
            }

            List<int> areas = new List<int>();
            List<ZoneEffect> effects = new List<ZoneEffect>();
            if (cfg.GlobalMode || cfg.LightsOff)
            {
                // Gemessen am PO3-655: Ein Befehl an Bereich 0 ändert die Zonen NICHT – die Lüfter folgen ihren eigenen
                // Zonenwerten (nach „global Herzschlag“ meldeten alle Zonen weiter „Statisch“). PredatorSense setzt bei
                // globalen Effekten deshalb jede Zone mit (subindex 0..n). Wir machen es genauso.
                ZoneEffect g = cfg.EffectiveFor(0);
                areas.Add(0);
                effects.Add(g);
                ZoneEffect zg = g.Clone();
                zg.Effect = g.Effect == LightEffect.Off ? LightEffect.Off : EffectInfo.ZoneEffectForGlobal(g.Effect);
                for (int z = 0; z < LightZones.Count; z++)
                {
                    areas.Add(LightZones.Area(z));
                    effects.Add(zg);
                }
            }
            else
            {
                for (int z = 0; z < LightZones.Count; z++)
                {
                    areas.Add(LightZones.Area(z));
                    effects.Add(cfg.Zones[z]);
                }
            }

            int changed = 0, failed = 0;
            string lastDetail = "";
            for (int k = 0; k < areas.Count; k++)
            {
                int area = areas[k];
                ZoneEffect fx = effects[k];
                ZoneEffect last = SentFor(area);
                if (!full && last != null && last.SameAs(fx)) continue;

                bool ok = false;
                for (int attempt = 1; attempt <= 3 && !ok; attempt++)
                {
                    string detail;
                    if (!_wmi.SetEffect(area, fx, out detail))
                    {
                        lastDetail = detail;
                        Thread.Sleep(60);
                        continue;
                    }
                    Thread.Sleep(50);
                    string vdetail;
                    ok = _wmi.Verify(area, fx, out vdetail);
                    if (!ok)
                    {
                        lastDetail = vdetail;
                        Log.Warn("LED Bereich " + area + " Versuch " + attempt + ": " + vdetail);
                        Thread.Sleep(80);
                    }
                }

                changed++;
                // Ein Sendeversuch kann die Firmware verändert haben, auch wenn die Prüfung fehlschlug:
                // globale Befehle betreffen alle Zonen, Zonenbefehle machen den globalen Stand ungültig.
                if (area != 0) _sent.Remove(0);
                if (ok) _sent[area] = fx.Clone();
                else
                {
                    failed++;
                    _sent.Remove(area);
                }
            }

            res.Success = failed == 0;
            if (changed == 0) res.Message = L.T("led.msg.noChange");
            else if (failed == 0) res.Message = L.T("led.msg.confirmed");
            else res.Message = L.F("led.msg.notConfirmed", failed, changed, lastDetail);
            if (changed > 0) Log.Info("Beleuchtung angewendet (" + (cfg.LightsOff ? "Aus" : cfg.GlobalMode ? "Global " + cfg.Global.Effect : "Bereiche") + "): " + res.Message);
            return res;
        }

        private LightingResult DoReadback()
        {
            LightingResult res = new LightingResult();
            res.IsReadback = true;
            if (!Available)
            {
                res.Message = L.T("led.msg.unavailable");
                return res;
            }

            LightingConfig cfg = new LightingConfig();
            cfg.Name = "Aktueller Zustand";
            bool allOk = true;
            ZoneEffect g;
            if (_wmi.TryReadZone(0, out g)) cfg.Global = g;
            else allOk = false;

            cfg.Zones = new List<ZoneEffect>();
            for (int z = 0; z < LightZones.Count; z++)
            {
                ZoneEffect fx;
                if (_wmi.TryReadZone(LightZones.Area(z), out fx)) cfg.Zones.Add(fx);
                else { cfg.Zones.Add(cfg.Global.Clone()); allOk = false; }
            }

            // Alle Zonen gleich -> globale Darstellung, sonst Bereichssteuerung
            bool same = true;
            for (int z = 1; z < cfg.Zones.Count; z++) if (!cfg.Zones[z].SameAs(cfg.Zones[0])) same = false;
            bool allOff = true;
            foreach (ZoneEffect z in cfg.Zones) if (z.Effect != LightEffect.Off) allOff = false;
            if (same)
            {
                cfg.GlobalMode = true;
                cfg.Global = cfg.Zones[0].Clone();
            }
            else
            {
                cfg.GlobalMode = false;
            }
            if (allOff)
            {
                cfg.GlobalMode = true;
                cfg.LightsOff = true;
                cfg.Global = ZoneEffect.Make(LightEffect.Static, "#00AEC7", 100, 3, 3, false);
            }
            cfg.Normalize();
            _sent.Clear();

            res.Success = allOk;
            res.ReadConfig = cfg;
            res.Message = allOk ? L.T("led.msg.readOk") : L.T("led.msg.readPartial");
            return res;
        }

        public void Dispose()
        {
            _running = false;
            _signal.Set();
            if (_thread != null) { try { _thread.Join(1500); } catch { } }
        }
    }
}
