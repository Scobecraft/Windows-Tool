using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using Corenook.Core;
using Corenook.Recording;
using Corenook.Sensors;

namespace Corenook.Bench
{
    public enum PhaseKind { CpuSingle, CpuMulti, Memory, Gpu, Combined, Cooldown }

    public sealed class BenchPhase
    {
        public PhaseKind Kind; public int Seconds; public string Name, Desc;
        public DateTime Start, End; public bool Done, Skipped; public string Note = "";
        public double Score = double.NaN; public string Unit = "Punkte";
    }

    /// <summary>Bewertung der Kühlung je Komponente.</summary>
    public sealed class CoolingResult
    {
        public string Component; public Metric Metric;
        public float Max = float.NaN, End = float.NaN, SlopePerMin = float.NaN, ClockDropPct = float.NaN;
        public Heat Level; public string Title, Text;
    }

    /// <summary>Führt die Benchmark-Phasen nacheinander aus und zeichnet alles als Sitzung auf.</summary>
    public sealed class BenchmarkRunner
    {
        public readonly List<BenchPhase> Phases = new List<BenchPhase>();
        public BenchPhase Current { get; private set; }
        public bool Running { get; private set; }
        public string AbortReason { get; private set; }
        public DateTime PhaseStart { get; private set; }
        public double LiveScore { get; private set; } = double.NaN;
        public event Action Changed, Finished;
        public TestSession Session { get; private set; }

        volatile bool stop, abort;
        Thread thread;
        readonly SynchronizationContext ui = SynchronizationContext.Current;

        public static List<BenchPhase> Plan(bool thorough)
        {
            int f = Environment.GetEnvironmentVariable("CORENOOK_BENCH_FAST") == "1" ? 6 : 1;
            List<BenchPhase> l = new List<BenchPhase>
            {
                new BenchPhase { Kind = PhaseKind.CpuSingle, Seconds = (thorough ? 30 : 20) / f, Name = "Prozessor · ein Kern", Desc = "Wie schnell ist ein einzelner Kern? Wichtig für Spiele und Alltag." },
                new BenchPhase { Kind = PhaseKind.CpuMulti, Seconds = (thorough ? 180 : 60) / f, Name = "Prozessor · alle Kerne", Desc = "Volllast auf allen Kernen – zeigt, ob der CPU-Kühler mithält." },
                new BenchPhase { Kind = PhaseKind.Memory, Seconds = (thorough ? 30 : 20) / f, Name = "Arbeitsspeicher", Desc = "Wie viele Daten pro Sekunde kopiert werden können.", Unit = "GB/s" },
                new BenchPhase { Kind = PhaseKind.Gpu, Seconds = (thorough ? 180 : 60) / f, Name = "Grafikkarte", Desc = "Aufwendige 3D-Szene in einem Fenster – lastet die Grafikkarte voll aus." },
                new BenchPhase { Kind = PhaseKind.Combined, Seconds = (thorough ? 240 : 60) / f, Name = "Alles zusammen", Desc = "CPU und Grafikkarte gleichzeitig – der härteste Test für die Gehäusekühlung." },
                new BenchPhase { Kind = PhaseKind.Cooldown, Seconds = (thorough ? 60 : 30) / f, Name = "Abkühlen", Desc = "Wie schnell der PC wieder herunterkühlt.", Unit = "" },
            };
            return l;
        }

        public void Start(bool thorough, IEnumerable<PhaseKind> enabled)
        {
            if (Running) return;
            Phases.Clear();
            var en = new HashSet<PhaseKind>(enabled);
            Phases.AddRange(Plan(thorough).Where(p => en.Contains(p.Kind) || p.Kind == PhaseKind.Cooldown));
            stop = abort = false; AbortReason = null; Running = true;
            guard.Reset(); App2.Hub.RawSampled -= Guard; App2.Hub.RawSampled += Guard;
            App2.Recorder.Start(0, 1, App2.Hub, "Benchmark");
            Session = App2.Recorder.Session;
            thread = new Thread(Run) { IsBackground = true, Name = "Corenook-Benchmark" };
            thread.Start();
            Changed?.Invoke();
        }

        public void Cancel(string reason = "Abgebrochen") { AbortReason = reason; abort = true; stop = true; }

        readonly HeatGuard guard = new HeatGuard();
        /// <summary>Sicherheitsabbruch bei Überhitzung. Läuft im Sensor-Thread, damit er auch greift, wenn das Fenster während des Grafiktests hängt.</summary>
        void Guard(DateTime t, float[] row)
        {
            if (!Running || abort) return;
            var why = guard.Check(row, t);
            if (why != null) { Log.Write("Benchmark: " + why); Cancel(why); }
        }
        /// <summary>Grafik-Phase läuft (Fenster soll dann sparsam zeichnen).</summary>
        public bool GpuBusy => Running && Current != null && (Current.Kind == PhaseKind.Gpu || Current.Kind == PhaseKind.Combined);

        void Post(Action a) { if (ui != null) ui.Post(_ => a(), null); else a(); }

        void Run()
        {
            try
            {
                foreach (var p in Phases)
                {
                    if (abort && p.Kind != PhaseKind.Cooldown) { p.Skipped = true; continue; }
                    Current = p; p.Start = DateTime.Now; PhaseStart = p.Start; LiveScore = double.NaN;
                    stop = false;
                    Post(() => Changed?.Invoke());
                    try { RunPhase(p); }
                    catch (Exception ex) { p.Note = "Fehler: " + ex.Message; Log.Write("Benchmark-Phase " + p.Name + ": " + ex); }
                    p.End = DateTime.Now; p.Done = true;
                    var ph = p;
                    Post(() => { Session.Phases.Add((ph.Name, ph.Start, ph.End)); Changed?.Invoke(); });
                    if (!abort && p.Kind != PhaseKind.Cooldown && p.Kind != PhaseKind.CpuSingle) Sleep(5);
                }
            }
            finally
            {
                Post(Finish);
            }
        }

        void Finish()
        {
            Current = null; Running = false;
            App2.Hub.RawSampled -= Guard;
            App2.Recorder.Stop(AbortReason ?? "Abgeschlossen");
            SaveResult();
            Changed?.Invoke(); Finished?.Invoke();
        }

        void Sleep(int seconds)
        {
            var until = DateTime.Now.AddSeconds(seconds);
            while (DateTime.Now < until && !abort) Thread.Sleep(100);
        }

        void RunPhase(BenchPhase p)
        {
            int cores = Environment.ProcessorCount;
            switch (p.Kind)
            {
                case PhaseKind.CpuSingle: p.Score = CpuLoad(1, p.Seconds, true) / 1e5; break;
                case PhaseKind.CpuMulti: p.Score = CpuLoad(cores, p.Seconds, true) / 1e5; break;
                case PhaseKind.Memory: p.Score = MemoryLoad(p.Seconds); break;
                case PhaseKind.Gpu:
                    {
                        var fps = GpuLoad(p.Seconds, p);
                        p.Score = double.IsNaN(fps) ? double.NaN : fps * 10;
                        break;
                    }
                case PhaseKind.Combined:
                    {
                        double cpu = 0;
                        var t = new Thread(() => cpu = CpuLoad(Math.Max(1, cores - 1), p.Seconds, false)) { IsBackground = true };
                        t.Start();
                        var fps = GpuLoad(p.Seconds, p);
                        t.Join();
                        p.Score = (cpu / 1e5) + (double.IsNaN(fps) ? 0 : fps * 10);
                        break;
                    }
                case PhaseKind.Cooldown: Sleep(p.Seconds); break;
            }
        }

        // ---------- CPU ----------
        /// <summary>Gemischte Ganzzahl- und Gleitkommarechnung auf n Threads. Liefert Durchläufe pro Sekunde.</summary>
        double CpuLoad(int threads, int seconds, bool report)
        {
            long total = 0;
            var until = DateTime.UtcNow.AddSeconds(seconds);
            var workers = new Thread[threads];
            var sw = Stopwatch.StartNew();
            for (int i = 0; i < threads; i++)
            {
                int seed = i + 1;
                workers[i] = new Thread(() =>
                {
                    long n = 0; ulong x = (ulong)seed * 0x9E3779B97F4A7C15UL; double a = 1.0001 + seed * 1e-6, b = 0;
                    while (!stop && DateTime.UtcNow < until)
                    {
                        for (int k = 0; k < 20000; k++)
                        {
                            x ^= x << 13; x ^= x >> 7; x ^= x << 17;
                            a = a * 1.0000001 + (x & 0xFF) * 1e-9; b += Math.Sqrt(a) * 0.5;
                        }
                        n++;
                        if (report && seed == 1 && (n & 31) == 0) LiveScore = Interlocked.Read(ref total) * 20000.0 / Math.Max(0.1, sw.Elapsed.TotalSeconds) / 1e5;
                        Interlocked.Increment(ref total);
                    }
                    if (b == 42) Console.Write("");
                }) { IsBackground = true, Priority = ThreadPriority.BelowNormal };
                workers[i].Start();
            }
            foreach (var w in workers) w.Join();
            return total * 20000.0 / Math.Max(0.1, sw.Elapsed.TotalSeconds);
        }

        // ---------- Arbeitsspeicher ----------
        double MemoryLoad(int seconds)
        {
            int threads = Math.Max(1, Math.Min(8, Environment.ProcessorCount / 2));
            const int size = 64 * 1024 * 1024; // 64 MB je Thread, zweimal
            long bytes = 0;
            var until = DateTime.UtcNow.AddSeconds(seconds);
            var sw = Stopwatch.StartNew();
            var workers = new Thread[threads];
            for (int i = 0; i < threads; i++)
            {
                workers[i] = new Thread(() =>
                {
                    var a = new byte[size]; var b = new byte[size];
                    for (int k = 0; k < size; k += 4096) a[k] = (byte)k;
                    while (!stop && DateTime.UtcNow < until)
                    {
                        Buffer.BlockCopy(a, 0, b, 0, size);
                        Buffer.BlockCopy(b, 0, a, 0, size);
                        Interlocked.Add(ref bytes, 4L * size); // lesen + schreiben je Kopie
                        LiveScore = Interlocked.Read(ref bytes) / Math.Max(0.1, sw.Elapsed.TotalSeconds) / 1e9;
                    }
                }) { IsBackground = true };
                workers[i].Start();
            }
            foreach (var w in workers) w.Join();
            GC.Collect();
            return bytes / Math.Max(0.1, sw.Elapsed.TotalSeconds) / 1e9;
        }

        // ---------- Grafikkarte ----------
        double GpuLoad(int seconds, BenchPhase p)
        {
            if (!AppInfo.IsWindows)
            {
                if (App2.Hub.IsDemo) { Sleep(seconds); LiveScore = 2380; return 238; }
                p.Note = "Grafiktest nur unter Windows"; Sleep(Math.Min(3, seconds)); return double.NaN;
            }
            double fps = double.NaN; string err = null;
            var t = new Thread(() =>
            {
                try { fps = GlStress.Run(seconds, () => stop, f => LiveScore = f * 10); }
                catch (Exception ex) { err = ex.Message; }
            });
            t.SetApartmentState(ApartmentState.STA);
            t.IsBackground = true; t.Start(); t.Join();
            if (err != null) { p.Note = "Grafiktest nicht möglich: " + err; Log.Write("GPU-Test: " + err); }
            return fps;
        }

        // ---------- Auswertung ----------
        public static List<CoolingResult> AnalyzeCooling(TestSession s)
        {
            var res = new List<CoolingResult>();
            CoolingResult One(string comp, Metric temp, Metric clock, params string[] phaseNames)
            {
                var ranges = s.Phases.Where(p => phaseNames.Contains(p.name)).ToList();
                if (ranges.Count == 0) return null;
                var r = new CoolingResult { Component = comp, Metric = temp };
                foreach (var ph in ranges)
                {
                    var idx = Enumerable.Range(0, s.Count).Where(i => s.Times[i] >= ph.start && s.Times[i] <= ph.end && !float.IsNaN(s.Rows[i][(int)temp])).ToList();
                    if (idx.Count < 5) continue;
                    float max = idx.Max(i => s.Rows[i][(int)temp]);
                    if (float.IsNaN(r.Max) || max > r.Max) r.Max = max;
                    // Steigung im letzten Viertel (°C pro Minute)
                    var tail = idx.Skip(idx.Count * 3 / 4).ToList();
                    // Nur aussagekräftig, wenn das letzte Viertel mindestens 30 s lang ist (kurze Phasen steigen immer)
                    if (tail.Count >= 3 && (s.Times[tail.Last()] - s.Times[tail.First()]).TotalSeconds >= 30)
                    {
                        double dt = (s.Times[tail.Last()] - s.Times[tail.First()]).TotalMinutes;
                        float slope = dt > 0 ? (float)((s.Rows[tail.Last()][(int)temp] - s.Rows[tail.First()][(int)temp]) / dt) : 0;
                        if (float.IsNaN(r.SlopePerMin) || slope > r.SlopePerMin) r.SlopePerMin = slope;
                        r.End = s.Rows[tail.Last()][(int)temp];
                    }
                    // Taktverlust: Anfang (nach 3 s) gegen letztes Drittel
                    if (clock == Metric.CpuClock)
                    {
                        var head = idx.Where(i => (s.Times[i] - ph.start).TotalSeconds >= 3).Take(Math.Max(3, idx.Count / 6)).Select(i => s.Rows[i][(int)clock]).Where(v => !float.IsNaN(v)).ToList();
                        var end = idx.Skip(idx.Count * 2 / 3).Select(i => s.Rows[i][(int)clock]).Where(v => !float.IsNaN(v)).ToList();
                        if (head.Count > 0 && end.Count > 0)
                        {
                            float drop = (head.Average() - end.Average()) / head.Average() * 100;
                            if (float.IsNaN(r.ClockDropPct) || drop > r.ClockDropPct) r.ClockDropPct = drop;
                        }
                    }
                }
                if (float.IsNaN(r.Max)) return null;
                float w = Metrics.Warn(temp);
                bool throttle = !float.IsNaN(r.ClockDropPct) && r.ClockDropPct >= 8 && r.Max >= w - 10;
                // "Steigt noch" zählt nur, wenn die Temperatur in ~5 Minuten in die Nähe der Warnschwelle käme
                bool rising = !float.IsNaN(r.SlopePerMin) && r.SlopePerMin > 1.5f && r.Max + r.SlopePerMin * 5 >= w - 5;
                if (r.Max >= w || throttle)
                {
                    r.Level = Heat.Critical; r.Title = "Kühlung reicht nicht";
                    r.Text = throttle ? comp + " hat " + r.ClockDropPct.ToString("0") + " % Takt verloren, weil es zu heiß wurde (" + Fmt.Temp(r.Max) + "). Kühler, Lüfterkurve und Gehäuselüftung prüfen."
                                      : comp + " hat die Warnschwelle erreicht (" + Fmt.Temp(r.Max) + "). Unter Dauerlast ist die Kühlung zu schwach.";
                }
                else if (r.Max >= w - 10 || rising)
                {
                    r.Level = Heat.Hot; r.Title = "Kühlung am Limit";
                    r.Text = rising ? comp + " wurde am Ende noch " + r.SlopePerMin.ToString("0.0", AppInfo.De) + " °C pro Minute wärmer – bei längerer Last wird es knapp."
                                    : comp + " lief bis " + Fmt.Temp(r.Max) + " – noch im Rahmen, aber mit wenig Reserve.";
                }
                else
                {
                    r.Level = Heat.Normal; r.Title = "Kühlung reicht gut aus";
                    r.Text = comp + " blieb unter Volllast bei höchstens " + Fmt.Temp(r.Max) + " und die Temperatur hat sich stabilisiert.";
                }
                return r;
            }
            var c = One("Prozessor", Metric.CpuTemp, Metric.CpuClock, "Prozessor · alle Kerne", "Alles zusammen"); if (c != null) res.Add(c);
            var g = One("Grafikkarte", Metric.GpuTemp, Metric.GpuLoad, "Grafikkarte", "Alles zusammen"); if (g != null) res.Add(g);
            var b = One("Mainboard", Metric.BoardTemp, Metric.BoardTemp, "Alles zusammen", "Prozessor · alle Kerne"); if (b != null) res.Add(b);
            return res;
        }

        void SaveResult()
        {
            var s = Session; if (s == null) return;
            var i = new Ini();
            foreach (var p in Phases)
            {
                i.Set("phase_" + p.Kind, p.Name);
                if (!double.IsNaN(p.Score)) i.Set("score_" + p.Kind, (float)p.Score);
                if (!string.IsNullOrEmpty(p.Note)) i.Set("note_" + p.Kind, p.Note);
                i.Set("skipped_" + p.Kind, p.Skipped);
            }
            i.Set("cores", Environment.ProcessorCount);
            if (AbortReason != null) i.Set("abort", AbortReason);
            try { i.Save(Path.Combine(s.Dir, "benchmark.ini")); } catch { }
            s.BenchIni = i;
        }
    }

    /// <summary>Kleiner Umweg, damit die Engine nicht vom UI-Namensraum abhängt.</summary>
    public static class App2
    {
        public static SensorHub Hub;
        public static Recorder Recorder;
    }

    /// <summary>
    /// Hitzeschutz für Benchmarks: stoppt, wenn Prozessor, Grafikkarte, Mainboard oder SSD
    /// 5 s lang mehr als 5 °C über der Warnschwelle liegen, oder 45 s am Stück über der Warnschwelle.
    /// </summary>
    public class HeatGuard
    {
        public const int HardSeconds = 5, SoftSeconds = 45;
        readonly DateTime[] over = new DateTime[4], hard = new DateTime[4];
        public HeatGuard() { Reset(); }
        public void Reset() { for (int i = 0; i < 4; i++) over[i] = hard[i] = DateTime.MinValue; }
        static float Warn(Metric m) => m switch
        {
            Metric.CpuTemp => Settings.Current.CpuWarn, Metric.GpuTemp => Settings.Current.GpuWarn,
            Metric.BoardTemp => Settings.Current.BoardWarn, _ => Settings.Current.DiskWarn
        };
        static string Name(Metric m) => m switch { Metric.CpuTemp => "Prozessor", Metric.GpuTemp => "Grafikkarte", Metric.BoardTemp => "Mainboard", _ => "SSD" };
        /// <summary>Gibt den Abbruchgrund zurück oder null, solange alles im grünen Bereich ist.</summary>
        public string Check(float[] row, DateTime? at = null)
        {
            var now = at ?? DateTime.Now;
            for (int i = 0; i < 4; i++)
            {
                var m = Metrics.Temps[i]; float v = row[(int)m], w = Warn(m);
                if (float.IsNaN(v) || v <= 0) { over[i] = hard[i] = DateTime.MinValue; continue; }
                if (v >= w + 5) { if (hard[i] == DateTime.MinValue) hard[i] = now; } else hard[i] = DateTime.MinValue;
                if (v >= w) { if (over[i] == DateTime.MinValue) over[i] = now; } else over[i] = DateTime.MinValue;
                string t = v.ToString("0", AppInfo.De) + " °C";
                if (hard[i] != DateTime.MinValue && (now - hard[i]).TotalSeconds >= HardSeconds)
                    return "Sicherheitsabbruch: " + Name(m) + " zu heiß (" + t + ")";
                if (over[i] != DateTime.MinValue && (now - over[i]).TotalSeconds >= SoftSeconds)
                    return "Sicherheitsabbruch: " + Name(m) + " zu lange zu warm (" + t + ", " + SoftSeconds + " s lang über " + w.ToString("0", AppInfo.De) + " °C)";
            }
            return null;
        }
    }
}
