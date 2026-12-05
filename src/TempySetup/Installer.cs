using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Threading;
using Microsoft.Win32;
using Tempy.Core;

namespace TempySetup
{
    public sealed class InstallOptions
    {
        public string Dir;
        public bool DesktopShortcut = true;
        public bool InstallDriver = true;
        public bool StartAfter = true;
    }

    /// <summary>Installation pro Benutzer nach %LOCALAPPDATA%\Programs\Tempy – ohne Adminrechte.</summary>
    public static class Installer
    {
        public const string Version = "1.2.0";
        const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Tempy";
        public const string ExeName = "Tempy.exe";
        public const string UninstallerName = "Tempy-Deinstallation.exe";

        /// <summary>Demo-Modus (nicht Windows): Dateien landen in einem Testordner, Registry/Verknüpfungen entfallen.</summary>
        public static bool Demo => !AppInfo.IsWindows;

        public static string DefaultDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Tempy");
        public static string DataDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Tempy");
        static string StartMenuLink => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Tempy.lnk");
        static string DesktopLink => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Tempy.lnk");

        // ---------------- Vorhandene Installation ----------------
        public static string InstalledDir()
        {
            if (Demo) return Directory.Exists(DefaultDir) && File.Exists(Path.Combine(DefaultDir, ExeName)) ? DefaultDir : null;
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(UninstallKey))
                {
                    var d = k?.GetValue("InstallLocation") as string;
                    return !string.IsNullOrEmpty(d) && Directory.Exists(d) ? d : null;
                }
            }
            catch { return null; }
        }
        public static string InstalledVersion()
        {
            try
            {
                if (Demo) { var d = InstalledDir(); return d == null ? null : FileVersionInfo.GetVersionInfo(Path.Combine(d, ExeName)).ProductVersion; }
                using (var k = Registry.CurrentUser.OpenSubKey(UninstallKey)) return k?.GetValue("DisplayVersion") as string;
            }
            catch { return null; }
        }
        /// <summary>Vergleicht Versionsnummern wie „1.2.10“ und „1.2.9“.</summary>
        public static int Compare(string a, string b)
        {
            int[] P(string v) => (v ?? "0").Split('.', '-', '+').Select(x => int.TryParse(x, out var n) ? n : 0).ToArray();
            var x1 = P(a); var y1 = P(b);
            for (int i = 0; i < Math.Max(x1.Length, y1.Length); i++)
            {
                int c = (i < x1.Length ? x1[i] : 0).CompareTo(i < y1.Length ? y1[i] : 0);
                if (c != 0) return c;
            }
            return 0;
        }
        public static bool HadDesktopShortcut => !Demo && File.Exists(DesktopLink);

        // ---------------- Paket ----------------
        static Stream Resource(string name) => Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
        public static bool HasPayload { get { using (var s = Resource("payload.zip")) return s != null; } }
        public static bool PayloadHasDriver
        {
            get
            {
                try { using (var s = Resource("payload.zip")) using (var z = new ZipArchive(s, ZipArchiveMode.Read)) return z.Entries.Any(e => e.FullName.Replace('\\', '/').Equals("driver/PawnIO_setup.exe", StringComparison.OrdinalIgnoreCase)); }
                catch { return false; }
            }
        }
        public static long PayloadBytes
        {
            get
            {
                try { using (var s = Resource("payload.zip")) using (var z = new ZipArchive(s, ZipArchiveMode.Read)) return z.Entries.Sum(e => e.Length); }
                catch { return 0; }
            }
        }

        public static bool DriverInstalled()
        {
            if (Demo) return false;
            try
            {
                using (var k = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64).OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO"))
                    return k != null;
            }
            catch { return false; }
        }

        // ---------------- Tempy beenden ----------------
        /// <summary>Bittet laufende Tempy-Fenster, sich zu beenden (Nachricht „Tempy.Quit“), und wartet darauf.</summary>
        public static void CloseTempy(Action<string> status)
        {
            var running = Running();
            if (running.Count == 0) return;
            status("Tempy wird beendet …");
            if (AppInfo.IsWindows)
            {
                try { Native.PostMessage((IntPtr)Native.HWND_BROADCAST, Native.RegisterWindowMessage("Tempy.Quit"), IntPtr.Zero, IntPtr.Zero); } catch { }
            }
            var until = DateTime.Now.AddSeconds(15);
            while (DateTime.Now < until && Running().Count > 0) Thread.Sleep(250);
            foreach (var p in Running())
            {
                try { p.Kill(); p.WaitForExit(5000); } catch { }
            }
            if (Running().Count > 0)
                throw new InstallException("Tempy läuft noch und lässt sich nicht beenden. Bitte schließe Tempy (Rechtsklick auf das Symbol im Infobereich → Beenden) und versuche es erneut.");
        }
        static List<Process> Running()
        {
            if (Demo) return new List<Process>();
            try { return Process.GetProcessesByName("Tempy").Where(p => p.Id != Process.GetCurrentProcess().Id).ToList(); }
            catch { return new List<Process>(); }
        }

        // ---------------- Installieren ----------------
        public static void Install(InstallOptions o, Action<float, string> progress, bool update)
        {
            if (!HasPayload) throw new InstallException("Dieses Setup enthält keine Programmdateien. Bitte lade das Setup erneut herunter.");
            string dir = o.Dir;
            CheckDir(dir);
            progress(0.02f, "Vorbereiten …");
            CloseTempy(s => progress(0.04f, s));

            Directory.CreateDirectory(dir);
            if (!CanWrite(dir)) throw new InstallException("In den Ordner „" + dir + "“ kann nicht geschrieben werden. Wähle einen anderen Ordner in deinem Benutzerprofil.");

            // Dateien entpacken
            using (var s = Resource("payload.zip"))
            using (var z = new ZipArchive(s, ZipArchiveMode.Read))
            {
                var files = z.Entries.Where(e => !string.IsNullOrEmpty(e.Name)).ToList();
                long total = Math.Max(1, files.Sum(e => e.Length)), done = 0;
                string root = Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                foreach (var e in files)
                {
                    var target = Path.GetFullPath(Path.Combine(dir, e.FullName.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar)));
                    if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase)) continue; // nur innerhalb des Zielordners
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    progress(0.06f + 0.74f * done / total, (update ? "Aktualisiere " : "Kopiere ") + e.Name);
                    Retry(() => { using (var src = e.Open()) using (var dst = File.Create(target)) src.CopyTo(dst); }, e.Name);
                    done += e.Length;
                }
            }

            // Update-Server
            using (var srv = Resource("server.txt"))
                if (srv != null) using (var dst = File.Create(Path.Combine(dir, "server.txt"))) srv.CopyTo(dst);

            // Deinstallationsprogramm (Kopie dieses Setups)
            progress(0.82f, "Deinstallation einrichten …");
            try
            {
                var self = Assembly.GetExecutingAssembly().Location;
                var un = Path.Combine(dir, UninstallerName);
                if (!string.Equals(Path.GetFullPath(self), Path.GetFullPath(un), StringComparison.OrdinalIgnoreCase)) Retry(() => File.Copy(self, un, true), UninstallerName);
            }
            catch (Exception ex) { Log("Deinstallationsprogramm: " + ex.Message); }

            if (!Demo)
            {
                WriteUninstallEntry(dir);
                progress(0.86f, "Verknüpfungen anlegen …");
                var exe = Path.Combine(dir, ExeName);
                Shortcut(StartMenuLink, exe, dir);
                if (o.DesktopShortcut) Shortcut(DesktopLink, exe, dir); else if (!update) TryDelete(DesktopLink);
            }

            // Sensortreiber
            if (o.InstallDriver && !DriverInstalled())
            {
                var drv = Path.Combine(dir, "driver", "PawnIO_setup.exe");
                if (File.Exists(drv) && !Demo)
                {
                    progress(0.9f, "Sensortreiber PawnIO wird installiert – bitte die Windows-Abfrage bestätigen …");
                    try
                    {
                        var p = Process.Start(new ProcessStartInfo(drv, "-install -silent") { UseShellExecute = true, Verb = "runas" });
                        p?.WaitForExit(180000);
                    }
                    catch (System.ComponentModel.Win32Exception) { Log("PawnIO: Abfrage abgelehnt"); DriverSkipped = true; }
                    catch (Exception ex) { Log("PawnIO: " + ex.Message); DriverSkipped = true; }
                }
            }
            progress(1f, "Fertig");
        }
        /// <summary>Der Sensortreiber wurde nicht installiert (Abfrage abgelehnt) – Tempy kann ihn später nachinstallieren.</summary>
        public static bool DriverSkipped;

        static void CheckDir(string dir)
        {
            if (string.IsNullOrWhiteSpace(dir)) throw new InstallException("Bitte wähle einen Installationsordner.");
            string full;
            try { full = Path.GetFullPath(dir); } catch { throw new InstallException("Der Ordnername „" + dir + "“ ist ungültig."); }
            var bad = new[] { Environment.GetFolderPath(Environment.SpecialFolder.Windows), Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Path.GetPathRoot(full) };
            if (bad.Any(b => !string.IsNullOrEmpty(b) && string.Equals(full.TrimEnd('\\', '/'), b.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase)))
                throw new InstallException("In diesen Ordner kann Tempy nicht installiert werden. Wähle einen eigenen Unterordner, z. B. „…\\Tempy“.");
        }
        static bool CanWrite(string dir)
        {
            try { var f = Path.Combine(dir, ".schreibtest"); File.WriteAllText(f, "ok"); File.Delete(f); return true; } catch { return false; }
        }
        static void Retry(Action a, string what)
        {
            for (int i = 0; ; i++)
            {
                try { a(); return; }
                catch (IOException) when (i < 20) { Thread.Sleep(300); }
                catch (UnauthorizedAccessException) when (i < 5) { Thread.Sleep(300); }
                catch (Exception ex) { throw new InstallException("„" + what + "“ konnte nicht geschrieben werden: " + ex.Message); }
            }
        }

        static void WriteUninstallEntry(string dir)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(UninstallKey))
            {
                var exe = Path.Combine(dir, ExeName);
                k.SetValue("DisplayName", "Tempy");
                k.SetValue("DisplayVersion", Version);
                k.SetValue("Publisher", "Tempy");
                k.SetValue("DisplayIcon", exe + ",0");
                k.SetValue("InstallLocation", dir);
                k.SetValue("UninstallString", "\"" + Path.Combine(dir, UninstallerName) + "\" --uninstall");
                k.SetValue("QuietUninstallString", "\"" + Path.Combine(dir, UninstallerName) + "\" --uninstall --silent");
                k.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"));
                k.SetValue("EstimatedSize", (int)(DirSize(dir) / 1024), RegistryValueKind.DWord);
                k.SetValue("NoModify", 1, RegistryValueKind.DWord);
                k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            }
        }
        static long DirSize(string dir) { try { return new DirectoryInfo(dir).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length); } catch { return 0; } }

        static void Shortcut(string link, string target, string workDir)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(link));
                var t = Type.GetTypeFromProgID("WScript.Shell");
                dynamic sh = Activator.CreateInstance(t);
                dynamic l = sh.CreateShortcut(link);
                l.TargetPath = target; l.WorkingDirectory = workDir; l.IconLocation = target + ",0";
                l.Description = "Tempy – PC-Temperaturen im Blick";
                l.Save();
            }
            catch (Exception ex) { Log("Verknüpfung " + link + ": " + ex.Message); }
        }

        // ---------------- Starten ----------------
        public static void StartTempy(string dir, bool afterUpdate)
        {
            var exe = Path.Combine(dir, ExeName);
            if (Demo || !File.Exists(exe)) return;
            try { Process.Start(new ProcessStartInfo(exe, afterUpdate ? "--restart" : "") { UseShellExecute = true, WorkingDirectory = dir }); }
            catch (Exception ex) { Log("Start: " + ex.Message); } // z. B. UAC-Abfrage abgelehnt
        }

        // ---------------- Deinstallieren ----------------
        public static void Uninstall(string dir, bool removeData, Action<float, string> progress)
        {
            progress(0.05f, "Vorbereiten …");
            CloseTempy(s => progress(0.1f, s));
            if (!Demo)
            {
                progress(0.2f, "Autostart und Verknüpfungen entfernen …");
                RunHidden("schtasks.exe", "/Delete /F /TN \"Tempy\"");
                try { using (var run = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true)) run?.DeleteValue("Tempy", false); } catch { }
                TryDelete(StartMenuLink); TryDelete(DesktopLink);
            }
            progress(0.35f, "Programmdateien löschen …");
            var self = Path.GetFullPath(Assembly.GetExecutingAssembly().Location);
            if (Directory.Exists(dir))
            {
                var files = Directory.GetFiles(dir, "*", SearchOption.AllDirectories);
                int i = 0;
                foreach (var f in files)
                {
                    i++;
                    if (string.Equals(Path.GetFullPath(f), self, StringComparison.OrdinalIgnoreCase)) continue;
                    progress(0.35f + 0.45f * i / Math.Max(1, files.Length), "Lösche " + Path.GetFileName(f));
                    TryDelete(f);
                }
                foreach (var d in Directory.GetDirectories(dir, "*", SearchOption.AllDirectories).OrderByDescending(x => x.Length))
                    try { Directory.Delete(d, false); } catch { }
            }
            if (removeData)
            {
                progress(0.85f, "Deine Daten löschen …");
                try { if (Directory.Exists(DataDir)) Directory.Delete(DataDir, true); } catch (Exception ex) { Log("Daten: " + ex.Message); }
            }
            if (!Demo) try { Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false); } catch { }
            progress(0.95f, "Aufräumen …");
            // Das laufende Deinstallationsprogramm kann sich nicht selbst löschen: kurz nach dem Beenden erledigt das cmd.
            if (!Demo && self.StartsWith(Path.GetFullPath(dir), StringComparison.OrdinalIgnoreCase))
                PendingCleanup = "/c ping -n 3 127.0.0.1 >nul & del /f /q \"" + self + "\" & rmdir /s /q \"" + dir + "\"";
            else
                try { if (Directory.Exists(dir) && !Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir); } catch { }
            progress(1f, "Fertig");
        }

        /// <summary>Wird beim Beenden des Setups ausgeführt (löscht das Deinstallationsprogramm selbst).</summary>
        public static string PendingCleanup;
        public static void RunPendingCleanup() { if (PendingCleanup != null) RunHidden("cmd.exe", PendingCleanup, wait: false); }

        static void TryDelete(string f) { try { if (File.Exists(f)) File.Delete(f); } catch (Exception ex) { Log("Löschen " + f + ": " + ex.Message); } }
        static void RunHidden(string exe, string args, bool wait = true)
        {
            try
            {
                var p = Process.Start(new ProcessStartInfo(exe, args) { CreateNoWindow = true, UseShellExecute = false, WindowStyle = ProcessWindowStyle.Hidden });
                if (wait) p?.WaitForExit(10000);
            }
            catch { }
        }

        public static readonly string LogFile = Path.Combine(Path.GetTempPath(), "Tempy-Setup.log");
        public static void Log(string msg)
        {
            try { File.AppendAllText(LogFile, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + msg + Environment.NewLine); } catch { }
        }
    }

    public class InstallException : Exception { public InstallException(string m) : base(m) { } }
}
