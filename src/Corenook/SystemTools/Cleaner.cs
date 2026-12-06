using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Corenook.Core;

namespace Corenook.SystemTools
{
    public class CleanCategory
    {
        public string Key, Name, Desc, Group;
        public bool DefaultOn, Advanced;
        public readonly List<(string dir, string pattern, bool recursive, double minAgeHours)> Targets = new List<(string, string, bool, double)>();
        public Func<long> CustomSize; public Func<long> CustomClean;   // z. B. Papierkorb
        public long Size; public int Files; public bool Scanned;
        public long Freed; public int Failed;
        /// <summary>0 = unbedenklich, 1 = Hinweis, 2 = Vorsicht (kann spürbare Folgen haben).</summary>
        public int Risk;
        /// <summary>Ausführliche Erklärung: was gelöscht wird und was danach passieren kann.</summary>
        public string Info;
    }

    /// <summary>Löscht überflüssige Dateien: Temp-Ordner, Browser-Caches, Update-Reste, Absturzberichte, Papierkorb.</summary>
    public static class Cleaner
    {
        public static bool Demo;

        static string Env(string v) => Environment.ExpandEnvironmentVariables(v);
        static string Local => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        static string Roaming => Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        static string Win => Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        static string ProgData => Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);

        // ---------------- Erklärungen und Risiken ----------------
        const string BrowserInfo = "Gelöscht wird nur der Zwischenspeicher: Bilder, Skripte und Teile von Webseiten, die der Browser aufhebt, damit Seiten schneller laden.\n\nBleibt erhalten: Verlauf, Lesezeichen, Passwörter, Cookies und Anmeldungen – du bleibst überall eingeloggt.\n\nWas passieren kann:\n• Webseiten laden beim ersten Besuch danach etwas langsamer.\n• Web-Apps, die Inhalte offline bereithalten (z. B. Offline-Modus von Google Docs oder Musik-Web-Apps), müssen diese neu laden.\n• Ist der Browser geöffnet, werden Dateien in Benutzung übersprungen. Schließe den Browser vorher für das beste Ergebnis.";
        const string AppCacheInfo = "Gelöscht werden zwischengespeicherte Bilder, Code und Grafikdaten des Programms. Chats, Einstellungen und Anmeldung bleiben erhalten.\n\nWas passieren kann:\n• Der nächste Start dauert etwas länger, Bilder und Emojis laden einmal neu.\n• Schließe das Programm vorher – sonst werden Dateien in Benutzung übersprungen.";
        static readonly Dictionary<string, (int risk, string info)> Notes = new Dictionary<string, (int, string)>
        {
            ["temp"] = (0, "Gelöscht werden Dateien im Temp-Ordner deines Benutzerkontos, die älter als einen Tag sind. Programme und Installationen legen dort Zwischendateien ab und vergessen oft, sie wieder zu entfernen.\n\nWas passieren kann:\n• Praktisch nichts. Neuere Dateien und Dateien, die gerade benutzt werden, rührt Corenook nicht an.\n• Wartet eine Installation noch auf einen Neustart, starte den PC am besten vorher neu."),
            ["wintemp"] = (0, "Gelöscht werden Dateien im Temp-Ordner von Windows (C:\\Windows\\Temp), die älter als einen Tag sind.\n\nWas passieren kann:\n• Praktisch nichts. Windows legt benötigte Dateien bei Bedarf neu an. Dateien in Benutzung werden übersprungen."),
            ["wu"] = (1, "Gelöscht werden heruntergeladene Update-Pakete (SoftwareDistribution\\Download), die älter als einen Tag sind. Bereits installierte Updates brauchen diese Dateien nicht mehr.\n\nWas passieren kann:\n• Läuft gerade ein Windows-Update oder wartet eines auf den Neustart, muss es danach eventuell neu heruntergeladen werden.\n• Tipp: Erst neu starten und Updates fertig installieren lassen, dann aufräumen.\n• Installierte Updates lassen sich weiterhin deinstallieren – dafür werden diese Dateien nicht gebraucht."),
            ["do"] = (1, "Die Übermittlungsoptimierung speichert Update-Dateien, damit Windows sie an andere PCs im Netzwerk (oder im Internet) weitergeben kann. Windows verwaltet diesen Speicher selbst und leert ihn nach einiger Zeit.\n\nWas passieren kann:\n• Lädt Windows gerade ein Update herunter, beginnt dieser Download von vorn.\n• Andere PCs in deinem Heimnetz laden Updates dann direkt von Microsoft statt von deinem PC.\n• Sonst keine Nachteile."),
            ["wer"] = (1, "Gelöscht werden Fehlerberichte und Speicherabbilder (Minidumps, MEMORY.DMP), die Windows nach Programmabstürzen und Bluescreens anlegt.\n\nWas passieren kann:\n• Hattest du zuletzt Bluescreens oder Abstürze und willst die Ursache noch untersuchen (z. B. mit BlueScreenView oder für den Support), lass diesen Punkt aus – nach dem Löschen sind die Absturzdaten weg.\n• Sonst keine Nachteile: Windows braucht diese Dateien nicht."),
            ["logs"] = (0, "Gelöscht werden ältere Protokolle der Windows-Wartung (CBS und DISM), zum Beispiel von Updates und „sfc /scannow“.\n\nWas passieren kann:\n• Nichts im Alltag. Nur wer gerade ein Windows-Problem mit diesen Protokollen untersucht, sollte sie behalten."),
            ["maclogs"] = (0, "Gelöscht werden Protokolldateien von Programmen in ~/Library/Logs, die älter als eine Woche sind.\n\nWas passieren kann:\n• Nichts im Alltag. Nur wer gerade ein Programmproblem untersucht, sollte sie behalten."),
            ["pip"] = (1, "Gelöscht werden heruntergeladene Python-Pakete. Sie werden bei der nächsten Installation neu geladen."),
            ["npm"] = (1, "Gelöscht werden heruntergeladene Node.js-Pakete. Sie werden bei der nächsten Installation neu geladen."),
            ["yarn"] = (1, "Gelöscht werden heruntergeladene Yarn-Pakete. Sie werden bei der nächsten Installation neu geladen."),
            ["thumbs"] = (0, "Gelöscht wird der Speicher für Vorschaubilder, die der Explorer bei Fotos, Videos und Dokumenten anzeigt.\n\nWas passieren kann:\n• Ordner mit vielen Bildern zeigen die Vorschaubilder beim nächsten Öffnen erst nach und nach – der Explorer erstellt sie neu.\n• Dateien, die der Explorer gerade benutzt, werden übersprungen."),
            ["shader"] = (2, "Gelöscht werden die Shader-Caches von DirectX, NVIDIA und AMD. Darin speichern Grafiktreiber vorberechnete Grafikprogramme deiner Spiele, damit sie nicht jedes Mal neu berechnet werden müssen.\n\nWas passieren kann:\n• Spiele bauen den Cache beim nächsten Start neu auf. Das kann einige Minuten „Shader werden kompiliert“ bedeuten und in den ersten Spielminuten zu Rucklern führen.\n• Der Cache wächst danach wieder auf ähnliche Größe – der Platzgewinn ist nur vorübergehend.\n• Sinnvoll vor allem nach einem Grafiktreiber-Update oder wenn Spiele Grafikfehler zeigen. Sonst lieber nicht löschen."),
            ["bin"] = (2, "Leert den Papierkorb auf allen Laufwerken.\n\nWas passieren kann:\n• Die Dateien sind danach endgültig gelöscht und lassen sich nicht mehr über den Papierkorb wiederherstellen.\n• Schau vorher kurz in den Papierkorb, ob nicht doch etwas Wichtiges dabei ist."),
            ["discord"] = (1, AppCacheInfo),
            ["teams"] = (1, AppCacheInfo),
            ["spotify"] = (2, "Gelöscht wird der Spotify-Zwischenspeicher mit zuletzt gehörten Songs und Bildern.\n\nWas passieren kann:\n• Heruntergeladene Playlists und Podcasts (Offline-Modus) können betroffen sein und müssen dann neu heruntergeladen werden.\n• Songs werden beim nächsten Abspielen neu aus dem Internet geladen – das braucht Datenvolumen.\n• Schließe Spotify vorher, sonst werden Dateien übersprungen.\n• Den Speicherplatz für den Zwischenspeicher kannst du auch direkt in Spotify unter Einstellungen → Speicher begrenzen."),
        };
        static List<CleanCategory> WithNotes(List<CleanCategory> l)
        {
            foreach (var c in l)
            {
                if (Notes.TryGetValue(c.Key, out var n)) { c.Risk = n.risk; c.Info = n.info; }
                else if (c.Group == "Browser") { c.Risk = 1; c.Info = BrowserInfo; }
                // Riskante Bereiche nie automatisch ankreuzen
                if (c.Risk >= 2) c.DefaultOn = false;
            }
            return l;
        }

        public static List<CleanCategory> Categories()
        {
            if (Demo) return WithNotes(DemoCategories());
            var l = new List<CleanCategory>();
            CleanCategory C(string key, string name, string desc, string group, bool on, bool adv = false) { var c = new CleanCategory { Key = key, Name = name, Desc = desc, Group = group, DefaultOn = on, Advanced = adv }; l.Add(c); return c; }

            var t = C("temp", "Temporäre Dateien", "Reste von Installationen und Programmen (älter als 1 Tag)", AppInfo.OsName, true);
            t.Targets.Add((Path.GetTempPath(), "*", true, 24));
            if (AppInfo.IsWindows)
            {
                C("wintemp", "Temporäre Windows-Dateien", "Der Temp-Ordner von Windows selbst", "Windows", true).Targets.Add((Path.Combine(Win, "Temp"), "*", true, 24));
                C("wu", "Windows-Update-Reste", "Bereits installierte Update-Downloads", "Windows", true).Targets.Add((Path.Combine(Win, @"SoftwareDistribution\Download"), "*", true, 24));
                C("do", "Übermittlungsoptimierung", "Update-Dateien, die Windows mit anderen PCs teilt", "Windows", true)
                    .Targets.Add((Path.Combine(Win, @"ServiceProfiles\NetworkService\AppData\Local\Microsoft\Windows\DeliveryOptimization\Cache"), "*", true, 0));
                var wer = C("wer", "Fehlerberichte und Absturzabbilder", "Berichte, die Windows nach Abstürzen anlegt", "Windows", true);
                wer.Targets.Add((Path.Combine(ProgData, @"Microsoft\Windows\WER\ReportArchive"), "*", true, 0));
                wer.Targets.Add((Path.Combine(ProgData, @"Microsoft\Windows\WER\ReportQueue"), "*", true, 0));
                wer.Targets.Add((Path.Combine(Local, "CrashDumps"), "*", true, 0));
                wer.Targets.Add((Path.Combine(Win, "Minidump"), "*.dmp", false, 0));
                wer.Targets.Add((Win, "MEMORY.DMP", false, 0));
                var logs = C("logs", "Windows-Protokolle", "Installations- und Wartungsprotokolle (CBS, DISM)", "Windows", false, true);
                logs.Targets.Add((Path.Combine(Win, @"Logs\CBS"), "*.log", false, 24)); logs.Targets.Add((Path.Combine(Win, @"Logs\CBS"), "*.cab", false, 0));
                logs.Targets.Add((Path.Combine(Win, @"Logs\DISM"), "*.log", false, 24));
                C("thumbs", "Miniaturansichten", "Vorschaubilder im Explorer – werden bei Bedarf neu erstellt", "Windows", false, true)
                    .Targets.Add((Path.Combine(Local, @"Microsoft\Windows\Explorer"), "thumbcache_*.db", false, 0));
                var shader = C("shader", "Grafik-Shader-Cache", "Wird von Spielen neu erstellt – kann danach kurz ruckeln", "Windows", false, true);
                shader.Targets.Add((Path.Combine(Local, "D3DSCache"), "*", true, 0));
                shader.Targets.Add((Path.Combine(Local, @"NVIDIA\DXCache"), "*", true, 0)); shader.Targets.Add((Path.Combine(Local, @"NVIDIA\GLCache"), "*", true, 0));
                shader.Targets.Add((Path.Combine(Local, @"AMD\DxCache"), "*", true, 0)); shader.Targets.Add((Path.Combine(Local, @"AMD\DxcCache"), "*", true, 0));
                var bin = C("bin", "Papierkorb", "Gelöschte Dateien endgültig entfernen", "Windows", false);
                bin.CustomSize = RecycleBinSize; bin.CustomClean = EmptyRecycleBin;

                // Browser: nur Caches, keine Verläufe, Passwörter oder Cookies
                Chromium(C, "chrome", "Google Chrome", Path.Combine(Local, @"Google\Chrome\User Data"));
                Chromium(C, "edge", "Microsoft Edge", Path.Combine(Local, @"Microsoft\Edge\User Data"));
                Chromium(C, "brave", "Brave", Path.Combine(Local, @"BraveSoftware\Brave-Browser\User Data"));
                Chromium(C, "vivaldi", "Vivaldi", Path.Combine(Local, @"Vivaldi\User Data"));
                Chromium(C, "opera", "Opera", Path.Combine(Roaming, @"Opera Software\Opera Stable"), single: true);
                Chromium(C, "operagx", "Opera GX", Path.Combine(Roaming, @"Opera Software\Opera GX Stable"), single: true);
                var ff = Path.Combine(Local, @"Mozilla\Firefox\Profiles");
                if (Directory.Exists(ff))
                {
                    var c = C("firefox", "Firefox – Zwischenspeicher", "Gespeicherte Webseiten-Teile (Verlauf und Anmeldungen bleiben)", "Browser", true);
                    foreach (var p in SafeDirs(ff)) { c.Targets.Add((Path.Combine(p, "cache2"), "*", true, 0)); c.Targets.Add((Path.Combine(p, "startupCache"), "*", true, 0)); }
                }
                foreach (var (key, name, dir) in new[] { ("discord", "Discord", Path.Combine(Roaming, "discord")), ("teams", "Microsoft Teams (klassisch)", Path.Combine(Roaming, @"Microsoft\Teams")), ("spotify", "Spotify", Path.Combine(Local, @"Spotify\Data")) })
                {
                    if (!Directory.Exists(dir)) continue;
                    var c = C(key, name + " – Zwischenspeicher", "Wird beim nächsten Start neu geladen", "Programme", false);
                    if (key == "spotify") c.Targets.Add((dir, "*", true, 0));
                    else foreach (var sub in new[] { "Cache", "Code Cache", "GPUCache" }) c.Targets.Add((Path.Combine(dir, sub), "*", true, 0));
                }
            }
            else UnixCategories(C);
            return WithNotes(l);
        }

        /// <summary>Linux und macOS: nur Zwischenspeicher und Papierkorb im eigenen Benutzerordner.</summary>
        static void UnixCategories(Func<string, string, string, string, bool, bool, CleanCategory> C)
        {
            string home = Environment.GetFolderPath(Environment.SpecialFolder.Personal);
            bool mac = AppInfo.IsMac;
            string cache = mac ? Path.Combine(home, "Library/Caches") : (Environment.GetEnvironmentVariable("XDG_CACHE_HOME") ?? Path.Combine(home, ".cache"));
            string sys = AppInfo.OsName;
            if (mac)
            {
                C("maclogs", "Programm-Protokolle", "Alte Protokolldateien von Programmen (älter als 7 Tage)", sys, true, true).Targets.Add((Path.Combine(home, "Library/Logs"), "*.log", true, 24 * 7));
                var bin = C("bin", "Papierkorb", "Gelöschte Dateien endgültig entfernen", sys, false, false);
                bin.Targets.Add((Path.Combine(home, ".Trash"), "*", true, 0));
            }
            else
            {
                C("thumbs", "Miniaturansichten", "Vorschaubilder des Dateimanagers – werden bei Bedarf neu erstellt", sys, false, true).Targets.Add((Path.Combine(cache, "thumbnails"), "*", true, 0));
                var bin = C("bin", "Papierkorb", "Gelöschte Dateien endgültig entfernen", sys, false, false);
                string trash = Path.Combine(Environment.GetEnvironmentVariable("XDG_DATA_HOME") ?? Path.Combine(home, ".local/share"), "Trash");
                bin.Targets.Add((Path.Combine(trash, "files"), "*", true, 0)); bin.Targets.Add((Path.Combine(trash, "info"), "*", true, 0));
            }
            // Browser: nur Caches
            void Chrome(string key, string name, string dir)
            {
                if (!Directory.Exists(dir)) return;
                var c = C(key, name + " – Zwischenspeicher", "Gespeicherte Webseiten-Teile (Verlauf, Passwörter und Anmeldungen bleiben)", "Browser", true, false);
                foreach (var p in SafeDirs(dir).Where(d => { var n = Path.GetFileName(d); return n == "Default" || n.StartsWith("Profile "); }))
                    foreach (var sub in new[] { "Cache/Cache_Data", "Cache", "Code Cache", "GPUCache" }) c.Targets.Add((Path.Combine(p, sub), "*", true, 0));
            }
            if (mac)
            {
                Chrome("chrome", "Google Chrome", Path.Combine(cache, "Google/Chrome"));
                Chrome("edge", "Microsoft Edge", Path.Combine(cache, "Microsoft Edge"));
                Chrome("brave", "Brave", Path.Combine(cache, "BraveSoftware/Brave-Browser"));
            }
            else
            {
                Chrome("chrome", "Google Chrome", Path.Combine(cache, "google-chrome"));
                Chrome("chromium", "Chromium", Path.Combine(cache, "chromium"));
                Chrome("edge", "Microsoft Edge", Path.Combine(cache, "microsoft-edge"));
                Chrome("brave", "Brave", Path.Combine(cache, "BraveSoftware/Brave-Browser"));
            }
            var ff = mac ? Path.Combine(cache, "Firefox/Profiles") : Path.Combine(cache, "mozilla/firefox");
            if (Directory.Exists(ff))
            {
                var c = C("firefox", "Firefox – Zwischenspeicher", "Gespeicherte Webseiten-Teile (Verlauf und Anmeldungen bleiben)", "Browser", true, false);
                foreach (var p in SafeDirs(ff)) { c.Targets.Add((Path.Combine(p, "cache2"), "*", true, 0)); c.Targets.Add((Path.Combine(p, "startupCache"), "*", true, 0)); }
            }
            // Entwickler-Caches (werden bei Bedarf neu geladen)
            foreach (var (key, name, dir) in new[] { ("pip", "Python (pip)", Path.Combine(cache, mac ? "pip" : "pip")), ("npm", "Node.js (npm)", Path.Combine(home, ".npm/_cacache")), ("yarn", "Yarn", Path.Combine(cache, "yarn")) })
            {
                if (!Directory.Exists(dir)) continue;
                C(key, name + " – Zwischenspeicher", "Heruntergeladene Pakete – werden bei Bedarf neu geladen", "Programme", false, true).Targets.Add((dir, "*", true, 0));
            }
        }

        static void Chromium(Func<string, string, string, string, bool, bool, CleanCategory> C, string key, string name, string root, bool single = false)
        {
            if (!Directory.Exists(root)) return;
            var c = C(key, name + " – Zwischenspeicher", "Gespeicherte Webseiten-Teile (Verlauf, Passwörter und Anmeldungen bleiben)", "Browser", true, false);
            var profiles = single ? new List<string> { root } : SafeDirs(root).Where(d => { var n = Path.GetFileName(d); return n == "Default" || n.StartsWith("Profile ") || n == "Guest Profile"; }).ToList();
            foreach (var p in profiles)
                foreach (var sub in new[] { @"Cache\Cache_Data", "Cache", "Code Cache", "GPUCache", @"Service Worker\CacheStorage", @"Service Worker\ScriptCache" })
                    c.Targets.Add((Path.Combine(p, sub), "*", true, 0));
            if (!single) c.Targets.Add((Path.Combine(root, "ShaderCache"), "*", true, 0));
        }

        static List<string> SafeDirs(string d) { try { return Directory.GetDirectories(d).ToList(); } catch { return new List<string>(); } }

        // ---------------- Durchsuchen und Löschen ----------------
        /// <summary>Alle Dateien eines Ziels, ohne Verknüpfungen/Junctions zu folgen.</summary>
        static IEnumerable<FileInfo> Files((string dir, string pattern, bool recursive, double minAgeHours) t)
        {
            if (!Directory.Exists(t.dir)) yield break;
            var cutoff = DateTime.Now.AddHours(-t.minAgeHours);
            var stack = new Stack<DirectoryInfo>(); stack.Push(new DirectoryInfo(t.dir));
            while (stack.Count > 0)
            {
                var d = stack.Pop();
                FileInfo[] files = null; DirectoryInfo[] subs = null;
                try { files = d.GetFiles(t.pattern); } catch { }
                if (files != null)
                    foreach (var f in files)
                    {
                        if ((f.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                        if (t.minAgeHours > 0 && f.LastWriteTime > cutoff && f.LastAccessTime > cutoff) continue;
                        yield return f;
                    }
                if (!t.recursive) continue;
                try { subs = d.GetDirectories(); } catch { }
                if (subs != null) foreach (var s in subs) if ((s.Attributes & FileAttributes.ReparsePoint) == 0) stack.Push(s);
            }
        }

        public static void Scan(CleanCategory c, CancellationToken ct)
        {
            if (Demo) { DemoScan(c); return; }
            long size = 0; int n = 0;
            if (c.CustomSize != null) { try { size = c.CustomSize(); } catch { } }
            else
            {
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var t in c.Targets)
                    foreach (var f in Files(t))
                    {
                        ct.ThrowIfCancellationRequested();
                        if (!seen.Add(f.FullName)) continue;
                        try { size += f.Length; n++; } catch { }
                    }
            }
            c.Size = size; c.Files = n; c.Scanned = true;
        }

        public static void Clean(CleanCategory c, CancellationToken ct)
        {
            c.Freed = 0; c.Failed = 0;
            if (Demo) { Thread.Sleep(250); c.Freed = (long)(c.Size * 0.94); c.Failed = c.Files - (int)(c.Files * 0.94); return; }
            if (c.CustomClean != null) { try { c.Freed = c.CustomClean(); } catch (Exception ex) { Log.Write("Aufräumen " + c.Key + ": " + ex.Message); } return; }
            foreach (var t in c.Targets)
            {
                foreach (var f in Files(t).ToList())
                {
                    ct.ThrowIfCancellationRequested();
                    try
                    {
                        long len = f.Length;
                        if ((f.Attributes & FileAttributes.ReadOnly) != 0) f.Attributes &= ~FileAttributes.ReadOnly;
                        f.Delete(); c.Freed += len;
                    }
                    catch { c.Failed++; } // in Benutzung – wird übersprungen
                }
                if (t.recursive) RemoveEmptyDirs(t.dir, true);
            }
            Log.Write("Aufräumen " + c.Key + ": " + c.Freed / 1048576 + " MB entfernt, " + c.Failed + " Dateien in Benutzung");
        }

        static void RemoveEmptyDirs(string dir, bool isRoot)
        {
            try
            {
                var di = new DirectoryInfo(dir);
                if (!di.Exists || (di.Attributes & FileAttributes.ReparsePoint) != 0) return;
                foreach (var s in di.GetDirectories()) RemoveEmptyDirs(s.FullName, false);
                if (!isRoot && !di.EnumerateFileSystemInfos().Any()) di.Delete();
            }
            catch { }
        }

        // ---------------- Papierkorb ----------------
        // shellapi.h packt die Struktur unter 32 Bit auf 1 Byte, unter 64 Bit (x64, ARM64) auf 8 Byte
        [StructLayout(LayoutKind.Sequential, Pack = 1)] struct SHQUERYRBINFO32 { public int cbSize; public long i64Size; public long i64NumItems; }
        [StructLayout(LayoutKind.Sequential, Pack = 8)] struct SHQUERYRBINFO64 { public int cbSize; public long i64Size; public long i64NumItems; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHQueryRecycleBinW")] static extern int SHQueryRecycleBin32(string root, ref SHQUERYRBINFO32 info);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHQueryRecycleBinW")] static extern int SHQueryRecycleBin64(string root, ref SHQUERYRBINFO64 info);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHEmptyRecycleBin(IntPtr hwnd, string root, int flags);
        public static long RecycleBinSize()
        {
            if (IntPtr.Size == 8)
            {
                var i = new SHQUERYRBINFO64 { cbSize = Marshal.SizeOf(typeof(SHQUERYRBINFO64)) };
                return SHQueryRecycleBin64(null, ref i) == 0 ? i.i64Size : 0;
            }
            var j = new SHQUERYRBINFO32 { cbSize = Marshal.SizeOf(typeof(SHQUERYRBINFO32)) };
            return SHQueryRecycleBin32(null, ref j) == 0 ? j.i64Size : 0;
        }
        public static long EmptyRecycleBin()
        {
            long before = RecycleBinSize();
            SHEmptyRecycleBin(IntPtr.Zero, null, 0x1 | 0x2 | 0x4); // keine Rückfrage, kein Fortschritt, kein Ton
            return before - RecycleBinSize();
        }

        /// <summary>Windows.old (alte Windows-Version nach einem großen Update) – nur Hinweis, Entfernen über die Datenträgerbereinigung.</summary>
        public static bool HasWindowsOld => AppInfo.IsWindows && Directory.Exists(Path.Combine(Path.GetPathRoot(Win), "Windows.old"));

        // ---------------- Demo ----------------
        public static List<CleanCategory> DemoCategories()
        {
            var l = new List<CleanCategory>();
            void C(string key, string name, string desc, string group, bool on, bool adv = false) => l.Add(new CleanCategory { Key = key, Name = name, Desc = desc, Group = group, DefaultOn = on, Advanced = adv });
            C("temp", "Temporäre Dateien", "Reste von Installationen und Programmen (älter als 1 Tag)", "Windows", true);
            C("wintemp", "Temporäre Windows-Dateien", "Der Temp-Ordner von Windows selbst", "Windows", true);
            C("wu", "Windows-Update-Reste", "Bereits installierte Update-Downloads", "Windows", true);
            C("do", "Übermittlungsoptimierung", "Update-Dateien, die Windows mit anderen PCs teilt", "Windows", true);
            C("wer", "Fehlerberichte und Absturzabbilder", "Berichte, die Windows nach Abstürzen anlegt", "Windows", true);
            C("logs", "Windows-Protokolle", "Installations- und Wartungsprotokolle (CBS, DISM)", "Windows", false, true);
            C("thumbs", "Miniaturansichten", "Vorschaubilder im Explorer – werden bei Bedarf neu erstellt", "Windows", false, true);
            C("shader", "Grafik-Shader-Cache", "Wird von Spielen neu erstellt – kann danach kurz ruckeln", "Windows", false, true);
            C("bin", "Papierkorb", "Gelöschte Dateien endgültig entfernen", "Windows", false);
            C("chrome", "Google Chrome – Zwischenspeicher", "Gespeicherte Webseiten-Teile (Verlauf, Passwörter und Anmeldungen bleiben)", "Browser", true);
            C("edge", "Microsoft Edge – Zwischenspeicher", "Gespeicherte Webseiten-Teile (Verlauf, Passwörter und Anmeldungen bleiben)", "Browser", true);
            C("firefox", "Firefox – Zwischenspeicher", "Gespeicherte Webseiten-Teile (Verlauf und Anmeldungen bleiben)", "Browser", true);
            C("discord", "Discord – Zwischenspeicher", "Wird beim nächsten Start neu geladen", "Programme", false);
            C("spotify", "Spotify – Zwischenspeicher", "Wird beim nächsten Start neu geladen", "Programme", false);
            return l;
        }
        static void DemoScan(CleanCategory c)
        {
            Thread.Sleep(120);
            var sizes = new Dictionary<string, (long mb, int n)>
            {
                ["temp"] = (1840, 4211), ["wintemp"] = (412, 388), ["wu"] = (2930, 162), ["do"] = (1120, 41), ["wer"] = (845, 23), ["logs"] = (318, 57),
                ["thumbs"] = (96, 9), ["shader"] = (1460, 2290), ["bin"] = (3870, 0), ["chrome"] = (1210, 8734), ["edge"] = (486, 3102), ["firefox"] = (702, 5410), ["discord"] = (233, 912), ["spotify"] = (4100, 1259),
            };
            var v = sizes.TryGetValue(c.Key, out var x) ? x : (10, 10);
            c.Size = v.mb * 1048576L + 123456; c.Files = v.n; c.Scanned = true;
        }
    }
}
