using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;

namespace BaronFan
{
    // ------------------------------------------------------------------
    // Lüfter
    // ------------------------------------------------------------------

    public enum FanMode { Auto = 0, Curve = 1, Manual = 2 }

    public enum TempSource { Cpu = 0, Gpu = 1, MaxCpuGpu = 2 }

    public class CurvePoint
    {
        public int T { get; set; }
        public int P { get; set; }

        public CurvePoint() { }
        public CurvePoint(int t, int p) { T = t; P = p; }
    }

    public class FanConfig
    {
        public FanMode Mode { get; set; }
        public TempSource Source { get; set; }
        public int ManualPercent { get; set; }
        public int HysteresisC { get; set; }
        public int RampPercent { get; set; }
        public List<CurvePoint> Points { get; set; }

        public FanConfig()
        {
            Mode = FanMode.Curve;
            Source = TempSource.Cpu;
            ManualPercent = 40;
            HysteresisC = 2;
            RampPercent = 2;
            Points = new List<CurvePoint>();
        }

        public FanConfig Clone()
        {
            FanConfig c = (FanConfig)MemberwiseClone();
            c.Points = new List<CurvePoint>();
            foreach (CurvePoint p in Points) c.Points.Add(new CurvePoint(p.T, p.P));
            return c;
        }

        public void Normalize(int minPercent)
        {
            if (Points == null) Points = new List<CurvePoint>();
            if (Points.Count < 2)
            {
                Points.Clear();
                Points.Add(new CurvePoint(40, Math.Max(minPercent, 30)));
                Points.Add(new CurvePoint(55, Math.Max(minPercent, 40)));
                Points.Add(new CurvePoint(65, 55));
                Points.Add(new CurvePoint(72, 75));
                Points.Add(new CurvePoint(80, 100));
            }
            Points.Sort(delegate(CurvePoint a, CurvePoint b) { return a.T.CompareTo(b.T); });
            int prevT = int.MinValue;
            int prevP = minPercent;
            for (int i = 0; i < Points.Count; i++)
            {
                CurvePoint p = Points[i];
                p.T = Math.Max(20, Math.Min(100, p.T));
                if (p.T <= prevT) p.T = Math.Min(100, prevT + 1);
                p.P = Math.Max(minPercent, Math.Min(100, p.P));
                if (p.P < prevP) p.P = prevP;
                prevT = p.T;
                prevP = p.P;
            }
            ManualPercent = Math.Max(minPercent, Math.Min(100, ManualPercent));
            HysteresisC = Math.Max(0, Math.Min(10, HysteresisC));
            RampPercent = Math.Max(1, Math.Min(25, RampPercent));
            if (!Enum.IsDefined(typeof(FanMode), Mode)) Mode = FanMode.Auto;
            if (!Enum.IsDefined(typeof(TempSource), Source)) Source = TempSource.Cpu;
        }

        public int Evaluate(int temp, int minPercent)
        {
            if (Points == null || Points.Count == 0) return Math.Max(minPercent, 50);
            if (temp <= Points[0].T) return Clamp(Points[0].P, minPercent);
            int last = Points.Count - 1;
            if (temp >= Points[last].T) return Clamp(Points[last].P, minPercent);
            for (int i = 0; i < last; i++)
            {
                CurvePoint a = Points[i];
                CurvePoint b = Points[i + 1];
                if (temp >= a.T && temp <= b.T)
                {
                    if (b.T == a.T) return Clamp(b.P, minPercent);
                    double ratio = (double)(temp - a.T) / (b.T - a.T);
                    return Clamp((int)Math.Round(a.P + ratio * (b.P - a.P)), minPercent);
                }
            }
            return Math.Max(minPercent, 50);
        }

        private static int Clamp(int v, int min) { return Math.Max(min, Math.Min(100, v)); }
    }

    public class FanProfile
    {
        public string Name { get; set; }
        public List<FanConfig> Fans { get; set; }

        public FanProfile()
        {
            Name = "Profil";
            Fans = new List<FanConfig>();
        }

        public FanProfile Clone()
        {
            FanProfile p = new FanProfile();
            p.Name = Name;
            foreach (FanConfig f in Fans) p.Fans.Add(f.Clone());
            return p;
        }

        public void Normalize()
        {
            if (string.IsNullOrWhiteSpace(Name)) Name = "Profil";
            if (Fans == null) Fans = new List<FanConfig>();
            while (Fans.Count < 3) Fans.Add(new FanConfig());
            while (Fans.Count > 3) Fans.RemoveAt(Fans.Count - 1);
            for (int i = 0; i < 3; i++)
            {
                if (Fans[i] == null) Fans[i] = new FanConfig();
                Fans[i].Normalize(FanEngine.MinPercent[i]);
            }
        }

        public bool SameSettings(FanProfile o)
        {
            if (o == null) return false;
            return Json.Serialize(StripName(this)) == Json.Serialize(StripName(o));
        }

        private static FanProfile StripName(FanProfile p)
        {
            FanProfile c = p.Clone();
            c.Name = "";
            return c;
        }

        public static FanProfile Create(string name, int[] manual, int[,] curve, TempSource[] sources)
        {
            FanProfile p = new FanProfile();
            p.Name = name;
            for (int f = 0; f < 3; f++)
            {
                FanConfig fc = new FanConfig();
                fc.Mode = FanMode.Curve;
                fc.Source = sources[f];
                fc.ManualPercent = manual[f];
                fc.HysteresisC = 2;
                fc.RampPercent = 2;
                for (int i = 0; i < 5; i++) fc.Points.Add(new CurvePoint(curve[f * 5 + i, 0], curve[f * 5 + i, 1]));
                p.Fans.Add(fc);
            }
            p.Normalize();
            return p;
        }

        /// <summary>
        /// Die drei Standardprofile (ab 1.1). Ausgelegt nach Messwerten und Höreindruck am PO3-655:
        ///   CPU-Kühler (2× 120 mm, max. ~1500 U/min): 40 % ≈ 700, 45 % ≈ 810, 55 % ≈ 900 U/min.
        ///   Gehäuselüfter: schon ~9 % ≈ 1000 U/min; 750–1000 U/min leise, bis 1500 noch angenehm,
        ///   1500–1750 laut (beim Spielen in Ordnung), 2500 deutlich zu hören.
        /// Leise: Gehäuse bleibt im leisen Bereich, CPU erst unter Dauerlast höher.
        /// Ausgewogen: Alltag und Spielen, Gehäuse höchstens im „geht noch“-Bereich.
        /// Kühl: maximale Kühlung beim Spielen, CPU früh auf voll, Gehäuse bis in den lauten Bereich.
        /// Gehäuselüfter folgen dem Maximum aus CPU und GPU (die GPU heizt das Gehäuse auf).
        /// Original-Kühler (aftermarket = false): Der kleinere Lüfter dreht bei gleichem Tastgrad viel schneller –
        /// gemessen am PO3-630 (Bericht 27.11.2026): 15 % ≈ 775, 25 % ≈ 1030 U/min (BIOS im Leerlauf: 15 %).
        /// Die Kurven starten deshalb bei 25 % (≈ 1000 U/min, noch im Bereich der Anlaufhilfe) statt bei 35–50 %
        /// und erreichen bei hoher Temperatur dieselben Höchstwerte. Die Gehäuselüfter-Kurven sind in beiden Varianten gleich.
        /// </summary>
        public static List<FanProfile> Defaults(bool aftermarket)
        {
            return aftermarket ? AftermarketDefaults() : StockDefaults();
        }

        private static List<FanProfile> StockDefaults()
        {
            List<FanProfile> list = AftermarketDefaults();
            SetCpu(list[0], 25, new int[,] { { 40, 25 }, { 55, 30 }, { 65, 40 }, { 72, 60 }, { 78, 95 } });
            SetCpu(list[1], 30, new int[,] { { 40, 28 }, { 55, 36 }, { 63, 50 }, { 70, 75 }, { 75, 100 } });
            SetCpu(list[2], 45, new int[,] { { 35, 35 }, { 50, 45 }, { 60, 62 }, { 68, 88 }, { 72, 100 } });
            return list;
        }

        private static void SetCpu(FanProfile p, int manual, int[,] curve)
        {
            FanConfig fc = p.Fans[0];
            fc.ManualPercent = manual;
            fc.Points.Clear();
            for (int i = 0; i < curve.GetLength(0); i++) fc.Points.Add(new CurvePoint(curve[i, 0], curve[i, 1]));
            p.Normalize();
        }

        /// <summary>Für nachgerüstete Tower-Kühler (am PO3-655 mit Peerless Assassin 120 Mini gemessen).</summary>
        private static List<FanProfile> AftermarketDefaults()
        {
            TempSource[] src = new TempSource[] { TempSource.Cpu, TempSource.MaxCpuGpu, TempSource.MaxCpuGpu };
            List<FanProfile> list = new List<FanProfile>();
            list.Add(Create("Leise", new int[] { 40, 10, 10 }, new int[,] {
                { 40, 35 }, { 55, 40 }, { 65, 55 }, { 72, 75 }, { 78, 95 },
                { 45, 10 }, { 60, 12 }, { 68, 18 }, { 74, 25 }, { 80, 32 },
                { 45, 10 }, { 60, 12 }, { 68, 18 }, { 74, 25 }, { 80, 32 } }, src));
            list.Add(Create("Ausgewogen", new int[] { 45, 15, 15 }, new int[,] {
                { 40, 40 }, { 55, 48 }, { 63, 62 }, { 70, 82 }, { 75, 100 },
                { 40, 10 }, { 55, 15 }, { 65, 22 }, { 72, 32 }, { 78, 42 },
                { 40, 10 }, { 55, 14 }, { 65, 20 }, { 72, 30 }, { 78, 40 } }, src));
            list.Add(Create("Kühl", new int[] { 55, 25, 25 }, new int[,] {
                { 35, 50 }, { 50, 60 }, { 60, 78 }, { 68, 95 }, { 72, 100 },
                { 35, 15 }, { 50, 22 }, { 60, 32 }, { 70, 45 }, { 76, 55 },
                { 35, 15 }, { 50, 20 }, { 60, 30 }, { 70, 42 }, { 76, 52 } }, src));
            return list;
        }

        /// <summary>true, wenn p unverändert einem veralteten Standardprofil namens name entspricht
        /// (Kurven von 1.0 oder Standard für den jeweils anderen CPU-Kühler).</summary>
        public static bool IsOutdatedDefault(FanProfile p, string name, bool aftermarket)
        {
            if (p == null) return false;
            List<FanProfile> outdated = LegacyDefaults();
            outdated.AddRange(Defaults(!aftermarket));
            foreach (FanProfile old in outdated)
                if (string.Equals(old.Name, name, StringComparison.CurrentCultureIgnoreCase) && p.SameSettings(old)) return true;
            return false;
        }

        /// <summary>Standardprofile von Version 1.0 – nur, um unveränderte alte Standardprofile beim Update zu erkennen.</summary>
        public static List<FanProfile> LegacyDefaults()
        {
            TempSource[] src = new TempSource[] { TempSource.Cpu, TempSource.MaxCpuGpu, TempSource.MaxCpuGpu };
            List<FanProfile> list = new List<FanProfile>();
            list.Add(Create("Leise", new int[] { 42, 10, 8 }, new int[,] {
                { 40, 42 }, { 52, 42 }, { 62, 55 }, { 70, 75 }, { 74, 95 },
                { 40, 10 }, { 55, 10 }, { 65, 25 }, { 72, 45 }, { 78, 70 },
                { 40,  8 }, { 55,  8 }, { 65, 22 }, { 72, 42 }, { 78, 65 } }, src));
            list.Add(Create("Ausgewogen", new int[] { 46, 20, 18 }, new int[,] {
                { 38, 45 }, { 50, 52 }, { 60, 68 }, { 68, 85 }, { 74, 100 },
                { 38, 20 }, { 50, 28 }, { 60, 45 }, { 70, 65 }, { 78, 85 },
                { 38, 18 }, { 50, 25 }, { 60, 42 }, { 70, 62 }, { 78, 82 } }, src));
            list.Add(Create("Kühl", new int[] { 55, 35, 35 }, new int[,] {
                { 35, 55 }, { 48, 68 }, { 58, 82 }, { 66, 95 }, { 73, 100 },
                { 35, 35 }, { 48, 50 }, { 58, 68 }, { 68, 85 }, { 76, 100 },
                { 35, 35 }, { 48, 48 }, { 58, 65 }, { 68, 82 }, { 76, 100 } }, src));
            return list;
        }
    }

    // ------------------------------------------------------------------
    // Beleuchtung (Funktionsumfang von PredatorSense v4 für Predator-Orion-Desktops)
    // ------------------------------------------------------------------

    /// <summary>Effekt-IDs der Acer-Firmware (AcerGamingFunction.SetGamingLedBehavior).</summary>
    public enum LightEffect
    {
        Static = 0x00,
        Breathing = 0x01,
        Heartbeat = 0x02,
        Twinkling = 0x03,
        Rainbow = 0x06,
        Wave = 0x09,
        Risen = 0x0A,
        Stack = 0x0B,
        Extend = 0x0C,
        Meteorite = 0x0D,
        Magic = 0x0E,
        Off = 0xFE
    }

    public sealed class EffectInfo
    {
        public LightEffect Effect;
        private readonly string _nameKey;
        /// <summary>Anzeigename in der aktuellen Sprache.</summary>
        public string Name { get { return L.T(_nameKey); } }
        public bool HasColor;
        public bool HasSpeed;
        public bool HasDuration;
        public bool AllowsRandom;
        public bool HasDirection;

        private EffectInfo(LightEffect e, string name, bool color, bool speed, bool duration, bool random, bool direction)
        {
            Effect = e; _nameKey = name; HasColor = color; HasSpeed = speed; HasDuration = duration; AllowsRandom = random; HasDirection = direction;
        }

        public override string ToString() { return Name; }

        // Bezeichnungen und Fähigkeiten wie in der deutschen PredatorSense-v4-Oberfläche
        public static readonly EffectInfo Static = new EffectInfo(LightEffect.Static, "effect.static", true, false, false, false, false);
        public static readonly EffectInfo Breathing = new EffectInfo(LightEffect.Breathing, "effect.breathing", true, true, true, true, false);
        public static readonly EffectInfo Heartbeat = new EffectInfo(LightEffect.Heartbeat, "effect.heartbeat", true, true, true, true, false);
        public static readonly EffectInfo Twinkling = new EffectInfo(LightEffect.Twinkling, "effect.twinkling", true, true, true, true, false);
        public static readonly EffectInfo Rainbow = new EffectInfo(LightEffect.Rainbow, "effect.rainbow", false, true, false, false, false);
        public static readonly EffectInfo Wave = new EffectInfo(LightEffect.Wave, "effect.wave", true, true, true, true, false);
        public static readonly EffectInfo Risen = new EffectInfo(LightEffect.Risen, "effect.risen", false, true, true, false, false);
        public static readonly EffectInfo Stack = new EffectInfo(LightEffect.Stack, "effect.stack", false, true, false, false, true);
        public static readonly EffectInfo Extend = new EffectInfo(LightEffect.Extend, "effect.extend", false, true, false, false, false);
        public static readonly EffectInfo Meteorite = new EffectInfo(LightEffect.Meteorite, "effect.meteorite", false, true, false, false, false);
        public static readonly EffectInfo Magic = new EffectInfo(LightEffect.Magic, "effect.magic", false, true, false, false, false);
        public static readonly EffectInfo Off = new EffectInfo(LightEffect.Off, "effect.off", false, false, false, false, false);

        private static readonly EffectInfo[] All = new EffectInfo[] { Static, Breathing, Heartbeat, Twinkling, Rainbow, Wave, Risen, Stack, Extend, Meteorite, Magic, Off };

        // Auswahl nach PredatorSense v4.2 für PO3-Modelle (Bi.GlobalPO3Effects / Bi.AreaPO3Effects), am PO3-655 per
        // Sichttest geprüft (29.11.2026, Tempo 1): Regenbogen funktioniert; Funkeln schaltet die Lüfter nur an/aus
        // (kein Funkeln) -> beim PO3 nicht angeboten. Welle braucht dort Zufallsfarben (einfarbig = nur Pulsieren).
        private static readonly EffectInfo[] GlobalPO3 = new EffectInfo[] { Static, Breathing, Heartbeat, Rainbow, Wave, Off };
        private static readonly EffectInfo[] GlobalFull = new EffectInfo[] { Static, Breathing, Heartbeat, Twinkling, Rainbow, Wave, Off };
        private static readonly EffectInfo[] AreaPO3 = new EffectInfo[] { Static, Breathing, Rainbow, Heartbeat, Off };

        /// <summary>PO3: „Welle“ läuft immer mit Zufallsfarben – einfarbig sieht sie dort genau wie „Pulsieren“ aus.</summary>
        public static bool WaveAlwaysRandom { get { return IsPO3; } }
        private static readonly EffectInfo[] AreaPO5 = new EffectInfo[] { Static, Breathing, Risen, Twinkling, Rainbow, Heartbeat, Stack, Extend, Meteorite, Magic, Off };
        private static readonly EffectInfo[] AreaOther = new EffectInfo[] { Static, Breathing, Twinkling, Rainbow, Heartbeat, Off };

        private static bool IsPO3 { get { return LightZones.Family == ModelFamily.PO3 || LightZones.Family == ModelFamily.Unknown; } }

        /// <summary>Globale Steuerung: wie PredatorSense v4 (GlobalPO3Effects), beim PO3 ohne die dort nicht funktionierenden Effekte.</summary>
        public static EffectInfo[] GlobalEffects { get { return IsPO3 ? GlobalPO3 : GlobalFull; } }

        /// <summary>Bereichssteuerung je nach Modell (PredatorSense v4: AreaPO3Effects / AreaPO5Effects).</summary>
        public static EffectInfo[] AreaEffects
        {
            get
            {
                ModelFamily f = LightZones.Family;
                if (f == ModelFamily.PO5 || f == ModelFamily.PO7) return AreaPO5;
                return IsPO3 ? AreaPO3 : AreaOther;
            }
        }

        /// <summary>
        /// Welcher Effekt bei einem globalen Effekt in die einzelnen Zonen geschrieben wird – wie PredatorSense
        /// (AreaMappeingEffect): Welle/Stapel/Erweitern/Meteor/Zauber/Schlange werden in den Zonen zu „Pulsieren“.
        /// </summary>
        public static LightEffect ZoneEffectForGlobal(LightEffect global)
        {
            foreach (EffectInfo i in AreaEffects) if (i.Effect == global) return global;
            switch (global)
            {
                case LightEffect.Wave:
                case LightEffect.Stack:
                case LightEffect.Extend:
                case LightEffect.Meteorite:
                case LightEffect.Magic:
                case LightEffect.Risen:
                case LightEffect.Twinkling:
                    return LightEffect.Breathing;
                default:
                    return LightEffect.Static;
            }
        }

        public static bool IsGlobalEffect(LightEffect e)
        {
            foreach (EffectInfo i in GlobalEffects) if (i.Effect == e) return true;
            return false;
        }

        public static EffectInfo Get(LightEffect e)
        {
            foreach (EffectInfo i in All) if (i.Effect == e) return i;
            return Static;
        }
    }

    public class ZoneEffect
    {
        public LightEffect Effect { get; set; }
        public string Color { get; set; }
        public int Brightness { get; set; }
        public int Speed { get; set; }
        public int Duration { get; set; }
        public bool RandomColor { get; set; }
        /// <summary>0 = links, 1 = rechts (nur für Effekte mit Richtung, z. B. „Stapel“).</summary>
        public int Direction { get; set; }

        /// <summary>Langsamster Wert (1–9, höher = schneller – wie der Regler in PredatorSense). Effekte beginnen damit.</summary>
        public const int SlowSpeed = 1;
        public const int SlowDuration = 1;

        public ZoneEffect()
        {
            Effect = LightEffect.Static;
            Color = "#00AEC7";
            Brightness = 100;
            Speed = SlowSpeed;
            Duration = SlowDuration;
            Direction = 1;
        }

        public ZoneEffect Clone() { return (ZoneEffect)MemberwiseClone(); }

        public void Normalize()
        {
            if (!Enum.IsDefined(typeof(LightEffect), Effect)) Effect = LightEffect.Static;
            Color c;
            if (!ColorUtil.TryParseHex(Color, out c)) Color = "#00AEC7";
            else Color = ColorUtil.ToHex(c);
            Brightness = Math.Max(1, Math.Min(100, Brightness));
            Speed = Math.Max(1, Math.Min(9, Speed));
            Duration = Math.Max(1, Math.Min(9, Duration));
            Direction = Direction == 0 ? 0 : 1;
        }

        public bool SameAs(ZoneEffect o)
        {
            if (o == null) return false;
            return Effect == o.Effect && string.Equals(Color, o.Color, StringComparison.OrdinalIgnoreCase) && Brightness == o.Brightness
                && Speed == o.Speed && Duration == o.Duration && RandomColor == o.RandomColor && Direction == o.Direction;
        }

        public System.Drawing.Color GetColor()
        {
            Color c;
            return ColorUtil.TryParseHex(Color, out c) ? c : System.Drawing.Color.FromArgb(0, 174, 199);
        }

        /// <summary>Farbe, wie sie an die Firmware geht: Grundfarbe × Helligkeit (1–100 %). Die Firmware wertet ihr
        /// eigenes Helligkeits-Byte nicht aus, die Farbe dagegen immer.</summary>
        public System.Drawing.Color OutputColor()
        {
            System.Drawing.Color c = GetColor();
            double k = Math.Max(1, Math.Min(100, Brightness)) / 100.0;
            return System.Drawing.Color.FromArgb((int)Math.Round(c.R * k), (int)Math.Round(c.G * k), (int)Math.Round(c.B * k));
        }

        public static ZoneEffect Make(LightEffect e, string color, int brightness, int speed, int duration, bool random)
        {
            ZoneEffect z = new ZoneEffect();
            z.Effect = e; z.Color = color; z.Brightness = brightness; z.Speed = speed; z.Duration = duration; z.RandomColor = random;
            return z;
        }
    }

    public class LightingConfig
    {
        public string Name { get; set; }
        public bool GlobalMode { get; set; }
        public bool LightsOff { get; set; }
        public ZoneEffect Global { get; set; }
        public List<ZoneEffect> Zones { get; set; }

        public LightingConfig()
        {
            Name = "Standard";
            GlobalMode = true;
            Global = new ZoneEffect();
            Zones = new List<ZoneEffect>();
        }

        public LightingConfig Clone()
        {
            LightingConfig c = new LightingConfig();
            c.Name = Name;
            c.GlobalMode = GlobalMode;
            c.LightsOff = LightsOff;
            c.Global = Global == null ? new ZoneEffect() : Global.Clone();
            c.Zones = new List<ZoneEffect>();
            if (Zones != null) foreach (ZoneEffect z in Zones) c.Zones.Add(z == null ? new ZoneEffect() : z.Clone());
            c.Normalize();
            return c;
        }

        public void Normalize()
        {
            if (string.IsNullOrWhiteSpace(Name)) Name = "Profil";
            if (Global == null) Global = new ZoneEffect();
            Global.Normalize();
            if (!EffectInfo.IsGlobalEffect(Global.Effect)) Global.Effect = EffectInfo.ZoneEffectForGlobal(Global.Effect);
            if (Global.Effect == LightEffect.Wave && EffectInfo.WaveAlwaysRandom) Global.RandomColor = true;
            if (Zones == null) Zones = new List<ZoneEffect>();
            while (Zones.Count < LightZones.Count) Zones.Add(Global.Clone());
            while (Zones.Count > LightZones.Count) Zones.RemoveAt(Zones.Count - 1);
            for (int i = 0; i < Zones.Count; i++)
            {
                if (Zones[i] == null) Zones[i] = new ZoneEffect();
                Zones[i].Normalize();
                Zones[i].RandomColor = false; // Zufallsfarben gibt es nur in der globalen Steuerung
                if (!IsAreaEffect(Zones[i].Effect)) Zones[i].Effect = LightEffect.Static;
            }
        }

        public static bool IsAreaEffect(LightEffect e)
        {
            foreach (EffectInfo i in EffectInfo.AreaEffects) if (i.Effect == e) return true;
            return false;
        }

        /// <summary>Was tatsächlich an Bereich (0..4) geschickt wird.</summary>
        public ZoneEffect EffectiveFor(int zoneIndex)
        {
            if (LightsOff) return ZoneEffect.Make(LightEffect.Off, "#000000", 1, 1, 1, false);
            return GlobalMode ? Global : Zones[zoneIndex];
        }

        /// <summary>
        /// Mitgelieferte Lichtprofile. Seit 29.11.2026 langsam (Tempo/Dauer 1 – so hatte der Nutzer Herzschlag und
        /// Pulsieren in PredatorSense eingestellt; Tempo 3–4 wirkte zu hektisch, die Welle mit Zufallsfarben wie eine
        /// Discokugel – mit Tempo 1 wechselt die Farbe nur noch etwa alle 9 s).
        /// </summary>
        public static List<LightingConfig> Defaults()
        {
            return BuildDefaults(ZoneEffect.SlowSpeed, ZoneEffect.SlowDuration);
        }

        /// <summary>Die Standardprofile bis 29.11.2026 (Tempo/Dauer 3–4) – nur zum Erkennen unveränderter alter
        /// Profildateien, die dann durch die neuen ersetzt werden.</summary>
        public static List<LightingConfig> LegacyDefaults()
        {
            return BuildDefaults(-1, -1);
        }

        /// <summary>speed/duration -1 = die alten Einzelwerte je Profil.</summary>
        private static List<LightingConfig> BuildDefaults(int speed, int duration)
        {
            bool legacy = speed < 0;
            int s3 = legacy ? 3 : speed, d3 = legacy ? 3 : duration;
            List<LightingConfig> list = new List<LightingConfig>();

            LightingConfig a = new LightingConfig();
            a.Name = "Cyan (Werkseinstellung)";
            a.Global = ZoneEffect.Make(LightEffect.Static, "#00AEC7", 100, s3, d3, false);
            list.Add(a);

            LightingConfig b = new LightingConfig();
            b.Name = "Herzschlag Blau";
            b.Global = ZoneEffect.Make(LightEffect.Heartbeat, "#0050FF", 100, legacy ? 4 : speed, legacy ? 4 : duration, false);
            list.Add(b);

            LightingConfig c = new LightingConfig();
            c.Name = "Welle (Zufallsfarben)";
            c.Global = ZoneEffect.Make(LightEffect.Wave, "#00AEC7", 100, legacy ? 4 : speed, d3, true);
            list.Add(c);

            LightingConfig d = new LightingConfig();
            d.Name = "Pulsierend Rot";
            d.Global = ZoneEffect.Make(LightEffect.Breathing, "#FF0000", 100, s3, d3, false);
            list.Add(d);

            // Zweifarbig: alle Zonen Cyan, die letzte Zone (beim PO3 die Lichtleiste) pulsierend Lila
            LightingConfig e = new LightingConfig();
            e.Name = "Zweifarbig Cyan + Lila";
            e.GlobalMode = false;
            e.Global = ZoneEffect.Make(LightEffect.Static, "#00AEC7", 100, s3, d3, false);
            e.Zones = new List<ZoneEffect>();
            for (int z = 0; z < LightZones.Count; z++)
            {
                e.Zones.Add(z == LightZones.Count - 1
                    ? ZoneEffect.Make(LightEffect.Breathing, "#A000FF", 100, s3, d3, false)
                    : ZoneEffect.Make(LightEffect.Static, "#00AEC7", 100, s3, d3, false));
            }
            list.Add(e);

            foreach (LightingConfig cfg in list) cfg.Normalize();
            return list;
        }

        /// <summary>Gleiche Wirkung (Modus, An/Aus, globaler Effekt und alle Zonen) – der Name zählt nicht.</summary>
        public bool SameEffectAs(LightingConfig o)
        {
            if (o == null || GlobalMode != o.GlobalMode || LightsOff != o.LightsOff || !Global.SameAs(o.Global)) return false;
            if (Zones.Count != o.Zones.Count) return false;
            for (int i = 0; i < Zones.Count; i++) if (!Zones[i].SameAs(o.Zones[i])) return false;
            return true;
        }
    }

    // ------------------------------------------------------------------
    // Einstellungen
    // ------------------------------------------------------------------

    public class AppSettings
    {
        public string ActiveFanProfile { get; set; }
        public FanProfile WorkingFanProfile { get; set; }
        public int CpuLimitC { get; set; }
        public int GpuLimitC { get; set; }
        public int WatchdogSeconds { get; set; }
        public bool AutoResumeAfterCooldown { get; set; }
        public bool MinimizeToTray { get; set; }
        public bool CloseToTray { get; set; }
        public bool TrayNotifications { get; set; }
        public bool ApplyLightingOnStart { get; set; }
        public int LightingStartDelaySeconds { get; set; }
        public string ActiveLightingProfile { get; set; }
        public LightingConfig Lighting { get; set; }
        public List<string> RecentColors { get; set; }
        public int LastPage { get; set; }
        public int ChartMinutes { get; set; }
        /// <summary>Im Monitor-Verlauf ausgeblendete Kurven (Kennungen aus LiveChart.SeriesIds, z. B. „sys,r2“).
        /// Fehlt das Feld (ältere Einstellungsdatei) oder ist es leer, sind alle Kurven sichtbar.</summary>
        public string ChartHidden { get; set; }
        /// <summary>Lüftersteuerung auf Modellen erlauben, die nicht auf echter Hardware geprüft wurden (nur ITE 0x8637).</summary>
        public bool AllowExperimentalFanControl { get; set; }
        /// <summary>Höchstgrenze je Lüfter in % (Hardware-Eigenschaft, gilt für alle Profile). Standard 98 % (= Register 250/255).</summary>
        public List<int> FanMaxPercent { get; set; }
        /// <summary>Bei der Vermessung ermittelte stabile Höchstdrehzahl je Lüfter (-1 = nicht vermessen).</summary>
        public List<int> FanMeasuredMaxRpm { get; set; }
        /// <summary>Drehzahl-Obergrenze für Front- und Heck-Lüfter (U/min). Darüber werden sie nur lauter.</summary>
        public int CaseFanMaxRpm { get; set; }
        /// <summary>Nachgerüsteter CPU-Kühler (z. B. Tower-Kühler mit 120-mm-Lüftern, max. ~1500 U/min) statt Acer-Originalkühler.</summary>
        public bool CpuCoolerAftermarket { get; set; }
        /// <summary>Drehzahl-Obergrenze CPU-Lüfter (U/min); Vorgabe je nach Kühler, in den Einstellungen änderbar.</summary>
        public int CpuFanMaxRpm { get; set; }
        /// <summary>Vorgabe für den Acer-Originalkühler (Höchstdrehzahl unbekannt – vorsichtig wie bei den Gehäuselüftern).</summary>
        public const int CpuFanMaxRpmStock = 2500;
        /// <summary>Vorgabe für einen Nachrüstkühler mit ~1500-U/min-Lüftern (+ Toleranz).</summary>
        public const int CpuFanMaxRpmAftermarket = 1700;
        /// <summary>Ergebnis des automatischen Kompatibilitätstests je Modell (Modellname -> Ergebnis).</summary>
        public List<CompatEntry> CompatibleModels { get; set; }
        /// <summary>Modell, für das der Lüftertest schon angeboten wurde (nicht bei jedem Start erneut fragen).</summary>
        public string CompatAskedModel { get; set; }
        /// <summary>Letzte Fensterposition und -größe („x,y,b,h“, nicht maximiert). Leer = auf dem Hauptbildschirm zentrieren.</summary>
        public string WindowBounds { get; set; }
        /// <summary>Fenster war zuletzt maximiert (Vollbild).</summary>
        public bool WindowMaximized { get; set; }
        /// <summary>Ruhige Regelung: Drehzahl bleibt konstant, statt jeder Temperaturspitze zu folgen.</summary>
        public bool QuietMode { get; set; }
        public int QuietSmoothingSeconds { get; set; }
        public int QuietDeadBandPercent { get; set; }
        public int QuietHoldSeconds { get; set; }
        /// <summary>GPU-Lüfter: Modus (Auto = Treiber), feste Drehzahl und Kennlinie. Standard: Treiber-Automatik.</summary>
        public FanConfig GpuFan { get; set; }
        /// <summary>Experimentelle GPU-Lüftersteuerung eingeschaltet (Standard aus: der Treiber regelt, BaronFan liest nur).</summary>
        public bool GpuFanExperimental { get; set; }
        /// <summary>Rückfrage beim Einschalten der experimentellen GPU-Lüftersteuerung nicht mehr zeigen (Standard: fragen).</summary>
        public bool GpuOptInDontAsk { get; set; }
        /// <summary>Oberflächensprache („de“/„en“); leer = Installer-Auswahl bzw. Windows-Sprache.</summary>
        public string Language { get; set; }

        public AppSettings()
        {
            ActiveFanProfile = "Leise";
            CpuLimitC = 75;
            GpuLimitC = 80;
            WatchdogSeconds = 5;
            AutoResumeAfterCooldown = true;
            MinimizeToTray = true;
            CloseToTray = true;
            TrayNotifications = true;
            ApplyLightingOnStart = true;
            LightingStartDelaySeconds = 8;
            RecentColors = new List<string>();
            ChartMinutes = 5;
            ChartHidden = "";
            FanMaxPercent = new List<int>(new int[] { FanEngine.SafeDefaultMaxPercent, FanEngine.SafeDefaultMaxPercent, FanEngine.SafeDefaultMaxPercent });
            FanMeasuredMaxRpm = new List<int>(new int[] { -1, -1, -1 });
            CaseFanMaxRpm = 2500;
            CpuFanMaxRpm = CpuFanMaxRpmStock;
            CompatibleModels = new List<CompatEntry>();
            QuietMode = true;
            QuietSmoothingSeconds = 15;
            QuietDeadBandPercent = 5;
            QuietHoldSeconds = 20;
        }

        public void Normalize()
        {
            CpuLimitC = Math.Max(50, Math.Min(100, CpuLimitC));
            GpuLimitC = Math.Max(50, Math.Min(95, GpuLimitC));
            WatchdogSeconds = Math.Max(3, Math.Min(30, WatchdogSeconds));
            LightingStartDelaySeconds = Math.Max(0, Math.Min(120, LightingStartDelaySeconds));
            if (RecentColors == null) RecentColors = new List<string>();
            if (FanMaxPercent == null) FanMaxPercent = new List<int>();
            while (FanMaxPercent.Count < 3) FanMaxPercent.Add(FanEngine.SafeDefaultMaxPercent);
            while (FanMaxPercent.Count > 3) FanMaxPercent.RemoveAt(3);
            for (int i = 0; i < 3; i++) FanMaxPercent[i] = Math.Max(FanEngine.MinPercent[i] + 10, Math.Min(FanEngine.DefaultMaxPercent, FanMaxPercent[i]));
            QuietSmoothingSeconds = Math.Max(1, Math.Min(60, QuietSmoothingSeconds));
            QuietDeadBandPercent = Math.Max(1, Math.Min(20, QuietDeadBandPercent));
            QuietHoldSeconds = Math.Max(0, Math.Min(120, QuietHoldSeconds));
            if (FanMeasuredMaxRpm == null) FanMeasuredMaxRpm = new List<int>();
            while (FanMeasuredMaxRpm.Count < 3) FanMeasuredMaxRpm.Add(-1);
            while (FanMeasuredMaxRpm.Count > 3) FanMeasuredMaxRpm.RemoveAt(3);
            if (CaseFanMaxRpm <= 0) CaseFanMaxRpm = 2500;
            CaseFanMaxRpm = Math.Max(800, Math.Min(4000, CaseFanMaxRpm));
            if (CpuFanMaxRpm <= 0) CpuFanMaxRpm = CpuCoolerAftermarket ? CpuFanMaxRpmAftermarket : CpuFanMaxRpmStock;
            CpuFanMaxRpm = Math.Max(800, Math.Min(4000, CpuFanMaxRpm));
            if (CompatibleModels == null) CompatibleModels = new List<CompatEntry>();
            if (WorkingFanProfile != null) WorkingFanProfile.Normalize();
            if (Lighting != null) Lighting.Normalize();
            if (GpuFan == null) { GpuFan = new FanConfig(); GpuFan.Mode = FanMode.Auto; GpuFan.ManualPercent = 50; }
            GpuFan.Normalize(GpuFanController.MinManualPercent);
            if (LastPage < 0 || LastPage > 4) LastPage = 0;
            // Zeiträume seit 1.1.3: 1 / 5 / 15 min (vorher 1 / 3 / 10) – alte Werte umstellen, Unbekanntes -> 5
            if (ChartMinutes == 3) ChartMinutes = 5;
            else if (ChartMinutes == 10) ChartMinutes = 15;
            if (ChartMinutes != 1 && ChartMinutes != 5 && ChartMinutes != 15) ChartMinutes = 5;
            if (ChartHidden == null) ChartHidden = "";
        }

        public static AppSettings Load()
        {
            AppSettings s = Json.Load<AppSettings>(AppPaths.SettingsFile);
            if (s == null) s = new AppSettings();
            s.Normalize();
            return s;
        }

        public void Save()
        {
            Json.Save(AppPaths.SettingsFile, this);
        }
    }

    // ------------------------------------------------------------------
    // Profil-Speicher
    // ------------------------------------------------------------------

    public sealed class FanProfileStore
    {
        private readonly string _dir;
        public FanProfileStore(string dir) { _dir = dir; }

        /// <summary>
        /// Legt fehlende Standardprofile an. Ein vorhandenes Standardprofil wird nur ersetzt, wenn es noch exakt einem
        /// veralteten Standard entspricht (1.0 oder die Variante für den anderen CPU-Kühler) – vom Nutzer geänderte
        /// Profile und eigene Profile bleiben unangetastet.
        /// </summary>
        public void EnsureDefaults(bool aftermarket)
        {
            foreach (FanProfile p in FanProfile.Defaults(aftermarket))
            {
                string path = PathFor(p.Name);
                if (!File.Exists(path)) { Json.Save(path, p); continue; }
                FanProfile stored = Json.Load<FanProfile>(path);
                if (stored == null) continue;
                stored.Normalize();
                if (FanProfile.IsOutdatedDefault(stored, p.Name, aftermarket) && Json.Save(path, p))
                    Log.Info("Standardprofil „" + p.Name + "“ auf die Kurven für den " + (aftermarket ? "nachgerüsteten" : "originalen") + " CPU-Kühler gesetzt (war unverändert).");
            }
        }

        public List<FanProfile> LoadAll()
        {
            List<FanProfile> list = new List<FanProfile>();
            string[] files;
            try { files = Directory.GetFiles(_dir, "*.json"); } catch { files = new string[0]; }
            Array.Sort(files, StringComparer.CurrentCultureIgnoreCase);
            foreach (string f in files)
            {
                FanProfile p = Json.Load<FanProfile>(f);
                if (p == null) continue;
                if (string.IsNullOrWhiteSpace(p.Name)) p.Name = Path.GetFileNameWithoutExtension(f);
                p.Normalize();
                list.Add(p);
            }
            // Standardprofile zuerst, in fester Reihenfolge
            string[] order = new string[] { "Leise", "Ausgewogen", "Kühl" };
            list.Sort(delegate(FanProfile a, FanProfile b)
            {
                int ia = Array.IndexOf(order, a.Name); if (ia < 0) ia = 100;
                int ib = Array.IndexOf(order, b.Name); if (ib < 0) ib = 100;
                if (ia != ib) return ia.CompareTo(ib);
                return string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
            });
            return list;
        }

        public FanProfile Get(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            foreach (FanProfile p in LoadAll()) if (string.Equals(p.Name, name, StringComparison.CurrentCultureIgnoreCase)) return p;
            return null;
        }

        public bool Save(FanProfile p) { return Json.Save(PathFor(p.Name), p); }

        public bool Delete(string name)
        {
            try { File.Delete(PathFor(name)); return true; } catch { return false; }
        }

        public bool IsDefault(string name)
        {
            foreach (FanProfile p in FanProfile.Defaults(false)) if (string.Equals(p.Name, name, StringComparison.CurrentCultureIgnoreCase)) return true;
            return false;
        }

        private string PathFor(string name) { return Path.Combine(_dir, FileNames.Sanitize(name) + ".json"); }
    }

    public sealed class LightingProfileStore
    {
        private readonly string _dir;
        public LightingProfileStore(string dir) { _dir = dir; }

        public void EnsureDefaults()
        {
            bool any = false;
            try { any = Directory.GetFiles(_dir, "*.json").Length > 0; }
            catch { }
            if (!any)
            {
                foreach (LightingConfig c in LightingConfig.Defaults()) Json.Save(PathFor(c.Name), c);
                return;
            }
            MigrateOldDefaults();
            MigrateSlowDefaults();
        }

        /// <summary>
        /// Seit 29.11.2026 sind die Standardprofile langsam (Tempo/Dauer 1). Profildateien, die noch exakt dem alten
        /// Standard entsprechen, werden ersetzt; selbst angepasste Profile (auch mit gleichem Namen) bleiben unangetastet.
        /// </summary>
        private void MigrateSlowDefaults()
        {
            try
            {
                List<LightingConfig> now = LightingConfig.Defaults();
                foreach (LightingConfig old in LightingConfig.LegacyDefaults())
                {
                    string p = PathFor(old.Name);
                    if (!File.Exists(p)) continue;
                    LightingConfig c = Json.Load<LightingConfig>(p);
                    if (c == null) continue;
                    c.Normalize();
                    if (!c.SameEffectAs(old)) continue;
                    foreach (LightingConfig d in now)
                    {
                        if (d.Name != old.Name || d.SameEffectAs(c)) continue;
                        Json.Save(p, d);
                        Log.Info("Lichtprofil „" + d.Name + "“ (unverändert) auf das neue langsame Standardtempo umgestellt.");
                    }
                }
            }
            catch (Exception ex) { Log.Warn("Profil-Migration (Tempo): " + ex.Message); }
        }

        /// <summary>
        /// Das frühere Standardprofil „Regenbogen“ (der Effekt funktioniert am PO3-655 nicht) wird – nur wenn es
        /// unverändert ist – durch „Herzschlag Blau“ ersetzt. Selbst angepasste Profile bleiben unangetastet.
        /// </summary>
        private void MigrateOldDefaults()
        {
            try
            {
                string old = PathFor("Regenbogen");
                if (!File.Exists(old)) return;
                LightingConfig c = Json.Load<LightingConfig>(old);
                bool untouched = c != null && c.GlobalMode && !c.LightsOff && c.Global != null &&
                                 c.Global.Effect == LightEffect.Rainbow && c.Global.Speed == 5 && c.Global.Duration == 3;
                if (!untouched) return;
                File.Delete(old);
                foreach (LightingConfig d in LightingConfig.Defaults())
                    if (d.Name == "Herzschlag Blau" && !File.Exists(PathFor(d.Name))) Json.Save(PathFor(d.Name), d);
                Log.Info("Lichtprofil „Regenbogen“ (Standard, am PO3 wirkungslos) durch „Herzschlag Blau“ ersetzt.");
            }
            catch (Exception ex) { Log.Warn("Profil-Migration: " + ex.Message); }
        }

        public List<LightingConfig> LoadAll()
        {
            List<LightingConfig> list = new List<LightingConfig>();
            string[] files;
            try { files = Directory.GetFiles(_dir, "*.json"); } catch { files = new string[0]; }
            Array.Sort(files, StringComparer.CurrentCultureIgnoreCase);
            foreach (string f in files)
            {
                LightingConfig c = Json.Load<LightingConfig>(f);
                if (c == null) continue;
                if (string.IsNullOrWhiteSpace(c.Name)) c.Name = Path.GetFileNameWithoutExtension(f);
                c.Normalize();
                list.Add(c);
            }
            return list;
        }

        public bool Save(LightingConfig c) { return Json.Save(PathFor(c.Name), c); }

        public bool Delete(string name)
        {
            try { File.Delete(PathFor(name)); return true; } catch { return false; }
        }

        private string PathFor(string name) { return Path.Combine(_dir, FileNames.Sanitize(name) + ".json"); }
    }

    // ------------------------------------------------------------------
    // Farben
    // ------------------------------------------------------------------

    public static class ColorUtil
    {
        public static bool TryParseHex(string s, out Color c)
        {
            c = Color.Black;
            if (string.IsNullOrWhiteSpace(s)) return false;
            s = s.Trim().TrimStart('#');
            if (s.Length == 3) s = new string(new char[] { s[0], s[0], s[1], s[1], s[2], s[2] });
            int v;
            if (s.Length != 6 || !int.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v)) return false;
            c = Color.FromArgb((v >> 16) & 0xFF, (v >> 8) & 0xFF, v & 0xFF);
            return true;
        }

        public static string ToHex(Color c)
        {
            return string.Format(CultureInfo.InvariantCulture, "#{0:X2}{1:X2}{2:X2}", c.R, c.G, c.B);
        }

        public static Color FromHsv(double h, double s, double v)
        {
            h = h - Math.Floor(h);
            double r = 0, g = 0, b = 0;
            int i = (int)Math.Floor(h * 6);
            double f = h * 6 - i;
            double p = v * (1 - s), q = v * (1 - f * s), t = v * (1 - (1 - f) * s);
            switch (i % 6)
            {
                case 0: r = v; g = t; b = p; break;
                case 1: r = q; g = v; b = p; break;
                case 2: r = p; g = v; b = t; break;
                case 3: r = p; g = q; b = v; break;
                case 4: r = t; g = p; b = v; break;
                default: r = v; g = p; b = q; break;
            }
            return Color.FromArgb(ToByte(r), ToByte(g), ToByte(b));
        }

        /// <summary>RGB -> Farbton/Sättigung/Helligkeit (je 0..1).</summary>
        public static void ToHsv(Color c, out double h, out double s, out double v)
        {
            double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
            double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), d = max - min;
            v = max;
            s = max <= 0 ? 0 : d / max;
            if (d <= 0) { h = 0; return; }
            if (max == r) h = ((g - b) / d) / 6.0;
            else if (max == g) h = ((b - r) / d + 2) / 6.0;
            else h = ((r - g) / d + 4) / 6.0;
            if (h < 0) h += 1;
        }

        public static Color Scale(Color c, double k)
        {
            k = Math.Max(0, Math.Min(1, k));
            return Color.FromArgb(ToByte(c.R / 255.0 * k), ToByte(c.G / 255.0 * k), ToByte(c.B / 255.0 * k));
        }

        public static Color Mix(Color a, Color b, double t)
        {
            t = Math.Max(0, Math.Min(1, t));
            return Color.FromArgb(
                (int)Math.Round(a.R + (b.R - a.R) * t),
                (int)Math.Round(a.G + (b.G - a.G) * t),
                (int)Math.Round(a.B + (b.B - a.B) * t));
        }

        private static int ToByte(double v) { return Math.Max(0, Math.Min(255, (int)Math.Round(v * 255))); }
    }
}
