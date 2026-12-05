using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;
using Corenook.Core;

namespace Corenook.Bench
{
    public class DiskTest
    {
        public string Key, Plain; public int Block, Queue; public bool Random;
        public DiskTest(string key, string plain, int block, int queue, bool random) { Key = key; Plain = plain; Block = block; Queue = queue; Random = random; }
    }

    public class DiskBenchResult
    {
        public DateTime Time = DateTime.Now;
        public string Drive = "", Model = "";
        public long FileSize;
        public readonly double[] ReadMBs = { double.NaN, double.NaN, double.NaN, double.NaN }, WriteMBs = { double.NaN, double.NaN, double.NaN, double.NaN };
        public readonly double[] ReadIops = new double[4], WriteIops = new double[4], ReadLatUs = new double[4], WriteLatUs = new double[4];
    }

    /// <summary>Laufwerks-Benchmark wie CrystalDiskMark: sequenziell und zufällig, mit und ohne Warteschlange, ohne Windows-Cache.</summary>
    public static class DiskBench
    {
        public static bool Demo;
        public static readonly DiskTest[] Tests =
        {
            new DiskTest("SEQ1M Q8T1", "Große Dateien, viele Anfragen gleichzeitig", 1 << 20, 8, false),
            new DiskTest("SEQ1M Q1T1", "Große Dateien kopieren", 1 << 20, 1, false),
            new DiskTest("RND4K Q32T1", "Viele kleine Dateien, stark ausgelastet", 4096, 32, true),
            new DiskTest("RND4K Q1T1", "Programme und Windows starten", 4096, 1, true),
        };

        static string HistFile => Path.Combine(Paths.DataDir, "laufwerkstests.ini");

        /// <param name="progress">(Testindex, schreiben?, aktuelle MB/s, Gesamtfortschritt 0..1, Text)</param>
        public static Task<DiskBenchResult> RunAsync(string drive, string model, long size, double secondsPerPhase, Action<int, bool, double, double, string> progress, CancellationToken ct)
        {
            return Task.Run(() =>
            {
                var res = new DiskBenchResult { Drive = drive, Model = model, FileSize = size };
                if (Demo) { RunDemo(res, secondsPerPhase, progress, ct); Save(res); return res; }
                string dir = TestDir(drive);
                string file = Path.Combine(dir, "Corenook-Laufwerkstest.tmp");
                try
                {
                    var free = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(dir))).AvailableFreeSpace;
                    if (free < size + (256L << 20)) throw new IOException("Zu wenig freier Speicher: Für den Test werden " + (size >> 20) + " MB plus etwas Reserve gebraucht.");
                    Prepare(file, size, p => progress(-1, false, double.NaN, p * 0.08, "Testdatei wird angelegt …"), ct);
                    int phases = Tests.Length * 2, done = 0;
                    for (int t = 0; t < Tests.Length; t++)
                        foreach (bool write in new[] { false, true })
                        {
                            ct.ThrowIfCancellationRequested();
                            int ti = t; bool w = write; int d0 = done;
                            var m = Measure(file, size, Tests[t], write, secondsPerPhase,
                                (mbs, p) => progress(ti, w, mbs, 0.08 + 0.92 * (d0 + p) / phases, Tests[ti].Key + (w ? " · Schreiben" : " · Lesen")), ct);
                            if (write) { res.WriteMBs[t] = m.mbs; res.WriteIops[t] = m.iops; res.WriteLatUs[t] = m.latUs; }
                            else { res.ReadMBs[t] = m.mbs; res.ReadIops[t] = m.iops; res.ReadLatUs[t] = m.latUs; }
                            done++;
                            progress(t, write, m.mbs, 0.08 + 0.92 * done / phases, "");
                            Thread.Sleep(300); // kurze Pause wie bei CrystalDiskMark
                        }
                }
                finally { try { File.Delete(file); } catch (Exception ex) { Log.Write("Laufwerkstest: Testdatei nicht gelöscht: " + ex.Message); } }
                Save(res);
                return res;
            }, ct);
        }

        static string TestDir(string drive)
        {
            if (!AppInfo.IsWindows) return Path.GetTempPath();
            var root = drive.Length >= 2 ? drive.Substring(0, 2) + "\\" : drive;
            // Auf dem Systemlaufwerk in den Temp-Ordner, sonst direkt ins Hauptverzeichnis
            var sys = Path.GetPathRoot(Environment.SystemDirectory);
            return string.Equals(root, sys, StringComparison.OrdinalIgnoreCase) ? Path.GetTempPath() : root;
        }

        static void Prepare(string file, long size, Action<double> progress, CancellationToken ct)
        {
            var buf = new byte[4 << 20]; new Random(42).NextBytes(buf); // zufällige Daten, damit Kompression nicht schummelt
            using (var fs = new FileStream(file, FileMode.Create, FileAccess.Write, FileShare.ReadWrite, 1 << 20, FileOptions.WriteThrough))
            {
                if (AppInfo.IsWindows) File.SetAttributes(file, FileAttributes.Hidden | FileAttributes.Temporary);
                for (long p = 0; p < size; p += buf.Length)
                {
                    ct.ThrowIfCancellationRequested();
                    fs.Write(buf, 0, (int)Math.Min(buf.Length, size - p));
                    progress((double)p / size);
                }
                fs.Flush(true);
            }
        }

        static (double mbs, double iops, double latUs) Measure(string file, long size, DiskTest t, bool write, double seconds, Action<double, double> live, CancellationToken ct)
        {
            long bytes = 0, ops = 0, latTicks = 0, seqPos = -1;
            long blocks = size / t.Block;
            var sw = Stopwatch.StartNew();
            var deadline = TimeSpan.FromSeconds(seconds);
            Exception error = null;
            var threads = new List<Thread>();
            for (int i = 0; i < t.Queue; i++)
            {
                int seed = Environment.TickCount + i * 7919;
                var th = new Thread(() =>
                {
                    try
                    {
                        using (var f = BlockFile.Open(file, t.Block))
                        {
                            var rnd = new Random(seed);
                            if (write) f.Fill(rnd);
                            var lsw = new Stopwatch();
                            while (sw.Elapsed < deadline && !ct.IsCancellationRequested && error == null)
                            {
                                long blk = t.Random ? (long)(rnd.NextDouble() * blocks) : Interlocked.Increment(ref seqPos) % blocks;
                                lsw.Restart();
                                int n = write ? f.Write(blk * t.Block) : f.Read(blk * t.Block);
                                lsw.Stop();
                                Interlocked.Add(ref bytes, n); Interlocked.Increment(ref ops); Interlocked.Add(ref latTicks, lsw.ElapsedTicks);
                            }
                        }
                    }
                    catch (Exception ex) { error = ex; }
                }) { IsBackground = true, Priority = ThreadPriority.AboveNormal };
                threads.Add(th); th.Start();
            }
            long lastBytes = 0; var lastT = TimeSpan.Zero;
            while (threads.Any(x => x.IsAlive))
            {
                Thread.Sleep(200);
                var now = sw.Elapsed; long b = Interlocked.Read(ref bytes);
                double cur = (b - lastBytes) / 1e6 / Math.Max(0.001, (now - lastT).TotalSeconds);
                lastBytes = b; lastT = now;
                live(cur, Math.Min(1, now.TotalSeconds / seconds));
            }
            if (error != null) throw new IOException("Laufwerkstest fehlgeschlagen: " + error.Message, error);
            ct.ThrowIfCancellationRequested();
            double secs = sw.Elapsed.TotalSeconds;
            double lat = ops > 0 ? latTicks * 1e6 / Stopwatch.Frequency / ops : double.NaN;
            return (bytes / 1e6 / secs, ops / secs, lat);
        }

        // ---------------- Datei ohne Windows-Cache ----------------
        abstract class BlockFile : IDisposable
        {
            protected int Block;
            public static BlockFile Open(string path, int block) => AppInfo.IsWindows ? (BlockFile)new WinFile(path, block) : new PortableFile(path, block);
            public abstract void Fill(Random r);
            public abstract int Read(long offset);
            public abstract int Write(long offset);
            public abstract void Dispose();
        }

        sealed class WinFile : BlockFile
        {
            [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFile(string n, uint a, uint s, IntPtr sec, uint d, uint f, IntPtr t);
            [DllImport("kernel32.dll", SetLastError = true)] static extern bool ReadFile(SafeFileHandle h, IntPtr buf, int n, out int read, ref NativeOverlapped ov);
            [DllImport("kernel32.dll", SetLastError = true)] static extern bool WriteFile(SafeFileHandle h, IntPtr buf, int n, out int written, ref NativeOverlapped ov);
            [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr VirtualAlloc(IntPtr a, UIntPtr size, uint type, uint protect);
            [DllImport("kernel32.dll", SetLastError = true)] static extern bool VirtualFree(IntPtr a, UIntPtr size, uint type);
            const uint GENERIC_READ = 0x80000000, GENERIC_WRITE = 0x40000000, OPEN_EXISTING = 3, NO_BUFFERING = 0x20000000;
            readonly SafeFileHandle h; readonly IntPtr buf;
            public WinFile(string path, int block)
            {
                Block = block;
                h = CreateFile(path, GENERIC_READ | GENERIC_WRITE, 3, IntPtr.Zero, OPEN_EXISTING, NO_BUFFERING, IntPtr.Zero);
                if (h.IsInvalid) throw new IOException("Testdatei lässt sich nicht öffnen (Fehler " + Marshal.GetLastWin32Error() + ")");
                buf = VirtualAlloc(IntPtr.Zero, (UIntPtr)block, 0x3000, 0x04); // seitenausgerichtet, wie NO_BUFFERING es verlangt
                if (buf == IntPtr.Zero) throw new OutOfMemoryException();
            }
            public override void Fill(Random r) { var b = new byte[Block]; r.NextBytes(b); Marshal.Copy(b, 0, buf, Block); }
            static NativeOverlapped Ov(long off) => new NativeOverlapped { OffsetLow = (int)(off & 0xFFFFFFFF), OffsetHigh = (int)(off >> 32) };
            public override int Read(long offset) { var ov = Ov(offset); if (!ReadFile(h, buf, Block, out int n, ref ov)) throw new IOException("Lesefehler " + Marshal.GetLastWin32Error()); return n; }
            public override int Write(long offset) { var ov = Ov(offset); if (!WriteFile(h, buf, Block, out int n, ref ov)) throw new IOException("Schreibfehler " + Marshal.GetLastWin32Error()); return n; }
            public override void Dispose() { h.Dispose(); VirtualFree(buf, UIntPtr.Zero, 0x8000); }
        }

        /// <summary>Ersatz für Nicht-Windows-Systeme (nur zum Entwickeln; misst mit Betriebssystem-Cache).</summary>
        sealed class PortableFile : BlockFile
        {
            readonly FileStream fs; readonly byte[] buf;
            public PortableFile(string path, int block) { Block = block; buf = new byte[block]; fs = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite, 1, FileOptions.WriteThrough); }
            public override void Fill(Random r) => r.NextBytes(buf);
            public override int Read(long offset) { fs.Position = offset; return fs.Read(buf, 0, Block); }
            public override int Write(long offset) { fs.Position = offset; fs.Write(buf, 0, Block); fs.Flush(); return Block; }
            public override void Dispose() => fs.Dispose();
        }

        // ---------------- Demo ----------------
        static void RunDemo(DiskBenchResult res, double seconds, Action<int, bool, double, double, string> progress, CancellationToken ct)
        {
            double[,] v = { { 7012, 5104 }, { 3881, 3392 }, { 1180, 962 }, { 86.4, 241.7 } };
            if (res.Drive.StartsWith("D")) v = new double[,] { { 561, 512 }, { 528, 496 }, { 402, 361 }, { 41.2, 118.5 } };
            if (res.Drive.StartsWith("E")) v = new double[,] { { 182, 176 }, { 179, 171 }, { 1.4, 1.9 }, { 0.62, 1.31 } };
            var rnd = new Random();
            for (int s = 0; s < 20; s++) { ct.ThrowIfCancellationRequested(); Thread.Sleep(40); progress(-1, false, double.NaN, s / 20.0 * 0.08, "Testdatei wird angelegt …"); }
            int done = 0;
            for (int t = 0; t < 4; t++)
                for (int w = 0; w < 2; w++)
                {
                    int steps = (int)(seconds * 5);
                    double target = v[t, w];
                    for (int s = 0; s < steps; s++)
                    {
                        ct.ThrowIfCancellationRequested(); Thread.Sleep(200);
                        progress(t, w == 1, target * (0.93 + rnd.NextDouble() * 0.12), 0.08 + 0.92 * (done + (s + 1.0) / steps) / 8, Tests[t].Key + (w == 1 ? " · Schreiben" : " · Lesen"));
                    }
                    double final = target * (0.98 + rnd.NextDouble() * 0.04);
                    double iops = final * 1e6 / Tests[t].Block, lat = Tests[t].Queue * 1e6 / iops;
                    if (w == 0) { res.ReadMBs[t] = final; res.ReadIops[t] = iops; res.ReadLatUs[t] = lat; } else { res.WriteMBs[t] = final; res.WriteIops[t] = iops; res.WriteLatUs[t] = lat; }
                    done++; progress(t, w == 1, final, 0.08 + 0.92 * done / 8, "");
                }
        }

        // ---------------- Verlauf ----------------
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        static void Save(DiskBenchResult r)
        {
            try
            {
                var ini = Ini.Load(HistFile);
                var vals = r.ReadMBs.Concat(r.WriteMBs).Select(x => x.ToString("0.00", Inv));
                ini.Set(r.Time.ToString("yyyy-MM-dd HH:mm:ss", Inv), string.Join(";", new[] { r.Drive.Replace(";", ""), r.Model.Replace(";", ""), r.FileSize.ToString(Inv) }.Concat(vals)));
                ini.Save(HistFile);
            }
            catch (Exception ex) { Log.Write("Laufwerkstest speichern: " + ex.Message); }
        }
        public static List<DiskBenchResult> History()
        {
            var l = new List<DiskBenchResult>();
            try
            {
                var ini = Ini.Load(HistFile);
                foreach (var k in ini.Keys)
                {
                    if (!DateTime.TryParseExact(k, "yyyy-MM-dd HH:mm:ss", Inv, DateTimeStyles.None, out var t)) continue;
                    var p = ini.Get(k).Split(';'); if (p.Length < 11) continue;
                    var r = new DiskBenchResult { Time = t, Drive = p[0], Model = p[1] }; long.TryParse(p[2], NumberStyles.Integer, Inv, out r.FileSize);
                    for (int i = 0; i < 4; i++) { r.ReadMBs[i] = D(p[3 + i]); r.WriteMBs[i] = D(p[7 + i]); }
                    l.Add(r);
                }
            }
            catch { }
            return l.OrderByDescending(x => x.Time).ToList();
        }
        static double D(string s) => double.TryParse(s, NumberStyles.Float, Inv, out var v) ? v : double.NaN;

        /// <summary>Einordnung in Alltagssprache anhand von SEQ1M Q8T1 (Lesen) und RND4K Q1T1 (Lesen).</summary>
        public static string Verdict(DiskBenchResult r)
        {
            double seq = r.ReadMBs[0], rnd = r.ReadMBs[3];
            if (double.IsNaN(seq)) return "";
            string kind = seq >= 9000 ? "so schnell wie eine Top-SSD mit PCIe 5.0" : seq >= 5000 ? "so schnell wie eine schnelle NVMe-SSD (PCIe 4.0)" :
                          seq >= 2500 ? "so schnell wie eine NVMe-SSD (PCIe 3.0)" : seq >= 1200 ? "so schnell wie eine einfache NVMe-SSD" :
                          seq >= 400 ? "so schnell wie eine SATA-SSD" : seq >= 120 ? "so schnell wie eine normale Festplatte (HDD)" : "eher langsam – typisch für USB-Sticks oder ältere Festplatten";
            string s = "Dein Laufwerk ist " + kind + ". ";
            if (!double.IsNaN(rnd))
                s += rnd >= 50 ? "Windows und Programme starten damit sehr flott." : rnd >= 20 ? "Windows und Programme starten zügig." :
                     rnd >= 5 ? "Für Windows reicht das, kleine Dateien gehen aber spürbar langsamer." : "Für Windows ist das zu langsam – eine SSD würde den PC deutlich beschleunigen.";
            return s;
        }
    }
}
