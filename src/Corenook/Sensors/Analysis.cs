using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using Corenook.Core;
using Corenook.Recording;

namespace Corenook.Sensors
{
    /// <summary>Die größten Verbraucher zu einem Zeitpunkt (aufsummiert je Programmname).</summary>
    public sealed class ProcSnap
    {
        public List<(string name, float v)> Cpu = new List<(string, float)>(), Gpu = new List<(string, float)>(), Ram = new List<(string, float)>();
        public bool IsEmpty => Cpu.Count == 0 && Gpu.Count == 0 && Ram.Count == 0;

        public string Serialize()
        {
            string L(List<(string n, float v)> l) => string.Join(";", l.Select(x => Esc(x.n) + "=" + x.v.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)));
            return "C:" + L(Cpu) + "|G:" + L(Gpu) + "|R:" + L(Ram);
        }
        static string Esc(string s) => s.Replace(";", ",").Replace("=", "-").Replace("|", "/");
        public static ProcSnap Parse(IEnumerable<string> parts)
        {
            var p = new ProcSnap();
            foreach (var part in parts)
            {
                if (part.Length < 2 || part[1] != ':') continue;
                var list = part[0] == 'C' ? p.Cpu : part[0] == 'G' ? p.Gpu : part[0] == 'R' ? p.Ram : null;
                if (list == null) continue;
                foreach (var kv in part.Substring(2).Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var i = kv.LastIndexOf('=');
                    if (i > 0 && float.TryParse(kv.Substring(i + 1), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v))
                        list.Add((kv.Substring(0, i), v));
                }
            }
            return p;
        }
    }

    /// <summary>Misst im Hintergrund, welche Programme CPU, Grafikkarte und Arbeitsspeicher belegen.</summary>
    public sealed class ProcessMonitor : IDisposable
    {
        public volatile ProcSnap Latest;
        public int IntervalMs = 2000;
        readonly bool demo;
        Thread thread; volatile bool running; volatile int users;
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        readonly Dictionary<int, (TimeSpan cpu, string name)> prevCpu = new Dictionary<int, (TimeSpan, string)>();
        DateTime prevTime;
        Dictionary<string, CounterSample> prevGpu = new Dictionary<string, CounterSample>();
        bool gpuBroken;
        static readonly Regex PidRx = new Regex(@"pid_(\d+)_", RegexOptions.Compiled);
        readonly Random rnd = new Random(3);

        public ProcessMonitor(bool demo) { this.demo = demo; }

        /// <summary>Messung wird gebraucht (Langzeittest oder Ansicht Erweitert).</summary>
        public void Acquire() { if (Interlocked.Increment(ref users) == 1) StartThread(); }
        public void Release() { if (Interlocked.Decrement(ref users) <= 0) { users = 0; running = false; wake.Set(); } }

        void StartThread()
        {
            if (running) return;
            running = true;
            thread = new Thread(Loop) { IsBackground = true, Name = "Corenook-Prozesse", Priority = ThreadPriority.BelowNormal };
            thread.Start();
        }

        void Loop()
        {
            prevCpu.Clear(); prevGpu.Clear(); prevTime = DateTime.MinValue;
            while (running)
            {
                try { Latest = demo ? DemoSnap() : Sample(); }
                catch (Exception ex) { Log.Write("Prozessmessung: " + ex.Message); }
                wake.WaitOne(Math.Max(1000, IntervalMs));
            }
        }

        ProcSnap Sample()
        {
            var now = DateTime.UtcNow;
            double elapsedMs = prevTime == DateTime.MinValue ? 0 : (now - prevTime).TotalMilliseconds;
            prevTime = now;
            int cores = Environment.ProcessorCount;
            var cpu = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
            var ram = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
            var names = new Dictionary<int, string>();
            var seen = new HashSet<int>();
            foreach (var p in Process.GetProcesses())
            {
                try
                {
                    if (p.Id == 0) continue;
                    string name = p.ProcessName;
                    names[p.Id] = name; seen.Add(p.Id);
                    float mb = p.WorkingSet64 / 1048576f;
                    ram[name] = (ram.TryGetValue(name, out var r) ? r : 0) + mb;
                    TimeSpan t;
                    try { t = p.TotalProcessorTime; } catch { continue; }
                    if (elapsedMs > 0 && prevCpu.TryGetValue(p.Id, out var prev) && prev.name == name)
                    {
                        float pct = (float)((t - prev.cpu).TotalMilliseconds / (elapsedMs * cores) * 100);
                        if (pct > 0.05f) cpu[name] = (cpu.TryGetValue(name, out var c) ? c : 0) + pct;
                    }
                    prevCpu[p.Id] = (t, name);
                }
                catch { }
                finally { p.Dispose(); }
            }
            foreach (var pid in prevCpu.Keys.Where(k => !seen.Contains(k)).ToList()) prevCpu.Remove(pid);

            var gpu = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
            if (!gpuBroken)
            {
                try
                {
                    // GPU-Auslastung je Prozess wie im Task-Manager: Leistungsindikator "GPU Engine"
                    var cat = new PerformanceCounterCategory("GPU Engine");
                    var data = cat.ReadCategory();
                    var util = data["Utilization Percentage"];
                    var cur = new Dictionary<string, CounterSample>();
                    var perPidEngine = new Dictionary<(int, string), float>();
                    if (util != null)
                        foreach (InstanceData inst in util.Values)
                        {
                            cur[inst.InstanceName] = inst.Sample;
                            if (!prevGpu.TryGetValue(inst.InstanceName, out var old)) continue;
                            float v = CounterSample.Calculate(old, inst.Sample);
                            if (v <= 0.05f) continue;
                            var m = PidRx.Match(inst.InstanceName);
                            if (!m.Success) continue;
                            int pid = int.Parse(m.Groups[1].Value);
                            int ei = inst.InstanceName.IndexOf("engtype_", StringComparison.Ordinal);
                            string eng = ei >= 0 ? inst.InstanceName.Substring(ei + 8) : "";
                            var key = (pid, eng);
                            perPidEngine[key] = (perPidEngine.TryGetValue(key, out var e) ? e : 0) + v;
                        }
                    prevGpu = cur;
                    foreach (var g in perPidEngine.GroupBy(k => k.Key.Item1))
                    {
                        if (!names.TryGetValue(g.Key, out var n)) continue;
                        float v = Math.Min(100, g.Max(x => x.Value));
                        gpu[n] = Math.Min(100, (gpu.TryGetValue(n, out var e) ? e : 0) + v);
                    }
                }
                catch (Exception ex) { gpuBroken = true; Log.Write("GPU je Prozess nicht verfügbar: " + ex.Message); }
            }

            var s = new ProcSnap();
            s.Cpu = cpu.Where(k => !k.Key.Equals("Idle", StringComparison.OrdinalIgnoreCase)).OrderByDescending(k => k.Value).Take(5).Select(k => (k.Key, Math.Min(100f, k.Value))).ToList();
            s.Gpu = gpu.OrderByDescending(k => k.Value).Take(5).Select(k => (k.Key, k.Value)).ToList();
            s.Ram = ram.OrderByDescending(k => k.Value).Take(5).Select(k => (k.Key, k.Value)).ToList();
            return s;
        }

        ProcSnap DemoSnap()
        {
            var s = new ProcSnap();
            float j() => (float)rnd.NextDouble();
            s.Cpu = new List<(string, float)> { ("Spiel (simuliert)", 18 + j() * 20), ("chrome", 4 + j() * 6), ("Discord", 1 + j() * 2), ("explorer", j() * 1.5f), ("Corenook", 0.4f + j() * 0.3f) }.OrderByDescending(x => x.Item2).ToList();
            s.Gpu = new List<(string, float)> { ("Spiel (simuliert)", 60 + j() * 35), ("dwm", 2 + j() * 3), ("chrome", j() * 4) }.OrderByDescending(x => x.Item2).ToList();
            s.Ram = new List<(string, float)> { ("Spiel (simuliert)", 6200 + j() * 300), ("chrome", 2400 + j() * 200), ("Discord", 520), ("explorer", 210), ("Corenook", 95) };
            return s;
        }

        public void Dispose() { running = false; wake.Set(); }
    }

    public enum Severity { Info, Warning, Critical }

    public sealed class TestEvent
    {
        public DateTime Time; public Severity Severity; public string Title, Text;
        public string Serialize() => Time.ToString("yyyy-MM-dd HH:mm:ss") + "|" + (int)Severity + "|" + Title.Replace("|", "/") + "|" + Text.Replace("|", "/");
        public static TestEvent Parse(string line)
        {
            var p = line.Split('|');
            if (p.Length < 4 || !DateTime.TryParseExact(p[0], "yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var t)) return null;
            return new TestEvent { Time = t, Severity = (Severity)int.Parse(p[1]), Title = p[2], Text = p[3] };
        }
    }

    /// <summary>Erkennt Ungewöhnliches: Überhitzung, stehende Lüfter, Hitze ohne Last, volle Auslastung, voller Arbeitsspeicher.</summary>
    public sealed class AnomalyDetector
    {
        public event Action<TestEvent> Detected;
        readonly List<(DateTime t, float[] row)> hist = new List<(DateTime, float[])>();
        readonly Dictionary<string, DateTime> since = new Dictionary<string, DateTime>();
        readonly Dictionary<string, DateTime> cooldown = new Dictionary<string, DateTime>();
        readonly Dictionary<string, DateTime> fanLastSpinning = new Dictionary<string, DateTime>();
        readonly Dictionary<string, float> fanLastRpm = new Dictionary<string, float>();

        public void Feed(DateTime t, float[] row, List<SensorReading> readings, ProcSnap procs)
        {
            hist.Add((t, row));
            while (hist.Count > 0 && (t - hist[0].t).TotalMinutes > 5) hist.RemoveAt(0);
            float V(Metric m) => row[(int)m];

            // 1) Über der Warnschwelle
            foreach (var m in Metrics.Temps)
            {
                var v = V(m); var w = Metrics.Warn(m);
                if (Hold("over" + m, !float.IsNaN(v) && v >= w, t, 10))
                    Fire("over" + m, t, Severity.Critical, Metrics.Short(m) + " ist zu heiß",
                        Metrics.Short(m) + " liegt mit " + Fmt.Temp(v) + " über der Warnschwelle von " + Fmt.Temp(w) + ".", 5);
            }

            // 2) Heiß, obwohl kaum Last
            void HotIdle(Metric temp, Metric load, string who)
            {
                var v = V(temp); var l = V(load);
                bool cond = !float.IsNaN(v) && !float.IsNaN(l) && v >= Metrics.Warn(temp) - 15 && l < 15;
                if (Hold("idle" + temp, cond, t, 60))
                    Fire("idle" + temp, t, Severity.Warning, who + " heiß ohne Last",
                        who + " hat " + Fmt.Temp(v) + ", obwohl nur " + l.ToString("0") + " % Last anliegen. Prüfe Kühler, Lüfter und Staub.", 15);
            }
            HotIdle(Metric.CpuTemp, Metric.CpuLoad, "Prozessor");
            HotIdle(Metric.GpuTemp, Metric.GpuLoad, "Grafikkarte");

            // 3) Schneller Anstieg ohne passende Last
            void Rise(Metric temp, Metric load, string who)
            {
                var v = V(temp); var l = V(load);
                if (float.IsNaN(v) || float.IsNaN(l) || l >= 30) return;
                var window = hist.Where(h => (t - h.t).TotalSeconds <= 30 && !float.IsNaN(h.row[(int)temp])).Select(h => h.row[(int)temp]).ToList();
                if (window.Count < 3) return;
                float rise = v - window.Min();
                if (rise >= 15)
                    Fire("rise" + temp, t, Severity.Warning, who + ": Temperatursprung",
                        who + " ist in 30 Sekunden um " + rise.ToString("0") + " °C gestiegen, ohne dass viel Last anlag.", 10);
            }
            Rise(Metric.CpuTemp, Metric.CpuLoad, "Prozessor");
            Rise(Metric.GpuTemp, Metric.GpuLoad, "Grafikkarte");

            // 4) Lüfter bleibt stehen
            foreach (var f in readings.Where(r => r.Kind == SKind.Fan))
            {
                if (float.IsNaN(f.Value)) continue;
                string key = f.Hardware + "/" + f.Name;
                if (f.Value >= 300) fanLastSpinning[key] = t;
                fanLastRpm[key] = f.Value;
                bool gpuFan = f.HwKind == HwKind.Gpu;
                var temp = gpuFan ? V(Metric.GpuTemp) : V(Metric.CpuTemp);
                bool wasSpinning = fanLastSpinning.TryGetValue(key, out var ls) && (t - ls).TotalMinutes < 2;
                bool cond = wasSpinning && f.Value < 50 && !float.IsNaN(temp) && temp >= 60;
                if (Hold("fan" + key, cond, t, 10))
                    Fire("fan" + key, t, Severity.Critical, "Lüfter steht still",
                        "„" + f.Name + "“ dreht sich nicht mehr, obwohl " + (gpuFan ? "die Grafikkarte" : "der Prozessor") + " " + Fmt.Temp(temp) + " warm ist.", 10);
            }

            // 5) Arbeitsspeicher fast voll
            var ramv = V(Metric.RamLoad);
            if (Hold("ram", !float.IsNaN(ramv) && ramv >= 92, t, 60))
                Fire("ram", t, Severity.Warning, "Arbeitsspeicher fast voll",
                    ramv.ToString("0") + " % belegt" + Top(procs?.Ram, " – am meisten braucht {0} ({1})", x => x >= 1024 ? (x / 1024).ToString("0.0", AppInfo.De) + " GB" : x.ToString("0") + " MB") + ".", 15);

            // 6) Dauerhaft volle Auslastung (nur Hinweis)
            var cl = V(Metric.CpuLoad);
            if (Hold("cpufull", !float.IsNaN(cl) && cl >= 90, t, 180))
                Fire("cpufull", t, Severity.Info, "Prozessor voll ausgelastet",
                    "Seit 3 Minuten über 90 % Last" + Top(procs?.Cpu, " – vor allem durch {0} ({1})", x => x.ToString("0") + " %") + ".", 20);
            var gl = V(Metric.GpuLoad);
            if (Hold("gpufull", !float.IsNaN(gl) && gl >= 95, t, 180))
                Fire("gpufull", t, Severity.Info, "Grafikkarte voll ausgelastet",
                    "Seit 3 Minuten über 95 % Last" + Top(procs?.Gpu, " – vor allem durch {0} ({1})", x => x.ToString("0") + " %") + ".", 20);
        }

        static string Top(List<(string n, float v)> list, string fmt, Func<float, string> val)
            => list == null || list.Count == 0 ? "" : string.Format(fmt, list[0].n, val(list[0].v));

        bool Hold(string key, bool cond, DateTime t, double seconds)
        {
            if (!cond) { since.Remove(key); return false; }
            if (!since.TryGetValue(key, out var s)) { since[key] = t; s = t; }
            return (t - s).TotalSeconds >= seconds;
        }

        void Fire(string key, DateTime t, Severity sev, string title, string text, double cooldownMin)
        {
            if (cooldown.TryGetValue(key, out var c) && (t - c).TotalMinutes < cooldownMin) return;
            cooldown[key] = t;
            Log.Write("Auffälligkeit: " + title + " – " + text);
            Detected?.Invoke(new TestEvent { Time = t, Severity = sev, Title = title, Text = text });
        }
    }
}
