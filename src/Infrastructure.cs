using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Security;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Web.Script.Serialization;

namespace BaronFan
{
    public static class AppInfo
    {
        public const string Title = "BaronFan";
        public const string Publisher = "BaronLabs";
        public const string Version = "1.1.1";
        public static string Tagline { get { return L.T("app.tagline"); } }

        /// <summary>Projektseite (GitHub). Zentral hier ändern.</summary>
        public const string ProjectUrl = "https://github.com/BaronLabsDev/BaronFan";
        public const string IssuesUrl = ProjectUrl + "/issues";
        /// <summary>Spendenlink (z. B. Ko-fi). Leer = der Unterstützen-Knopf wird nicht angezeigt.</summary>
        public const string DonateUrl = "https://ko-fi.com/baronlabs";

        public static string Disclaimer { get { return L.T("app.disclaimer"); } }

        public const string TaskName = "BaronFan";
        public const string ShowEventName = "Local\\BaronFan_ShowWindow";
        public const string ExitEventName = "Local\\BaronFan_Exit";
        public const string InstanceMutexName = "Global\\BaronFan_SingleInstance";
    }

    /// <summary>Alle Datei-Pfade an einer Stelle. Programmdateien liegen im Installationsordner,
    /// Benutzerdaten (Profile, Einstellungen, Logs) unter %ProgramData%\BaronFan.</summary>
    public static class AppPaths
    {
        public static string InstallDir { get; private set; }
        public static string DataDir { get; private set; }
        public static string FanProfilesDir { get; private set; }
        public static string LightingProfilesDir { get; private set; }
        public static string LogsDir { get; private set; }
        public static string SettingsFile { get; private set; }
        public static string RecoveryFile { get; private set; }

        public static void Init(string overrideDataDir)
        {
            InstallDir = AppDomain.CurrentDomain.BaseDirectory;
            DataDir = !string.IsNullOrEmpty(overrideDataDir)
                ? overrideDataDir
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "BaronFan");
            FanProfilesDir = Path.Combine(DataDir, "Lueftprofile");
            LightingProfilesDir = Path.Combine(DataDir, "Lichtprofile");
            LogsDir = Path.Combine(DataDir, "Logs");
            SettingsFile = Path.Combine(DataDir, "einstellungen.json");
            RecoveryFile = Path.Combine(DataDir, "ite_original_register.json");
            foreach (string d in new string[] { DataDir, FanProfilesDir, LightingProfilesDir, LogsDir })
            {
                try { Directory.CreateDirectory(d); } catch { }
            }
            if (string.IsNullOrEmpty(overrideDataDir)) ProtectDataDir(DataDir);
        }

        /// <summary>
        /// Das Programm läuft mit Adminrechten und wendet Profile/Einstellungen auf die Hardware an. Deshalb dürfen
        /// nur Administratoren und SYSTEM im Datenordner schreiben; Benutzer haben nur Leserechte.
        /// (Standardrechte von %ProgramData% erlauben Benutzern sonst das Anlegen von Dateien.)
        /// </summary>
        private static void ProtectDataDir(string dir)
        {
            try
            {
                if (!new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator)) return;
                InheritanceFlags inherit = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
                DirectorySecurity ds = new DirectorySecurity();
                ds.SetAccessRuleProtection(true, false);
                ds.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
                    FileSystemRights.FullControl, inherit, PropagationFlags.None, AccessControlType.Allow));
                ds.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
                    FileSystemRights.FullControl, inherit, PropagationFlags.None, AccessControlType.Allow));
                ds.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null),
                    FileSystemRights.ReadAndExecute, inherit, PropagationFlags.None, AccessControlType.Allow));
                Directory.SetAccessControl(dir, ds);
            }
            catch (Exception ex)
            {
                // Log ist hier noch nicht initialisiert – Hinweis landet nur in der Debug-Ausgabe
                System.Diagnostics.Debug.WriteLine("Datenordner-Rechte: " + ex.Message);
            }
        }
    }

    public static class Log
    {
        private static readonly object Sync = new object();
        private static string _dir;
        private static readonly List<string> Recent = new List<string>();

        public static void Init(string dir)
        {
            _dir = dir;
            try
            {
                Directory.CreateDirectory(dir);
                // Alte Logdateien (> 14 Tage) aufräumen
                foreach (string f in Directory.GetFiles(dir, "BaronFan_*.log"))
                {
                    if ((DateTime.Now - File.GetLastWriteTime(f)).TotalDays > 14) File.Delete(f);
                }
            }
            catch { }
        }

        public static void Info(string msg) { Write("INFO", msg); }
        public static void Warn(string msg) { Write("WARN", msg); }
        public static void Error(string msg) { Write("FEHL", msg); }

        public static string[] GetRecent()
        {
            lock (Sync) { return Recent.ToArray(); }
        }

        private static void Write(string level, string msg)
        {
            string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture) + " [" + level + "] " + Privacy.Scrub(msg);
            lock (Sync)
            {
                Recent.Add(line);
                if (Recent.Count > 200) Recent.RemoveAt(0);
                if (string.IsNullOrEmpty(_dir)) return;
                try
                {
                    string file = Path.Combine(_dir, "BaronFan_" + DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".log");
                    File.AppendAllText(file, line + Environment.NewLine, Encoding.UTF8);
                }
                catch { }
            }
        }
    }

    public static class Json
    {
        private static JavaScriptSerializer Create()
        {
            JavaScriptSerializer s = new JavaScriptSerializer();
            s.MaxJsonLength = 16 * 1024 * 1024;
            return s;
        }

        public static string Serialize(object o)
        {
            return Indent(Create().Serialize(o));
        }

        public static T Deserialize<T>(string json) where T : class
        {
            return Create().Deserialize<T>(json);
        }

        public static T Load<T>(string path) where T : class
        {
            try
            {
                if (!File.Exists(path)) return null;
                return Deserialize<T>(File.ReadAllText(path, Encoding.UTF8));
            }
            catch (Exception ex)
            {
                Log.Warn("Datei konnte nicht gelesen werden (" + path + "): " + ex.Message);
                return null;
            }
        }

        /// <summary>Schreibt atomar (erst .tmp, dann ersetzen), damit bei Absturz/Stromausfall keine halbe Datei entsteht.</summary>
        public static bool Save(string path, object o)
        {
            string tmp = path + ".tmp";
            try
            {
                File.WriteAllText(tmp, Serialize(o), new UTF8Encoding(false));
                if (File.Exists(path))
                {
                    try { File.Replace(tmp, path, null); }
                    catch
                    {
                        File.Copy(tmp, path, true);
                        File.Delete(tmp);
                    }
                }
                else
                {
                    File.Move(tmp, path);
                }
                return true;
            }
            catch (Exception ex)
            {
                Log.Warn("Datei konnte nicht gespeichert werden (" + path + "): " + ex.Message);
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                return false;
            }
        }

        private static string Indent(string json)
        {
            StringBuilder sb = new StringBuilder(json.Length * 2);
            int indent = 0;
            bool inString = false;
            for (int i = 0; i < json.Length; i++)
            {
                char c = json[i];
                if (inString)
                {
                    sb.Append(c);
                    if (c == '\\' && i + 1 < json.Length) { sb.Append(json[++i]); }
                    else if (c == '"') inString = false;
                    continue;
                }
                switch (c)
                {
                    case '"':
                        inString = true;
                        sb.Append(c);
                        break;
                    case '{':
                    case '[':
                        if (i + 1 < json.Length && (json[i + 1] == '}' || json[i + 1] == ']'))
                        {
                            sb.Append(c).Append(json[i + 1]);
                            i++;
                            break;
                        }
                        sb.Append(c);
                        indent++;
                        sb.Append(Environment.NewLine).Append(' ', indent * 2);
                        break;
                    case '}':
                    case ']':
                        indent--;
                        sb.Append(Environment.NewLine).Append(' ', indent * 2).Append(c);
                        break;
                    case ',':
                        sb.Append(c).Append(Environment.NewLine).Append(' ', indent * 2);
                        break;
                    case ':':
                        sb.Append(": ");
                        break;
                    default:
                        sb.Append(c);
                        break;
                }
            }
            return sb.ToString();
        }
    }

    /// <summary>Entfernt persönliche Angaben (Benutzername, Profilpfad, PC-Name) aus Logs und Diagnoseberichten,
    /// damit Berichte gefahrlos öffentlich (z. B. als GitHub-Issue) geteilt werden können.</summary>
    public static class Privacy
    {
        private static readonly string Profile = SafeGet(delegate { return Environment.GetFolderPath(Environment.SpecialFolder.UserProfile); });
        private static readonly string User = SafeGet(delegate { return Environment.UserName; });
        private static readonly string Machine = SafeGet(delegate { return Environment.MachineName; });

        private delegate string Getter();

        private static string SafeGet(Getter g)
        {
            try { return g() ?? ""; } catch { return ""; }
        }

        public static string Scrub(string s)
        {
            if (string.IsNullOrEmpty(s)) return s;
            if (Profile.Length > 3) s = ReplaceIgnoreCase(s, Profile, "%USERPROFILE%");
            if (User.Length > 2) s = ReplaceIgnoreCase(s, User, "<Benutzer>");
            if (Machine.Length > 2) s = ReplaceIgnoreCase(s, Machine, "<PC>");
            return s;
        }

        private static string ReplaceIgnoreCase(string s, string find, string repl)
        {
            int idx = s.IndexOf(find, StringComparison.OrdinalIgnoreCase);
            while (idx >= 0)
            {
                s = s.Substring(0, idx) + repl + s.Substring(idx + find.Length);
                idx = s.IndexOf(find, idx + repl.Length, StringComparison.OrdinalIgnoreCase);
            }
            return s;
        }
    }

    public static class Web
    {
        public static void Open(string url)
        {
            if (string.IsNullOrEmpty(url)) return;
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); }
            catch (Exception ex) { Log.Warn("Link konnte nicht geöffnet werden: " + ex.Message); }
        }
    }

    /// <summary>
    /// Entfernt die Internet-Markierung („Mark of the Web“, Datenstrom Zone.Identifier) einer Datei.
    /// Wird das ZIP aus dem Browser mit dem Windows-Explorer entpackt, tragen alle Dateien diese Markierung, und
    /// .NET 4.8 verweigert Assembly.LoadFrom dann mit 0x80131515 („Vorgang wird nicht unterstützt“) – so geschehen
    /// beim ersten Bericht vom PO3-630. Der Inhalt der Datei bleibt unverändert (die Prüfsumme gilt weiter).
    /// </summary>
    public static class InternetMark
    {
        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
        private static extern bool DeleteFileW(string path);

        /// <summary>true, wenn eine Markierung entfernt wurde.</summary>
        public static bool Remove(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return false;
                if (!DeleteFileW(path + ":Zone.Identifier")) return false; // Fehler 2 = keine Markierung vorhanden
                Log.Info("Internet-Markierung entfernt: " + Path.GetFileName(path));
                return true;
            }
            catch (Exception ex)
            {
                Log.Warn("Internet-Markierung von " + Path.GetFileName(path) + " nicht entfernbar: " + ex.Message);
                return false;
            }
        }
    }

    public static class FileNames
    {
        public static string Sanitize(string name)
        {
            if (name == null) return "Profil";
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            name = name.Trim().Trim('.');
            return name.Length == 0 ? "Profil" : name;
        }
    }

    /// <summary>Autostart über die Aufgabenplanung (startet mit höchsten Rechten ohne UAC-Abfrage,
    /// ohne die 72-Stunden-Laufzeitgrenze, die schtasks sonst standardmäßig setzt).</summary>
    public static class Autostart
    {
        private static int RunSchtasks(string args, out string output)
        {
            output = "";
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("schtasks.exe", args);
                psi.CreateNoWindow = true;
                psi.UseShellExecute = false;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                using (Process p = Process.Start(psi))
                {
                    string o = p.StandardOutput.ReadToEnd();
                    string e = p.StandardError.ReadToEnd();
                    p.WaitForExit(10000);
                    output = (o + " " + e).Trim();
                    return p.ExitCode;
                }
            }
            catch (Exception ex)
            {
                output = ex.Message;
                return -1;
            }
        }

        public static bool IsEnabled()
        {
            string o;
            return RunSchtasks("/Query /TN \"" + AppInfo.TaskName + "\"", out o) == 0;
        }

        public static bool Enable(string exePath, int delaySeconds, out string error)
        {
            error = "";
            string user = WindowsIdentity.GetCurrent().Name;
            string xml =
                "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n" +
                "<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\r\n" +
                "  <RegistrationInfo><Description>" + SecurityElement.Escape(AppInfo.Title + " by " + AppInfo.Publisher + " – " + AppInfo.Tagline) + "</Description></RegistrationInfo>\r\n" +
                "  <Triggers><LogonTrigger><Enabled>true</Enabled><UserId>" + SecurityElement.Escape(user) + "</UserId><Delay>PT" + Math.Max(0, delaySeconds) + "S</Delay></LogonTrigger></Triggers>\r\n" +
                "  <Principals><Principal id=\"Author\"><UserId>" + SecurityElement.Escape(user) + "</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>\r\n" +
                "  <Settings>\r\n" +
                "    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>\r\n" +
                "    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>\r\n" +
                "    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>\r\n" +
                "    <AllowHardTerminate>true</AllowHardTerminate>\r\n" +
                "    <StartWhenAvailable>false</StartWhenAvailable>\r\n" +
                "    <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>\r\n" +
                "    <IdleSettings><StopOnIdleEnd>false</StopOnIdleEnd><RestartOnIdle>false</RestartOnIdle></IdleSettings>\r\n" +
                "    <AllowStartOnDemand>true</AllowStartOnDemand>\r\n" +
                "    <Enabled>true</Enabled>\r\n" +
                "    <Hidden>false</Hidden>\r\n" +
                "    <RunOnlyIfIdle>false</RunOnlyIfIdle>\r\n" +
                "    <WakeToRun>false</WakeToRun>\r\n" +
                "    <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>\r\n" +
                "    <Priority>4</Priority>\r\n" +
                "  </Settings>\r\n" +
                "  <Actions Context=\"Author\"><Exec><Command>\"" + SecurityElement.Escape(exePath) + "\"</Command><Arguments>--minimized</Arguments>" +
                "<WorkingDirectory>" + SecurityElement.Escape(Path.GetDirectoryName(exePath)) + "</WorkingDirectory></Exec></Actions>\r\n" +
                "</Task>\r\n";

            // Nicht in %TEMP% (dort könnte ein anderer Prozess desselben Benutzers die Datei vor dem Import austauschen)
            string tmp = Path.Combine(AppPaths.DataDir, "autostart_task_" + Guid.NewGuid().ToString("N") + ".xml");
            try
            {
                File.WriteAllText(tmp, xml, Encoding.Unicode);
                string output;
                int code = RunSchtasks("/Create /TN \"" + AppInfo.TaskName + "\" /XML \"" + tmp + "\" /F", out output);
                if (code != 0)
                {
                    error = output;
                    return false;
                }
                Log.Info("Autostart-Aufgabe eingerichtet (" + exePath + ").");
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
            finally
            {
                try { File.Delete(tmp); } catch { }
            }
        }

        public static bool Disable(out string error)
        {
            string output;
            int code = RunSchtasks("/Delete /TN \"" + AppInfo.TaskName + "\" /F", out output);
            error = code == 0 ? "" : output;
            if (code == 0) Log.Info("Autostart-Aufgabe entfernt.");
            return code == 0;
        }
    }
}
