using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Corenook.Core;

namespace Corenook.SystemTools
{
    public sealed class SpeedResult
    {
        public DateTime Time; public double PingMs = double.NaN, JitterMs = double.NaN, DownMbps = double.NaN, UpMbps = double.NaN; public string Server = "Cloudflare";
    }

    /// <summary>Internet-Geschwindigkeitstest über die öffentlichen Endpunkte von speed.cloudflare.com.</summary>
    public static class SpeedTest
    {
        public static bool Demo;
        const string Base = "https://speed.cloudflare.com";
        static string HistFile => Path.Combine(Paths.DataDir, "speedtests.ini");

        static HttpClient Client()
        {
            var c = new HttpClient(new HttpClientHandler { UseProxy = true }) { Timeout = TimeSpan.FromSeconds(30) };
            c.DefaultRequestHeaders.UserAgent.ParseAdd("Corenook/" + AppInfo.Version);
            return c;
        }

        /// <summary>phase: "ping", "down", "up"; value: aktueller Messwert (ms bzw. Mbit/s); progress 0..1 je Phase.</summary>
        public static async Task<SpeedResult> RunAsync(Action<string, double, double> live, CancellationToken ct)
        {
            System.Net.ServicePointManager.SecurityProtocol |= System.Net.SecurityProtocolType.Tls12;
            System.Net.ServicePointManager.DefaultConnectionLimit = Math.Max(System.Net.ServicePointManager.DefaultConnectionLimit, 16);
            var res = new SpeedResult { Time = DateTime.Now };
            if (Demo) return await DemoRun(live, ct, res);
            using (var c = Client())
            {
                // Latenz: 12 kleine Anfragen, Median und Schwankung
                var pings = new List<double>();
                for (int i = 0; i < 12; i++)
                {
                    ct.ThrowIfCancellationRequested();
                    var sw = Stopwatch.StartNew();
                    using (var r = await c.GetAsync(Base + "/__down?bytes=0", HttpCompletionOption.ResponseHeadersRead, ct)) { r.EnsureSuccessStatusCode(); }
                    sw.Stop(); if (i > 0) pings.Add(sw.Elapsed.TotalMilliseconds);
                    if (pings.Count > 0) live("ping", pings.OrderBy(x => x).ElementAt(pings.Count / 2), (i + 1) / 12.0);
                }
                pings.Sort(); res.PingMs = pings[pings.Count / 2];
                res.JitterMs = pings.Zip(pings.Skip(1), (a, b) => Math.Abs(b - a)).DefaultIfEmpty(0).Average();

                res.DownMbps = await Measure(c, true, 10, v => live("down", v.mbps, v.p), ct);
                res.UpMbps = await Measure(c, false, 8, v => live("up", v.mbps, v.p), ct);
            }
            Save(res);
            return res;
        }

        static async Task<double> Measure(HttpClient c, bool down, int seconds, Action<(double mbps, double p)> live, CancellationToken ct)
        {
            long bytes = 0; var sw = Stopwatch.StartNew();
            var until = TimeSpan.FromSeconds(seconds);
            using (var cts = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                var payload = new byte[4 * 1024 * 1024]; new Random(1).NextBytes(payload);
                async Task Worker()
                {
                    while (sw.Elapsed < until && !cts.IsCancellationRequested)
                    {
                        try
                        {
                            if (down)
                            {
                                using (var r = await c.GetAsync(Base + "/__down?bytes=25000000", HttpCompletionOption.ResponseHeadersRead, cts.Token))
                                using (var s = await r.Content.ReadAsStreamAsync())
                                {
                                    var buf = new byte[65536]; int n;
                                    while ((n = await s.ReadAsync(buf, 0, buf.Length, cts.Token)) > 0) { Interlocked.Add(ref bytes, n); if (sw.Elapsed >= until) break; }
                                }
                            }
                            else
                            {
                                var content = new ProgressContent(payload, n => Interlocked.Add(ref bytes, n), () => sw.Elapsed >= until);
                                using (var r = await c.PostAsync(Base + "/__up", content, cts.Token)) { }
                            }
                        }
                        catch (OperationCanceledException) { break; }
                        catch (Exception ex) { Log.Write("Speedtest: " + ex.Message); await Task.Delay(200); }
                    }
                }
                var workers = Enumerable.Range(0, down ? 6 : 4).Select(_ => Worker()).ToList();
                // Erste Sekunde (TCP-Anlauf) nicht mitzählen
                long startBytes = 0; double startT = 0;
                while (sw.Elapsed < until)
                {
                    await Task.Delay(250, ct);
                    if (startT == 0 && sw.Elapsed.TotalSeconds >= 1.5) { startBytes = Interlocked.Read(ref bytes); startT = sw.Elapsed.TotalSeconds; }
                    double t = sw.Elapsed.TotalSeconds; long b = Interlocked.Read(ref bytes);
                    double mbps = startT > 0 && t > startT + 0.2 ? (b - startBytes) * 8 / 1e6 / (t - startT) : b * 8 / 1e6 / Math.Max(0.1, t);
                    live((mbps, Math.Min(1, t / seconds)));
                }
                double total = sw.Elapsed.TotalSeconds; long tb = Interlocked.Read(ref bytes);
                cts.Cancel();
                try { await Task.WhenAll(workers); } catch { }
                return startT > 0 ? (tb - startBytes) * 8 / 1e6 / (total - startT) : tb * 8 / 1e6 / total;
            }
        }

        sealed class ProgressContent : HttpContent
        {
            readonly byte[] data; readonly Action<int> sent; readonly Func<bool> stop;
            public ProgressContent(byte[] d, Action<int> s, Func<bool> stop) { data = d; sent = s; this.stop = stop; Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/octet-stream"); }
            protected override async Task SerializeToStreamAsync(Stream stream, System.Net.TransportContext context)
            {
                for (int o = 0; o < data.Length; o += 65536)
                {
                    int n = Math.Min(65536, data.Length - o);
                    await stream.WriteAsync(data, o, n); sent(n);
                    if (stop()) break;
                }
            }
            protected override bool TryComputeLength(out long length) { length = data.Length; return true; }
        }

        static async Task<SpeedResult> DemoRun(Action<string, double, double> live, CancellationToken ct, SpeedResult res)
        {
            var rnd = new Random();
            for (int i = 0; i < 12; i++) { await Task.Delay(80, ct); live("ping", 14 + rnd.NextDouble() * 3, (i + 1) / 12.0); }
            res.PingMs = 15.2; res.JitterMs = 1.8;
            for (int i = 0; i <= 30; i++) { await Task.Delay(90, ct); live("down", 230 + 20 * Math.Sin(i) + rnd.NextDouble() * 10, i / 30.0); }
            res.DownMbps = 241.7;
            for (int i = 0; i <= 25; i++) { await Task.Delay(90, ct); live("up", 44 + rnd.NextDouble() * 4, i / 25.0); }
            res.UpMbps = 45.3; res.Server = "Demo";
            Save(res);
            return res;
        }

        static void Save(SpeedResult r)
        {
            try
            {
                var ini = Ini.Load(HistFile);
                var inv = System.Globalization.CultureInfo.InvariantCulture;
                ini.Set(r.Time.ToString("yyyy-MM-dd HH:mm:ss"), string.Join(";", new[] { r.PingMs, r.JitterMs, r.DownMbps, r.UpMbps }.Select(v => v.ToString("0.0", inv))));
                ini.Save(HistFile);
            }
            catch { }
        }

        public static List<SpeedResult> History()
        {
            var ini = Ini.Load(HistFile); var inv = System.Globalization.CultureInfo.InvariantCulture;
            var l = new List<SpeedResult>();
            foreach (var k in ini.Keys)
            {
                if (!DateTime.TryParseExact(k, "yyyy-MM-dd HH:mm:ss", inv, System.Globalization.DateTimeStyles.None, out var t)) continue;
                var p = ini.Get(k).Split(';'); if (p.Length < 4) continue;
                double D(string x) => double.TryParse(x, System.Globalization.NumberStyles.Float, inv, out var v) ? v : double.NaN;
                l.Add(new SpeedResult { Time = t, PingMs = D(p[0]), JitterMs = D(p[1]), DownMbps = D(p[2]), UpMbps = D(p[3]) });
            }
            return l.OrderByDescending(x => x.Time).ToList();
        }
    }
}
