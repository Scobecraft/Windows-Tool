using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using Microsoft.Win32;
using Corenook.Core;
using Corenook.SystemTools;

namespace Corenook.Tools
{
    /// <summary>Programm oder Spiel, das lange nicht benutzt wurde.</summary>
    public sealed class UnusedItem
    {
        public string Name, Kind, Path;          // Kind: „Programm“, „Steam-Spiel“, „Epic-Spiel“
        public long Size;
        public DateTime LastUsed, Installed;      // MinValue = unbekannt
        public InstalledApp App;                  // bei Programmen
        public string SteamId;                    // bei Steam-Spielen
        public bool IsGame => Kind != "Programm";
        /// <summary>Tage seit der letzten Nutzung (bzw. seit der Installation, wenn nie eine Nutzung erkannt wurde).</summary>
        public int IdleDays => (int)(DateTime.Now - (LastUsed > DateTime.MinValue ? LastUsed : Installed)).TotalDays;
    }

    /// <summary>Alles, was Corenook für die Empfehlungen „Platz freigeben“ zusammenträgt.</summary>
    public sealed class SpaceAdviceResult
    {
        public readonly List<UnusedItem> Unused = new List<UnusedItem>();
        public string DownloadsDir; public long OldDownloads; public int OldDownloadsCount; public readonly List<string> OldDownloadFiles = new List<string>();
        public long RecycleBin;
        public string SystemRoot = @"C:\"; public long Hiberfil; public bool HasBattery;
        public long WindowsOld;
        public long Cleanable;
        public bool StorageSenseOn;
    }

    public static class SpaceAdvice
    {
        public const int IdleDaysThreshold = 90;     // „lange nicht benutzt“
        public const int OldDownloadDays = 90;
        const long MinProgram = 50L * 1000 * 1000;  // kleine Programme lohnen sich nicht
        const long MinGame = 500L * 1000 * 1000;

        public static SpaceAdviceResult Analyze(CancellationToken ct)
        {
            if (AppInfo.Fake) { Thread.Sleep(900); return Demo(); }
            var r = new SpaceAdviceResult();
            try { r.SystemRoot = System.IO.Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows)); } catch { }
            Step("Spiele", () => Games(r));
            ct.ThrowIfCancellationRequested();
            Step("Programme", () => UnusedPrograms(r));
            ct.ThrowIfCancellationRequested();
            Step("Downloads", () => Downloads(r, ct));
            Step("Papierkorb", () => r.RecycleBin = Cleaner.RecycleBinSize());
            Step("Ruhezustand", () =>
            {
                r.HasBattery = (System.Windows.Forms.SystemInformation.PowerStatus.BatteryChargeStatus & System.Windows.Forms.BatteryChargeStatus.NoSystemBattery) == 0
                               && System.Windows.Forms.SystemInformation.PowerStatus.BatteryChargeStatus != System.Windows.Forms.BatteryChargeStatus.Unknown;
                var f = new DirectoryInfo(r.SystemRoot).GetFiles("hiberfil.sys");
                if (f.Length > 0) r.Hiberfil = f[0].Length;
            });
            Step("Windows.old", () => { var d = System.IO.Path.Combine(r.SystemRoot, "Windows.old"); if (Directory.Exists(d)) r.WindowsOld = Programs.DirSize(d); });
            Step("Speicheroptimierung", () =>
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\StorageSense\Parameters\StoragePolicy"))
                    r.StorageSenseOn = Convert.ToInt32(k?.GetValue("01", 0) ?? 0) == 1;
            });
            ct.ThrowIfCancellationRequested();
            Step("Aufräumen", () =>
            {
                foreach (var c in Cleaner.Categories().Where(c => c.DefaultOn && c.Key != "bin"))
                {
                    ct.ThrowIfCancellationRequested();
                    Cleaner.Scan(c, ct); r.Cleanable += c.Size;
                }
            });
            return r;
        }

        static void Step(string what, Action a)
        {
            try { a(); }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) { Log.Write("Platz-Empfehlungen (" + what + "): " + ex.Message); }
        }

        // ---------------- Zuletzt benutzt: Prefetch ----------------
        static Dictionary<string, DateTime> prefetch;
        /// <summary>Windows merkt sich in C:\Windows\Prefetch, wann eine .exe zuletzt gestartet wurde (Dateiname „PROGRAMM.EXE-1A2B3C4D.pf“).</summary>
        public static Dictionary<string, DateTime> Prefetch()
        {
            if (prefetch != null) return prefetch;
            var d = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
            try
            {
                var dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Prefetch");
                if (Directory.Exists(dir))
                    foreach (var f in new DirectoryInfo(dir).EnumerateFiles("*.pf"))
                    {
                        int i = f.Name.LastIndexOf('-'); if (i <= 0) continue;
                        var exe = f.Name.Substring(0, i);
                        var t = f.LastWriteTime;
                        if (!d.TryGetValue(exe, out var old) || t > old) d[exe] = t;
                    }
            }
            catch (Exception ex) { Log.Write("Prefetch: " + ex.Message); }
            return prefetch = d;
        }
        /// <summary>Prefetch ist aktiv und hat genug Einträge, um „nie gestartet“ halbwegs sicher zu sagen.</summary>
        public static bool PrefetchUsable => Prefetch().Count >= 50;

        /// <summary>Letzter Start einer der .exe-Dateien in diesem Ordner (bis zu zwei Ebenen tief).</summary>
        public static DateTime LastRunIn(string dir)
        {
            var best = DateTime.MinValue;
            try
            {
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return best;
                var pf = Prefetch();
                IEnumerable<string> exes = Directory.EnumerateFiles(dir, "*.exe", SearchOption.TopDirectoryOnly);
                try { exes = exes.Concat(Directory.EnumerateDirectories(dir).Take(40).SelectMany(s => { try { return Directory.EnumerateFiles(s, "*.exe", SearchOption.TopDirectoryOnly).Take(30); } catch { return Enumerable.Empty<string>(); } })); } catch { }
                foreach (var e in exes.Take(200))
                {
                    var n = System.IO.Path.GetFileName(e);
                    if (Regex.IsMatch(n, @"^(unins\d*|uninstall|setup|update|crashpad|crashreport|vc_?redist|dxsetup|UnityCrashHandler\d*)", RegexOptions.IgnoreCase)) continue;
                    if (pf.TryGetValue(n, out var t) && t > best) best = t;
                }
            }
            catch { }
            return best;
        }

        // ---------------- Programme ----------------
        static void UnusedPrograms(SpaceAdviceResult r)
        {
            var gameDirs = r.Unused.Select(u => u.Path).Where(p => !string.IsNullOrEmpty(p)).ToList();
            var gameNames = new HashSet<string>(r.Unused.Select(u => u.Name), StringComparer.OrdinalIgnoreCase);
            bool pfOk = PrefetchUsable;
            foreach (var a in Programs.List())
            {
                if (a.System || a.Size < MinProgram) continue;
                if (gameNames.Contains(a.Name) || Regex.IsMatch(a.Name, @"^Steam App \d+$")) continue;
                if (!string.IsNullOrEmpty(a.Location) && gameDirs.Any(g => a.Location.StartsWith(g, StringComparison.OrdinalIgnoreCase))) continue;
                if (Regex.IsMatch(a.Name + " " + a.Publisher, @"Corenook|Microsoft Office|Microsoft 365|Windows|Steam$|Epic Games Launcher|NVIDIA|AMD Software|Intel|Realtek|Antivirus|Defender|Kaspersky|Norton|Avast|AVG|Bitdefender|ESET", RegexOptions.IgnoreCase)) continue;
                var run = LastRunIn(a.Location);
                var used = run > a.LastUsed ? run : a.LastUsed;
                // Ohne erkannten Start nur melden, wenn Prefetch zuverlässig ist und die Installation alt genug
                if (used == DateTime.MinValue && !(pfOk && a.Installed > DateTime.MinValue && (DateTime.Now - a.Installed).TotalDays > IdleDaysThreshold)) continue;
                var item = new UnusedItem { Name = a.Name, Kind = "Programm", Path = a.Location, Size = a.Size, LastUsed = used, Installed = a.Installed, App = a };
                if (item.IdleDays >= IdleDaysThreshold) r.Unused.Add(item);
            }
        }

        // ---------------- Spiele ----------------
        static void Games(SpaceAdviceResult r)
        {
            var found = new List<UnusedItem>();
            try { Steam(found); } catch (Exception ex) { Log.Write("Steam lesen: " + ex.Message); }
            try { Epic(found); } catch (Exception ex) { Log.Write("Epic lesen: " + ex.Message); }
            foreach (var g in found)
            {
                var run = LastRunIn(g.Path); if (run > g.LastUsed) g.LastUsed = run;
                if (g.Size >= MinGame && g.IdleDays >= IdleDaysThreshold) r.Unused.Add(g);
            }
        }

        static Dictionary<string, string> Vdf(string text)
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (Match m in Regex.Matches(text, "\"([^\"]+)\"\\s+\"([^\"]*)\""))
                if (!d.ContainsKey(m.Groups[1].Value)) d[m.Groups[1].Value] = m.Groups[2].Value.Replace("\\\\", "\\");
            return d;
        }
        static DateTime Unix(string s) => long.TryParse(s, out var v) && v > 0 ? DateTimeOffset.FromUnixTimeSeconds(v).LocalDateTime : DateTime.MinValue;

        static void Steam(List<UnusedItem> list)
        {
            string steam = null;
            using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam")) steam = (k?.GetValue("SteamPath") as string)?.Replace('/', '\\');
            if (string.IsNullOrEmpty(steam) || !Directory.Exists(steam)) return;
            var libs = new List<string> { steam };
            var lf = System.IO.Path.Combine(steam, "steamapps", "libraryfolders.vdf");
            if (File.Exists(lf))
                foreach (Match m in Regex.Matches(File.ReadAllText(lf), "\"path\"\\s+\"([^\"]+)\""))
                    libs.Add(m.Groups[1].Value.Replace("\\\\", "\\"));
            // Zuletzt gespielt laut Steam-Benutzerdaten (Fallback für ältere Manifeste)
            var played = new Dictionary<string, DateTime>();
            try
            {
                var ud = System.IO.Path.Combine(steam, "userdata");
                if (Directory.Exists(ud))
                    foreach (var cfg in Directory.GetDirectories(ud).Select(u => System.IO.Path.Combine(u, "config", "localconfig.vdf")).Where(File.Exists))
                        foreach (Match m in Regex.Matches(File.ReadAllText(cfg), "\"(\\d+)\"\\s*\\{[^{}]*?\"LastPlayed\"\\s+\"(\\d+)\""))
                        {
                            var t = Unix(m.Groups[2].Value);
                            if (!played.TryGetValue(m.Groups[1].Value, out var o) || t > o) played[m.Groups[1].Value] = t;
                        }
            }
            catch { }
            foreach (var lib in libs.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var apps = System.IO.Path.Combine(lib, "steamapps");
                if (!Directory.Exists(apps)) continue;
                foreach (var acf in Directory.GetFiles(apps, "appmanifest_*.acf"))
                {
                    try
                    {
                        var v = Vdf(File.ReadAllText(acf));
                        if (!v.TryGetValue("appid", out var id) || !v.TryGetValue("name", out var name)) continue;
                        if (id == "228980" || Regex.IsMatch(name, @"^(Proton|Steam Linux Runtime|Steamworks Common)", RegexOptions.IgnoreCase)) continue;
                        long.TryParse(v.TryGetValue("SizeOnDisk", out var sz) ? sz : "0", out var size);
                        var last = Unix(v.TryGetValue("LastPlayed", out var lp) ? lp : "");
                        if (played.TryGetValue(id, out var p2) && p2 > last) last = p2;
                        var dir = v.TryGetValue("installdir", out var inst) ? System.IO.Path.Combine(apps, "common", inst) : null;
                        var installed = File.GetCreationTime(acf);
                        list.Add(new UnusedItem { Name = name, Kind = "Steam-Spiel", Path = dir, Size = size, LastUsed = last, Installed = installed, SteamId = id });
                    }
                    catch { }
                }
            }
        }

        static void Epic(List<UnusedItem> list)
        {
            var dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Epic\EpicGamesLauncher\Data\Manifests");
            if (!Directory.Exists(dir)) return;
            var js = new JavaScriptSerializer();
            foreach (var f in Directory.GetFiles(dir, "*.item"))
            {
                try
                {
                    var d = js.Deserialize<Dictionary<string, object>>(File.ReadAllText(f));
                    var name = Convert.ToString(d.TryGetValue("DisplayName", out var n) ? n : "");
                    var loc = Convert.ToString(d.TryGetValue("InstallLocation", out var l) ? l : "");
                    if (name == "" || loc == "" || !Directory.Exists(loc)) continue;
                    if (d.TryGetValue("bIsApplication", out var isApp) && isApp is bool b && !b) continue;
                    long size = d.TryGetValue("InstallSize", out var s) ? Convert.ToInt64(s) : 0;
                    list.Add(new UnusedItem { Name = name, Kind = "Epic-Spiel", Path = loc, Size = size, Installed = File.GetCreationTime(f) });
                }
                catch { }
            }
        }

        // ---------------- Downloads ----------------
        [DllImport("shell32.dll")] static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, uint flags, IntPtr token, out IntPtr path);
        public static string DownloadsFolder()
        {
            try
            {
                if (AppInfo.IsWindows && SHGetKnownFolderPath(new Guid("374DE290-123F-4565-9164-39C4925E467B"), 0, IntPtr.Zero, out var p) == 0)
                {
                    var s = Marshal.PtrToStringUni(p); Marshal.FreeCoTaskMem(p);
                    if (!string.IsNullOrEmpty(s)) return s;
                }
            }
            catch { }
            return System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        }

        static void Downloads(SpaceAdviceResult r, CancellationToken ct)
        {
            var dir = DownloadsFolder(); r.DownloadsDir = dir;
            if (!Directory.Exists(dir)) return;
            var limit = DateTime.Now.AddDays(-OldDownloadDays);
            var files = new List<(string path, long size)>();
            int n = 0;
            foreach (var f in new DirectoryInfo(dir).EnumerateFiles("*", SearchOption.AllDirectories))
            {
                if (++n > 100000) break;
                if ((n & 511) == 0) ct.ThrowIfCancellationRequested();
                try
                {
                    if ((f.Attributes & (FileAttributes.System | FileAttributes.Hidden)) != 0) continue;
                    var t = f.LastWriteTime > f.CreationTime ? f.LastWriteTime : f.CreationTime;
                    if (f.LastAccessTime > t && (DateTime.Now - f.LastAccessTime).TotalDays < 30 && f.LastAccessTime.Date != f.LastWriteTime.Date) t = f.LastAccessTime;
                    if (t < limit) files.Add((f.FullName, f.Length));
                }
                catch { }
            }
            r.OldDownloads = files.Sum(x => x.size); r.OldDownloadsCount = files.Count;
            r.OldDownloadFiles.AddRange(files.OrderByDescending(x => x.size).Select(x => x.path));
        }

        /// <summary>Verschiebt die alten Downloads in den Papierkorb. Liefert die Anzahl verschobener Dateien.</summary>
        public static int RecycleOldDownloads(SpaceAdviceResult r, out long bytes)
        {
            int ok = 0; bytes = 0;
            if (AppInfo.Fake) { bytes = r.OldDownloads; return r.OldDownloadsCount; }
            foreach (var p in r.OldDownloadFiles)
            {
                try
                {
                    long len = new FileInfo(p).Length;
                    Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(p, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
                    ok++; bytes += len;
                }
                catch (Exception ex) { Log.Write("Download in Papierkorb: " + ex.Message); }
            }
            return ok;
        }

        /// <summary>Schaltet den Ruhezustand aus (entfernt hiberfil.sys). Braucht Adminrechte.</summary>
        public static bool HibernateOff(out string error)
        {
            error = null;
            if (AppInfo.Fake) { Thread.Sleep(600); return true; }
            try
            {
                var psi = new System.Diagnostics.ProcessStartInfo(Corenook.Core.Platform.SystemExe("powercfg.exe"), "/hibernate off") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true };
                using (var p = System.Diagnostics.Process.Start(psi))
                {
                    var err = p.StandardError.ReadToEnd() + p.StandardOutput.ReadToEnd();
                    p.WaitForExit(20000);
                    if (p.ExitCode != 0) { error = string.IsNullOrWhiteSpace(err) ? "powercfg meldet Fehler " + p.ExitCode : err.Trim(); return false; }
                }
                return true;
            }
            catch (Exception ex) { error = ex.Message; return false; }
        }

        // ---------------- Demo ----------------
        public static bool DemoHiberOff, DemoBinEmpty, DemoDownloadsDone;
        static SpaceAdviceResult Demo()
        {
            var now = DateTime.Now;
            var r = new SpaceAdviceResult { DownloadsDir = @"C:\Users\Demo\Downloads", RecycleBin = DemoBinEmpty ? 0 : 3_870_000_000, Hiberfil = DemoHiberOff ? 0 : 12_700_000_000, HasBattery = false, WindowsOld = 0, Cleanable = 9_420_000_000, StorageSenseOn = false };
            if (!DemoDownloadsDone) { r.OldDownloads = 6_310_000_000; r.OldDownloadsCount = 214; }
            void U(string n, string kind, long mb, int idle, int inst, string path, string steam = null) =>
                r.Unused.Add(new UnusedItem { Name = n, Kind = kind, Size = mb * 1_000_000, LastUsed = idle < 0 ? DateTime.MinValue : now.AddDays(-idle), Installed = now.AddDays(-inst), Path = path, SteamId = steam,
                    App = kind == "Programm" ? new InstalledApp { Name = n, Uninstall = "demo", Size = mb * 1_000_000 } : null });
            U("Red Dead Redemption 2", "Steam-Spiel", 121_400, 240, 600, @"D:\SteamLibrary\steamapps\common\Red Dead Redemption 2", "1174180");
            U("Call of Duty: Black Ops III", "Steam-Spiel", 97_800, 410, 900, @"D:\SteamLibrary\steamapps\common\Call of Duty Black Ops III", "311210");
            U("Fortnite", "Epic-Spiel", 48_200, 160, 700, @"C:\Program Files\Epic Games\Fortnite");
            U("Cyberpunk 2077", "Steam-Spiel", 70_500, -1, 200, @"C:\Program Files (x86)\Steam\steamapps\common\Cyberpunk 2077", "1091500");
            U("Adobe Premiere Pro 2023", "Programm", 9_800, 310, 500, @"C:\Program Files\Adobe\Adobe Premiere Pro 2023");
            U("GIMP 2.10.38", "Programm", 410, 280, 700, @"C:\Program Files\GIMP 2");
            U("WinRAR 6.02 (64-bit)", "Programm", 8, 520, 1300, @"C:\Program Files\WinRAR");
            r.Unused.RemoveAll(u => u.Size < (u.IsGame ? MinGame : MinProgram));
            return r;
        }
    }
}
