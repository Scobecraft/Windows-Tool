using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using Corenook.Core;

namespace Corenook.Tools
{
    public enum ProcTrust { Windows, Known, Signed, Unsigned, Suspicious, Hidden }

    public class ProcGroup
    {
        public string Name, Path, Title, Explain, Publisher;
        public List<int> Pids = new List<int>();
        public long Memory;
        public ProcTrust Trust;
        public bool System;     // Windows-Kernbestandteil – nicht beenden
    }

    /// <summary>Laufende Prozesse erklären: was ist das, woher kommt es, ist es signiert?</summary>
    public static class ProcExplain
    {
        // Name (ohne .exe, klein) → (Titel, Erklärung, Windows-Kern?)
        static readonly Dictionary<string, (string t, string e, bool core)> Db = new Dictionary<string, (string, string, bool)>(StringComparer.OrdinalIgnoreCase)
        {
            ["system"] = ("Windows-Kernel", "Der Kern von Windows. Läuft immer.", true),
            ["registry"] = ("Registry-Speicher", "Hält die Windows-Registry im Arbeitsspeicher.", true),
            ["smss"] = ("Sitzungs-Manager", "Startet beim Hochfahren die Windows-Sitzungen.", true),
            ["csrss"] = ("Client/Server-Laufzeit", "Grundlegender Windows-Dienst für Fenster und Konsolen.", true),
            ["wininit"] = ("Windows-Start", "Startet beim Hochfahren wichtige Systemdienste.", true),
            ["winlogon"] = ("Windows-Anmeldung", "Zuständig für Anmelden, Abmelden und Sperrbildschirm.", true),
            ["services"] = ("Dienststeuerung", "Startet und verwaltet alle Windows-Dienste.", true),
            ["lsass"] = ("Sicherheits-Authentifizierung", "Prüft Passwörter und Anmeldungen. Wichtig für die Sicherheit.", true),
            ["svchost"] = ("Dienst-Host", "Sammelprozess, in dem viele Windows-Dienste laufen. Dass er mehrfach läuft, ist normal.", true),
            ["dwm"] = ("Desktop-Fenster-Manager", "Zeichnet Fenster, Transparenz und Animationen auf den Bildschirm.", true),
            ["explorer"] = ("Windows-Explorer", "Taskleiste, Startmenü und Datei-Explorer.", true),
            ["fontdrvhost"] = ("Schriftarten-Treiber", "Stellt Schriftarten sicher bereit.", true),
            ["sihost"] = ("Shell-Infrastruktur", "Steuert Teile der Benutzeroberfläche, z. B. Info-Center.", true),
            ["taskhostw"] = ("Aufgaben-Host", "Führt geplante Aufgaben und Hintergrund-Tätigkeiten aus.", true),
            ["runtimebroker"] = ("Laufzeit-Vermittler", "Prüft Berechtigungen von Store-Apps (z. B. Kamera, Standort).", true),
            ["searchhost"] = ("Windows-Suche (Oberfläche)", "Das Suchfeld in der Taskleiste.", true),
            ["searchindexer"] = ("Suchindex", "Indiziert Dateien, damit die Suche schnell ist.", true),
            ["searchapp"] = ("Windows-Suche", "Das Suchfeld in der Taskleiste.", true),
            ["startmenuexperiencehost"] = ("Startmenü", "Zeigt das Startmenü an.", true),
            ["shellexperiencehost"] = ("Shell-Oberfläche", "Uhr, Kalender und Benachrichtigungen in der Taskleiste.", true),
            ["textinputhost"] = ("Texteingabe", "Bildschirmtastatur, Emoji-Auswahl und Eingabehilfen.", true),
            ["ctfmon"] = ("Eingabe-Dienst", "Tastaturlayouts, Spracheingabe und Handschrift.", true),
            ["conhost"] = ("Konsolenfenster-Host", "Gehört zu Befehlszeilen-Programmen.", true),
            ["dllhost"] = ("COM-Ersatzprozess", "Führt Programmteile (z. B. Vorschaubilder) getrennt aus.", true),
            ["wmiprvse"] = ("WMI-Anbieter", "Liefert Systeminformationen an Programme (auch an Corenook).", true),
            ["spoolsv"] = ("Druckwarteschlange", "Verwaltet Druckaufträge.", true),
            ["audiodg"] = ("Audio-Verarbeitung", "Verarbeitet Ton und Klangeffekte.", true),
            ["msmpeng"] = ("Microsoft Defender", "Der Virenscanner von Windows.", true),
            ["nissrv"] = ("Defender-Netzwerkschutz", "Teil von Microsoft Defender.", true),
            ["securityhealthservice"] = ("Windows-Sicherheit", "Überwacht den Schutzstatus.", true),
            ["securityhealthsystray"] = ("Windows-Sicherheit (Symbol)", "Das Schild-Symbol im Infobereich.", true),
            ["smartscreen"] = ("SmartScreen", "Warnt vor gefährlichen Downloads und Webseiten.", true),
            ["lsaiso"] = ("Credential Guard", "Geschützter Speicher für Anmeldedaten.", true),
            ["memory compression"] = ("Speicherkomprimierung", "Komprimiert selten genutzten Arbeitsspeicher, damit mehr frei bleibt.", true),
            ["secure system"] = ("Sicherer Kernel", "Virtualisierungsbasierte Sicherheit.", true),
            ["system idle process"] = ("Leerlauf", "Zeigt an, wie viel die CPU gerade nichts tut.", true),
            ["idle"] = ("Leerlauf", "Zeigt an, wie viel die CPU gerade nichts tut.", true),
            ["wudfhost"] = ("Treiber-Host", "Führt bestimmte Gerätetreiber sicher aus.", true),
            ["dashost"] = ("Geräte-Zuordnung", "Verbindet Geräte wie Bluetooth und Drucker.", true),
            ["lockapp"] = ("Sperrbildschirm", "Der Windows-Sperrbildschirm.", true),
            ["applicationframehost"] = ("App-Fensterrahmen", "Rahmen für Apps aus dem Microsoft Store.", true),
            ["systemsettings"] = ("Einstellungen", "Die Windows-Einstellungen-App.", true),
            ["widgets"] = ("Widgets", "Wetter, News und Co. in der Taskleiste.", false),
            ["phoneexperiencehost"] = ("Smartphone-Link", "Verbindet dein Handy mit dem PC.", false),
            ["msedge"] = ("Microsoft Edge", "Webbrowser. Viele Einträge sind normal – jeder Tab läuft getrennt.", false),
            ["msedgewebview2"] = ("Edge WebView2", "Webansicht, die viele Programme (z. B. Teams, Widgets) nutzen.", false),
            ["chrome"] = ("Google Chrome", "Webbrowser. Viele Einträge sind normal – jeder Tab läuft getrennt.", false),
            ["firefox"] = ("Mozilla Firefox", "Webbrowser.", false),
            ["opera"] = ("Opera", "Webbrowser.", false),
            ["brave"] = ("Brave", "Webbrowser.", false),
            ["discord"] = ("Discord", "Chat- und Sprachprogramm.", false),
            ["steam"] = ("Steam", "Spiele-Plattform von Valve.", false),
            ["steamwebhelper"] = ("Steam (Oberfläche)", "Zeigt die Steam-Oberfläche an.", false),
            ["epicgameslauncher"] = ("Epic Games Launcher", "Spiele-Plattform von Epic.", false),
            ["spotify"] = ("Spotify", "Musik-Streaming.", false),
            ["onedrive"] = ("OneDrive", "Cloud-Speicher von Microsoft, gleicht Dateien ab.", false),
            ["teams"] = ("Microsoft Teams", "Chat und Videokonferenzen.", false),
            ["ms-teams"] = ("Microsoft Teams", "Chat und Videokonferenzen.", false),
            ["outlook"] = ("Outlook", "E-Mail-Programm.", false),
            ["winword"] = ("Word", "Textverarbeitung.", false),
            ["excel"] = ("Excel", "Tabellenkalkulation.", false),
            ["nvcontainer"] = ("NVIDIA Container", "Hilfsdienst des NVIDIA-Treibers.", false),
            ["nvdisplay.container"] = ("NVIDIA Display Container", "Hilfsdienst des NVIDIA-Treibers (Systemsteuerung).", false),
            ["radeonsoftware"] = ("AMD Software", "Oberfläche des AMD-Grafiktreibers.", false),
            ["rtkauduservice64"] = ("Realtek Audio", "Hilfsdienst des Realtek-Soundtreibers.", false),
            ["corenook"] = ("Corenook", "Dieses Programm.", false),
        };

        public static List<ProcGroup> List()
        {
            if (AppInfo.Fake) return Demo();
            var groups = new Dictionary<string, ProcGroup>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in Process.GetProcesses())
                using (p)
                {
                    string name; long mem = 0; string path = null;
                    try { name = p.ProcessName; } catch { continue; }
                    try { mem = p.WorkingSet64; } catch { }
                    if (p.Id > 4) path = PathOf(p.Id);
                    string key = name + "|" + (path ?? "");
                    if (!groups.TryGetValue(key, out var g)) groups[key] = g = new ProcGroup { Name = name, Path = path };
                    g.Pids.Add(p.Id); g.Memory += mem;
                }
            var list = groups.Values.ToList();
            foreach (var g in list) Classify(g);
            return list;
        }

        static void Classify(ProcGroup g)
        {
            var win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            Db.TryGetValue(g.Name, out var info);
            g.Title = info.t ?? g.Name; g.Explain = info.e;
            bool inWindows = g.Path != null && g.Path.StartsWith(win + "\\", StringComparison.OrdinalIgnoreCase);
            if (g.Path == null)
            {
                g.Trust = info.t != null ? ProcTrust.Windows : ProcTrust.Hidden;
                g.System = info.core || g.Pids.Any(pid => pid <= 4);
                if (g.Explain == null) g.Explain = "Geschützter Prozess – Windows gibt keinen Pfad heraus. Meist ein System- oder Sicherheitsdienst.";
                return;
            }
            if (inWindows && (info.core || info.t == null))
            {
                g.Trust = ProcTrust.Windows; g.System = info.core;
                if (g.Explain == null) g.Explain = "Liegt im Windows-Ordner und gehört damit zu Windows (der Ordner ist schreibgeschützt).";
                return;
            }
            g.Publisher = Signer(g.Path);
            if (info.t != null && g.Publisher != null) { g.Trust = ProcTrust.Known; return; }
            if (g.Publisher != null) { g.Trust = ProcTrust.Signed; if (g.Explain == null) g.Explain = "Unbekanntes Programm, aber digital signiert von „" + g.Publisher + "“."; return; }
            var lower = g.Path.ToLowerInvariant();
            bool risky = lower.Contains("\\appdata\\local\\temp\\") || lower.Contains("\\downloads\\") || lower.Contains("\\appdata\\roaming\\") && !lower.Contains("\\microsoft\\") || lower.Contains("\\programdata\\") && Path.GetDirectoryName(lower).TrimEnd('\\').Count(c => c == '\\') <= 2;
            g.Trust = risky ? ProcTrust.Suspicious : ProcTrust.Unsigned;
            if (g.Explain == null) g.Explain = risky
                ? "Nicht signiert und läuft aus einem ungewöhnlichen Ordner. Kennst du das Programm nicht, lass es mit Microsoft Defender prüfen."
                : "Nicht digital signiert. Das ist bei kleinen oder selbst geschriebenen Programmen normal – kennst du es nicht, prüfe den Ordner.";
        }

        // ---------- Pfad und Signatur ----------
        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(int access, bool inherit, int pid);
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder name, ref int size);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        public static string PathOf(int pid)
        {
            var h = OpenProcess(0x1000, false, pid); // PROCESS_QUERY_LIMITED_INFORMATION
            if (h == IntPtr.Zero) return null;
            try { var sb = new StringBuilder(1024); int n = sb.Capacity; return QueryFullProcessImageName(h, 0, sb, ref n) ? sb.ToString() : null; }
            finally { CloseHandle(h); }
        }

        static readonly Dictionary<string, string> signerCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        /// <summary>Herausgeber einer gültig signierten Datei, sonst null (nur eingebettete Signaturen).</summary>
        public static string Signer(string path)
        {
            lock (signerCache) if (signerCache.TryGetValue(path, out var c)) return c;
            string res = null;
            try { if (Verify(path)) res = PublisherOf(path); } catch { }
            lock (signerCache) signerCache[path] = res;
            return res;
        }
        static string PublisherOf(string path)
        {
            try
            {
                var cert = System.Security.Cryptography.X509Certificates.X509Certificate.CreateFromSignedFile(path);
                var subj = cert.Subject;
                string Part(string k) { var i = subj.IndexOf(k + "=", StringComparison.Ordinal); if (i < 0) return null; i += k.Length + 1; if (i < subj.Length && subj[i] == '"') { var e = subj.IndexOf('"', i + 1); return subj.Substring(i + 1, e - i - 1); } var j = subj.IndexOf(',', i); return (j < 0 ? subj.Substring(i) : subj.Substring(i, j - i)).Trim(); }
                return Part("O") ?? Part("CN") ?? subj;
            }
            catch { return "unbekannt"; }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct WINTRUST_FILE_INFO { public int cbStruct; public string pcwszFilePath; public IntPtr hFile; public IntPtr pgKnownSubject; }
        [StructLayout(LayoutKind.Sequential)]
        struct WINTRUST_DATA
        {
            public int cbStruct; public IntPtr pPolicyCallbackData, pSIPClientData; public int dwUIChoice, fdwRevocationChecks, dwUnionChoice;
            public IntPtr pFile; public int dwStateAction; public IntPtr hWVTStateData, pwszURLReference; public int dwProvFlags, dwUIContext; public IntPtr pSignatureSettings;
        }
        [DllImport("wintrust.dll", CharSet = CharSet.Unicode)] static extern int WinVerifyTrust(IntPtr hwnd, ref Guid action, ref WINTRUST_DATA data);
        [MethodImpl(MethodImplOptions.NoInlining)]
        static bool Verify(string path)
        {
            var action = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE"); // WINTRUST_ACTION_GENERIC_VERIFY_V2
            var fi = new WINTRUST_FILE_INFO { cbStruct = Marshal.SizeOf(typeof(WINTRUST_FILE_INFO)), pcwszFilePath = path };
            var pFi = Marshal.AllocHGlobal(fi.cbStruct);
            try
            {
                Marshal.StructureToPtr(fi, pFi, false);
                var d = new WINTRUST_DATA { cbStruct = Marshal.SizeOf(typeof(WINTRUST_DATA)), dwUIChoice = 2, fdwRevocationChecks = 0, dwUnionChoice = 1, pFile = pFi, dwStateAction = 1, dwProvFlags = 0x1000 /* nur Cache, kein Netz */ };
                int r = WinVerifyTrust(IntPtr.Zero, ref action, ref d);
                d.dwStateAction = 2; WinVerifyTrust(IntPtr.Zero, ref action, ref d); // aufräumen
                return r == 0;
            }
            finally { Marshal.DestroyStructure(pFi, typeof(WINTRUST_FILE_INFO)); Marshal.FreeHGlobal(pFi); }
        }

        public static string Kill(IEnumerable<int> pids)
        {
            if (AppInfo.Fake) return null;
            var errs = new List<string>();
            foreach (var pid in pids)
                try { using (var p = Process.GetProcessById(pid)) { p.Kill(); p.WaitForExit(3000); } }
                catch (ArgumentException) { }
                catch (Exception ex) { errs.Add(ex.Message); }
            return errs.Count == 0 ? null : string.Join(" ", errs.Distinct());
        }

        static List<ProcGroup> Demo()
        {
            ProcGroup G(string n, string path, long mb, int count, string pub = null, ProcTrust? t = null)
            {
                var g = new ProcGroup { Name = n, Path = path, Memory = mb * 1024 * 1024 };
                for (int i = 0; i < count; i++) g.Pids.Add(1000 + n.Length * 37 + i);
                Db.TryGetValue(n, out var info); g.Title = info.t ?? n; g.Explain = info.e; g.Publisher = pub; g.System = info.core;
                g.Trust = t ?? (info.core ? ProcTrust.Windows : info.t != null ? ProcTrust.Known : pub != null ? ProcTrust.Signed : ProcTrust.Unsigned);
                if (g.Explain == null) g.Explain = g.Trust == ProcTrust.Signed ? "Unbekanntes Programm, aber digital signiert von „" + pub + "“." : g.Trust == ProcTrust.Suspicious ? "Nicht signiert und läuft aus einem ungewöhnlichen Ordner. Kennst du das Programm nicht, lass es mit Microsoft Defender prüfen." : "Nicht digital signiert. Das ist bei kleinen oder selbst geschriebenen Programmen normal – kennst du es nicht, prüfe den Ordner.";
                return g;
            }
            return new List<ProcGroup>
            {
                G("chrome", @"C:\Program Files\Google\Chrome\Application\chrome.exe", 1480, 23, "Google LLC"),
                G("svchost", @"C:\Windows\System32\svchost.exe", 610, 74),
                G("Discord", @"C:\Users\Max\AppData\Local\Discord\app-1.0.9172\Discord.exe", 420, 6, "Discord Inc."),
                G("explorer", @"C:\Windows\explorer.exe", 180, 1),
                G("steamwebhelper", @"C:\Program Files (x86)\Steam\bin\cef\cef.win7x64\steamwebhelper.exe", 350, 7, "Valve Corp."),
                G("MsMpEng", null, 240, 1, null, ProcTrust.Windows),
                G("dwm", @"C:\Windows\System32\dwm.exe", 160, 1),
                G("Spotify", @"C:\Users\Max\AppData\Roaming\Spotify\Spotify.exe", 310, 5, "Spotify AB"),
                G("Corenook", @"C:\Program Files\Corenook\Corenook.exe", 95, 1, "Scobecraft"),
                G("updater_x64", @"C:\Users\Max\AppData\Local\Temp\upd4711\updater_x64.exe", 22, 1, null, ProcTrust.Suspicious),
                G("PowerToys", @"C:\Program Files\PowerToys\PowerToys.exe", 85, 1, "Microsoft Corporation"),
                G("RtkAudUService64", @"C:\Windows\System32\RtkAudUService64.exe", 12, 1, "Realtek Semiconductor Corp.", ProcTrust.Known),
                G("lsass", @"C:\Windows\System32\lsass.exe", 28, 1),
                G("csrss", null, 6, 2, null, ProcTrust.Windows),
                G("mytool", @"D:\Tools\mytool.exe", 14, 1),
            };
        }
    }

    public class LockInfo { public int Pid; public string Name, App, Path; public bool Service; }

    /// <summary>Welche Programme halten eine Datei offen? (Windows-Neustart-Manager)</summary>
    public static class FileLocks
    {
        [StructLayout(LayoutKind.Sequential)] struct RM_UNIQUE_PROCESS { public int dwProcessId; public System.Runtime.InteropServices.ComTypes.FILETIME ProcessStartTime; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct RM_PROCESS_INFO
        {
            public RM_UNIQUE_PROCESS Process;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string strAppName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string strServiceShortName;
            public int ApplicationType; public uint AppStatus, TSSessionId; [MarshalAs(UnmanagedType.Bool)] public bool bRestartable;
        }
        [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)] static extern int RmStartSession(out uint handle, int flags, StringBuilder key);
        [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)] static extern int RmRegisterResources(uint h, uint nFiles, string[] files, uint nApps, RM_UNIQUE_PROCESS[] apps, uint nSvc, string[] svcs);
        [DllImport("rstrtmgr.dll")] static extern int RmGetList(uint h, out uint needed, ref uint count, [In, Out] RM_PROCESS_INFO[] info, ref uint reasons);
        [DllImport("rstrtmgr.dll")] static extern int RmEndSession(uint h);

        /// <summary>Datei oder Ordner (Ordner: bis zu 3000 Dateien darin) prüfen.</summary>
        public static List<LockInfo> Find(string path, out string error)
        {
            error = null;
            if (AppInfo.Fake)
                return new List<LockInfo> { new LockInfo { Pid = 4711, Name = "WINWORD", App = "Microsoft Word", Path = @"C:\Program Files\Microsoft Office\root\Office16\WINWORD.EXE" }, new LockInfo { Pid = 812, Name = "SearchIndexer", App = "Windows-Suche", Service = true } };
            var files = new List<string>();
            try
            {
                if (File.Exists(path)) files.Add(path);
                else if (Directory.Exists(path))
                {
                    var stack = new Stack<string>(); stack.Push(path);
                    while (stack.Count > 0 && files.Count < 3000)
                    {
                        var d = stack.Pop();
                        try { foreach (var f in Directory.EnumerateFiles(d)) { files.Add(f); if (files.Count >= 3000) break; } } catch { }
                        try { foreach (var s in Directory.EnumerateDirectories(d)) if ((new DirectoryInfo(s).Attributes & FileAttributes.ReparsePoint) == 0) stack.Push(s); } catch { }
                    }
                }
                else { error = "Datei oder Ordner nicht gefunden."; return new List<LockInfo>(); }
                return Query(files, out error);
            }
            catch (Exception ex) { error = ex.Message; return new List<LockInfo>(); }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static List<LockInfo> Query(List<string> files, out string error)
        {
            error = null; var res = new Dictionary<int, LockInfo>();
            if (files.Count == 0) return new List<LockInfo>();
            var key = new StringBuilder(Guid.NewGuid().ToString());
            if (RmStartSession(out uint h, 0, key) != 0) { error = "Neustart-Manager nicht verfügbar."; return new List<LockInfo>(); }
            try
            {
                for (int i = 0; i < files.Count; i += 400)
                {
                    var chunk = files.Skip(i).Take(400).ToArray();
                    int r = RmRegisterResources(h, (uint)chunk.Length, chunk, 0, null, 0, null);
                    if (r != 0) { error = "Dateien konnten nicht geprüft werden (Fehler " + r + ")."; break; }
                }
                uint needed, count = 0, reasons = 0;
                int rc = RmGetList(h, out needed, ref count, null, ref reasons);
                if (rc == 234 && needed > 0) // ERROR_MORE_DATA
                {
                    var info = new RM_PROCESS_INFO[needed]; count = needed;
                    rc = RmGetList(h, out needed, ref count, info, ref reasons);
                    if (rc == 0)
                        for (int i = 0; i < count; i++)
                        {
                            int pid = info[i].Process.dwProcessId; if (res.ContainsKey(pid)) continue;
                            string name = ""; try { using (var p = Process.GetProcessById(pid)) name = p.ProcessName; } catch { }
                            res[pid] = new LockInfo { Pid = pid, Name = name, App = info[i].strAppName, Service = !string.IsNullOrEmpty(info[i].strServiceShortName) || info[i].ApplicationType == 3, Path = ProcExplain.PathOf(pid) };
                        }
                }
                else if (rc != 0) error = "Abfrage fehlgeschlagen (Fehler " + rc + ").";
            }
            finally { RmEndSession(h); }
            return res.Values.ToList();
        }
    }
}
