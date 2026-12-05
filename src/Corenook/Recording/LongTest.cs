using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Corenook.Core;
using Corenook.Sensors;

namespace Corenook.Recording
{
    public interface IChartData
    {
        int Count { get; }
        DateTime Time(int i);
        float Value(int i, Metric m);
    }

    public sealed class LiveChartData : IChartData
    {
        readonly LiveBuffer b;
        public LiveChartData(LiveBuffer b) { this.b = b; }
        public int Count => b.Count;
        public DateTime Time(int i) => b.Time(i);
        public float Value(int i, Metric m) => b.Value(i, m);
    }

    public struct Stat
    {
        public float Min, Max, Avg, P95; public int N;
        public bool Has => N > 0;
    }

    public sealed class TestSession : IChartData
    {
        public string Dir;
        public DateTime Start, End;
        public int PlannedMinutes;   // 0 = unbegrenzt
        public int IntervalSec;
        public string EndReason = "";
        public bool Simulated;
        public string CpuName = "", GpuName = "", BoardName = "", DiskName = "";
        public string Kind = "Langzeittest";   // oder "Benchmark"
        public bool IsBenchmark => Kind == "Benchmark";
        public readonly List<DateTime> Times = new List<DateTime>();
        public readonly List<float[]> Rows = new List<float[]>();
        // Lüfter (Namen fest ab Teststart), Prozesse und Auffälligkeiten
        public readonly List<string> FanNames = new List<string>();
        public readonly List<float[]> FanRows = new List<float[]>();
        public readonly List<ProcSnap> Procs = new List<ProcSnap>();
        public readonly List<TestEvent> Events = new List<TestEvent>();
        public readonly List<(string name, DateTime start, DateTime end)> Phases = new List<(string, DateTime, DateTime)>();
        public Ini BenchIni;   // Benchmark-Ergebnis
        string DetailsPath => Path.Combine(Dir, "details.txt");
        string EventsPath => Path.Combine(Dir, "ereignisse.txt");
        public float Fan(int i, int f) => i < FanRows.Count && FanRows[i] != null && f < FanRows[i].Length ? FanRows[i][f] : float.NaN;
        public ProcSnap Proc(int i) => i < Procs.Count ? Procs[i] : null;
        // Zusammenfassung aus test.ini (für die Liste, ohne CSV zu laden)
        public readonly float[] SummaryMax = Metrics.NewRow(), SummaryAvg = Metrics.NewRow();
        public int SummarySamples, SummaryEvents;
        bool loaded;

        public int Count => Rows.Count;
        public DateTime Time(int i) => Times[i];
        public float Value(int i, Metric m) => Rows[i][(int)m];
        public TimeSpan Duration => (End > Start ? End : Start) - Start;
        public DateTime PlannedEnd => PlannedMinutes > 0 ? Start.AddMinutes(PlannedMinutes) : End;
        string CsvPath => Path.Combine(Dir, "messwerte.csv");
        string IniPath => Path.Combine(Dir, "test.ini");

        public Stat GetStat(Metric m)
        {
            var vals = new List<float>(Rows.Count);
            foreach (var r in Rows) { var v = r[(int)m]; if (!float.IsNaN(v)) vals.Add(v); }
            if (vals.Count == 0) return default;
            vals.Sort();
            return new Stat { Min = vals[0], Max = vals[vals.Count - 1], Avg = vals.Average(), P95 = vals[(int)Math.Min(vals.Count - 1, Math.Round(vals.Count * 0.95))], N = vals.Count };
        }

        /// <summary>Anteil der Messungen je Wärmeklasse (Normal..Kritisch).</summary>
        public double[] HeatShares(Metric m, out int n)
        {
            var c = new double[4]; n = 0;
            foreach (var r in Rows)
            {
                var v = r[(int)m]; if (float.IsNaN(v)) continue;
                c[(int)HeatScale.Classify(m, v)]++; n++;
            }
            if (n > 0) for (int i = 0; i < 4; i++) c[i] /= n;
            return c;
        }

        public TimeSpan TimeAbove(Metric m, float threshold)
        {
            int k = 0;
            foreach (var r in Rows) { var v = r[(int)m]; if (!float.IsNaN(v) && v >= threshold) k++; }
            return TimeSpan.FromSeconds(k * (double)Math.Max(1, IntervalSec));
        }

        public void EnsureLoaded()
        {
            if (loaded) return;
            loaded = true;
            if (Rows.Count > 0 || !File.Exists(CsvPath)) return;
            try
            {
                var de = AppInfo.De;
                using (var sr = new StreamReader(CsvPath, Encoding.UTF8))
                {
                    var header = sr.ReadLine();
                    if (header == null) return;
                    var cols = header.Split(';');
                    var map = new int[cols.Length];
                    for (int c = 0; c < cols.Length; c++)
                    {
                        map[c] = -1;
                        for (int m = 0; m < Metrics.Count; m++) if (Metrics.CsvHeader((Metric)m) == cols[c]) map[c] = m;
                    }
                    string line;
                    while ((line = sr.ReadLine()) != null)
                    {
                        var p = line.Split(';');
                        if (p.Length < 2 || !DateTime.TryParseExact(p[0], "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var t)) continue;
                        var row = Metrics.NewRow();
                        for (int c = 1; c < p.Length && c < map.Length; c++)
                            if (map[c] >= 0 && float.TryParse(p[c], NumberStyles.Float, de, out var v)) row[map[c]] = v;
                        Times.Add(t); Rows.Add(row);
                    }
                }
            }
            catch (Exception ex) { Log.Write("Langzeittest konnte nicht gelesen werden: " + ex.Message); }
            LoadDetails();
        }

        void LoadDetails()
        {
            var index = new Dictionary<DateTime, int>();
            for (int i = 0; i < Times.Count; i++) index[Times[i]] = i;
            while (FanRows.Count < Rows.Count) FanRows.Add(null);
            while (Procs.Count < Rows.Count) Procs.Add(null);
            try
            {
                if (File.Exists(DetailsPath))
                    foreach (var line in File.ReadLines(DetailsPath, Encoding.UTF8))
                    {
                        var parts = line.Split('|');
                        if (parts.Length < 2 || !DateTime.TryParseExact(parts[0], "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var t)) continue;
                        if (!index.TryGetValue(t, out var i)) continue;
                        var fp = parts.FirstOrDefault(x => x.StartsWith("F:"));
                        if (fp != null)
                        {
                            var vals = fp.Substring(2).Split(';');
                            var row = new float[FanNames.Count];
                            for (int k = 0; k < row.Length; k++) row[k] = k < vals.Length && float.TryParse(vals[k], NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : float.NaN;
                            FanRows[i] = row;
                        }
                        var ps = ProcSnap.Parse(parts.Skip(1).Where(x => !x.StartsWith("F:")));
                        if (!ps.IsEmpty) Procs[i] = ps;
                    }
                if (File.Exists(EventsPath))
                    foreach (var line in File.ReadLines(EventsPath, Encoding.UTF8)) { var e = TestEvent.Parse(line); if (e != null) Events.Add(e); }
            }
            catch (Exception ex) { Log.Write("Details nicht lesbar: " + ex.Message); }
        }

        internal void AppendDetails(DateTime t, float[] fans, ProcSnap procs)
        {
            try
            {
                var sb = new StringBuilder(t.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
                if (fans != null && fans.Length > 0) sb.Append("|F:").Append(string.Join(";", fans.Select(v => float.IsNaN(v) ? "" : v.ToString("0", CultureInfo.InvariantCulture))));
                if (procs != null && !procs.IsEmpty) sb.Append('|').Append(procs.Serialize());
                File.AppendAllText(DetailsPath, sb.ToString() + Environment.NewLine, Encoding.UTF8);
            }
            catch { }
        }
        public void AddEvent(TestEvent e)
        {
            Events.Add(e);
            try { File.AppendAllText(EventsPath, e.Serialize() + Environment.NewLine, Encoding.UTF8); } catch { }
        }

        public void SaveMeta()
        {
            var i = new Ini();
            i.Set("start", Start); i.Set("end", End);
            i.Set("planned_min", PlannedMinutes); i.Set("interval_s", IntervalSec);
            i.Set("end_reason", EndReason); i.Set("simulated", Simulated);
            i.Set("cpu", CpuName); i.Set("gpu", GpuName); i.Set("board", BoardName); i.Set("disk", DiskName);
            i.Set("samples", Rows.Count);
            i.Set("kind", Kind);
            i.Set("fans", string.Join(";", FanNames.Select(n => n.Replace(";", ","))));
            i.Set("events", Events.Count);
            i.Set("phases", string.Join(";", Phases.Select(p => p.name.Replace(";", ",").Replace("~", "-") + "~" + p.start.ToString("o", CultureInfo.InvariantCulture) + "~" + p.end.ToString("o", CultureInfo.InvariantCulture))));
            foreach (Metric m in Enum.GetValues(typeof(Metric)))
            {
                var s = GetStat(m);
                if (s.Has) { i.Set("max_" + m, s.Max); i.Set("avg_" + m, s.Avg); }
            }
            try { i.Save(IniPath); } catch (Exception ex) { Log.Write("test.ini: " + ex.Message); }
        }

        public static TestSession LoadMeta(string dir)
        {
            var f = Path.Combine(dir, "test.ini");
            if (!File.Exists(f)) return null;
            var i = Ini.Load(f);
            var s = new TestSession
            {
                Dir = dir, Start = i.GetDate("start"), End = i.GetDate("end"),
                PlannedMinutes = i.GetInt("planned_min", 0), IntervalSec = i.GetInt("interval_s", 2),
                EndReason = i.Get("end_reason"), Simulated = i.GetBool("simulated", false),
                CpuName = i.Get("cpu"), GpuName = i.Get("gpu"), BoardName = i.Get("board"), DiskName = i.Get("disk"),
                SummarySamples = i.GetInt("samples", 0),
                Kind = i.Get("kind", "Langzeittest"),
            };
            s.SummaryEvents = i.GetInt("events", 0);
            foreach (var n in i.Get("fans").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries)) s.FanNames.Add(n);
            foreach (var ph in i.Get("phases").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var q = ph.Split('~');
                if (q.Length == 3 && DateTime.TryParse(q[1], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var a) && DateTime.TryParse(q[2], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var b))
                    s.Phases.Add((q[0], a, b));
            }
            var bf = Path.Combine(dir, "benchmark.ini");
            if (File.Exists(bf)) s.BenchIni = Ini.Load(bf);
            foreach (Metric m in Enum.GetValues(typeof(Metric)))
            {
                s.SummaryMax[(int)m] = i.GetFloat("max_" + m, float.NaN);
                s.SummaryAvg[(int)m] = i.GetFloat("avg_" + m, float.NaN);
            }
            if (s.Start == DateTime.MinValue) return null;
            return s;
        }

        public static List<TestSession> All()
        {
            var list = new List<TestSession>();
            try
            {
                foreach (var d in Directory.GetDirectories(Paths.TestsDir))
                {
                    var s = LoadMeta(d);
                    if (s != null) list.Add(s);
                }
            }
            catch { }
            return list.OrderByDescending(s => s.Start).ToList();
        }

        public float MaxOf(Metric m)
        {
            if (Rows.Count > 0) { var st = GetStat(m); return st.Has ? st.Max : float.NaN; }
            return SummaryMax[(int)m];
        }

        internal StreamWriter OpenWriter()
        {
            var exists = File.Exists(CsvPath);
            var w = new StreamWriter(CsvPath, true, new UTF8Encoding(true));
            if (!exists)
            {
                var sb = new StringBuilder("Zeit");
                for (int m = 0; m < Metrics.Count; m++) sb.Append(';').Append(Metrics.CsvHeader((Metric)m));
                w.WriteLine(sb.ToString());
            }
            return w;
        }

        internal static string CsvLine(DateTime t, float[] row)
        {
            var sb = new StringBuilder(t.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
            foreach (var v in row) { sb.Append(';'); if (!float.IsNaN(v)) sb.Append(v.ToString("0.#", AppInfo.De)); }
            return sb.ToString();
        }

        /// <summary>Bewertung: schlechteste Klasse über alle Komponenten, gemessen am 99. Perzentil (kurze Spitzen zählen nicht).</summary>
        public Verdict GetVerdict()
        {
            var v = new Verdict { Level = Heat.Normal };
            if (Events.Any(e => e.Severity == Severity.Critical && e.Title == "Lüfter steht still")) { v.Level = Heat.Critical; v.Title = "Lüfter ist ausgefallen"; v.Text = "Mindestens ein Lüfter ist während des Tests stehen geblieben, obwohl es warm war. Schau dir die Auffälligkeiten unten an."; v.Worst = "Lüfter"; return v; }
            foreach (var m in Metrics.Temps)
            {
                var vals = Rows.Select(r => r[(int)m]).Where(x => !float.IsNaN(x)).OrderBy(x => x).ToList();
                if (vals.Count == 0) continue;
                var p99 = vals[(int)Math.Min(vals.Count - 1, Math.Floor(vals.Count * 0.99))];
                var h = HeatScale.Classify(m, p99);
                if (h > v.Level || v.Worst == null && h == v.Level && h > Heat.Normal) { v.Level = h; v.Worst = Metrics.Short(m); v.WorstMetric = m; }
            }
            string who = v.Worst ?? "";
            switch (v.Level)
            {
                case Heat.Normal: v.Title = "Alles im grünen Bereich"; v.Text = "Deine Komponenten sind während des Tests angenehm kühl geblieben – auch unter Last."; break;
                case Heat.Warm: v.Title = "Etwas warm, aber unkritisch"; v.Text = who + " wurde zeitweise warm. Unter Last ist das normal, eine gute Belüftung schadet trotzdem nicht."; break;
                case Heat.Hot: v.Title = "Ziemlich warm"; v.Text = who + " lief nah an der Warnschwelle. Prüfe Lüfter, Staub und die Luftzirkulation im Gehäuse."; break;
                default:
                    var above = TimeAbove(v.WorstMetric, Metrics.Warn(v.WorstMetric));
                    v.Title = "Zu heiß"; v.Text = who + " lag " + Fmt.Duration(above) + " über der Warnschwelle. Reinige Kühler und Lüfter und prüfe die Wärmeleitpaste."; break;
            }
            return v;
        }
    }

    public sealed class Verdict { public Heat Level; public string Title, Text, Worst; public Metric WorstMetric; }

    public static class Fmt
    {
        public static float T(float c) => Settings.Current.Fahrenheit ? c * 9f / 5f + 32f : c;
        public static string TUnit => Settings.Current.Fahrenheit ? "°F" : "°C";
        public static string Temp(float c, bool unit = true, int decimals = 0)
        {
            if (float.IsNaN(c)) return "–";
            var v = T(c).ToString(decimals == 0 ? "0" : "0.0", AppInfo.De);
            return unit ? v + " " + TUnit : v + "°";
        }
        public static string Value(float v, SKind k)
        {
            if (float.IsNaN(v)) return "–";
            var de = AppInfo.De;
            switch (k)
            {
                case SKind.Temperature: return Temp(v, true, 1);
                case SKind.Load: return v.ToString("0", de) + " %";
                case SKind.Clock: return v >= 1000 ? (v / 1000).ToString("0.00", de) + " GHz" : v.ToString("0", de) + " MHz";
                case SKind.Fan: return v.ToString("#,0", de) + " U/min";
                case SKind.Power: return v.ToString(v < 10 ? "0.0" : "0", de) + " W";
                case SKind.Voltage: return v.ToString("0.000", de) + " V";
                default: return v.ToString("0.##", de);
            }
        }
        public static string Metric(Metric m, float v)
        {
            if (float.IsNaN(v)) return "–";
            if (Metrics.IsTemp(m)) return Temp(v);
            switch (m)
            {
                case Sensors.Metric.CpuLoad: case Sensors.Metric.GpuLoad: case Sensors.Metric.RamLoad: return Value(v, SKind.Load);
                case Sensors.Metric.CpuPower: case Sensors.Metric.GpuPower: return Value(v, SKind.Power);
                case Sensors.Metric.CpuClock: return Value(v, SKind.Clock);
                case Sensors.Metric.Fan: return Value(v, SKind.Fan);
            }
            return v.ToString("0.#", AppInfo.De);
        }
        public static string Duration(TimeSpan d)
        {
            if (d.TotalSeconds < 60) return Math.Max(0, (int)d.TotalSeconds) + " Sek.";
            if (d.TotalMinutes < 60) return (int)d.TotalMinutes + " Min.";
            int h = (int)d.TotalHours, m = d.Minutes;
            return m == 0 ? h + " Std." : h + " Std. " + m + " Min.";
        }
        public static string Clock(TimeSpan d) => ((int)d.TotalHours).ToString("0") + ":" + d.Minutes.ToString("00") + ":" + d.Seconds.ToString("00");
        public static string Date(DateTime t) => t.ToString("ddd, d. MMM yyyy · HH:mm", AppInfo.De);
    }

    /// <summary>Nimmt einen laufenden Langzeittest auf.</summary>
    public sealed class Recorder
    {
        public TestSession Session { get; private set; }
        public bool Running { get; private set; }
        public event Action Changed;
        public event Action Sampled;

        StreamWriter writer;
        DateTime lastSample = DateTime.MinValue, lastMetaSave;

        public ProcessMonitor Procs;
        List<string> fanKeys = new List<string>();

        public void Start(int minutes, int intervalSec, SensorHub hub, string kind = "Langzeittest")
        {
            if (Running) return;
            var now = DateTime.Now;
            var dir = Path.Combine(Paths.TestsDir, now.ToString("yyyy-MM-dd_HH-mm-ss"));
            Directory.CreateDirectory(dir);
            Session = new TestSession
            {
                Dir = dir, Start = now, End = now, PlannedMinutes = minutes, IntervalSec = Math.Max(1, intervalSec),
                EndReason = "Unterbrochen", Simulated = hub.IsDemo,
                CpuName = hub.CpuName, GpuName = hub.GpuName, BoardName = hub.BoardName, DiskName = hub.DiskName, Kind = kind,
            };
            fanKeys = hub.Readings.Where(r => r.Kind == SKind.Fan).Select(r => r.Hardware + "/" + r.Name).Distinct().ToList();
            foreach (var r in hub.Readings.Where(r => r.Kind == SKind.Fan).GroupBy(r => r.Hardware + "/" + r.Name).Select(g => g.First()))
                Session.FanNames.Add(r.Name + (r.HwKind == HwKind.Gpu ? " (GPU)" : ""));
            if (Procs != null) { Procs.IntervalMs = Math.Max(2000, intervalSec * 1000); Procs.Acquire(); }
            Session.SaveMeta();
            writer = Session.OpenWriter();
            Running = true; lastSample = DateTime.MinValue; lastMetaSave = now;
            Log.Write(kind + " gestartet (" + (minutes == 0 ? "unbegrenzt" : minutes + " Min.") + ", alle " + intervalSec + " s)");
            Changed?.Invoke();
        }

        public void OnSample(DateTime t, float[] row, SensorHub hub)
        {
            if (!Running) return;
            if ((t - lastSample).TotalSeconds < Session.IntervalSec - 0.25) return;
            lastSample = t;
            Session.Times.Add(t); Session.Rows.Add((float[])row.Clone()); Session.End = t;
            var fans = new float[fanKeys.Count];
            for (int k = 0; k < fans.Length; k++)
            {
                var fr = hub.Readings.FirstOrDefault(r => r.Kind == SKind.Fan && r.Hardware + "/" + r.Name == fanKeys[k]);
                fans[k] = fr?.Value ?? float.NaN;
            }
            var ps = Procs?.Latest;
            Session.FanRows.Add(fans); Session.Procs.Add(ps);
            Session.AppendDetails(t, fans, ps);
            if (string.IsNullOrEmpty(Session.CpuName)) { Session.CpuName = hub.CpuName; Session.GpuName = hub.GpuName; Session.BoardName = hub.BoardName; Session.DiskName = hub.DiskName; }
            try { writer.WriteLine(TestSession.CsvLine(t, row)); if (Session.Rows.Count % 10 == 0) writer.Flush(); } catch { }
            if ((t - lastMetaSave).TotalSeconds > 60) { lastMetaSave = t; try { writer.Flush(); } catch { } Session.SaveMeta(); }
            Sampled?.Invoke();
            if (Session.PlannedMinutes > 0 && t >= Session.Start.AddMinutes(Session.PlannedMinutes))
                Stop("Abgeschlossen");
        }

        public void Stop(string reason)
        {
            if (!Running) return;
            Running = false;
            Session.EndReason = reason;
            Procs?.Release();
            try { writer?.Flush(); writer?.Dispose(); } catch { }
            writer = null;
            Session.SaveMeta();
            Log.Write("Langzeittest beendet: " + reason + ", " + Session.Rows.Count + " Messungen");
            Changed?.Invoke();
        }

        /// <summary>Erzeugt einen simulierten Bericht für den Demo-Modus.</summary>
        public static void SeedDemo(SensorHub hub)
        {
            var src = new DemoSource();
            var start = DateTime.Now.AddHours(-26);
            var dir = Path.Combine(Paths.TestsDir, start.ToString("yyyy-MM-dd_HH-mm-ss"));
            if (Directory.Exists(dir)) return;
            Directory.CreateDirectory(dir);
            var demoProcs = new ProcessMonitor(true);
            ProcSnap DemoProcs(int i) { var r = new Random(i); return new ProcSnap { Cpu = { ("Spiel (simuliert)", 10 + (float)r.NextDouble() * 30 + (i > 2200 && i < 2600 ? 45 : 0)), ("chrome", 3 + (float)r.NextDouble() * 5), ("Discord", 1.5f) }, Gpu = { ("Spiel (simuliert)", 40 + (float)r.NextDouble() * 50), ("dwm", 3) }, Ram = { ("Spiel (simuliert)", 6100), ("chrome", 2300), ("Discord", 510) } }; }
            var s = new TestSession { Dir = dir, Start = start, PlannedMinutes = 120, IntervalSec = 2, EndReason = "Abgeschlossen", Simulated = true,
                CpuName = "AMD Ryzen 7 7800X3D", GpuName = "NVIDIA GeForce RTX 4070", BoardName = "MSI MAG B650 TOMAHAWK WIFI", DiskName = "Samsung SSD 990 PRO 2TB" };
            s.FanNames.AddRange(new[] { "CPU Fan", "System Fan #1", "GPU Fan 1 (GPU)" });
            using (var w = s.OpenWriter())
            {
                var list = new List<SensorReading>();
                for (int i = 0; i < 3600; i++)
                {
                    list.Clear(); src.Read(list);
                    var row = Metrics.NewRow();
                    float Get(string n, SKind k) => list.First(r => r.Name == n && r.Kind == k).Value;
                    row[(int)Metric.CpuTemp] = Get("Core (Tctl/Tdie)", SKind.Temperature) + (i > 2200 && i < 2600 ? 14 : 0);
                    row[(int)Metric.GpuTemp] = Get("GPU Core", SKind.Temperature);
                    row[(int)Metric.GpuHotspot] = Get("GPU Hot Spot", SKind.Temperature);
                    row[(int)Metric.BoardTemp] = Get("System", SKind.Temperature);
                    row[(int)Metric.DiskTemp] = Get("Temperature", SKind.Temperature);
                    row[(int)Metric.CpuLoad] = Math.Min(100, Get("CPU Total", SKind.Load) + (i > 2200 && i < 2600 ? 40 : 0));
                    row[(int)Metric.GpuLoad] = Get("GPU Core", SKind.Load);
                    row[(int)Metric.RamLoad] = Get("Memory", SKind.Load);
                    row[(int)Metric.CpuPower] = Get("Package", SKind.Power);
                    row[(int)Metric.GpuPower] = Get("GPU Package", SKind.Power);
                    var t = start.AddSeconds(i * 2);
                    s.Times.Add(t); s.Rows.Add(row);
                    w.WriteLine(TestSession.CsvLine(t, row));
                    var fans = new[] { Get("CPU Fan", SKind.Fan) + (i > 2200 && i < 2600 ? 500 : 0), Get("System Fan #1", SKind.Fan), Get("GPU Fan 1", SKind.Fan) };
                    if (i > 2900 && i < 2960) fans[0] = 0;
                    s.AppendDetails(t, fans, demoProcs.Latest ?? DemoProcs(i));
                }
            }
            s.End = s.Times.Last();
            s.AddEvent(new TestEvent { Time = start.AddSeconds(2300 * 2), Severity = Severity.Info, Title = "Prozessor voll ausgelastet", Text = "Seit 3 Minuten über 90 % Last – vor allem durch Spiel (simuliert) (78 %)." });
            s.AddEvent(new TestEvent { Time = start.AddSeconds(2905 * 2), Severity = Severity.Critical, Title = "Lüfter steht still", Text = "„CPU Fan“ dreht sich nicht mehr, obwohl der Prozessor 64 °C warm ist." });
            s.SaveMeta();
        }
    }
}
