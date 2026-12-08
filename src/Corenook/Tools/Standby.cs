using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Corenook.Core;

namespace Corenook.Tools
{
    public sealed class WakeEvent { public DateTime Slept, Woke; public string Source; }
    public sealed class StandbyBlocker { public string Kind, Who, Reason; }
    public sealed class SleepDrain { public DateTime Start; public TimeSpan Duration; public double Percent; public double PerHour => Duration.TotalHours > 0 ? Percent / Duration.TotalHours : 0; }

    /// <summary>Standby-Detektiv: Warum wacht der PC auf, was verhindert den Standby, wie viel Akku geht über Nacht verloren?</summary>
    public static class Standby
    {
        static string DisabledFile => Path.Combine(Paths.DataDir, "wake-disabled.txt");

        // ---------------- Weck-Verlauf ----------------
        public static List<WakeEvent> History(int days = 14)
        {
            if (AppInfo.Fake)
            {
                var n = DateTime.Today;
                return new List<WakeEvent>
                {
                    new WakeEvent { Slept = n.AddHours(-1.5), Woke = n.AddHours(7.2), Source = "Gerät – HID-Tastatur (USB)" },
                    new WakeEvent { Slept = n.AddDays(-1).AddHours(2.1), Woke = n.AddDays(-1).AddHours(3.0), Source = "Zeitgeber – Windows Update (Neustart nach Updates)" },
                    new WakeEvent { Slept = n.AddDays(-1).AddHours(-0.8), Woke = n.AddDays(-1).AddHours(2.0), Source = "Gerät – Realtek Gaming 2.5GbE Family Controller" },
                    new WakeEvent { Slept = n.AddDays(-2).AddHours(-1), Woke = n.AddDays(-2).AddHours(7), Source = "Netzschalter" },
                };
            }
            return ReadHistory(days);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static List<WakeEvent> ReadHistory(int days)
        {
            var res = new List<WakeEvent>();
            var q = new System.Diagnostics.Eventing.Reader.EventLogQuery("System", System.Diagnostics.Eventing.Reader.PathType.LogName,
                "*[System[Provider[@Name='Microsoft-Windows-Power-Troubleshooter'] and EventID=1 and TimeCreated[timediff(@SystemTime) <= " + (long)days * 86400000 + "]]]") { ReverseDirection = true };
            using (var rd = new System.Diagnostics.Eventing.Reader.EventLogReader(q))
                for (var ev = rd.ReadEvent(); ev != null && res.Count < 30; ev = rd.ReadEvent())
                    using (ev)
                    {
                        try
                        {
                            var x = XDocument.Parse(ev.ToXml());
                            string D(string name) => x.Descendants().FirstOrDefault(e => e.Name.LocalName == "Data" && (string)e.Attribute("Name") == name)?.Value;
                            var w = new WakeEvent { Source = D("WakeSourceText") };
                            DateTime.TryParse(D("SleepTime"), null, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var s);
                            DateTime.TryParse(D("WakeTime"), null, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var wk);
                            w.Slept = s == DateTime.MinValue ? DateTime.MinValue : s.ToLocalTime();
                            w.Woke = wk == DateTime.MinValue ? (ev.TimeCreated ?? DateTime.MinValue) : wk.ToLocalTime();
                            int.TryParse(D("WakeSourceType"), out int type);
                            w.Source = Source(type, w.Source);
                            res.Add(w);
                        }
                        catch { }
                    }
            return res;
        }

        static string Source(int type, string text)
        {
            text = (text ?? "").Trim();
            string kind;
            switch (type)
            {
                case 1: kind = "Gerät"; break;
                case 3: kind = "Zeitgeber"; break;
                case 4: kind = "Netzschalter"; break;
                case 5: kind = "Deckel geöffnet"; break;
                default: kind = null; break;
            }
            if (kind == null && text.Length == 0) return "Unbekannt (oft Tastatur, Maus oder Netzwerk)";
            if (kind == null) return text;
            return text.Length == 0 ? kind : kind + " – " + text;
        }

        // ---------------- Was verhindert den Standby? ----------------
        public static List<StandbyBlocker> Requests()
        {
            if (AppInfo.Fake) return new List<StandbyBlocker>
            {
                new StandbyBlocker { Kind = "Bildschirm bleibt an", Who = "chrome.exe", Reason = "Video Wake Lock" },
                new StandbyBlocker { Kind = "PC bleibt wach", Who = "Audiostream (Realtek High Definition Audio)", Reason = "Ein Programm spielt Ton ab" },
            };
            var r = Shell.Run("powercfg.exe", "/requests", 20000);
            var res = new List<StandbyBlocker>();
            string kind = null; StandbyBlocker cur = null;
            foreach (var raw in (r.Output ?? "").Split('\n'))
            {
                var l = raw.Trim();
                if (Regex.IsMatch(l, @"^[A-Z]+:$")) { kind = Kind(l.TrimEnd(':')); cur = null; continue; }
                if (kind == null || l.Length == 0) continue;
                if (l.StartsWith("["))
                {
                    var who = Regex.Replace(l, @"^\[[^\]]+\]\s*", "");
                    if (who.Contains("\\")) who = Path.GetFileName(who);
                    cur = new StandbyBlocker { Kind = kind, Who = who }; res.Add(cur);
                }
                else if (cur != null && cur.Reason == null) cur.Reason = l;
            }
            return res;
        }

        static string Kind(string k)
        {
            switch (k)
            {
                case "DISPLAY": return "Bildschirm bleibt an";
                case "SYSTEM": return "PC bleibt wach";
                case "AWAYMODE": return "Abwesenheitsmodus";
                case "EXECUTION": return "Programm läuft weiter";
                case "PERFBOOST": return "Leistungsschub";
                case "ACTIVELOCKSCREEN": return "Sperrbildschirm bleibt an";
                default: return k;
            }
        }

        // ---------------- Weck-Timer ----------------
        public static List<string> WakeTimers()
        {
            if (AppInfo.Fake) return new List<string> { "Aufgabenplanung: \\Microsoft\\Windows\\UpdateOrchestrator\\Reboot" };
            var r = Shell.Run("powercfg.exe", "/waketimers", 20000);
            var res = new List<string>();
            foreach (var raw in (r.Output ?? "").Split('\n'))
            {
                var l = raw.Trim();
                var m = Regex.Match(l, @"\[([^\]]+)\]\s*(.+?)(\s+(läuft|expires|bis|until)\b.*)?$", RegexOptions.IgnoreCase);
                if (m.Success) res.Add(m.Groups[2].Value.Trim().TrimEnd('.'));
            }
            return res.Distinct().ToList();
        }

        /// <summary>Weck-Timer erlaubt? (1 = ja, 0 = nein, 2 = nur wichtige)</summary>
        public static int TimersAllowed()
        {
            if (AppInfo.Fake) return 1;
            var r = Shell.Run("powercfg.exe", "/q SCHEME_CURRENT SUB_SLEEP RTCWAKE", 15000);
            var hex = Regex.Matches(r.Output ?? "", @"0x([0-9a-fA-F]{8})").Cast<Match>().Select(m => Convert.ToInt32(m.Groups[1].Value, 16)).ToList();
            if (hex.Count < 2) return -1;
            return Math.Max(hex[hex.Count - 1], hex[hex.Count - 2]) == 0 ? 0 : hex[hex.Count - 2];
        }

        public static string SetTimersAllowed(bool on)
        {
            if (AppInfo.Fake) return null;
            int v = on ? 1 : 0;
            var a = Shell.Run("powercfg.exe", "/setacvalueindex SCHEME_CURRENT SUB_SLEEP RTCWAKE " + v, 15000);
            var b = Shell.Run("powercfg.exe", "/setdcvalueindex SCHEME_CURRENT SUB_SLEEP RTCWAKE " + v, 15000);
            Shell.Run("powercfg.exe", "/setactive SCHEME_CURRENT", 15000);
            Log.Write("Weck-Timer " + (on ? "erlaubt" : "verboten") + ": " + a.Exit + "/" + b.Exit);
            return a.Ok ? null : "Ließ sich nicht ändern: " + a.Output?.Trim();
        }

        // ---------------- Geräte, die wecken dürfen ----------------
        public static List<string> WakeDevices()
        {
            if (AppInfo.Fake) return new List<string> { "HID-Tastatur (USB)", "HID-konforme Maus", "Realtek Gaming 2.5GbE Family Controller" };
            var r = Shell.Run("powercfg.exe", "/devicequery wake_armed", 20000);
            return (r.Output ?? "").Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && !Regex.IsMatch(l, "^(KEINE|NONE|NO DEVICES|Keine)\\.?$", RegexOptions.IgnoreCase)).Distinct().ToList();
        }

        public static List<string> DisabledByCorenook()
        {
            try { return File.Exists(DisabledFile) ? File.ReadAllLines(DisabledFile).Where(l => l.Trim().Length > 0).Distinct().ToList() : new List<string>(); }
            catch { return new List<string>(); }
        }

        public static string SetDeviceWake(string name, bool on)
        {
            var list = DisabledByCorenook();
            if (!AppInfo.Fake)
            {
                var r = Shell.Run("powercfg.exe", (on ? "/deviceenablewake " : "/devicedisablewake ") + Shell.Arg(name), 20000);
                Log.Write("Wecken " + (on ? "erlaubt" : "verboten") + " für " + name + ": " + r.Exit);
                if (!r.Ok) return "Ließ sich nicht ändern: " + r.Output?.Trim();
            }
            if (on) list.Remove(name); else if (!list.Contains(name)) list.Add(name);
            try { File.WriteAllLines(DisabledFile, list); } catch { }
            return null;
        }

        // ---------------- Akkuverlust im Standby ----------------
        public static List<SleepDrain> Drain()
        {
            if (AppInfo.Fake)
            {
                var n = DateTime.Today;
                return new List<SleepDrain>
                {
                    new SleepDrain { Start = n.AddHours(-1.2), Duration = TimeSpan.FromHours(8.1), Percent = 14 },
                    new SleepDrain { Start = n.AddDays(-1).AddHours(-0.5), Duration = TimeSpan.FromHours(7.4), Percent = 11 },
                    new SleepDrain { Start = n.AddDays(-2).AddHours(13), Duration = TimeSpan.FromHours(2.2), Percent = 2 },
                };
            }
            var file = Path.Combine(Path.GetTempPath(), "corenook-battery.xml");
            try
            {
                var r = Shell.Run("powercfg.exe", "/batteryreport /xml /output " + Shell.Arg(file), 60000);
                if (!File.Exists(file)) return new List<SleepDrain>();
                var x = XDocument.Load(file);
                var e = x.Descendants().Where(d => d.Name.LocalName == "UsageEntry").ToList();
                var res = new List<SleepDrain>();
                for (int i = 0; i + 1 < e.Count; i++)
                {
                    var t = ((string)e[i].Attribute("EntryType") ?? "");
                    if (!(t.IndexOf("Suspend", StringComparison.OrdinalIgnoreCase) >= 0 || t.IndexOf("Standby", StringComparison.OrdinalIgnoreCase) >= 0)) continue;
                    if ((string)e[i].Attribute("Ac") == "1" || (string)e[i + 1].Attribute("Ac") == "1") continue;
                    if (!DateTime.TryParse((string)e[i].Attribute("LocalTimestamp") ?? (string)e[i].Attribute("Timestamp"), out var s)) continue;
                    if (!DateTime.TryParse((string)e[i + 1].Attribute("LocalTimestamp") ?? (string)e[i + 1].Attribute("Timestamp"), out var w)) continue;
                    double c0 = Num(e[i], "ChargeCapacity"), c1 = Num(e[i + 1], "ChargeCapacity"), full = Num(e[i], "FullChargeCapacity");
                    if (full <= 0 || c0 <= 0 || w <= s || (w - s).TotalMinutes < 30) continue;
                    res.Add(new SleepDrain { Start = s, Duration = w - s, Percent = Math.Max(0, (c0 - c1) / full * 100) });
                }
                return res.OrderByDescending(d => d.Start).Take(10).ToList();
            }
            finally { try { File.Delete(file); } catch { } }
        }

        static double Num(XElement e, string a) => double.TryParse((string)e.Attribute(a), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : 0;

        /// <summary>Nach einiger Zeit im Standby in den Ruhezustand wechseln (spart Akku über Nacht). 0 = aus.</summary>
        public static string SetHibernateAfter(int minutes)
        {
            if (AppInfo.Fake) return null;
            var r = Shell.Run("powercfg.exe", "/change hibernate-timeout-dc " + minutes, 15000);
            if (!r.Ok) return "Ließ sich nicht einstellen. Ist der Ruhezustand ausgeschaltet? (" + r.Output?.Trim() + ")";
            return null;
        }
    }
}
