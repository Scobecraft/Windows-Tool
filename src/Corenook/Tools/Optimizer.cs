using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using Corenook.Core;
using Corenook.Privacy;

namespace Corenook.Tools
{
    /// <summary>Eine Leistungs-Einstellung. Entweder Registry-Werte (über die Tweaks-Mechanik mit Sicherung) oder eigene Logik.</summary>
    public sealed class OptItem
    {
        public string Id, Group, Title, Desc, Info;
        public Corenook.Privacy.Level Level;
        public bool Restart;            // wirkt erst nach Neustart/Abmelden
        public bool LaptopWarn;         // auf Akku-Geräten eher nicht
        public Tweak Tweak;
        public Func<bool> CustomIsOn; public Func<bool, bool> CustomSet;
        public Action After;            // nach dem Schreiben sofort anwenden (z. B. Maus)
        public Func<bool> Applies = () => true;
    }

    public static class Optimizer
    {
        public static readonly string[] Groups = { "Energie", "Spiele", "Windows-Oberfläche", "Hintergrund und Start", "Eingabe und Netzwerk" };
        public static readonly List<OptItem> All = new List<OptItem>();
        static readonly HashSet<string> demoOn = new HashSet<string>();
        static bool Demo => Tweaks.Demo;
        static bool Win11 => Tweaks.IsWin11;
        static string BackupFile => System.IO.Path.Combine(Paths.DataDir, "optimieren-sicherung.ini");

        const RegistryHive LM = RegistryHive.LocalMachine, CU = RegistryHive.CurrentUser;
        const string MM = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile";

        static OptItem R(string group, string id, Corenook.Privacy.Level lvl, string title, string desc, params (RegistryHive h, string path, string name, object on)[] vals)
        {
            var t = new Tweak { Id = "opt-" + id, Category = group, Level = lvl, Title = title, Desc = desc };
            foreach (var v in vals) t.Values.Add(new RegVal { Hive = v.h, Path = v.path, Name = v.name, On = v.on, Kind = v.on is string ? RegistryValueKind.String : RegistryValueKind.DWord });
            var o = new OptItem { Id = id, Group = group, Level = lvl, Title = title, Desc = desc, Tweak = t };
            All.Add(o); return o;
        }

        static Optimizer()
        {
            var L = Corenook.Privacy.Level.Limited; var G = Corenook.Privacy.Level.Recommended;

            // ---------------- Energie ----------------
            All.Add(new OptItem
            {
                Id = "powerplan", Group = "Energie", Level = G, LaptopWarn = true,
                Title = "Energiesparplan „Höchstleistung“",
                Desc = "Prozessor taktet nicht mehr herunter, reagiert schneller. Braucht etwas mehr Strom.",
                Info = "Corenook aktiviert „Ultimative Leistung“ bzw. „Höchstleistung“. Der Prozessor bleibt dann auf hohem Takt und wacht nicht erst aus Stromsparzuständen auf – Spiele und Programme reagieren direkter.\n\nNachteil: etwas höherer Stromverbrauch und Wärme im Leerlauf. Auf Laptops im Akkubetrieb nicht empfohlen.\n\nAusschalten stellt den Plan wieder her, der vorher aktiv war.",
                CustomIsOn = PowerPlanIsHigh, CustomSet = SetPowerPlan,
            });
            R("Energie", "throttle", L, "Energiedrosselung für Hintergrundprozesse aus", "Windows bremst Programme im Hintergrund nicht mehr ab. Gut für Streaming und Rendern, kostet Akku.",
                (LM, @"SYSTEM\CurrentControlSet\Control\Power\PowerThrottling", "PowerThrottlingOff", 1)).LaptopWarn = true;

            // ---------------- Spiele ----------------
            R("Spiele", "gamemode", G, "Spielmodus einschalten", "Windows gibt dem laufenden Spiel Vorrang und hält Updates und Benachrichtigungen zurück.",
                (CU, @"Software\Microsoft\GameBar", "AutoGameModeEnabled", 1), (CU, @"Software\Microsoft\GameBar", "AllowAutoGameMode", 1));
            R("Spiele", "gamedvr", G, "Hintergrundaufnahme (Game DVR) aus", "Die Xbox Game Bar zeichnet nicht mehr ständig im Hintergrund auf – spart Leistung in Spielen.",
                (CU, @"System\GameConfigStore", "GameDVR_Enabled", 0), (CU, @"Software\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled", 0));
            var hags = R("Spiele", "hags", G, "Hardwarebeschleunigte GPU-Planung", "Die Grafikkarte verwaltet ihren Speicher selbst – weniger Verzögerung. Wirkt nach einem Neustart.",
                (LM, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode", 2));
            hags.Restart = true;
            hags.Info = "Ab Windows 10 2004 mit aktuellen NVIDIA-, AMD- oder Intel-Treibern. Verringert die Eingabeverzögerung und entlastet den Prozessor. Bei sehr alten Grafikkarten ohne Auswirkung.\n\nFalls ein Spiel danach ruckelt oder abstürzt: einfach wieder ausschalten und neu starten.";
            R("Spiele", "gamesprio", G, "Spielen mehr Rechenzeit geben", "Windows plant Spiele mit höherer Priorität für Prozessor und Grafikkarte ein.",
                (LM, MM + @"\Tasks\Games", "GPU Priority", 8), (LM, MM + @"\Tasks\Games", "Priority", 6),
                (LM, MM + @"\Tasks\Games", "Scheduling Category", "High"), (LM, MM + @"\Tasks\Games", "SFIO Priority", "High"));
            R("Spiele", "responsiveness", L, "Weniger Rechenzeit für Hintergrund-Multimedia", "Reserviert nur noch 10 % statt 20 % der CPU für Hintergrunddienste beim Spielen.",
                (LM, MM, "SystemResponsiveness", 10));

            // ---------------- Oberfläche ----------------
            var anim = R("Windows-Oberfläche", "animations", L, "Fenster-Animationen aus", "Fenster öffnen und minimieren sich sofort statt mit Animation – fühlt sich schneller an.",
                (CU, @"Control Panel\Desktop\WindowMetrics", "MinAnimate", "0"), (CU, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "TaskbarAnimations", 0));
            anim.After = ApplyAnimations;
            var transp = R("Windows-Oberfläche", "transparency", L, "Transparenzeffekte aus", "Startmenü und Taskleiste ohne Glas-Effekt. Entlastet ältere Grafikchips etwas.",
                (CU, @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency", 0));
            transp.After = BroadcastSettings;
            R("Windows-Oberfläche", "menudelay", G, "Menüs sofort öffnen", "Untermenüs erscheinen ohne die übliche Verzögerung von 0,4 Sekunden.",
                (CU, @"Control Panel\Desktop", "MenuShowDelay", "50")).Restart = true;

            // ---------------- Hintergrund und Start ----------------
            R("Hintergrund und Start", "startupdelay", G, "Autostart-Programme ohne Wartezeit starten", "Windows wartet nach der Anmeldung nicht mehr einige Sekunden, bevor es Autostart-Programme lädt.",
                (CU, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Serialize", "StartupDelayInMSec", 0));
            var bg10 = R("Hintergrund und Start", "bgapps", L, "Hintergrund-Apps aus", "Store-Apps (Wetter, Mail, News …) laufen nicht mehr im Hintergrund. Benachrichtigungen dieser Apps kommen dann erst beim Öffnen.",
                (CU, @"Software\Microsoft\Windows\CurrentVersion\BackgroundAccessApplications", "GlobalUserDisabled", 1), (CU, @"Software\Microsoft\Windows\CurrentVersion\Search", "BackgroundAppGlobalToggle", 0));
            bg10.Applies = () => !Win11;
            var bg11 = R("Hintergrund und Start", "bgapps11", L, "Hintergrund-Apps aus", "Store-Apps (Wetter, Mail, News …) laufen nicht mehr im Hintergrund. Benachrichtigungen dieser Apps kommen dann erst beim Öffnen.",
                (LM, @"SOFTWARE\Policies\Microsoft\Windows\AppPrivacy", "LetAppsRunInBackground", 2));
            bg11.Applies = () => Win11;
            R("Hintergrund und Start", "tips", G, "Tipps und Vorschläge von Windows aus", "Keine „Erste Schritte“-Hinweise und App-Vorschläge mehr, die im Hintergrund nachgeladen werden.",
                (CU, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-338389Enabled", 0),
                (CU, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SystemPaneSuggestionsEnabled", 0),
                (CU, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SilentInstalledAppsEnabled", 0));

            // ---------------- Eingabe und Netzwerk ----------------
            var mouse = R("Eingabe und Netzwerk", "mouseaccel", G, "Mausbeschleunigung aus", "Der Mauszeiger bewegt sich immer gleich weit, egal wie schnell du die Maus bewegst – präziser beim Zielen.",
                (CU, @"Control Panel\Mouse", "MouseSpeed", "0"), (CU, @"Control Panel\Mouse", "MouseThreshold1", "0"), (CU, @"Control Panel\Mouse", "MouseThreshold2", "0"));
            mouse.After = ApplyMouse;
            mouse.Info = "Windows nennt das „Zeigerbeschleunigung verbessern“. Mit Beschleunigung fährt der Zeiger bei schneller Handbewegung weiter. Ohne ist die Bewegung immer gleich – das Muskelgedächtnis funktioniert besser, darum schalten fast alle Spieler sie aus.\n\nGilt sofort.";
            R("Eingabe und Netzwerk", "netthrottle", L, "Netzwerkdrosselung bei Multimedia aus", "Windows bremst den Netzwerkverkehr nicht mehr, während Musik oder Videos laufen.",
                (LM, MM, "NetworkThrottlingIndex", unchecked((int)0xFFFFFFFF))).Restart = true;
        }

        public static IEnumerable<OptItem> Visible => All.Where(o => o.Applies());

        public static bool IsOn(OptItem o)
        {
            if (o.CustomIsOn != null) { if (Demo) return demoOn.Contains(o.Id); try { return o.CustomIsOn(); } catch { return false; } }
            return Tweaks.IsOn(o.Tweak);
        }
        public static bool Touched(OptItem o) => o.CustomIsOn != null ? (Demo ? demoOn.Contains(o.Id) : Ini.Load(BackupFile).Get(o.Id, null) != null) : Tweaks.Touched(o.Tweak);

        public static bool Set(OptItem o, bool on)
        {
            bool ok;
            if (o.CustomSet != null)
            {
                if (Demo) { if (on) demoOn.Add(o.Id); else demoOn.Remove(o.Id); return true; }
                try { ok = o.CustomSet(on); } catch (Exception ex) { Log.Write("Optimieren " + o.Id + ": " + ex.Message); ok = false; }
            }
            else ok = Tweaks.Set(o.Tweak, on);
            if (!Demo && o.After != null) { try { o.After(); } catch (Exception ex) { Log.Write("Optimieren anwenden " + o.Id + ": " + ex.Message); } }
            Log.Write("Optimieren: " + o.Title + " → " + (on ? "an" : "aus") + (ok ? "" : " (fehlgeschlagen)"));
            return ok;
        }

        /// <summary>Kurzbeschreibung des aktiven Energiesparplans (für die Übersicht).</summary>
        public static string PowerPlanName()
        {
            if (Demo) return demoOn.Contains("powerplan") ? "Ultimative Leistung" : "Ausbalanciert";
            var r = Shell.Run("powercfg.exe", "/getactivescheme", 10000);
            var m = Regex.Match(r.Output ?? "", @"\(([^)]+)\)");
            return m.Success ? m.Groups[1].Value : "unbekannt";
        }

        // ---------------- Energiesparplan ----------------
        const string Ultimate = "e9a42b02-d5df-448d-aa00-03f14749eb61", High = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c", Balanced = "381b4222-f694-41f0-9685-ff5bb260df2e";
        static readonly Regex GuidRx = new Regex(@"[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}", RegexOptions.IgnoreCase);
        static readonly Regex HighName = new Regex(@"Ultimat|Höchstleistung|High performance|Hohe Leistung", RegexOptions.IgnoreCase);

        static string ActiveScheme(out string name)
        {
            var o = Shell.Run("powercfg.exe", "/getactivescheme", 10000).Output ?? "";
            var n = Regex.Match(o, @"\(([^)]+)\)"); name = n.Success ? n.Groups[1].Value : "";
            var g = GuidRx.Match(o); return g.Success ? g.Value.ToLowerInvariant() : null;
        }
        static bool PowerPlanIsHigh()
        {
            var g = ActiveScheme(out var name);
            return g == Ultimate || g == High || HighName.IsMatch(name);
        }
        static bool SetPowerPlan(bool on)
        {
            var backup = Ini.Load(BackupFile);
            if (on)
            {
                var cur = ActiveScheme(out var curName);
                if (cur != null && !HighName.IsMatch(curName) && backup.Get("powerplan", null) == null) { backup.Set("powerplan", cur); backup.Save(BackupFile); }
                // Vorhandenen Hochleistungsplan suchen, sonst „Ultimative Leistung“ anlegen, sonst „Höchstleistung“
                string target = null;
                foreach (var line in (Shell.Run("powercfg.exe", "/list", 10000).Output ?? "").Split('\n'))
                {
                    var g = GuidRx.Match(line);
                    if (g.Success && (HighName.IsMatch(line) || g.Value.Equals(Ultimate, StringComparison.OrdinalIgnoreCase))) { target = g.Value; if (Regex.IsMatch(line, "Ultimat", RegexOptions.IgnoreCase)) break; }
                }
                if (target == null)
                {
                    var dup = Shell.Run("powercfg.exe", "-duplicatescheme " + Ultimate, 15000);
                    var g = GuidRx.Match(dup.Output ?? "");
                    target = dup.Ok && g.Success ? g.Value : High;
                }
                var r = Shell.Run("powercfg.exe", "/setactive " + target, 10000);
                if (!r.Ok && target != High) r = Shell.Run("powercfg.exe", "/setactive " + High, 10000);
                return r.Ok;
            }
            else
            {
                var prev = backup.Get("powerplan", Balanced);
                var r = Shell.Run("powercfg.exe", "/setactive " + prev, 10000);
                if (!r.Ok) r = Shell.Run("powercfg.exe", "/setactive " + Balanced, 10000);
                backup.Remove("powerplan"); try { backup.Save(BackupFile); } catch { }
                return r.Ok;
            }
        }

        // ---------------- Sofort anwenden ----------------
        [DllImport("user32.dll", SetLastError = true)] static extern bool SystemParametersInfo(uint action, uint param, int[] vparam, uint winIni);
        [DllImport("user32.dll", SetLastError = true)] static extern bool SystemParametersInfo(uint action, uint param, ref ANIMATIONINFO vparam, uint winIni);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessageTimeout(IntPtr h, uint msg, IntPtr w, string l, uint flags, uint timeout, out IntPtr result);
        [StructLayout(LayoutKind.Sequential)] struct ANIMATIONINFO { public uint cbSize; public int iMinAnimate; }

        static int RegInt(string path, string name, int def)
        {
            using (var k = Registry.CurrentUser.OpenSubKey(path)) return int.TryParse(Convert.ToString(k?.GetValue(name)), out var v) ? v : def;
        }
        static void ApplyMouse()
        {
            var p = new[] { RegInt(@"Control Panel\Mouse", "MouseThreshold1", 6), RegInt(@"Control Panel\Mouse", "MouseThreshold2", 10), RegInt(@"Control Panel\Mouse", "MouseSpeed", 1) };
            SystemParametersInfo(0x0004 /*SPI_SETMOUSE*/, 0, p, 0x02);
        }
        static void ApplyAnimations()
        {
            var a = new ANIMATIONINFO { cbSize = (uint)Marshal.SizeOf(typeof(ANIMATIONINFO)), iMinAnimate = RegInt(@"Control Panel\Desktop\WindowMetrics", "MinAnimate", 1) };
            SystemParametersInfo(0x0049 /*SPI_SETANIMATION*/, a.cbSize, ref a, 0x02);
            BroadcastSettings();
        }
        static void BroadcastSettings()
        {
            SendMessageTimeout((IntPtr)0xFFFF, 0x001A /*WM_SETTINGCHANGE*/, IntPtr.Zero, "ImmersiveColorSet", 0x0002, 1000, out _);
            SendMessageTimeout((IntPtr)0xFFFF, 0x001A, IntPtr.Zero, "WindowMetrics", 0x0002, 1000, out _);
        }

        // ---------------- Arbeitsspeicher freigeben ----------------
        [DllImport("psapi.dll")] static extern bool EmptyWorkingSet(IntPtr h);
        [DllImport("ntdll.dll")] static extern int NtSetSystemInformation(int infoClass, ref int info, int length);
        [DllImport("advapi32.dll", SetLastError = true)] static extern bool OpenProcessToken(IntPtr h, uint access, out IntPtr token);
        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool LookupPrivilegeValue(string sys, string name, out long luid);
        [DllImport("advapi32.dll", SetLastError = true)] static extern bool AdjustTokenPrivileges(IntPtr token, bool disableAll, ref TOKEN_PRIVILEGES newState, int len, IntPtr prev, IntPtr retLen);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [StructLayout(LayoutKind.Sequential, Pack = 4)] struct TOKEN_PRIVILEGES { public int Count; public long Luid; public int Attr; }
        [StructLayout(LayoutKind.Sequential)] struct MEMORYSTATUSEX { public uint dwLength, dwMemoryLoad; public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual; }
        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX m);

        public static (long total, long avail) Memory()
        {
            if (!AppInfo.IsWindows) return (16L << 30, 7L << 30);
            var m = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX)) };
            return GlobalMemoryStatusEx(ref m) ? ((long)m.ullTotalPhys, (long)m.ullAvailPhys) : (0, 0);
        }

        static bool EnablePrivilege(string name)
        {
            if (!OpenProcessToken(Process.GetCurrentProcess().Handle, 0x0020 | 0x0008, out var tok)) return false;
            try
            {
                if (!LookupPrivilegeValue(null, name, out var luid)) return false;
                var tp = new TOKEN_PRIVILEGES { Count = 1, Luid = luid, Attr = 2 };
                return AdjustTokenPrivileges(tok, false, ref tp, 0, IntPtr.Zero, IntPtr.Zero) && Marshal.GetLastWin32Error() == 0;
            }
            finally { CloseHandle(tok); }
        }

        /// <summary>Verkleinert die Arbeitsspeicher-Belegung aller Programme und leert die Standby-Liste. Liefert freigegebene Bytes und Anzahl Programme.</summary>
        public static (long freed, int procs) FreeMemory()
        {
            if (AppInfo.Fake) { System.Threading.Thread.Sleep(1500); return (2_840_000_000, 148); }
            var before = Memory().avail; int n = 0;
            foreach (var p in Process.GetProcesses())
            {
                try { if (p.Id > 4 && EmptyWorkingSet(p.Handle)) n++; } catch { }
                finally { p.Dispose(); }
            }
            try
            {
                if (EnablePrivilege("SeProfileSingleProcessPrivilege"))
                {
                    int cmd = 4; // MemoryPurgeStandbyList
                    NtSetSystemInformation(80 /*SystemMemoryListInformation*/, ref cmd, sizeof(int));
                }
            }
            catch (Exception ex) { Log.Write("Standby-Liste: " + ex.Message); }
            System.Threading.Thread.Sleep(500);
            return (Math.Max(0, Memory().avail - before), n);
        }
    }
}
