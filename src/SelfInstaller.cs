using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace BaronFan
{
    public enum InstallChoice { Install, RunPortable, Cancel }

    /// <summary>
    /// Installationsdialog im App-Design mit Sprachauswahl (Deutsch / English). Vorauswahl: bei einer Neuinstallation
    /// die Windows-Anzeigesprache, bei einem Update die bisher gewählte Sprache. Der Dialog selbst wechselt sofort
    /// in die gewählte Sprache; die Auswahl wird bei der Installation in der Registry gespeichert.
    /// </summary>
    public static class InstallDialog
    {
        /// <param name="renderFile">Nur für Tests: Dialog als PNG speichern und sofort schließen (nichts wird installiert).</param>
        public static InstallChoice Show(bool allowPortable, string renderFile = null)
        {
            InstallChoice result = InstallChoice.Cancel;
            using (Form f = new Form())
            {
                f.AutoScaleMode = AutoScaleMode.None;
                f.FormBorderStyle = FormBorderStyle.FixedDialog;
                f.StartPosition = FormStartPosition.CenterScreen;
                f.MaximizeBox = false;
                f.MinimizeBox = false;
                f.ShowInTaskbar = true;
                f.BackColor = Theme.Surface;
                f.ForeColor = Theme.Text;
                f.Font = Theme.Body;
                f.Icon = Theme.AppIcon;
                f.HandleCreated += delegate { Theme.DarkTitleBar(f); };
                int pad = Theme.S(22), w = Theme.S(560);

                PictureBox logo = new PictureBox();
                logo.Image = Glyphs.CreateLogo(Theme.S(64), true);
                logo.SizeMode = PictureBoxSizeMode.AutoSize;
                logo.Location = new Point(pad, pad);
                f.Controls.Add(logo);
                Label head = Theme.Label("", Theme.H1, Theme.Text);
                head.Location = new Point(pad + Theme.S(80), pad + Theme.S(4));
                f.Controls.Add(head);
                Label sub = Theme.Label("", Theme.Small, Theme.Muted);
                sub.Location = new Point(pad + Theme.S(82), pad + Theme.S(40));
                f.Controls.Add(sub);

                Label langLabel = Theme.Label("Sprache / Language", Theme.Caption, Theme.Accent);
                langLabel.Location = new Point(pad, pad + Theme.S(92));
                f.Controls.Add(langLabel);
                Segmented lang = new Segmented();
                lang.Items = new string[] { L.NativeName("de"), L.NativeName("en") };
                lang.SetSilently(Array.IndexOf(L.Supported, L.Code) < 0 ? 0 : Array.IndexOf(L.Supported, L.Code));
                lang.Bounds = new Rectangle(pad, pad + Theme.S(112), Theme.S(280), Theme.S(34));
                f.Controls.Add(lang);

                Label text = Theme.Label("", Theme.Body, Theme.Text);
                text.MaximumSize = new Size(w - pad * 2, 0);
                text.Location = new Point(pad, pad + Theme.S(166));
                text.UseMnemonic = false;
                f.Controls.Add(text);

                Button install = Theme.Button("", true);
                Button portable = Theme.Button("", false);
                Button cancel = Theme.Button("", false);
                install.Click += delegate { result = InstallChoice.Install; f.Close(); };
                portable.Click += delegate { result = InstallChoice.RunPortable; f.Close(); };
                cancel.Click += delegate { result = InstallChoice.Cancel; f.Close(); };
                portable.Visible = allowPortable;
                f.Controls.Add(install);
                f.Controls.Add(portable);
                f.Controls.Add(cancel);
                f.AcceptButton = install;

                MethodInvoker retext = delegate
                {
                    bool update = SelfInstaller.IsInstalled;
                    f.Text = AppInfo.Title + " " + AppInfo.Version + " – " + L.T("inst.windowTitle");
                    head.Text = update ? L.T("inst.head.update") : L.T("inst.head.install");
                    sub.Text = AppInfo.Tagline;
                    text.Text = update ? L.T("inst.text.update") : L.F("inst.text.install", SelfInstaller.InstallDir);
                    if (allowPortable) text.Text += "\n\n" + L.T("inst.text.portable");
                    install.Text = update ? L.T("inst.btn.update") : L.T("inst.btn.install");
                    portable.Text = L.T("inst.btn.portable");
                    cancel.Text = L.T("common.cancel");
                    foreach (Button b in new Button[] { install, portable, cancel })
                        using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
                            b.Width = Math.Max(Theme.S(96), (int)Math.Ceiling(g.MeasureString(b.Text, Theme.DisplayBold).Width) + Theme.S(30));
                    int y = text.Bottom + Theme.S(24);
                    int x = w - pad;
                    // Nicht b.Visible prüfen: vor dem Anzeigen des Fensters ist das für alle Unterelemente false
                    foreach (Button b in allowPortable ? new Button[] { cancel, portable, install } : new Button[] { cancel, install })
                    {
                        x -= b.Width;
                        b.Location = new Point(x, y);
                        x -= Theme.S(8);
                    }
                    f.ClientSize = new Size(w, y + Theme.S(32) + pad);
                    f.Invalidate(true);
                };
                lang.SelectedIndexChanged += delegate
                {
                    L.Init(L.Supported[Math.Max(0, lang.SelectedIndex)]);
                    retext();
                };
                retext();
                f.Shown += delegate { install.Focus(); };
                if (renderFile != null)
                {
                    f.Shown += delegate
                    {
                        Application.DoEvents();
                        using (Bitmap bmp = new Bitmap(f.Width, f.Height))
                        {
                            f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height));
                            bmp.Save(renderFile, System.Drawing.Imaging.ImageFormat.Png);
                        }
                        f.Close();
                    };
                    f.ShowDialog();
                    return InstallChoice.Cancel;
                }
                f.ShowDialog();
            }
            if (result != InstallChoice.Cancel) L.WriteRegistry(L.Code);
            return result;
        }
    }

    /// <summary>
    /// Installation ohne Skripte: die (signierte) EXE installiert sich selbst. Dadurch läuft auf fremden Geräten mit
    /// Smart App Control nur signierter Code – keine unsignierten Installationsskripte, keine lokale Kompilierung.
    ///   BaronFan.exe --install      installiert nach C:\Program Files\BaronFan
    ///   BaronFan.exe --uninstall    entfernt das Programm (Daten bleiben, außer mit --purge)
    /// </summary>
    public static class SelfInstaller
    {
        private const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\BaronFan";
        private const string LibName = "LibreHardwareMonitorLib.dll";

        public static string InstallDir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "BaronFan"); }
        }

        public static string InstalledExe { get { return Path.Combine(InstallDir, "BaronFan.exe"); } }

        public static bool RunningFromInstallDir
        {
            get
            {
                try
                {
                    return string.Equals(Path.GetFullPath(AppPaths.InstallDir).TrimEnd('\\'), Path.GetFullPath(InstallDir).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
                }
                catch { return false; }
            }
        }

        public static bool IsInstalled { get { return File.Exists(InstalledExe); } }

        /// <summary>Gleiche Datei bereits installiert?</summary>
        public static bool InstalledIsIdentical()
        {
            try
            {
                if (!IsInstalled) return false;
                return HashOf(InstalledExe) == HashOf(Application.ExecutablePath);
            }
            catch { return false; }
        }

        private static string HashOf(string path)
        {
            using (SHA256 sha = SHA256.Create())
            using (FileStream fs = File.OpenRead(path))
                return BitConverter.ToString(sha.ComputeHash(fs));
        }

        /// <summary>Beim normalen Start aus einem anderen Ordner (z. B. Downloads): Installation anbieten.
        /// Gibt true zurück, wenn dieser Prozess beendet werden soll.</summary>
        public static bool OfferInstallation()
        {
            if (RunningFromInstallDir) return false;
            if (InstalledIsIdentical())
            {
                // Diese Version ist schon installiert -> die installierte Kopie starten
                try { Process.Start(InstalledExe); return true; } catch { return false; }
            }
            InstallChoice choice = InstallDialog.Show(true);
            if (choice == InstallChoice.Cancel) return true;
            if (choice == InstallChoice.RunPortable) return false;
            string msg;
            bool ok = Install(true, out msg);
            if (!ok) Prompt.Info(null, AppInfo.Title, msg, MessageBoxIcon.Error);
            return ok;
        }

        public static bool Install(bool launch, out string message)
        {
            message = "";
            try
            {
                string srcDir = AppPaths.InstallDir;
                string srcLib = Path.Combine(srcDir, LibName);
                if (!File.Exists(srcLib)) srcLib = Path.Combine(Path.Combine(srcDir, "lib"), LibName);
                if (!File.Exists(srcLib))
                {
                    message = L.F("inst.err.lib", LibName);
                    return false;
                }
                string libError;
                if (!ItePwmController.VerifyLibrary(srcLib, out libError))
                {
                    message = libError;
                    return false;
                }

                if (!StopRunningInstance())
                {
                    message = L.T("inst.err.running");
                    return false;
                }

                Directory.CreateDirectory(InstallDir);
                CopyWithRetry(Application.ExecutablePath, InstalledExe);
                CopyWithRetry(srcLib, Path.Combine(InstallDir, LibName));
                foreach (string doc in new string[] { "LICENSE", "THIRD-PARTY-NOTICES.md", "README.md", "LIESMICH.md" })
                {
                    string p = Path.Combine(srcDir, doc);
                    if (File.Exists(p)) CopyWithRetry(p, Path.Combine(InstallDir, doc));
                }

                CreateShortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "BaronFan.lnk"));
                CreateShortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), "BaronFan.lnk"));
                RegisterUninstallEntry();
                L.WriteRegistry(L.Code); // gewählte Sprache für die installierte App (alle Benutzer)
                CleanupLegacy();
                RefreshShellIcons();

                // Eine bestehende Autostart-Aufgabe auf den Installationsort umstellen
                if (Autostart.IsEnabled())
                {
                    string err;
                    Autostart.Enable(InstalledExe, 10, out err);
                }

                Log.Info("Installiert nach " + InstallDir);
                message = L.T("inst.done");
                if (launch) Process.Start(InstalledExe);
                return true;
            }
            catch (Exception ex)
            {
                message = L.F("inst.err.failed", ex.Message);
                Log.Error(message);
                return false;
            }
        }

        public static bool Uninstall(bool purgeData, out string message)
        {
            message = "";
            try
            {
                StopRunningInstance();
                string err;
                if (Autostart.IsEnabled()) Autostart.Disable(out err);
                DeleteQuietly(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "BaronFan.lnk"));
                DeleteQuietly(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), "BaronFan.lnk"));
                try { Registry.LocalMachine.DeleteSubKeyTree(UninstallKey, false); } catch { }
                L.DeleteRegistry();

                // Lüfter-Sicherung (falls vorhanden) wird beim nächsten Start ohnehin ausgewertet – nur auf Wunsch löschen
                if (purgeData)
                {
                    try { Directory.Delete(AppPaths.DataDir, true); } catch { }
                }

                // Die laufende EXE kann sich nicht selbst löschen: ein versteckter Hilfsprozess wartet, bis dieser
                // Prozess (inkl. Abschlussmeldung) beendet ist, und löscht dann den Programmordner.
                if (Directory.Exists(InstallDir))
                {
                    int pid = Process.GetCurrentProcess().Id;
                    string cmd = "Wait-Process -Id " + pid + " -Timeout 300 -ErrorAction SilentlyContinue; Start-Sleep -Milliseconds 500; " +
                                 "Remove-Item -LiteralPath '" + InstallDir.Replace("'", "''") + "' -Recurse -Force -ErrorAction SilentlyContinue";
                    ProcessStartInfo psi = new ProcessStartInfo("powershell.exe",
                        "-NoProfile -NonInteractive -WindowStyle Hidden -Command \"" + cmd + "\"");
                    psi.CreateNoWindow = true;
                    psi.UseShellExecute = false;
                    psi.WorkingDirectory = Path.GetTempPath();
                    Process.Start(psi);
                }
                Log.Info("Deinstalliert (Daten gelöscht: " + purgeData + ").");
                message = L.T("inst.removed") + (purgeData ? "" : "\n" + L.F("inst.removed.dataKept", AppPaths.DataDir));
                return true;
            }
            catch (Exception ex)
            {
                message = L.F("inst.err.uninstall", ex.Message);
                return false;
            }
        }

        // ---------------- Hilfen ----------------

        /// <summary>Beendet eine laufende Instanz sauber (sie gibt dabei die Lüfter an das BIOS zurück).</summary>
        private static bool StopRunningInstance()
        {
            int self = Process.GetCurrentProcess().Id;
            Process[] others = Array.FindAll(Process.GetProcessesByName("BaronFan"), delegate(Process p) { return p.Id != self; });
            if (others.Length == 0) return true;
            try
            {
                EventWaitHandle ev = EventWaitHandle.OpenExisting(AppInfo.ExitEventName);
                ev.Set();
                ev.Close();
            }
            catch { }
            DateTime until = DateTime.Now.AddSeconds(15);
            foreach (Process p in others)
            {
                try
                {
                    int left = (int)Math.Max(0, (until - DateTime.Now).TotalMilliseconds);
                    if (!p.WaitForExit(left)) return false;
                }
                catch { }
            }
            return true;
        }

        private static void CopyWithRetry(string src, string dst)
        {
            if (string.Equals(Path.GetFullPath(src), Path.GetFullPath(dst), StringComparison.OrdinalIgnoreCase)) return;
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    File.Copy(src, dst, true);
                    InternetMark.Remove(dst); // File.Copy übernimmt die Internet-Markierung aus dem entpackten ZIP
                    return;
                }
                catch (IOException)
                {
                    if (attempt >= 10) throw;
                    Thread.Sleep(500);
                }
            }
        }

        private static void DeleteQuietly(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch { }
        }

        private static object ComGet(object o, string name)
        {
            return o.GetType().InvokeMember(name, BindingFlags.GetProperty, null, o, null);
        }

        private static void ComSet(object o, string name, object value)
        {
            o.GetType().InvokeMember(name, BindingFlags.SetProperty, null, o, new object[] { value });
        }

        private static object ComCall(object o, string name, params object[] args)
        {
            return o.GetType().InvokeMember(name, BindingFlags.InvokeMethod, null, o, args);
        }

        [System.Runtime.InteropServices.DllImport("shell32.dll")]
        private static extern void SHChangeNotify(int eventId, uint flags, IntPtr item1, IntPtr item2);

        [System.Runtime.InteropServices.DllImport("shell32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern void SHChangeNotify(int eventId, uint flags, string item1, IntPtr item2);

        /// <summary>
        /// Windows hält Programmsymbole im Symbol-Zwischenspeicher – nach einem Update am selben Pfad zeigten Desktop,
        /// Taskleiste und Benachrichtigungen sonst weiter das alte Logo. Explorer neu einlesen lassen.
        /// </summary>
        private static void RefreshShellIcons()
        {
            try
            {
                const int SHCNE_UPDATEITEM = 0x00002000, SHCNE_ASSOCCHANGED = 0x08000000;
                const uint SHCNF_PATHW = 0x0005, SHCNF_IDLIST = 0x0000, SHCNF_FLUSH = 0x1000;
                SHChangeNotify(SHCNE_UPDATEITEM, SHCNF_PATHW | SHCNF_FLUSH, InstalledExe, IntPtr.Zero);
                foreach (string lnk in new string[]
                {
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "BaronFan.lnk"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), "BaronFan.lnk")
                })
                    if (File.Exists(lnk)) SHChangeNotify(SHCNE_UPDATEITEM, SHCNF_PATHW | SHCNF_FLUSH, lnk, IntPtr.Zero);
                SHChangeNotify(SHCNE_ASSOCCHANGED, SHCNF_IDLIST | SHCNF_FLUSH, IntPtr.Zero, IntPtr.Zero);
                // Windows 10/11: Symbol-Zwischenspeicher des Benutzers erneuern
                string ie4 = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "ie4uinit.exe");
                if (File.Exists(ie4))
                {
                    ProcessStartInfo psi = new ProcessStartInfo(ie4, "-show");
                    psi.UseShellExecute = false;
                    psi.CreateNoWindow = true;
                    using (Process p = Process.Start(psi)) { if (p != null) p.WaitForExit(5000); }
                }
            }
            catch (Exception ex)
            {
                Log.Warn("Symbol-Zwischenspeicher konnte nicht erneuert werden: " + ex.Message);
            }
        }

        private static void CreateShortcut(string lnkPath)
        {
            object shell = null, lnk = null;
            try
            {
                shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                lnk = ComCall(shell, "CreateShortcut", lnkPath);
                ComSet(lnk, "TargetPath", InstalledExe);
                ComSet(lnk, "WorkingDirectory", InstallDir);
                ComSet(lnk, "Description", "BaronFan – " + L.T("inst.shortcut"));
                ComSet(lnk, "IconLocation", InstalledExe + ",0");
                ComCall(lnk, "Save");
            }
            catch (Exception ex)
            {
                Log.Warn("Verknüpfung " + lnkPath + ": " + ex.Message);
            }
            finally
            {
                if (lnk != null) Marshal.ReleaseComObject(lnk);
                if (shell != null) Marshal.ReleaseComObject(shell);
            }
        }

        private static string ShortcutTarget(string lnkPath)
        {
            object shell = null, lnk = null;
            try
            {
                shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                lnk = ComCall(shell, "CreateShortcut", lnkPath);
                return ComGet(lnk, "TargetPath") as string;
            }
            catch { return null; }
            finally
            {
                if (lnk != null) Marshal.ReleaseComObject(lnk);
                if (shell != null) Marshal.ReleaseComObject(shell);
            }
        }

        private static void RegisterUninstallEntry()
        {
            using (RegistryKey k = Registry.LocalMachine.CreateSubKey(UninstallKey))
            {
                if (k == null) return;
                k.SetValue("DisplayName", AppInfo.Title);
                k.SetValue("DisplayVersion", AppInfo.Version);
                k.SetValue("Publisher", "BaronFan");
                k.SetValue("DisplayIcon", InstalledExe + ",0");
                k.SetValue("InstallLocation", InstallDir);
                k.SetValue("UninstallString", "\"" + InstalledExe + "\" --uninstall");
                k.SetValue("NoModify", 1, RegistryValueKind.DWord);
                k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                try
                {
                    long bytes = new FileInfo(InstalledExe).Length + new FileInfo(Path.Combine(InstallDir, LibName)).Length;
                    k.SetValue("EstimatedSize", (int)(bytes / 1024), RegistryValueKind.DWord);
                }
                catch { }
            }
        }

        /// <summary>Entfernt Reste der Vorgängerversionen, die ins Leere zeigen (nichts, was noch funktioniert).</summary>
        private static void CleanupLegacy()
        {
            try
            {
                using (RegistryKey run = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true))
                {
                    if (run != null && run.GetValue("PredatorFanStudioV6") != null) run.DeleteValue("PredatorFanStudioV6", false);
                }
            }
            catch { }
            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            foreach (string name in new string[] { "Lueftersteuerung PO3-655.lnk", "Predator Fan Studio v6.lnk" })
            {
                string p = Path.Combine(desktop, name);
                if (!File.Exists(p)) continue;
                string target = ShortcutTarget(p);
                if (!string.IsNullOrEmpty(target) && !File.Exists(target))
                {
                    DeleteQuietly(p);
                    Log.Info("Defekte alte Verknüpfung entfernt: " + name);
                }
            }
        }
    }
}
