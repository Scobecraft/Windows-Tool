using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Corenook.Core;

namespace Corenook.Info
{
    public enum Impact { Info, Small, Medium, Large }

    public sealed class Finding
    {
        public Impact Impact; public string Title, Text, Component;
    }

    public sealed class Suggestion
    {
        public string Component, Title, Text; public double CostEur = double.NaN; public int GainPct; public string Search;
    }

    /// <summary>Wert eines Bauteils: damals (UVP), heute (Schätzung oder eigener Preis).</summary>
    public sealed class Valuation
    {
        public Part Part; public double ThenEur = double.NaN, NowEur = double.NaN; public bool NowIsUser; public DateTime Release; public string Basis = "";
    }

    /// <summary>Regelbasierte Engpass-Analyse und Upgrade-Vorschläge.</summary>
    public static class Advisor
    {
        /// <summary>Höchste GPU-Leistung, die eine CPU in Spielen (1440p) noch gut versorgt.</summary>
        static double GpuCapFor(DbEntry cpu) => Math.Max(10, (cpu.Game - 30) * 1.6);

        public static List<Finding> Analyze(Inventory inv, Bench.CoolingResult[] cooling = null)
        {
            var f = new List<Finding>();
            var cpu = inv.Cpu?.Db; var gpu = inv.Gpu?.Db;
            if (cpu != null && gpu != null && !(inv.Gpu?.IsLaptopGpu ?? false) && !(inv.IsLaptop && inv.Battery != null))
            {
                double cap = GpuCapFor(cpu);
                if (gpu.Perf > cap * 1.15)
                    f.Add(new Finding { Impact = gpu.Perf > cap * 1.5 ? Impact.Large : Impact.Medium, Component = "Prozessor", Title = "Der Prozessor bremst die Grafikkarte",
                        Text = cpu.Name + " kann die " + gpu.Name + " in vielen Spielen nicht voll auslasten. Du verschenkst grob " + Math.Round((1 - cap / gpu.Perf) * 100) + " % der Grafikleistung – vor allem bei hohen Bildraten und in Full HD." });
                else if (gpu.Perf < cap * 0.45)
                    f.Add(new Finding { Impact = Impact.Medium, Component = "Grafikkarte", Title = "Die Grafikkarte ist das schwächste Glied",
                        Text = "Der " + cpu.Name + " hätte Reserven für eine deutlich stärkere Grafikkarte. Für Spiele bringt ein GPU-Upgrade hier am meisten." });
                else
                    f.Add(new Finding { Impact = Impact.Info, Component = "Balance", Title = "Prozessor und Grafikkarte passen gut zusammen", Text = "Keine Komponente bremst die andere spürbar aus." });
            }
            if (gpu != null && gpu.Vram > 0 && gpu.Vram < 8)
                f.Add(new Finding { Impact = Impact.Medium, Component = "Grafikkarte", Title = "Wenig Grafikspeicher (" + gpu.Vram + " GB)", Text = "Aktuelle Spiele brauchen oft 8 GB oder mehr. Texturen müssen reduziert werden, sonst ruckelt es." });
            if (inv.RamGb > 0)
            {
                if (inv.RamGb < 15) f.Add(new Finding { Impact = Impact.Large, Component = "Arbeitsspeicher", Title = "Zu wenig Arbeitsspeicher (" + inv.RamGb.ToString("0") + " GB)", Text = "Unter 16 GB lagert Windows ständig auf die Festplatte aus. 16 GB sind das Minimum, 32 GB ideal für Spiele und Multitasking." });
                else if (inv.RamGb < 31) f.Add(new Finding { Impact = Impact.Small, Component = "Arbeitsspeicher", Title = "16 GB Arbeitsspeicher – reicht noch", Text = "Für neue Spiele mit Browser und Discord im Hintergrund werden 32 GB zunehmend sinnvoll." });
                if (inv.RamModules == 1) f.Add(new Finding { Impact = Impact.Medium, Component = "Arbeitsspeicher", Title = "Nur ein RAM-Riegel (Single-Channel)", Text = "Mit zwei gleichen Riegeln verdoppelt sich die Speicherbandbreite – das bringt in Spielen oft 10–20 % mehr Bilder." });
                if (inv.RamSpeed > 0 && inv.RamConfiguredSpeed > 0 && inv.RamConfiguredSpeed < inv.RamSpeed * 0.9)
                    f.Add(new Finding { Impact = Impact.Medium, Component = "Arbeitsspeicher", Title = "Arbeitsspeicher läuft unter seinem Nenntakt", Text = "Aktiv sind " + inv.RamConfiguredSpeed + " MT/s, möglich wären " + inv.RamSpeed + " MT/s. Schalte im BIOS das XMP- bzw. EXPO-Profil ein – kostenlos mehr Leistung." });
            }
            if (inv.SystemDriveIsHdd)
                f.Add(new Finding { Impact = Impact.Large, Component = "Laufwerk", Title = "Windows läuft auf einer Festplatte (HDD)", Text = "Eine SSD macht Start, Programme und Ladezeiten um ein Vielfaches schneller. Das ist das günstigste große Upgrade." });
            else if (inv.SystemDriveType == "SATA-SSD")
                f.Add(new Finding { Impact = Impact.Info, Component = "Laufwerk", Title = "SATA-SSD als Systemlaufwerk", Text = "Schnell genug für den Alltag. Eine NVMe-SSD lädt große Spiele noch etwas schneller." });
            if (inv.Battery != null && !double.IsNaN(inv.Battery.HealthPct) && inv.Battery.HealthPct < 75)
                f.Add(new Finding { Impact = inv.Battery.HealthPct < 60 ? Impact.Large : Impact.Medium, Component = "Akku", Title = "Akku hat stark nachgelassen (" + inv.Battery.HealthPct.ToString("0") + " %)", Text = "Der Akku speichert nur noch einen Teil seiner ursprünglichen Kapazität. Ein Ersatzakku bringt die Laufzeit zurück." });
            if (cooling != null)
                foreach (var c in cooling.Where(x => x.Level >= Sensors.Heat.Hot))
                    f.Add(new Finding { Impact = c.Level == Sensors.Heat.Critical ? Impact.Large : Impact.Medium, Component = c.Component, Title = c.Title + " (" + c.Component + ")", Text = c.Text });
            if (cpu == null && inv.Cpu != null) f.Add(new Finding { Impact = Impact.Info, Component = "Prozessor", Title = "Prozessor nicht in der Datenbank", Text = "„" + inv.Cpu.Name + "“ ist zu alt, zu neu oder ein Laptop-Modell – Engpässe lassen sich nur eingeschränkt bewerten." });
            return f.OrderByDescending(x => x.Impact).ToList();
        }

        public static List<Suggestion> Suggest(Inventory inv)
        {
            var s = new List<Suggestion>();
            var cpu = inv.Cpu?.Db; var gpu = inv.Gpu?.Db;
            bool laptop = inv.IsLaptop && inv.Battery != null;
            if (laptop)
            {
                if (inv.RamGb < 31) s.Add(new Suggestion { Component = "Arbeitsspeicher", Title = "Arbeitsspeicher aufrüsten (falls steckbar)", Text = "Viele Laptops haben SO-DIMM-Steckplätze. Prüfe im Handbuch, ob der RAM verlötet ist.", CostEur = 70, GainPct = 0, Search = inv.RamType + " SO-DIMM 32GB Kit" });
                if (inv.SystemDriveIsHdd || inv.SystemDriveType == "SATA-SSD") s.Add(new Suggestion { Component = "Laufwerk", Title = "NVMe-SSD einbauen", Text = "Meist der einfachste und spürbarste Laptop-Umbau.", CostEur = 90, Search = "NVMe SSD 2TB" });
                return s;
            }
            // Grafikkarte: aktuelle Karten mit deutlich mehr Leistung, nach Preis gestaffelt
            if (gpu != null || inv.Gpu != null)
            {
                int cur = gpu?.Perf ?? 15;
                double cap = cpu != null ? GpuCapFor(cpu) : 999;
                var cands = HardwareDb.All.Where(e => e.Kind == PartKind.Gpu && e.Release.Year >= 2024 && e.Perf >= cur * 1.35).OrderBy(e => e.MsrpUsd).ToList();
                var picks = new List<DbEntry>();
                if (cands.Count > 0) picks.Add(cands.OrderByDescending(e => (double)e.Perf / e.MsrpUsd).First());
                var mid = cands.Where(e => e.MsrpUsd <= 650 && e.Perf <= cap * 1.1).OrderByDescending(e => e.Perf).FirstOrDefault(); if (mid != null && !picks.Contains(mid)) picks.Add(mid);
                var high = cands.Where(e => e.Perf <= cap * 1.25).OrderByDescending(e => e.Perf).FirstOrDefault(); if (high != null && !picks.Contains(high)) picks.Add(high);
                foreach (var p in picks.OrderBy(e => e.MsrpUsd).Take(3))
                {
                    int gain = (int)Math.Round((Math.Min(p.Perf, cap) / (double)cur - 1) * 100);
                    s.Add(new Suggestion
                    {
                        Component = "Grafikkarte", Title = p.Name + " (" + p.Vram + " GB)", CostEur = HardwareDb.LaunchEur(p), GainPct = gain, Search = p.Name,
                        Text = "Etwa " + gain + " % mehr Spieleleistung" + (p.Perf > cap ? " – dein Prozessor würde sie aber etwas ausbremsen." : ".") + " Achte auf ein ausreichend starkes Netzteil."
                    });
                }
            }
            // Prozessor: Aufrüsten im selben Sockel, sonst Plattformwechsel
            if (cpu != null)
            {
                var same = HardwareDb.All.Where(e => e.Kind == PartKind.Cpu && e.Socket == cpu.Socket && e.Game >= cpu.Game * 1.12).OrderByDescending(e => (double)e.Game / e.MsrpUsd).ToList();
                var bestGame = HardwareDb.All.Where(e => e.Kind == PartKind.Cpu && e.Socket == cpu.Socket && e.Game > cpu.Game * 1.12).OrderByDescending(e => e.Game).FirstOrDefault();
                foreach (var p in new[] { same.FirstOrDefault(), bestGame }.Where(x => x != null).Distinct())
                    s.Add(new Suggestion
                    {
                        Component = "Prozessor", Title = p.Name + " (passt in " + cpu.Socket + ")", CostEur = HardwareDb.LaunchEur(p) * (p.AgeYears > 2 ? 0.6 : 0.9), GainPct = (int)Math.Round(((double)p.Game / cpu.Game - 1) * 100), Search = p.Name,
                        Text = "Passt ohne neues Mainboard – vorher ein BIOS-Update machen. Etwa " + Math.Round(((double)p.Game / cpu.Game - 1) * 100) + " % mehr Leistung in Spielen."
                    });
                if (!same.Any() && cpu.Socket != "AM5" && cpu.Socket != "LGA1851")
                {
                    var target = HardwareDb.All.First(e => e.Name == "Ryzen 7 9800X3D");
                    s.Add(new Suggestion
                    {
                        Component = "Plattform", Title = "Plattformwechsel: AM5 mit " + target.Name, CostEur = HardwareDb.LaunchEur(target) + 180 + 110, GainPct = (int)Math.Round(((double)target.Game / cpu.Game - 1) * 100), Search = target.Name,
                        Text = "Dein Sockel " + cpu.Socket + " bekommt keine schnelleren Prozessoren mehr. Neues Mainboard und DDR5-RAM sind nötig, dafür ist AM5 noch Jahre aufrüstbar."
                    });
                }
            }
            if (inv.RamGb > 0 && inv.RamGb < 31)
                s.Add(new Suggestion { Component = "Arbeitsspeicher", Title = "32 GB " + (string.IsNullOrEmpty(inv.RamType) ? "" : inv.RamType + " ") + "(2 × 16 GB)", CostEur = inv.RamType == "DDR5" ? 100 : 65, Search = "32GB " + inv.RamType + " Kit 2x16GB", Text = "Ein Kit aus zwei gleichen Riegeln – danach XMP/EXPO im BIOS einschalten." });
            if (inv.SystemDriveIsHdd || inv.SystemDriveType == "SATA-SSD")
                s.Add(new Suggestion { Component = "Laufwerk", Title = "NVMe-SSD mit 2 TB", CostEur = 110, Search = "NVMe SSD 2TB PCIe 4.0", Text = "Windows und Spiele umziehen – deutlich kürzere Ladezeiten." });
            return s;
        }

        // ---------- Wert damals / heute ----------
        static string PricesFile => Path.Combine(Paths.DataDir, "preise.ini");
        public static double UserPrice(Part p) { var i = Ini.Load(PricesFile); return i.GetFloat("now|" + p.Name, float.NaN); }
        public static void SetUserPrice(Part p, double eur) { var i = Ini.Load(PricesFile); i.Set("now|" + p.Name, double.IsNaN(eur) ? "" : eur.ToString(System.Globalization.CultureInfo.InvariantCulture)); i.Save(PricesFile); }

        public static List<Valuation> Value(Inventory inv)
        {
            var list = new List<Valuation>();
            foreach (var p in inv.Parts.Where(x => x.Kind == PartKind.Cpu || x.Kind == PartKind.Gpu || x.Kind == PartKind.Ram || x.Kind == PartKind.Board || x.Kind == PartKind.Storage))
            {
                if (p.Kind == PartKind.Storage && p.Detail == "USB") continue;
                var v = new Valuation { Part = p };
                if (p.Db != null)
                {
                    v.Release = p.Db.Release; v.ThenEur = HardwareDb.LaunchEur(p.Db);
                    v.NowEur = HardwareDb.UsedValueEur(p.Kind, v.ThenEur, p.Db.AgeYears);
                    v.Basis = "UVP " + p.Db.MsrpUsd + " US-$ zum Marktstart";
                }
                else if (p.Kind == PartKind.Ram && p.SizeGb > 0)
                {
                    double perGbThen = inv.RamType == "DDR5" ? 5.0 : 4.0, perGbNow = inv.RamType == "DDR5" ? 2.8 : 1.6;
                    v.ThenEur = Math.Round(p.SizeGb * perGbThen / 5) * 5; v.NowEur = Math.Round(p.SizeGb * perGbNow / 5) * 5; v.Basis = "Schätzung je GB";
                }
                else if (p.Kind == PartKind.Storage && p.SizeGb > 0)
                {
                    bool hdd = p.Detail == "HDD"; double tb = p.SizeGb / 1000;
                    v.ThenEur = Math.Round(tb * (hdd ? 30 : 90) / 5) * 5; v.NowEur = Math.Round(tb * (hdd ? 14 : 45) / 5) * 5; v.Basis = "Schätzung je TB";
                }
                else if (p.Kind == PartKind.Board)
                {
                    var sock = inv.Cpu?.Db?.Socket ?? "";
                    v.ThenEur = sock == "AM5" ? 220 : sock == "LGA1851" ? 250 : sock == "LGA1700" ? 190 : sock == "AM4" ? 130 : 120;
                    double age = inv.Cpu?.Db?.AgeYears ?? 4;
                    v.NowEur = HardwareDb.UsedValueEur(PartKind.Board, v.ThenEur, age); v.Basis = "Schätzung nach Plattform";
                    if (inv.Cpu?.Db != null) v.Release = inv.Cpu.Db.Release;
                }
                var up = UserPrice(p);
                if (!double.IsNaN(up)) { v.NowEur = up; v.NowIsUser = true; }
                list.Add(v);
            }
            return list;
        }

        // ---------- Lokale KI über Ollama ----------
        public const string OllamaUrl = "http://localhost:11434";

        public static async Task<List<string>> OllamaModels()
        {
            try
            {
                using (var c = new WebClient { Encoding = Encoding.UTF8 })
                {
                    var json = await c.DownloadStringTaskAsync(OllamaUrl + "/api/tags");
                    return System.Text.RegularExpressions.Regex.Matches(json, "\"name\"\\s*:\\s*\"([^\"]+)\"").Cast<System.Text.RegularExpressions.Match>().Select(m => m.Groups[1].Value).Distinct().ToList();
                }
            }
            catch { return null; }
        }

        public static string BuildPrompt(Inventory inv, List<Finding> findings, string question)
        {
            var sb = new StringBuilder();
            sb.AppendLine("Du bist ein erfahrener PC-Hardware-Berater. Antworte auf Deutsch, freundlich, konkret und knapp (max. 12 Sätze oder eine kurze Liste).");
            sb.AppendLine("Hardware dieses PCs:");
            foreach (var p in inv.Parts) sb.AppendLine("- " + p.Title + ": " + p.Name + (p.Props.Count > 0 ? " (" + string.Join(", ", p.Props.Take(3).Select(x => x.k + " " + x.v)) + ")" : ""));
            if (inv.Battery != null) sb.AppendLine("- Akku: Zustand " + inv.Battery.HealthPct.ToString("0") + " %, " + inv.Battery.Cycles + " Ladezyklen");
            sb.AppendLine("Ergebnis der automatischen Analyse:");
            foreach (var f in findings) sb.AppendLine("- " + f.Title + ": " + f.Text);
            sb.AppendLine();
            sb.AppendLine("Frage des Nutzers: " + (string.IsNullOrWhiteSpace(question) ? "Wo liegen die Engpässe und welches Upgrade lohnt sich am meisten pro Euro?" : question));
            return sb.ToString();
        }

        /// <summary>Streamt die Antwort des lokalen Modells Stück für Stück.</summary>
        public static async Task Ask(string model, string prompt, Action<string> onChunk, CancellationToken ct)
        {
            var req = (HttpWebRequest)WebRequest.Create(OllamaUrl + "/api/generate");
            req.Method = "POST"; req.ContentType = "application/json"; req.Timeout = 600000; req.ReadWriteTimeout = 600000;
            var body = "{\"model\":" + Json(model) + ",\"prompt\":" + Json(prompt) + ",\"stream\":true}";
            var bytes = Encoding.UTF8.GetBytes(body);
            using (var rs = await req.GetRequestStreamAsync()) await rs.WriteAsync(bytes, 0, bytes.Length);
            using (ct.Register(() => { try { req.Abort(); } catch { } }))
            using (var resp = await req.GetResponseAsync())
            using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
            {
                string line;
                while ((line = await sr.ReadLineAsync()) != null)
                {
                    var m = System.Text.RegularExpressions.Regex.Match(line, "\"response\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
                    if (m.Success) onChunk(Unescape(m.Groups[1].Value));
                    if (line.Contains("\"done\":true")) break;
                }
            }
        }

        public static string Json(string s)
        {
            var sb = new StringBuilder("\"");
            foreach (var ch in s)
            {
                switch (ch)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': break;
                    case '\t': sb.Append("\\t"); break;
                    default: if (ch < 0x20) sb.Append("\\u").Append(((int)ch).ToString("x4")); else sb.Append(ch); break;
                }
            }
            return sb.Append('"').ToString();
        }
        public static string Unescape(string s) => System.Text.RegularExpressions.Regex.Unescape(s);
    }
}
