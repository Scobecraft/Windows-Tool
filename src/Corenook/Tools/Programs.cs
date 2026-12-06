using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;
using Corenook.Core;

namespace Corenook.Tools
{
    public sealed class InstalledApp
    {
        public string Name, Publisher, Version, Uninstall, QuietUninstall, Location, RegPath, Icon;
        public RegistryHive Hive; public RegistryView View;
        public long Size; public DateTime Installed; public DateTime LastUsed;
        public bool System; // Laufzeitumgebungen, Treiber-Pakete … – eher nicht entfernen
        public bool Selected;
    }

    public sealed class Leftover
    {
        public string Path; public bool IsRegistry; public long Size; public bool Selected = true;
        public RegistryHive Hive; public RegistryView View; public string Key;
    }

    /// <summary>Installierte Programme auflisten, Deinstallation starten und danach Reste finden.</summary>
    public static class Programs
    {
        const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";

        public static List<InstalledApp> List()
        {
            if (AppInfo.Fake) return Demo();
            var res = new List<InstalledApp>();
            foreach (var (hive, view) in new[] { (RegistryHive.LocalMachine, RegistryView.Registry64), (RegistryHive.LocalMachine, RegistryView.Registry32), (RegistryHive.CurrentUser, RegistryView.Default) })
            {
                try
                {
                    using (var bk = RegistryKey.OpenBaseKey(hive, view))
                    using (var k = bk.OpenSubKey(UninstallKey))
                    {
                        if (k == null) continue;
                        foreach (var sub in k.GetSubKeyNames())
                        {
                            try
                            {
                                using (var a = k.OpenSubKey(sub))
                                {
                                    var name = a?.GetValue("DisplayName") as string;
                                    if (string.IsNullOrWhiteSpace(name)) continue;
                                    if (Convert.ToInt32(a.GetValue("SystemComponent", 0)) == 1) continue;
                                    if (a.GetValue("ParentKeyName") != null || a.GetValue("ReleaseType") is string rt && Regex.IsMatch(rt, "Update|Hotfix", RegexOptions.IgnoreCase)) continue;
                                    var un = a.GetValue("UninstallString") as string;
                                    if (string.IsNullOrWhiteSpace(un)) continue;
                                    var app = new InstalledApp
                                    {
                                        Name = name.Trim(), Publisher = (a.GetValue("Publisher") as string ?? "").Trim(), Version = a.GetValue("DisplayVersion") as string ?? "",
                                        Uninstall = un, QuietUninstall = a.GetValue("QuietUninstallString") as string, Location = (a.GetValue("InstallLocation") as string ?? "").Trim('"', ' '),
                                        RegPath = UninstallKey + "\\" + sub, Hive = hive, View = view, Icon = a.GetValue("DisplayIcon") as string,
                                    };
                                    try { app.Size = Convert.ToInt64(a.GetValue("EstimatedSize", 0)) * 1024; } catch { }
                                    var d = a.GetValue("InstallDate") as string;
                                    if (d != null && DateTime.TryParseExact(d.Trim(), "yyyyMMdd", null, System.Globalization.DateTimeStyles.None, out var dt)) app.Installed = dt;
                                    app.System = Regex.IsMatch(app.Name, @"Visual C\+\+|\.NET (Runtime|Framework|Desktop)|Windows SDK|Microsoft Edge WebView|Redistributable|Driver|Treiber|Chipset|Runtime", RegexOptions.IgnoreCase);
                                    res.Add(app);
                                }
                            }
                            catch { }
                        }
                    }
                }
                catch (Exception ex) { Log.Write("Programme lesen: " + ex.Message); }
            }
            // Doppelte (32/64 Bit) zusammenfassen
            res = res.GroupBy(a => a.Name + "|" + a.Version).Select(g => g.First()).ToList();
            foreach (var a in res) a.LastUsed = GuessLastUsed(a);
            return res.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        /// <summary>Letzte Nutzung schätzen: jüngster Zugriff auf eine .exe im Programmordner.</summary>
        static DateTime GuessLastUsed(InstalledApp a)
        {
            try
            {
                var dir = a.Location;
                if (string.IsNullOrEmpty(dir) && !string.IsNullOrEmpty(a.Icon)) dir = Path.GetDirectoryName(a.Icon.Split(',')[0].Trim('"'));
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return DateTime.MinValue;
                var exes = Directory.EnumerateFiles(dir, "*.exe", SearchOption.TopDirectoryOnly).Take(20).ToList();
                if (exes.Count == 0) return DateTime.MinValue;
                return exes.Max(f => File.GetLastAccessTime(f));
            }
            catch { return DateTime.MinValue; }
        }

        /// <summary>Deinstallationsprogramm des Herstellers starten und warten, bis es fertig ist.</summary>
        public static bool RunUninstaller(InstalledApp a, out string error)
        {
            error = null;
            if (AppInfo.Fake) { Thread.Sleep(1500); return true; }
            try
            {
                var cmd = a.Uninstall.Trim();
                string exe, args;
                var msi = Regex.Match(cmd, @"msiexec(\.exe)?\s+/[IX]\s*(\{[0-9A-F-]+\})", RegexOptions.IgnoreCase);
                if (msi.Success) { exe = "msiexec.exe"; args = "/x " + msi.Groups[2].Value; }
                else if (cmd.StartsWith("\"")) { int q = cmd.IndexOf('"', 1); exe = cmd.Substring(1, q - 1); args = cmd.Substring(q + 1).Trim(); }
                else
                {
                    var m = Regex.Match(cmd, @"^(.+?\.exe)\s*(.*)$", RegexOptions.IgnoreCase);
                    if (m.Success) { exe = m.Groups[1].Value; args = m.Groups[2].Value; } else { exe = cmd; args = ""; }
                }
                var p = Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = true });
                if (p != null) { p.WaitForExit(); }
                // Viele Deinstaller starten eine Kopie aus %TEMP% und beenden sich sofort – kurz auf sie warten
                for (int i = 0; i < 600 && Exists(a); i++)
                {
                    if (!Process.GetProcesses().Any(pr => { try { var n = pr.ProcessName.ToLowerInvariant(); return n.StartsWith("au_") || n.StartsWith("un_") || n.Contains("uninst") || n == "msiexec" && pr.StartTime > DateTime.Now.AddMinutes(-30); } catch { return false; } })) break;
                    Thread.Sleep(1000);
                }
                return true;
            }
            catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223) { error = "Abgebrochen"; return false; }
            catch (Exception ex) { error = ex.Message; Log.Write("Deinstallieren " + a.Name + ": " + ex.Message); return false; }
        }

        /// <summary>Ist der Uninstall-Eintrag noch da (= Programm noch installiert)?</summary>
        public static bool Exists(InstalledApp a)
        {
            if (AppInfo.Fake) return false;
            try { using (var bk = RegistryKey.OpenBaseKey(a.Hive, a.View)) using (var k = bk.OpenSubKey(a.RegPath)) return k != null; } catch { return false; }
        }

        static readonly string[] Generic = { "microsoft", "windows", "common files", "program files", "programs", "packages", "temp", "intel", "amd", "nvidia", "google", "mozilla", "software", "corporation", "inc", "gmbh", "ltd", "llc", "the" };

        /// <summary>Nach der Deinstallation zurückgebliebene Ordner und Registry-Schlüssel suchen.</summary>
        public static List<Leftover> FindLeftovers(InstalledApp a)
        {
            var res = new List<Leftover>();
            if (AppInfo.Fake)
            {
                res.Add(new Leftover { Path = @"C:\Users\Max\AppData\Roaming\" + a.Name.Split(' ')[0], Size = 48_300_000 });
                res.Add(new Leftover { Path = @"C:\ProgramData\" + a.Name.Split(' ')[0], Size = 2_100_000 });
                res.Add(new Leftover { Path = @"HKEY_CURRENT_USER\Software\" + a.Name.Split(' ')[0], IsRegistry = true });
                return res;
            }
            var names = new List<string>();
            var n1 = Clean(a.Name); if (n1.Length >= 4) names.Add(n1);
            var first = Clean(a.Name.Split(' ')[0]); if (first.Length >= 4 && !Generic.Contains(first.ToLowerInvariant())) names.Add(first);
            names = names.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var pub = Clean(a.Publisher.Split(',')[0]);
            var roots = new[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs"),
            }.Where(d => !string.IsNullOrEmpty(d) && Directory.Exists(d)).Distinct().ToList();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            void AddDir(string d) { if (Directory.Exists(d) && seen.Add(d) && !IsProtected(d)) res.Add(new Leftover { Path = d, Size = DirSize(d) }); }
            if (!string.IsNullOrEmpty(a.Location) && a.Location.Length > 12) AddDir(a.Location.TrimEnd('\\'));
            foreach (var root in roots)
            {
                foreach (var n in names) AddDir(Path.Combine(root, n));
                if (pub.Length >= 3 && !Generic.Contains(pub.ToLowerInvariant()))
                    foreach (var n in names) AddDir(Path.Combine(root, pub, n));
            }
            foreach (var (hive, view) in new[] { (RegistryHive.CurrentUser, RegistryView.Default), (RegistryHive.LocalMachine, RegistryView.Registry64), (RegistryHive.LocalMachine, RegistryView.Registry32) })
            {
                try
                {
                    using (var bk = RegistryKey.OpenBaseKey(hive, view))
                    {
                        var cands = names.Select(n => @"SOFTWARE\" + n).ToList();
                        if (pub.Length >= 3 && !Generic.Contains(pub.ToLowerInvariant())) cands.AddRange(names.Select(n => @"SOFTWARE\" + pub + @"\" + n));
                        foreach (var c in cands)
                            using (var k = bk.OpenSubKey(c))
                                if (k != null)
                                {
                                    var full = (hive == RegistryHive.CurrentUser ? "HKEY_CURRENT_USER\\" : "HKEY_LOCAL_MACHINE\\") + c + (view == RegistryView.Registry32 && hive == RegistryHive.LocalMachine ? " (32 Bit)" : "");
                                    if (seen.Add(full)) res.Add(new Leftover { Path = full, IsRegistry = true, Hive = hive, View = view, Key = c });
                                }
                    }
                }
                catch { }
            }
            return res;
        }

        static string Clean(string s) => Regex.Replace(Regex.Replace(s ?? "", @"\s*[\(\[].*$|\s+v?\d+(\.\d+)+.*$|\s+(x64|x86|64-bit|32-bit)$", "", RegexOptions.IgnoreCase), @"[\\/:*?""<>|]", "").Trim();

        static bool IsProtected(string d)
        {
            var full = Path.GetFullPath(d).TrimEnd('\\');
            var sys = new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.CommonApplicationData, Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.Windows, Environment.SpecialFolder.UserProfile }
                .Select(f => Environment.GetFolderPath(f).TrimEnd('\\'));
            return sys.Any(x => string.Equals(x, full, StringComparison.OrdinalIgnoreCase)) || full.Length <= 3 || full.IndexOf(@"\Windows\", StringComparison.OrdinalIgnoreCase) >= 0 && full.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows), StringComparison.OrdinalIgnoreCase);
        }

        public static long DirSize(string d)
        {
            long s = 0;
            try { foreach (var f in new DirectoryInfo(d).EnumerateFiles("*", SearchOption.AllDirectories)) try { s += f.Length; } catch { } } catch { }
            return s;
        }

        public static int RemoveLeftovers(IEnumerable<Leftover> items, out int failed)
        {
            int ok = 0; failed = 0;
            foreach (var l in items)
            {
                if (AppInfo.Fake) { ok++; continue; }
                try
                {
                    if (l.IsRegistry) { using (var bk = RegistryKey.OpenBaseKey(l.Hive, l.View)) bk.DeleteSubKeyTree(l.Key, false); }
                    else Directory.Delete(l.Path, true);
                    ok++;
                }
                catch (Exception ex) { failed++; Log.Write("Rest entfernen " + l.Path + ": " + ex.Message); }
            }
            return ok;
        }

        static List<InstalledApp> Demo()
        {
            var now = DateTime.Now;
            InstalledApp A(string n, string p, string v, long mb, int instDays, int usedDays, bool sys = false) => new InstalledApp { Name = n, Publisher = p, Version = v, Size = mb * 1_000_000, Installed = now.AddDays(-instDays), LastUsed = usedDays < 0 ? DateTime.MinValue : now.AddDays(-usedDays), System = sys, Uninstall = "demo" };
            return new List<InstalledApp>
            {
                A("7-Zip 24.07 (x64)", "Igor Pavlov", "24.07", 6, 300, 3),
                A("Adobe Acrobat Reader (64-bit)", "Adobe", "24.004.20220", 820, 410, 41),
                A("Discord", "Discord Inc.", "1.0.9171", 380, 520, 0),
                A("GIMP 2.10.38", "The GIMP Team", "2.10.38", 410, 700, 280),
                A("Google Chrome", "Google LLC", "131.0.6778.86", 610, 900, 12),
                A("McAfee WebAdvisor", "McAfee, LLC", "4.1.1.722", 95, 1000, -1),
                A("Microsoft Visual C++ 2015-2022 Redistributable (x64)", "Microsoft Corporation", "14.40.33810", 24, 600, -1, true),
                A("Mozilla Firefox (x64 de)", "Mozilla", "132.0.1", 260, 800, 1),
                A("Steam", "Valve Corporation", "2.10.91.91", 1200, 1100, 2),
                A("VLC media player", "VideoLAN", "3.0.20", 160, 650, 95),
                A("WinRAR 6.02 (64-bit)", "win.rar GmbH", "6.02", 8, 1300, 520),
            };
        }
    }
}
