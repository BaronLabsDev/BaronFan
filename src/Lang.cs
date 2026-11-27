using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;

namespace BaronFan
{
    /// <summary>
    /// Sprachdateien (src\lang\de.json, en.json – als Ressource in die EXE eingebettet). Alle sichtbaren Texte kommen
    /// über L.T("schlüssel") bzw. L.F("schlüssel", werte…). Fehlt ein Text in der gewählten Sprache, wird Deutsch
    /// genommen, fehlt er auch dort, der Schlüssel selbst (und einmal ins Log geschrieben).
    /// Gewählte Sprache: --lang &gt; Registry (Installer/App) &gt; Einstellungsdatei &gt; Windows-Anzeigesprache.
    /// </summary>
    /// <summary>Listeneintrag für Profile: merkt sich den echten (Datei-)Namen, zeigt den übersetzten an.</summary>
    public sealed class ProfileItem
    {
        public readonly string Name;
        public ProfileItem(string name) { Name = name; }
        public override string ToString() { return L.ProfileName(Name); }
    }

    public static class L
    {
        public static readonly string[] Supported = new string[] { "de", "en" };
        private const string RegKey = @"SOFTWARE\BaronLabs\BaronFan";
        private const string RegValue = "Language";

        private static string _code = "de";
        private static Dictionary<string, string> _current = new Dictionary<string, string>();
        private static Dictionary<string, string> _fallback;
        private static readonly HashSet<string> Missing = new HashSet<string>();

        /// <summary>Wird nach einem Sprachwechsel ausgelöst (Oberfläche neu aufbauen).</summary>
        public static event EventHandler Changed;

        public static string Code { get { return _code; } }
        public static bool IsEnglish { get { return _code == "en"; } }

        /// <summary>Anzeigename der Sprache in ihrer eigenen Sprache (für Auswahllisten).</summary>
        public static string NativeName(string code) { return code == "en" ? "English" : "Deutsch"; }

        public static string Normalize(string code)
        {
            if (string.IsNullOrEmpty(code)) return null;
            code = code.Trim().ToLowerInvariant();
            if (code.StartsWith("de")) return "de";
            if (code.StartsWith("en")) return "en";
            return null;
        }

        /// <summary>Vorgabe nach Windows-Anzeigesprache: Deutsch für de-*, sonst Englisch.</summary>
        public static string SystemDefault()
        {
            try { return CultureInfo.InstalledUICulture.TwoLetterISOLanguageName == "de" || CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "de" ? "de" : "en"; }
            catch { return "de"; }
        }

        public static string Resolve(string commandLine, string settingsValue)
        {
            return Normalize(commandLine) ?? Normalize(ReadRegistry()) ?? Normalize(settingsValue) ?? SystemDefault();
        }

        public static void Init(string code)
        {
            code = Normalize(code) ?? "de";
            if (_fallback == null) _fallback = LoadTable("de");
            _current = code == "de" ? _fallback : LoadTable(code);
            _code = code;
            try
            {
                CultureInfo ci = CultureInfo.GetCultureInfo(code == "en" ? "en-US" : "de-DE");
                System.Threading.Thread.CurrentThread.CurrentUICulture = ci;
            }
            catch { }
        }

        /// <summary>Sprache zur Laufzeit wechseln; die Oberfläche baut sich über das Changed-Ereignis neu auf.</summary>
        public static void Switch(string code)
        {
            code = Normalize(code) ?? "de";
            if (code == _code) return;
            Init(code);
            EventHandler h = Changed;
            if (h != null) h(null, EventArgs.Empty);
        }

        public static string T(string key)
        {
            string s;
            if (_current != null && _current.TryGetValue(key, out s)) return s;
            if (_fallback != null && _fallback.TryGetValue(key, out s)) { Report(key); return s; }
            Report(key);
            return key;
        }

        public static string F(string key, params object[] args)
        {
            string fmt = T(key);
            try { return string.Format(CultureInfo.CurrentCulture, fmt, args); }
            catch (FormatException) { return fmt; }
        }

        /// <summary>
        /// Anzeigename eines Profils: Mitgelieferte Profile heißen intern (Dateiname) immer deutsch, z. B. „Leise“;
        /// angezeigt wird die Übersetzung („Quiet“). Eigene Profilnamen bleiben unverändert.
        /// </summary>
        public static string ProfileName(string name)
        {
            if (string.IsNullOrEmpty(name)) return name ?? "";
            string s;
            return _current != null && _current.TryGetValue("profile." + name, out s) ? s : name;
        }

        public static bool Has(string key)
        {
            return (_current != null && _current.ContainsKey(key)) || (_fallback != null && _fallback.ContainsKey(key));
        }

        private static void Report(string key)
        {
            lock (Missing)
            {
                if (!Missing.Add(key)) return;
            }
            Log.Warn("Sprachtext fehlt (" + _code + "): " + key);
        }

        /// <summary>Alle Schlüssel einer Sprache (für den Selbsttest: fehlende Übersetzungen finden).</summary>
        public static Dictionary<string, string> LoadTable(string code)
        {
            Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.Ordinal);
            try
            {
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("BaronFan.lang." + code + ".json"))
                {
                    if (s == null) { Log.Warn("Sprachdatei fehlt in der EXE: " + code); return d; }
                    using (StreamReader r = new StreamReader(s, Encoding.UTF8))
                    {
                        Dictionary<string, object> raw = Json.Deserialize<Dictionary<string, object>>(r.ReadToEnd());
                        foreach (KeyValuePair<string, object> kv in raw)
                            if (!kv.Key.StartsWith("_") && kv.Value != null) d[kv.Key] = kv.Value.ToString();
                    }
                }
            }
            catch (Exception ex) { Log.Warn("Sprachdatei " + code + " fehlerhaft: " + ex.Message); }
            return d;
        }

        public static string ReadRegistry()
        {
            try
            {
                using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(RegKey))
                    return k == null ? null : k.GetValue(RegValue) as string;
            }
            catch { return null; }
        }

        /// <summary>Speichert die Sprache für alle Benutzer (nur mit Adminrechten möglich – Installer und App haben sie).</summary>
        public static bool WriteRegistry(string code)
        {
            try
            {
                using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.LocalMachine.CreateSubKey(RegKey))
                    k.SetValue(RegValue, Normalize(code) ?? "de");
                return true;
            }
            catch (Exception ex)
            {
                Log.Warn("Sprache konnte nicht in der Registry gespeichert werden: " + ex.Message);
                return false;
            }
        }

        /// <summary>Entfernt nur den Sprachwert. Nicht den ganzen Schlüssel: dort liegt auch die Sicherung der Lüfterregister.</summary>
        public static void DeleteRegistry()
        {
            try
            {
                using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(RegKey, true))
                    if (k != null) k.DeleteValue(RegValue, false);
            }
            catch { }
        }
    }
}
