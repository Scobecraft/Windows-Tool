using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Microsoft.Win32;
using Corenook.Core;

namespace Corenook.SystemTools
{
    public enum StartupKind { RunUser, RunMachine, RunMachine32, FolderUser, FolderCommon, Task }

    public sealed class StartupEntry
    {
        public string Name, Command, Publisher = "", Location, TaskPath;
        public StartupKind Kind; public bool Enabled; public bool Missing;
        public string FilePath;
        public bool CanDelete => Kind != StartupKind.Task;
        public bool NeedsAdmin => Kind == StartupKind.RunMachine || Kind == StartupKind.RunMachine32 || Kind == StartupKind.FolderCommon || Kind == StartupKind.Task;
    }

    /// <summary>Autostart-Einträge lesen, aktivieren/deaktivieren (wie im Task-Manager), entfernen und hinzufügen.</summary>
    public static class Startup
    {
        public static bool Demo;
        const string RunPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string Run32Path = @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run";
        const string Approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";
        static readonly List<StartupEntry> demoList = new List<StartupEntry>();
        static string BackupFile => Path.Combine(Paths.DataDir, "autostart-sicherung.ini");

        public static List<StartupEntry> Read()
        {
            if (Demo || !AppInfo.IsWindows)
            {
                if (demoList.Count == 0)
                    demoList.AddRange(new[]
                    {
                        new StartupEntry { Name = "Discord", Command = "\"C:\\Users\\Demo\\AppData\\Local\\Discord\\Update.exe\" --processStart Discord.exe", Publisher = "Discord Inc.", Kind = StartupKind.RunUser, Enabled = true },
                        new StartupEntry { Name = "Steam", Command = "\"C:\\Program Files (x86)\\Steam\\steam.exe\" -silent", Publisher = "Valve Corporation", Kind = StartupKind.RunUser, Enabled = true },
                        new StartupEntry { Name = "Spotify", Command = "\"C:\\Users\\Demo\\AppData\\Roaming\\Spotify\\Spotify.exe\" --autostart --minimized", Publisher = "Spotify AB", Kind = StartupKind.RunUser, Enabled = false },
                        new StartupEntry { Name = "Microsoft Edge Update", Command = "\"C:\\Program Files (x86)\\Microsoft\\EdgeUpdate\\MicrosoftEdgeUpdate.exe\" /c", Publisher = "Microsoft Corporation", Kind = StartupKind.RunUser, Enabled = true },
                        new StartupEntry { Name = "SecurityHealth", Command = "%windir%\\system32\\SecurityHealthSystray.exe", Publisher = "Microsoft Corporation", Kind = StartupKind.RunMachine, Enabled = true },
                        new StartupEntry { Name = "RtkAudUService", Command = "\"C:\\Windows\\System32\\DriverStore\\FileRepository\\realtekservice.inf_amd64\\RtkAudUService64.exe\" -background", Publisher = "Realtek Semiconductor", Kind = StartupKind.RunMachine, Enabled = true },
                        new StartupEntry { Name = "OneDrive", Command = "\"C:\\Program Files\\Microsoft OneDrive\\OneDrive.exe\" /background", Publisher = "Microsoft Corporation", Kind = StartupKind.RunUser, Enabled = true },
                        new StartupEntry { Name = "Logitech G HUB", Command = "\"C:\\Program Files\\LGHUB\\lghub.exe\" --background", Publisher = "Logitech", Kind = StartupKind.FolderUser, Enabled = true },
                        new StartupEntry { Name = "Corenook", Command = "\"C:\\Users\\Demo\\AppData\\Local\\Programs\\Corenook\\Corenook.exe\" --tray", Publisher = "Corenook", Kind = StartupKind.Task, Enabled = true, TaskPath = "\\Corenook" },
                        new StartupEntry { Name = "Adobe Acrobat Update Task", Command = "\"C:\\Program Files (x86)\\Common Files\\Adobe\\ARM\\1.0\\AdobeARM.exe\"", Publisher = "Adobe Inc.", Kind = StartupKind.Task, Enabled = true, TaskPath = "\\Adobe Acrobat Update Task" },
                    });
                foreach (var e in demoList) e.Location = LocationName(e.Kind);
                return demoList.ToList();
            }
            var list = new List<StartupEntry>();
            ReadRun(list, Registry.CurrentUser, RunPath, StartupKind.RunUser, "Run");
            ReadRun(list, Registry.LocalMachine, RunPath, StartupKind.RunMachine, "Run");
            ReadRun(list, Registry.LocalMachine, Run32Path, StartupKind.RunMachine32, "Run32");
            ReadFolder(list, Environment.GetFolderPath(Environment.SpecialFolder.Startup), StartupKind.FolderUser);
            ReadFolder(list, Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), StartupKind.FolderCommon);
            ReadTasks(list);
            foreach (var e in list)
            {
                e.Location = LocationName(e.Kind);
                e.FilePath = ExtractPath(e.Command);
                if (!string.IsNullOrEmpty(e.FilePath))
                {
                    if (File.Exists(e.FilePath)) { try { var vi = FileVersionInfo.GetVersionInfo(e.FilePath); e.Publisher = vi.CompanyName?.Trim() ?? ""; if (string.IsNullOrEmpty(e.Publisher) && !string.IsNullOrEmpty(vi.FileDescription)) e.Publisher = vi.FileDescription; } catch { } }
                    else e.Missing = true;
                }
            }
            return list.OrderBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        public static string LocationName(StartupKind k) => k switch
        {
            StartupKind.RunUser => "Registrierung · Benutzer",
            StartupKind.RunMachine => "Registrierung · Alle Benutzer",
            StartupKind.RunMachine32 => "Registrierung · Alle Benutzer (32 Bit)",
            StartupKind.FolderUser => "Autostart-Ordner",
            StartupKind.FolderCommon => "Autostart-Ordner · Alle Benutzer",
            _ => "Aufgabenplanung · bei Anmeldung",
        };

        static void ReadRun(List<StartupEntry> list, RegistryKey root, string path, StartupKind kind, string approvedSub)
        {
            try
            {
                using (var k = root.OpenSubKey(path))
                using (var a = root.OpenSubKey(Approved + approvedSub))
                {
                    if (k == null) return;
                    foreach (var n in k.GetValueNames())
                    {
                        if (string.IsNullOrEmpty(n)) continue;
                        var cmd = Convert.ToString(k.GetValue(n, "", RegistryValueOptions.DoNotExpandEnvironmentNames));
                        list.Add(new StartupEntry { Name = n, Command = cmd, Kind = kind, Enabled = IsApproved(a?.GetValue(n) as byte[]) });
                    }
                }
            }
            catch (Exception ex) { Log.Write("Autostart lesen (" + path + "): " + ex.Message); }
        }

        static void ReadFolder(List<StartupEntry> list, string dir, StartupKind kind)
        {
            try
            {
                if (!Directory.Exists(dir)) return;
                var root = kind == StartupKind.FolderUser ? Registry.CurrentUser : Registry.LocalMachine;
                using (var a = root.OpenSubKey(Approved + "StartupFolder"))
                    foreach (var f in Directory.GetFiles(dir))
                    {
                        var fn = Path.GetFileName(f);
                        if (fn.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                        var target = f;
                        if (fn.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) target = ResolveLink(f) ?? f;
                        list.Add(new StartupEntry { Name = Path.GetFileNameWithoutExtension(f), Command = "\"" + target + "\"", FilePath = f, Kind = kind, Enabled = IsApproved(a?.GetValue(fn) as byte[]) });
                    }
            }
            catch (Exception ex) { Log.Write("Autostart-Ordner: " + ex.Message); }
        }

        static string ResolveLink(string lnk)
        {
            try
            {
                dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                dynamic sc = sh.CreateShortcut(lnk);
                string t = sc.TargetPath; string a = sc.Arguments;
                return string.IsNullOrEmpty(t) ? null : t + (string.IsNullOrEmpty(a) ? "" : "\" " + a).TrimEnd('"');
            }
            catch { return null; }
        }

        static void ReadTasks(List<StartupEntry> list)
        {
            try
            {
                dynamic svc = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service"));
                svc.Connect();
                void Walk(dynamic folder)
                {
                    string fp = folder.Path;
                    if (fp.StartsWith("\\Microsoft", StringComparison.OrdinalIgnoreCase)) return;
                    foreach (dynamic t in folder.GetTasks(1))
                    {
                        try
                        {
                            bool logon = false;
                            foreach (dynamic tr in t.Definition.Triggers) { int ty = tr.Type; if (ty == 9 || ty == 8) logon = true; }
                            if (!logon) continue;
                            string cmd = "";
                            foreach (dynamic ac in t.Definition.Actions) { if ((int)ac.Type == 0) { string p = ac.Path; string ar = ac.Arguments; cmd = "\"" + p.Trim('"') + "\"" + (string.IsNullOrEmpty(ar) ? "" : " " + ar); break; } }
                            if (cmd == "") continue;
                            list.Add(new StartupEntry { Name = (string)t.Name, TaskPath = (string)t.Path, Command = cmd, Kind = StartupKind.Task, Enabled = (bool)t.Enabled });
                        }
                        catch { }
                    }
                    foreach (dynamic sub in folder.GetFolders(0)) Walk(sub);
                }
                Walk(svc.GetFolder("\\"));
            }
            catch (Exception ex) { Log.Write("Aufgabenplanung lesen: " + ex.Message); }
        }

        /// <summary>Task-Manager-Format: erstes Byte gerade = aktiv, ungerade = deaktiviert. Kein Eintrag = aktiv.</summary>
        static bool IsApproved(byte[] v) => v == null || v.Length == 0 || (v[0] & 1) == 0;

        public static bool SetEnabled(StartupEntry e, bool on, out string error)
        {
            error = null;
            if (Demo || !AppInfo.IsWindows) { e.Enabled = on; return true; }
            try
            {
                if (e.Kind == StartupKind.Task)
                {
                    dynamic svc = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service"));
                    svc.Connect();
                    var path = e.TaskPath; int cut = path.LastIndexOf('\\');
                    dynamic folder = svc.GetFolder(cut <= 0 ? "\\" : path.Substring(0, cut));
                    dynamic t = folder.GetTask(path.Substring(cut + 1));
                    t.Enabled = on;
                }
                else
                {
                    RegistryKey root = e.Kind == StartupKind.RunUser || e.Kind == StartupKind.FolderUser ? Registry.CurrentUser : Registry.LocalMachine;
                    string sub = e.Kind == StartupKind.RunMachine32 ? "Run32" : e.Kind == StartupKind.FolderUser || e.Kind == StartupKind.FolderCommon ? "StartupFolder" : "Run";
                    string valueName = sub == "StartupFolder" ? Path.GetFileName(e.FilePath) : e.Name;
                    using (var k = root.CreateSubKey(Approved + sub))
                    {
                        var data = new byte[12];
                        data[0] = (byte)(on ? 2 : 3);
                        if (!on) BitConverter.GetBytes(DateTime.Now.ToFileTimeUtc()).CopyTo(data, 4);
                        k.SetValue(valueName, data, RegistryValueKind.Binary);
                    }
                }
                e.Enabled = on;
                Log.Write("Autostart " + (on ? "aktiviert: " : "deaktiviert: ") + e.Name);
                return true;
            }
            catch (UnauthorizedAccessException) { error = "Dafür fehlen Administratorrechte."; }
            catch (Exception ex) { error = ex.Message; }
            Log.Write("Autostart ändern fehlgeschlagen (" + e.Name + "): " + error);
            return false;
        }

        /// <summary>Entfernt einen Eintrag dauerhaft. Registrierungseinträge werden gesichert und lassen sich wiederherstellen.</summary>
        public static bool Remove(StartupEntry e, out string error)
        {
            error = null;
            if (Demo || !AppInfo.IsWindows) { demoList.RemoveAll(x => x.Name == e.Name && x.Kind == e.Kind); Backup(e); return true; }
            try
            {
                switch (e.Kind)
                {
                    case StartupKind.RunUser: using (var k = Registry.CurrentUser.OpenSubKey(RunPath, true)) k?.DeleteValue(e.Name, false); break;
                    case StartupKind.RunMachine: using (var k = Registry.LocalMachine.OpenSubKey(RunPath, true)) k?.DeleteValue(e.Name, false); break;
                    case StartupKind.RunMachine32: using (var k = Registry.LocalMachine.OpenSubKey(Run32Path, true)) k?.DeleteValue(e.Name, false); break;
                    case StartupKind.FolderUser:
                    case StartupKind.FolderCommon:
                        var bdir = Path.Combine(Paths.DataDir, "Autostart-Sicherung"); Directory.CreateDirectory(bdir);
                        File.Copy(e.FilePath, Path.Combine(bdir, Path.GetFileName(e.FilePath)), true);
                        File.Delete(e.FilePath); break;
                    default: error = "Aufgaben lassen sich hier nur deaktivieren."; return false;
                }
                Backup(e);
                Log.Write("Autostart entfernt: " + e.Name);
                return true;
            }
            catch (UnauthorizedAccessException) { error = "Dafür fehlen Administratorrechte."; }
            catch (Exception ex) { error = ex.Message; }
            return false;
        }

        static void Backup(StartupEntry e)
        {
            var ini = Ini.Load(BackupFile);
            ini.Set(((int)e.Kind) + "|" + e.Name, e.Kind == StartupKind.FolderUser || e.Kind == StartupKind.FolderCommon ? e.FilePath : e.Command);
            ini.Save(BackupFile);
        }

        public static List<(StartupKind kind, string name, string value)> Removed()
        {
            var ini = Ini.Load(BackupFile);
            var res = new List<(StartupKind, string, string)>();
            foreach (var k in ini.Keys)
            {
                var i = k.IndexOf('|'); if (i < 1 || !int.TryParse(k.Substring(0, i), out var kind)) continue;
                var v = ini.Get(k, ""); if (string.IsNullOrEmpty(v)) continue;
                res.Add(((StartupKind)kind, k.Substring(i + 1), v));
            }
            return res;
        }

        public static bool Restore(StartupKind kind, string name, string value, out string error)
        {
            error = null;
            try
            {
                if (!(Demo || !AppInfo.IsWindows))
                    switch (kind)
                    {
                        case StartupKind.RunUser: using (var k = Registry.CurrentUser.CreateSubKey(RunPath)) k.SetValue(name, value); break;
                        case StartupKind.RunMachine: using (var k = Registry.LocalMachine.CreateSubKey(RunPath)) k.SetValue(name, value); break;
                        case StartupKind.RunMachine32: using (var k = Registry.LocalMachine.CreateSubKey(Run32Path)) k.SetValue(name, value); break;
                        default:
                            var src = Path.Combine(Paths.DataDir, "Autostart-Sicherung", Path.GetFileName(value));
                            File.Copy(src, value, true); break;
                    }
                else demoList.Add(new StartupEntry { Name = name, Command = value, Kind = kind, Enabled = true, Publisher = "" });
                var ini = Ini.Load(BackupFile); ini.Set(((int)kind) + "|" + name, ""); ini.Save(BackupFile);
                return true;
            }
            catch (Exception ex) { error = ex.Message; return false; }
        }

        /// <summary>Fügt ein Programm für den aktuellen Benutzer hinzu.</summary>
        public static bool Add(string exe, string args, out string error)
        {
            error = null;
            var name = Path.GetFileNameWithoutExtension(exe);
            var cmd = "\"" + exe + "\"" + (string.IsNullOrWhiteSpace(args) ? "" : " " + args.Trim());
            if (Demo || !AppInfo.IsWindows) { demoList.Add(new StartupEntry { Name = name, Command = cmd, Kind = StartupKind.RunUser, Enabled = true }); return true; }
            try { using (var k = Registry.CurrentUser.CreateSubKey(RunPath)) k.SetValue(name, cmd); return true; }
            catch (Exception ex) { error = ex.Message; return false; }
        }

        public static string ExtractPath(string cmd)
        {
            if (string.IsNullOrWhiteSpace(cmd)) return null;
            cmd = Environment.ExpandEnvironmentVariables(cmd.Trim());
            if (cmd.StartsWith("\"")) { int e = cmd.IndexOf('"', 1); return e > 1 ? cmd.Substring(1, e - 1) : null; }
            int exe = cmd.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            return exe > 0 ? cmd.Substring(0, exe + 4) : cmd.Split(' ')[0];
        }
    }
}
