using System;
using System.Collections.Generic;
using System.Globalization;
using System.Management;
using System.Text;
using System.Threading;

namespace BaronFan
{
    public struct LedBehaviorReadback
    {
        public bool Ok;
        public int Enable;
        public int Mode;
        public int Speed;
        public int Duration;
        public ulong Raw;
    }

    public struct LedColorReadback
    {
        public bool Ok;
        public int R, G, B;
        public int Brightness;
        public ulong Raw;
    }

    /// <summary>
    /// Zugriff auf die Acer-Firmware-Schnittstelle root\WMI:AcerGamingFunction (GUID 7A4DDFE7-5B5D-40B4-8595-4408E0CC7F56).
    /// Auf dem PO3-655 (BIOS 1.03) gemessen:
    ///   GetGamingSysInfo((id &lt;&lt; 8) | 1)  -> Byte0 Status, Bits 8..23 Messwert
    ///      1 = CPU-Temperatur, 2 = CPU-Lüfter U/min, 3 = Systemtemperatur, 4/5/7 = Systemlüfter U/min
    ///   GetGamingLedBehavior(1 &lt;&lt; Bereich) -> [Status, Aktiv, Modus, Geschwindigkeit, Dauer, ...]
    ///   GetGamingRgbSetting(1 &lt;&lt; Bereich)  -> [Status, R, G, B, Helligkeit, ...]
    ///   SetGamingLedBehavior(u64 [MaskeLo, MaskeHi, 1, Modus, 0x07, Geschwindigkeit, Dauer, Zufallsfarbe], reserved u16)
    ///   SetGamingRgbSetting (u64 [MaskeLo, MaskeHi, R, G, B, Helligkeit, 0x03 Farbeffekt / 0x02 farblos, 0])
    /// Methoden für Lüfter, Übertaktung oder BIOS-Optionen werden bewusst NICHT aufgerufen.
    /// Alle Aufrufe sind serialisiert (ein Aufruf löst auf diesen Boards einen kurzen SMI aus).
    /// </summary>
    public sealed class AcerGamingWmi : IDisposable
    {
        public const int SensorCpuTemp = 1;
        public const int SensorCpuFan = 2;
        public const int SensorSysTemp = 3;
        public const int SensorSysFan1 = 4;
        public const int SensorSysFan2 = 5;
        public const int SensorSysFan3 = 7;

        private readonly object _sync = new object();
        private ManagementObject _obj;

        public bool Available { get { return _obj != null; } }
        private string _statusKey = "wmi.status.unavailable", _statusArg = "";
        /// <summary>Zustand in der aktuellen Sprache.</summary>
        public string Status { get { return L.F(_statusKey, _statusArg); } }
        private void SetStatus(string key, string arg) { _statusKey = key; _statusArg = arg ?? ""; }
        public string LastError { get; private set; }

        public AcerGamingWmi()
        {
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(@"root\WMI", "SELECT * FROM AcerGamingFunction"))
                {
                    foreach (ManagementObject o in s.Get())
                    {
                        _obj = o;
                        break;
                    }
                }
                SetStatus(_obj != null ? "wmi.status.ready" : "wmi.status.notFound", "");
                if (_obj != null) DetectLedSignature();
            }
            catch (ManagementException ex)
            {
                SetStatus("wmi.status.error", ex.Message);
            }
            catch (UnauthorizedAccessException)
            {
                SetStatus("wmi.status.denied", "");
            }
            catch (Exception ex)
            {
                SetStatus("wmi.status.unavailableX", ex.Message);
            }
            Log.Info("Acer-WMI: " + Status);
        }

        /// <summary>true = SetGamingLedBehavior erwartet uint8[16] (neuere Firmware, mit Richtungs-Byte),
        /// false = UInt64 + reserved (z. B. PO3-655, BIOS 1.03).</summary>
        public bool LedLongForm { get; private set; }
        private bool _ledHasReserved;

        private void DetectLedSignature()
        {
            try
            {
                ManagementBaseObject p = _obj.GetMethodParameters("SetGamingLedBehavior");
                foreach (PropertyData pd in p.Properties)
                {
                    if (string.Equals(pd.Name, "input", StringComparison.OrdinalIgnoreCase)) LedLongForm = pd.IsArray;
                    if (string.Equals(pd.Name, "reserved", StringComparison.OrdinalIgnoreCase)) _ledHasReserved = true;
                }
                Log.Info("LED-Befehlsform: " + (LedLongForm ? "16 Byte (uint8[16])" : "8 Byte (UInt64)") + (_ledHasReserved ? " + reserved" : ""));
            }
            catch (Exception ex)
            {
                Log.Warn("LED-Signatur nicht lesbar: " + ex.Message);
            }
        }

        private bool Invoke(string method, object input, bool withReserved, out ulong output)
        {
            return Invoke(method, input, withReserved ? (object)(ushort)0 : null, out output);
        }

        private bool Invoke(string method, object input, object reserved, out ulong output)
        {
            return Invoke(method, input, reserved, 1000, out output);
        }

        /// <summary>Dauer des letzten Firmware-Aufrufs in ms (0 = nicht ausgeführt). Nur unter _sync gültig.</summary>
        private int _lastCallMs;

        /// <summary>
        /// Jeder Acer-WMI-Aufruf – auch für das Licht – ist ein Firmware-/SMI-Aufruf und läuft deshalb nie gleichzeitig mit
        /// unseren Port-Zugriffen auf den Lüfterchip (HwGate). Reihenfolge wie überall: erst _sync, dann HwGate.
        /// gateMs = höchste Wartezeit auf HwGate; ist der Chip so lange belegt, entfällt der Aufruf (Aufrufer wiederholt).
        /// </summary>
        private bool Invoke(string method, object input, object reserved, int gateMs, out ulong output)
        {
            output = 0;
            if (_obj == null) return false;
            lock (_sync)
            {
                _lastCallMs = 0;
                if (_obj == null) return false;
                if (!Monitor.TryEnter(HwGate.Sync, gateMs))
                {
                    LastError = method + ": " + L.T("wmi.err.chipBusy");
                    return false;
                }
                int start = Environment.TickCount;
                HwGate.WmiBegin(method);
                try
                {
                    ManagementBaseObject inParams = _obj.GetMethodParameters(method);
                    inParams["input"] = input;
                    if (reserved != null) inParams["reserved"] = reserved;
                    ManagementBaseObject outParams = _obj.InvokeMethod(method, inParams, null);
                    if (outParams == null) return false;
                    object o = outParams["output"];
                    if (o == null) return false;
                    output = Convert.ToUInt64(o, CultureInfo.InvariantCulture);
                    return true;
                }
                catch (Exception ex)
                {
                    LastError = method + ": " + ex.Message;
                    return false;
                }
                finally
                {
                    _lastCallMs = Math.Max(1, Environment.TickCount - start);
                    HwGate.WmiEnd();
                    Monitor.Exit(HwGate.Sync);
                }
            }
        }

        // ---------------- Sensoren ----------------

        private DateTime _lastSlowLog = DateTime.MinValue;

        /// <summary>Dauer der letzten Sensorabfrage in ms (0, wenn sie wegen belegtem Chip ausgelassen wurde).</summary>
        public int LastSensorMs { get; private set; }

        public bool TryReadSensor(int sensorId, out int value)
        {
            value = -1;
            ulong raw;
            // Nie gleichzeitig mit unseren eigenen Port-Zugriffen auf den Lüfterchip (ACPI liest die Drehzahlen
            // vermutlich vom selben Chip). Ist der Chip gerade belegt, diese Abfrage auslassen – der nächste Takt holt sie nach.
            LastSensorMs = 0;
            if (_obj == null) return false;
            // Reihenfolge: erst die WMI-Sperre (_sync, max. 1 s), dann in Invoke HwGate (max. 300 ms). So hält dieser Thread
            // HwGate nie, während er auf einen laufenden LED-Aufruf wartet – Regelschleife/Halte-Wächter würden sonst warten.
            // (Kein Pfad nimmt HwGate und danach _sync – die Reihenfolge _sync -> HwGate ist verklemmungsfrei.)
            if (!Monitor.TryEnter(_sync, 1000)) return false;
            bool ok;
            int ms;
            try
            {
                ok = Invoke("GetGamingSysInfo", (uint)((sensorId << 8) | 0x01), null, 300, out raw);
                ms = _lastCallMs;
            }
            finally { Monitor.Exit(_sync); }
            if (ms == 0) return false; // Chip gerade belegt – Abfrage ausgelassen, der nächste Takt holt sie nach
            // Über 2 min: Der PC war während des Aufrufs im Standby (die Tick-Zählung läuft dort weiter) – kein langsamer
            // Aufruf. Gemessen am PO3-655: „dauerte 20749547 ms“ nach 5,8 h Standby.
            if (ms > 120000) ms = 0;
            LastSensorMs = ms;
            if (ms > 1000 && (DateTime.UtcNow - _lastSlowLog).TotalSeconds > 60)
            {
                _lastSlowLog = DateTime.UtcNow;
                Log.Warn("Acer-WMI-Sensorabfrage dauerte " + ms + " ms (Sensor " + sensorId + ").");
            }
            if (!ok) return false;
            if ((raw & 0xFF) != 0) return false;
            value = (int)((raw >> 8) & 0xFFFF);
            return true;
        }

        // ---------------- Beleuchtung ----------------

        public bool TryGetBehavior(int area, out LedBehaviorReadback rb)
        {
            rb = new LedBehaviorReadback();
            ulong raw;
            if (!Invoke("GetGamingLedBehavior", (ulong)1 << area, false, out raw)) return false;
            byte[] b = BitConverter.GetBytes(raw);
            rb.Raw = raw;
            rb.Ok = b[0] == 0;
            rb.Enable = b[1];
            rb.Mode = b[2];
            rb.Speed = b[3];
            rb.Duration = b[4];
            return rb.Ok;
        }

        public bool TryGetColor(int area, out LedColorReadback rb)
        {
            rb = new LedColorReadback();
            ulong raw;
            if (!Invoke("GetGamingRgbSetting", (uint)1 << area, false, out raw)) return false;
            byte[] b = BitConverter.GetBytes(raw);
            rb.Raw = raw;
            rb.Ok = b[0] == 0;
            rb.R = b[1];
            rb.G = b[2];
            rb.B = b[3];
            rb.Brightness = b[4];
            return rb.Ok;
        }

        public bool TryGetPatternMask(int area, out int mask)
        {
            mask = 0;
            ulong raw;
            if (!Invoke("GetLightingPatternArea", (uint)1 << area, false, out raw)) return false;
            if ((raw & 0xFF) != 0) return false;
            mask = (int)((raw >> 8) & 0xFFFF);
            return true;
        }

        /// <summary>Schickt einen Effekt an einen Bereich (0 = alle). Reihenfolge wie PredatorSense: erst Verhalten, dann Farbe.</summary>
        public bool SetEffect(int area, ZoneEffect fx, out string detail)
        {
            detail = "";
            if (_obj == null) { detail = L.T("wmi.detail.unavailable"); return false; }

            byte[] beh;
            ulong rgbIn;
            int direction;
            BuildPayloads(area, fx, LedLongForm, out beh, out rgbIn, out direction);
            ulong outBeh, outRgb;

            bool ok1;
            if (LedLongForm)
            {
                ok1 = Invoke("SetGamingLedBehavior", beh, false, out outBeh);
            }
            else
            {
                // Kurzform: UInt64 + reserved (UInt16). Das reserved-Feld liegt im Firmware-Puffer an Byte 8,
                // also dort, wo die Langform die Richtung erwartet.
                object reserved = _ledHasReserved ? (object)(ushort)direction : null;
                ok1 = Invoke("SetGamingLedBehavior", BitConverter.ToUInt64(beh, 0), reserved, out outBeh);
            }
            Thread.Sleep(20);
            bool ok2 = Invoke("SetGamingRgbSetting", rgbIn, false, out outRgb);
            Thread.Sleep(20);

            detail = L.F("wmi.detail.sent", area, BitConverter.ToString(beh), outBeh.ToString("X", CultureInfo.InvariantCulture),
                rgbIn.ToString("X16", CultureInfo.InvariantCulture), outRgb.ToString("X", CultureInfo.InvariantCulture));
            if (!ok1 || !ok2) detail += " | " + L.F("common.errorX", LastError);
            return ok1 && ok2;
        }

        /// <summary>Alte Testschnittstelle (8-Byte-Form).</summary>
        public static void BuildPayloads(int area, ZoneEffect fx, out ulong behaviorInput, out ulong rgbInput)
        {
            byte[] beh;
            int dir;
            BuildPayloads(area, fx, false, out beh, out rgbInput, out dir);
            behaviorInput = BitConverter.ToUInt64(beh, 0);
        }

        /// <summary>Baut die Befehle (little endian): Verhalten als 8 Byte (Kurzform, Byte 4 = 0x07) oder 16 Byte
        /// (Langform, Byte 4 = 0x0F, Byte 8 = Richtung) und die Farbe als UInt64.</summary>
        public static void BuildPayloads(int area, ZoneEffect fx, bool longForm, out byte[] behaviorBytes, out ulong rgbInput, out int direction)
        {
            bool off = fx.Effect == LightEffect.Off;
            int mode = off ? 0x00 : (int)fx.Effect;
            EffectInfo info = EffectInfo.Get(fx.Effect);
            // Helligkeit steckt in der Farbe (Farbe × Helligkeit): Das Helligkeits-Byte ignoriert die Firmware des PO3-655
            // (Rücklesen meldet immer 16, der Regler hatte keine Wirkung). Byte 5 bleibt 100, damit Modelle, die es doch
            // auswerten, nicht doppelt abdunkeln.
            System.Drawing.Color c = off ? System.Drawing.Color.Black : fx.OutputColor();
            int brightness = off ? 0 : 100;
            int speed = Math.Max(0, Math.Min(9, fx.Speed));
            int duration = Math.Max(0, Math.Min(9, fx.Duration));
            // Zufallsfarben auch je Zone (globale Effekte werden jetzt zusätzlich in jede Zone geschrieben)
            bool random = !off && fx.RandomColor && info.AllowsRandom;
            ushort mask = (ushort)(1 << area);

            direction = (!off && info.HasDirection) ? (fx.Direction == 0 ? 0 : 1) : 0;

            byte[] beh = new byte[longForm ? 16 : 8];
            beh[0] = (byte)(mask & 0xFF);
            beh[1] = (byte)(mask >> 8);
            beh[2] = 1;
            beh[3] = (byte)mode;
            beh[4] = (byte)(longForm ? 0x0F : 0x07);
            beh[5] = (byte)speed;
            beh[6] = (byte)duration;
            beh[7] = (byte)(random ? 1 : 0);
            if (longForm) beh[8] = (byte)direction;
            behaviorBytes = beh;

            byte[] rgb = new byte[8];
            rgb[0] = (byte)(mask & 0xFF);
            rgb[1] = (byte)(mask >> 8);
            rgb[2] = c.R;
            rgb[3] = c.G;
            rgb[4] = c.B;
            rgb[5] = (byte)brightness;
            rgb[6] = (byte)((info.HasColor || off) ? 0x03 : 0x02);
            rgb[7] = 0;

            rgbInput = BitConverter.ToUInt64(rgb, 0);
        }

        /// <summary>Welche LED-Bereiche (1..8) meldet die Firmware als vorhanden (Status-Byte 0)?</summary>
        public List<int> ProbeAreas()
        {
            List<int> areas = new List<int>();
            for (int a = 1; a <= 8; a++)
            {
                LedBehaviorReadback b;
                if (TryGetBehavior(a, out b) && b.Ok) areas.Add(a);
            }
            return areas;
        }

        /// <summary>Prüft per Rücklesen, ob die Firmware den Effekt übernommen hat (die Firmware verwirft Änderungen,
        /// wenn ihr interner Bus belegt ist, und meldet trotzdem Erfolg).</summary>
        public bool Verify(int area, ZoneEffect fx, out string detail)
        {
            detail = "";
            LedBehaviorReadback b;
            if (!TryGetBehavior(area, out b)) { detail = L.T("wmi.detail.readFailed"); return false; }
            bool off = fx.Effect == LightEffect.Off;
            int expectedMode = off ? 0x00 : (int)fx.Effect;
            if (b.Mode != expectedMode)
            {
                detail = L.F("wmi.detail.mode", b.Mode.ToString("X2", CultureInfo.InvariantCulture), expectedMode.ToString("X2", CultureInfo.InvariantCulture));
                return false;
            }
            // Tempo/Dauer: Die Firmware meldet sie exakt zurück (gemessen am PO3-655) und verwirft Änderungen manchmal,
            // wenn sich nur Tempo/Dauer ändern – dann als nicht übernommen werten, damit erneut gesendet wird.
            EffectInfo info = EffectInfo.Get(fx.Effect);
            if (!off && ((info.HasSpeed && b.Speed != fx.Speed) || (info.HasDuration && b.Duration != fx.Duration)))
            {
                detail = L.F("wmi.detail.speed", b.Speed, b.Duration, fx.Speed, fx.Duration);
                return false;
            }
            if (off || fx.Effect == LightEffect.Static)
            {
                LedColorReadback c;
                if (!TryGetColor(area, out c)) { detail = L.T("wmi.detail.colorUnreadable"); return false; }
                System.Drawing.Color want = off ? System.Drawing.Color.Black : fx.OutputColor();
                if (c.R != want.R || c.G != want.G || c.B != want.B)
                {
                    detail = L.F("wmi.detail.color", string.Format(CultureInfo.InvariantCulture, "#{0:X2}{1:X2}{2:X2}", c.R, c.G, c.B));
                    return false;
                }
            }
            return true;
        }

        /// <summary>Liest den Zustand eines Bereichs als ZoneEffect (für die Anzeige des Ist-Zustands).</summary>
        public bool TryReadZone(int area, out ZoneEffect fx)
        {
            fx = null;
            LedBehaviorReadback b;
            LedColorReadback c;
            if (!TryGetBehavior(area, out b)) return false;
            Thread.Sleep(5);
            if (!TryGetColor(area, out c)) return false;
            fx = new ZoneEffect();
            fx.Color = ColorUtil.ToHex(System.Drawing.Color.FromArgb(c.R, c.G, c.B));
            // Byte 4 der Farbabfrage ist KEINE Helligkeit: gemessen meldet die Firmware dort immer 16,
            // egal ob 4, 8, 30 oder 100 gesendet wurde. Deshalb nicht übernehmen (sonst stand der Regler auf 16 %).
            fx.Brightness = 100;
            fx.Speed = b.Speed;
            fx.Duration = b.Duration;
            if (b.Mode == 0x00 && c.R == 0 && c.G == 0 && c.B == 0)
            {
                fx.Effect = LightEffect.Off;
                fx.Color = "#00AEC7";
                fx.Brightness = 100;
            }
            else if (Enum.IsDefined(typeof(LightEffect), b.Mode)) fx.Effect = (LightEffect)b.Mode;
            else fx.Effect = LightEffect.Static;
            fx.Normalize();
            return true;
        }

        public string DescribeLighting()
        {
            StringBuilder sb = new StringBuilder();
            int maxArea = 0;
            for (int z = 0; z < LightZones.Count; z++) maxArea = Math.Max(maxArea, LightZones.Area(z));
            for (int area = 0; area <= maxArea; area++)
            {
                LedBehaviorReadback b;
                LedColorReadback c;
                int pm;
                bool okB = TryGetBehavior(area, out b);
                bool okC = TryGetColor(area, out c);
                bool okP = TryGetPatternMask(area, out pm);
                string name = area == 0 ? "Global" : "–";
                for (int z = 0; z < LightZones.Count; z++) if (LightZones.Area(z) == area) name = LightZones.Name(z);
                sb.Append("  ").Append(L.F("wmi.describe", area, name, okB ? "ok" : "–",
                    ((int)b.Mode).ToString("X2", CultureInfo.InvariantCulture), b.Speed, b.Duration, okC ? "ok" : "–",
                    string.Format(CultureInfo.InvariantCulture, "#{0:X2}{1:X2}{2:X2}", c.R, c.G, c.B), c.Brightness,
                    okP ? "0x" + pm.ToString("X", CultureInfo.InvariantCulture) : "–")).Append("\r\n");
            }
            return sb.ToString();
        }

        public void Dispose()
        {
            lock (_sync)
            {
                try { if (_obj != null) _obj.Dispose(); } catch { }
                _obj = null;
            }
        }
    }
}
