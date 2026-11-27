using System;
using System.Collections.Generic;
using System.Drawing;
using System.Management;

namespace BaronFan
{
    public enum ModelFamily { Unknown, PO3, PO5, PO7, POX, PO9 }

    public enum ZoneKind { Fan, Bar }

    /// <summary>Ansicht der Gehäusevorschau (wie in PredatorSense: Front, Seite mit Glasscheibe, Rückseite).</summary>
    public enum CaseView { Front, Side, Rear }

    /// <summary>
    /// Position einer Lichtzone in einer Ansicht. X/Y = Mittelpunkt als Anteil der Ansichtsbreite/-höhe,
    /// W = Durchmesser (Lüfter) bzw. Länge (Leiste) als Anteil der Breite, H = Dicke einer Leiste als Anteil der Höhe.
    /// </summary>
    public sealed class ZoneSpec
    {
        /// <summary>Sprachschlüssel des Zonennamens (Anzeige über Name in der aktuellen Sprache).</summary>
        public readonly string NameKey;
        private readonly object _nameArg;
        public string Name { get { return L.F(NameKey, _nameArg); } }
        public ZoneKind Kind;
        public CaseView View;
        public float X, Y, W, H;

        public ZoneSpec(string nameKey, ZoneKind kind, CaseView view, float x, float y, float w, float h) : this(nameKey, null, kind, view, x, y, w, h) { }

        public ZoneSpec(string nameKey, object nameArg, ZoneKind kind, CaseView view, float x, float y, float w, float h)
        {
            NameKey = nameKey; _nameArg = nameArg; Kind = kind; View = view; X = x; Y = y; W = w; H = h;
        }
    }

    /// <summary>Erkanntes Gerät (aus DMI/WMI) und was darauf freigegeben ist.</summary>
    public sealed class ModelInfo
    {
        /// <summary>Modelle, auf denen die direkte Lüftersteuerung über den ITE-Chip auf echter Hardware geprüft wurde.</summary>
        public static readonly string[] VerifiedFanModels = new string[] { "Predator PO3-655" };

        /// <summary>
        /// Von Nutzern per Lüftertest gemeldete Modelle (gleicher ITE 0x8637, alle drei Lüfter reagierten). Sie gelten
        /// ohne eigenen Test als freigeschaltet, bekommen aber NICHT die nur am PO3-655 gemessenen Registerwerte und
        /// starten mit der vorsichtigen 70-%-Höchstgrenze. Der Chip wird beim Start weiterhin geprüft (nur ITE 0x8637).
        ///   PO3-630 (Board PO3-630, BIOS R01-A4): Bericht vom 27.11.2026 – CPU 15→25 %, Front/Heck 6→16 % reagierten.
        /// </summary>
        public static readonly string[] ReportedFanModels = new string[] { "Predator PO3-630" };

        public static bool IsReported(string model)
        {
            foreach (string m in ReportedFanModels) if (string.Equals(m, model, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        public string Manufacturer = "";
        public string Model = "";
        public string Board = "";
        public string Bios = "";
        public ModelFamily Family = ModelFamily.Unknown;

        public bool IsAcer
        {
            get { return Manufacturer.IndexOf("Acer", StringComparison.OrdinalIgnoreCase) >= 0; }
        }

        /// <summary>Per Lüftertest auf diesem PC freigeschaltete Modelle (aus den Einstellungen).</summary>
        private static readonly List<string> _localVerified = new List<string>();

        public static void SetLocallyVerified(List<CompatEntry> entries)
        {
            lock (_localVerified)
            {
                _localVerified.Clear();
                if (entries != null) foreach (CompatEntry e in entries) if (!string.IsNullOrEmpty(e.Model)) _localVerified.Add(e.Model);
            }
        }

        public static bool IsBuiltInVerified(string model)
        {
            foreach (string m in VerifiedFanModels) if (string.Equals(m, model, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        public bool FanControlVerified
        {
            get
            {
                if (IsBuiltInVerified(Model) || IsReported(Model)) return true;
                lock (_localVerified)
                    foreach (string m in _localVerified) if (string.Equals(m, Model, StringComparison.OrdinalIgnoreCase)) return true;
                return false;
            }
        }

        public string ShortName
        {
            get
            {
                string s = Model.Replace("Predator ", "").Trim();
                return s.Length > 0 ? s : L.T("model.unknownDevice");
            }
        }

        public static ModelInfo Detect()
        {
            ModelInfo m = new ModelInfo();
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Manufacturer, Model FROM Win32_ComputerSystem"))
                    foreach (ManagementObject o in s.Get())
                    {
                        m.Manufacturer = Convert.ToString(o["Manufacturer"]).Trim();
                        m.Model = Convert.ToString(o["Model"]).Trim();
                        break;
                    }
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Product FROM Win32_BaseBoard"))
                    foreach (ManagementObject o in s.Get()) { m.Board = Convert.ToString(o["Product"]).Trim(); break; }
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT SMBIOSBIOSVersion FROM Win32_BIOS"))
                    foreach (ManagementObject o in s.Get()) { m.Bios = Convert.ToString(o["SMBIOSBIOSVersion"]).Trim(); break; }
            }
            catch (Exception ex)
            {
                Log.Warn("Modellerkennung: " + ex.Message);
            }
            string id = (m.Model + " " + m.Board).ToUpperInvariant();
            if (id.Contains("PO3")) m.Family = ModelFamily.PO3;
            else if (id.Contains("PO5")) m.Family = ModelFamily.PO5;
            else if (id.Contains("PO7")) m.Family = ModelFamily.PO7;
            else if (id.Contains("POX")) m.Family = ModelFamily.POX;
            else if (id.Contains("PO9")) m.Family = ModelFamily.PO9;
            Log.Info("Gerät: " + m.Manufacturer + " " + m.Model + " (Board " + m.Board + ", BIOS " + m.Bios + ", Familie " + m.Family + ")");
            return m;
        }

        public string Describe()
        {
            return L.F("model.describe", Manufacturer, Model, Board, Bios, Family);
        }
    }

    /// <summary>
    /// Lichtzonen des erkannten Modells (Zuordnung wie in PredatorSense v4). Die tatsächlich vorhandenen Bereiche
    /// werden zur Laufzeit über das Status-Byte von GetGamingLedBehavior ermittelt.
    /// </summary>
    public static class LightZones
    {
        public const int MaxZones = 6;
        private static List<ZoneSpec> _zones = DefaultsFor(ModelFamily.PO3);
        private static List<int> _areas = new List<int>(new int[] { 1, 2, 3, 4 });

        public static ModelFamily Family { get; private set; }
        public static int Count { get { return _zones.Count; } }
        public static ZoneSpec Spec(int zoneIndex) { return _zones[zoneIndex]; }
        public static string Name(int zoneIndex) { return _zones[zoneIndex].Name; }
        /// <summary>Firmware-Bereich (1..n) einer Zone.</summary>
        public static int Area(int zoneIndex) { return _areas[zoneIndex]; }

        public static string[] Names
        {
            get
            {
                string[] n = new string[_zones.Count];
                for (int i = 0; i < n.Length; i++) n[i] = _zones[i].Name;
                return n;
            }
        }

        static LightZones()
        {
            Family = ModelFamily.PO3;
        }

        /// <summary>Stellt die Zonen für das Modell ein. availableAreas = von der Firmware bestätigte Bereiche (oder null).</summary>
        public static void Configure(ModelFamily family, IList<int> availableAreas)
        {
            Family = family;
            List<ZoneSpec> specs = DefaultsFor(family);
            List<ZoneSpec> zones = new List<ZoneSpec>();
            List<int> areas = new List<int>();
            if (availableAreas == null || availableAreas.Count == 0)
            {
                for (int i = 0; i < specs.Count; i++) { zones.Add(specs[i]); areas.Add(i + 1); }
            }
            else
            {
                int generic = 0;
                foreach (int a in availableAreas)
                {
                    if (a < 1 || zones.Count >= MaxZones) continue;
                    if (a <= specs.Count) zones.Add(specs[a - 1]);
                    else zones.Add(GenericSpec(a, generic++));
                    areas.Add(a);
                }
            }
            if (zones.Count == 0)
            {
                for (int i = 0; i < specs.Count; i++) { zones.Add(specs[i]); areas.Add(i + 1); }
            }
            _zones = zones;
            _areas = areas;
            Log.Info("Lichtzonen: " + string.Join(", ", Names) + " (Bereiche " + string.Join(",", areas.ConvertAll(delegate(int x) { return x.ToString(); }).ToArray()) + ")");
        }

        private static ZoneSpec GenericSpec(int area, int slot)
        {
            return new ZoneSpec("zone.generic", area, ZoneKind.Fan, CaseView.Side, 0.25f + slot * 0.2f, 0.88f, 0.14f, 0);
        }

        // Geometrie nach den Gehäuse-Skizzen von PredatorSense (PO3-655):
        //   Front:     Lüfter unten mittig, Predator-Logo oben
        //   Seite:     Netzteilkammer oben, direkt darunter die Lichtleiste über die ganze Breite,
        //              CPU-Lüfter oben links auf dem Mainboard, Frontblende rechts
        //   Rückseite: Heck-Lüfter oben rechts unter der Netzteilkammer
        private static ZoneSpec CpuFan() { return new ZoneSpec("zone.cpuFan", ZoneKind.Fan, CaseView.Side, 0.29f, 0.37f, 0.225f, 0); }
        private static ZoneSpec RearFan() { return new ZoneSpec("zone.rearFan", ZoneKind.Fan, CaseView.Rear, 0.62f, 0.275f, 0.52f, 0); }

        public static List<ZoneSpec> DefaultsFor(ModelFamily family)
        {
            List<ZoneSpec> l = new List<ZoneSpec>();
            switch (family)
            {
                case ModelFamily.PO5:
                case ModelFamily.PO7:
                    l.Add(CpuFan());
                    l.Add(new ZoneSpec("zone.frontFanN", 1, ZoneKind.Fan, CaseView.Front, 0.5f, 0.42f, 0.5f, 0));
                    l.Add(new ZoneSpec("zone.frontFanN", 2, ZoneKind.Fan, CaseView.Front, 0.5f, 0.74f, 0.5f, 0));
                    l.Add(RearFan());
                    l.Add(new ZoneSpec("zone.mainboard", ZoneKind.Bar, CaseView.Side, 0.40f, 0.62f, 0.55f, 0.018f));
                    break;
                case ModelFamily.POX:
                    l.Add(CpuFan());
                    l.Add(new ZoneSpec("zone.sysFanN", 1, ZoneKind.Fan, CaseView.Front, 0.5f, 0.42f, 0.5f, 0));
                    l.Add(new ZoneSpec("zone.sysFanN", 2, ZoneKind.Fan, CaseView.Front, 0.5f, 0.74f, 0.5f, 0));
                    l.Add(new ZoneSpec("zone.bezel", ZoneKind.Bar, CaseView.Front, 0.5f, 0.12f, 0.6f, 0.014f));
                    break;
                default: // PO3 und unbekannt
                    l.Add(CpuFan());
                    l.Add(new ZoneSpec("zone.frontFan", ZoneKind.Fan, CaseView.Front, 0.5f, 0.78f, 0.51f, 0));
                    l.Add(RearFan());
                    l.Add(new ZoneSpec("zone.lightBar", ZoneKind.Bar, CaseView.Side, 0.42f, 0.13f, 0.80f, 0.018f));
                    break;
            }
            return l;
        }
    }
}
