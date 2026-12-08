using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Corenook.Core;
using Microsoft.Win32;

namespace Corenook.Tools
{
    public sealed class MenuEntry
    {
        public string Name, Program, Where;
        public bool Handler;               // Shell-Erweiterung (CLSID) statt einfachem Befehl
        public string Clsid;
        public readonly List<string> Keys = new List<string>();   // Registry-Pfade unter HKCR (Befehle)
        public bool Hidden;
    }

    /// <summary>Rechtsklick-Menü aufräumen: Einträge anderer Programme ausblenden – vollständig umkehrbar.</summary>
    public static class ShellMenu
    {
        const string BlockedKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Shell Extensions\Blocked";
        const string Win11Key = @"Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}";

        static readonly (string path, string where)[] Places =
        {
            ("*", "Dateien"), ("AllFilesystemObjects", "Dateien und Ordner"), ("Directory", "Ordner"), ("Folder", "Ordner"),
            ("Directory\\Background", "Ordner-Hintergrund"), ("Drive", "Laufwerke"),
        };

        // Eingebaute Windows-Befehle – nie anzeigen
        static readonly HashSet<string> Builtin = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "open", "opennew", "openas", "print", "printto", "edit", "runas", "runasuser", "find", "explore", "properties", "pintohome", "cmd", "powershell",
            "UpdateEncryptionSettings", "UpdateEncryptionSettingsWork", "encrypt-bde", "encrypt-bde-elev", "manage-bde", "resume-bde", "resume-bde-elev", "unlock-bde",
            "change-passphrase", "change-pin", "format", "Windows.Share", "Windows.ModernShare", "removeproperties", "WSL", "AnyCode",
        };

        public static bool IsWin11 => AppInfo.IsWindows && Environment.OSVersion.Version.Build >= 22000;

        public static List<MenuEntry> List()
        {
            if (AppInfo.Fake) return Demo;
            var res = new Dictionary<string, MenuEntry>(StringComparer.OrdinalIgnoreCase);
            var blocked = BlockedSet();
            foreach (var (place, where) in Places)
            {
                // 1) einfache Befehle (shell\…)
                using (var shell = Registry.ClassesRoot.OpenSubKey(place + "\\shell"))
                    if (shell != null)
                        foreach (var verb in shell.GetSubKeyNames())
                        {
                            if (Builtin.Contains(verb)) continue;
                            try
                            {
                                using (var k = shell.OpenSubKey(verb))
                                {
                                    if (k == null || k.GetValue("ProgrammaticAccessOnly") != null) continue;
                                    var name = Name(k.GetValue("MUIVerb") as string ?? k.GetValue(null) as string) ?? verb;
                                    string cmd = null; using (var c = k.OpenSubKey("command")) cmd = c?.GetValue(null) as string;
                                    var exe = ExeOf(cmd);
                                    if (exe == null && k.GetValue("ExplorerCommandHandler") == null && k.GetValue("SubCommands") == null && k.OpenSubKey("shell") == null) continue;
                                    if (IsSystem(exe)) continue;
                                    var e = Get(res, "v:" + name, name, where);
                                    e.Keys.Add(place + "\\shell\\" + verb);
                                    e.Program = e.Program ?? Product(exe);
                                    e.Hidden = k.GetValue("LegacyDisable") != null;
                                }
                            }
                            catch { }
                        }
                // 2) Shell-Erweiterungen (shellex\ContextMenuHandlers\…)
                using (var hx = Registry.ClassesRoot.OpenSubKey(place + "\\shellex\\ContextMenuHandlers"))
                    if (hx != null)
                        foreach (var h in hx.GetSubKeyNames())
                        {
                            try
                            {
                                string clsid; using (var k = hx.OpenSubKey(h)) clsid = k?.GetValue(null) as string;
                                if (string.IsNullOrEmpty(clsid) || !clsid.StartsWith("{")) clsid = h.StartsWith("{") ? h : null;
                                if (clsid == null) continue;
                                string dll = null, cname = null;
                                using (var ck = Registry.ClassesRoot.OpenSubKey("CLSID\\" + clsid))
                                {
                                    cname = ck?.GetValue(null) as string;
                                    using (var ip = ck?.OpenSubKey("InprocServer32")) dll = ip?.GetValue(null) as string;
                                }
                                dll = string.IsNullOrEmpty(dll) ? null : Environment.ExpandEnvironmentVariables(dll.Trim('"'));
                                if (dll == null || IsSystem(dll)) continue;
                                var prog = Product(dll);
                                var name = prog ?? (h.StartsWith("{") ? cname : h) ?? h;
                                var e = Get(res, "h:" + clsid, name, where);
                                e.Handler = true; e.Clsid = clsid; e.Program = prog ?? Path.GetFileName(dll);
                                e.Hidden = blocked.Contains(clsid);
                            }
                            catch { }
                        }
            }
            return res.Values.OrderBy(e => e.Hidden).ThenBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        static MenuEntry Get(Dictionary<string, MenuEntry> d, string key, string name, string where)
        {
            if (!d.TryGetValue(key, out var e)) d[key] = e = new MenuEntry { Name = name, Where = where };
            else if (!e.Where.Contains(where)) e.Where += ", " + where;
            return e;
        }

        public static string SetHidden(MenuEntry e, bool hide)
        {
            if (AppInfo.Fake) { e.Hidden = hide; return null; }
            try
            {
                if (e.Handler)
                {
                    using (var k = Registry.LocalMachine.CreateSubKey(BlockedKey))
                    {
                        if (hide) k.SetValue(e.Clsid, e.Name ?? "", RegistryValueKind.String);
                        else k.DeleteValue(e.Clsid, false);
                    }
                }
                else
                    foreach (var path in e.Keys)
                        using (var k = Registry.ClassesRoot.OpenSubKey(path, true))
                        {
                            if (k == null) continue;
                            if (hide) k.SetValue("LegacyDisable", "", RegistryValueKind.String);
                            else k.DeleteValue("LegacyDisable", false);
                        }
                Log.Write("Kontextmenü " + (hide ? "ausgeblendet" : "eingeblendet") + ": " + e.Name);
                e.Hidden = hide; return null;
            }
            catch (UnauthorizedAccessException) { return "Keine Berechtigung – dieser Eintrag ist von Windows geschützt."; }
            catch (Exception ex) { return "Hat nicht geklappt: " + ex.Message; }
        }

        /// <summary>Windows 11: klassisches (vollständiges) Rechtsklick-Menü statt „Weitere Optionen anzeigen“.</summary>
        public static bool ClassicMenu
        {
            get
            {
                if (AppInfo.Fake) return demoClassic;
                try { using (var k = Registry.CurrentUser.OpenSubKey(Win11Key + "\\InprocServer32")) return k != null; } catch { return false; }
            }
        }
        static bool demoClassic;

        public static string SetClassicMenu(bool on)
        {
            if (AppInfo.Fake) { demoClassic = on; return null; }
            try
            {
                if (on) using (var k = Registry.CurrentUser.CreateSubKey(Win11Key + "\\InprocServer32")) k.SetValue(null, "", RegistryValueKind.String);
                else Registry.CurrentUser.DeleteSubKeyTree(Win11Key, false);
                return null;
            }
            catch (Exception ex) { return "Hat nicht geklappt: " + ex.Message; }
        }

        /// <summary>Explorer neu starten, damit Änderungen sofort sichtbar werden.</summary>
        public static void RestartExplorer()
        {
            if (AppInfo.Fake) return;
            try
            {
                foreach (var p in Process.GetProcessesByName("explorer")) try { p.Kill(); p.WaitForExit(5000); } catch { }
                System.Threading.Thread.Sleep(1500);
                if (Process.GetProcessesByName("explorer").Length == 0) Shell.Start("explorer.exe");
            }
            catch (Exception ex) { Log.Write("Explorer-Neustart: " + ex.Message); }
        }

        // ---------------- Hilfen ----------------
        static HashSet<string> BlockedSet()
        {
            var s = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try { using (var k = Registry.LocalMachine.OpenSubKey(BlockedKey)) if (k != null) foreach (var n in k.GetValueNames()) s.Add(n); } catch { }
            return s;
        }

        static string Name(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;
            if (raw.StartsWith("@"))
            {
                var sb = new StringBuilder(512);
                if (SHLoadIndirectString(raw, sb, sb.Capacity, IntPtr.Zero) == 0) raw = sb.ToString(); else return null;
            }
            raw = raw.Replace("&&", "\u0001").Replace("&", "").Replace("\u0001", "&").Trim();
            return raw.Length == 0 ? null : raw;
        }

        static string ExeOf(string cmd)
        {
            if (string.IsNullOrWhiteSpace(cmd)) return null;
            cmd = Environment.ExpandEnvironmentVariables(cmd.Trim());
            var m = cmd.StartsWith("\"") ? Regex.Match(cmd, "^\"([^\"]+)\"") : Regex.Match(cmd, @"^(.+?\.(exe|com|bat|cmd))\b", RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value : cmd.Split(' ')[0];
        }

        static bool IsSystem(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            var win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            if (!path.Contains("\\")) return true; // z. B. "rundll32.exe" ohne Pfad = Windows
            return path.StartsWith(win, StringComparison.OrdinalIgnoreCase) || path.IndexOf("\\WindowsApps\\Microsoft.", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        static string Product(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
                var v = FileVersionInfo.GetVersionInfo(path);
                var p = (v.ProductName ?? "").Trim(); var c = (v.CompanyName ?? "").Trim();
                if (p.Length > 0) return p;
                return c.Length > 0 ? c : Path.GetFileNameWithoutExtension(path);
            }
            catch { return null; }
        }

        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] static extern int SHLoadIndirectString(string src, StringBuilder buf, int size, IntPtr reserved);

        static readonly List<MenuEntry> Demo = new List<MenuEntry>
        {
            new MenuEntry { Name = "7-Zip", Program = "7-Zip", Where = "Dateien, Ordner", Handler = true, Clsid = "{23170F69-40C1-278A-1000-000100020000}" },
            new MenuEntry { Name = "Mit VLC media player wiedergeben", Program = "VLC media player", Where = "Ordner" },
            new MenuEntry { Name = "Zur Wiedergabeliste von VLC hinzufügen", Program = "VLC media player", Where = "Ordner" },
            new MenuEntry { Name = "Open Git Bash here", Program = "Git for Windows", Where = "Ordner, Ordner-Hintergrund" },
            new MenuEntry { Name = "Open Git GUI here", Program = "Git for Windows", Where = "Ordner, Ordner-Hintergrund", Hidden = true },
            new MenuEntry { Name = "NVIDIA Control Panel", Program = "NVIDIA Control Panel", Where = "Ordner-Hintergrund", Handler = true, Clsid = "{3D1975AF-48C6-4f8e-A182-BE0E08FA86A9}" },
            new MenuEntry { Name = "Mit Microsoft Defender überprüfen …", Program = "Microsoft Defender", Where = "Dateien und Ordner", Handler = true, Clsid = "{09A47860-11B0-4DA5-AFA5-26D86198A780}" },
            new MenuEntry { Name = "Dropbox", Program = "Dropbox", Where = "Dateien und Ordner", Handler = true, Clsid = "{ECD97DE5-3C8F-4ABF-9A6F-A5A6B0EC2E8E}" },
        };
    }
}
