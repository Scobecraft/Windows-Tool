using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Corenook.Core;
using Microsoft.Win32.SafeHandles;

namespace Corenook.Tools
{
    /// <summary>Ein Wechseldatenträger (USB-Stick, SD-Karte, externe USB-Platte).</summary>
    public sealed class RemovableDrive
    {
        public string Letter;          // "E:"
        public string Label = "", FileSystem = "", Model = "", Kind = "USB-Stick";
        public long Total, Free;       // laut Dateisystem
        public long DiskSize;          // laut Laufwerk
        public int DiskIndex = -1;
        public string Display => Letter + "  " + (string.IsNullOrEmpty(Label) ? Kind : Label) + " · " + FakeTest.Gb(Total);
    }

    public sealed class FakeTestResult
    {
        public string Drive;
        public long Declared, UsedBefore, Tested, Ok, Bad, FirstBad = -1;
        public double WriteMBs, ReadMBs;
        public string WriteError;
        public bool Cancelled;
        /// <summary>Fehlerfrei geprüft bis zum ersten Fehler (Testdaten).</summary>
        public long GoodBeforeFirstBad => FirstBad < 0 ? Tested : FirstBad;
        /// <summary>
        /// Geschätzt wirklich nutzbarer Speicher: belegter Teil + fehlerfrei gelesene Testdaten. (Bei Sticks, die hinter der
        /// echten Grenze wieder von vorn beginnen, liegen die guten Daten verstreut – ihre Menge entspricht trotzdem dem echten Speicher.)
        /// </summary>
        public long RealCapacity => UsedBefore + Ok;
        public bool Passed => Bad == 0 && WriteError == null && !Cancelled && Tested > 0;
        /// <summary>Gefälscht: großer Teil des Speichers existiert nicht (Daten verschwinden oder überschreiben sich).</summary>
        public bool Fake => Tested > 0 && (Bad > Tested / 20 || WriteError != null && Ok < Declared / 2);
    }

    /// <summary>
    /// Echtheitstest für Speicher (wie H2testw): füllt den freien Platz mit Prüfdaten, in denen jede Stelle ihre eigene
    /// Position kennt, liest alles ohne Windows-Zwischenspeicher zurück und vergleicht. Gefälschte Sticks melden mehr
    /// Speicher, als sie haben – die Daten hinter der echten Grenze landen im Nichts oder überschreiben den Anfang.
    /// </summary>
    public static class FakeTest
    {
        public const int Block = 4 << 20;          // 4 MiB pro Schreib-/Lesevorgang
        public const long FileSize = 1L << 30;     // 1 GiB pro Testdatei
        const int Sector = 512;
        const ulong Magic = 0x436F72656E6F6F6BUL;  // „Corenook“
        public const string Dir = "CorenookEchtheitstest";

        public static string Gb(long b) => b <= 0 ? "0 GB" : b >= 1_000_000_000_000 ? (b / 1e12).ToString("0.0#", AppInfo.De) + " TB" : (b / 1e9).ToString(b >= 10e9 ? "0.0" : "0.00", AppInfo.De) + " GB";

        // ---------------- Laufwerke ----------------
        public static List<RemovableDrive> Drives()
        {
            if (AppInfo.Fake || !AppInfo.IsWindows) return DemoDrives();
            var list = new List<RemovableDrive>();
            string sys = Path.GetPathRoot(Environment.SystemDirectory).Substring(0, 2).ToUpperInvariant();
            Dictionary<string, (int idx, string model, string iface, string media, long size)> map = null;
            try { map = DiskMap(); } catch (Exception ex) { Log.Write("Echtheitstest WMI: " + ex.Message); }
            foreach (var di in DriveInfo.GetDrives())
            {
                try
                {
                    if (!di.IsReady) continue;
                    var letter = di.Name.Substring(0, 2).ToUpperInvariant();
                    if (letter == sys) continue;
                    (int idx, string model, string iface, string media, long size) d = (-1, "", "", "", 0);
                    bool known = map != null && map.TryGetValue(letter, out d);
                    bool usb = known && (d.iface == "USB" || (d.media ?? "").IndexOf("Removable", StringComparison.OrdinalIgnoreCase) >= 0 || (d.media ?? "").IndexOf("External", StringComparison.OrdinalIgnoreCase) >= 0);
                    if (di.DriveType != DriveType.Removable && !usb) continue;
                    list.Add(new RemovableDrive
                    {
                        Letter = letter, Label = di.VolumeLabel ?? "", FileSystem = di.DriveFormat ?? "", Total = di.TotalSize, Free = di.AvailableFreeSpace,
                        DiskIndex = known ? d.idx : -1, Model = known ? d.model : "", DiskSize = known ? d.size : 0,
                        Kind = di.DriveType == DriveType.Removable ? ((d.model ?? "").IndexOf("SD", StringComparison.OrdinalIgnoreCase) >= 0 || (d.model ?? "").IndexOf("Card", StringComparison.OrdinalIgnoreCase) >= 0 ? "Speicherkarte" : "USB-Stick") : "USB-Laufwerk",
                    });
                }
                catch { }
            }
            return list;
        }

        /// <summary>Laufwerksbuchstabe → Datenträger (Index, Modell, Schnittstelle).</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        static Dictionary<string, (int, string, string, string, long)> DiskMap()
        {
            var res = new Dictionary<string, (int, string, string, string, long)>(StringComparer.OrdinalIgnoreCase);
            var disks = new Dictionary<int, (string, string, string, long)>();
            using (var s = new System.Management.ManagementObjectSearcher("SELECT Index, Model, InterfaceType, MediaType, Size FROM Win32_DiskDrive"))
                foreach (System.Management.ManagementObject o in s.Get())
                    disks[Convert.ToInt32(o["Index"])] = (Convert.ToString(o["Model"]) ?? "", Convert.ToString(o["InterfaceType"]) ?? "", Convert.ToString(o["MediaType"]) ?? "", o["Size"] == null ? 0 : Convert.ToInt64(o["Size"]));
            using (var s = new System.Management.ManagementObjectSearcher("SELECT Antecedent, Dependent FROM Win32_LogicalDiskToPartition"))
                foreach (System.Management.ManagementObject o in s.Get())
                {
                    var part = Convert.ToString(o["Antecedent"]) ?? ""; var ld = Convert.ToString(o["Dependent"]) ?? "";
                    var m = System.Text.RegularExpressions.Regex.Match(part, @"Disk #(\d+)");
                    var l = System.Text.RegularExpressions.Regex.Match(ld, "DeviceID=\"([A-Za-z]:)\"");
                    if (!m.Success || !l.Success) continue;
                    int idx = int.Parse(m.Groups[1].Value);
                    if (disks.TryGetValue(idx, out var d)) res[l.Groups[1].Value] = (idx, d.Item1, d.Item2, d.Item3, d.Item4);
                }
            return res;
        }

        // ---------------- Muster ----------------
        /// <summary>Wert an Byte-Position <paramref name="pos"/> (8-Byte-Schritte): hängt nur von der Position ab.</summary>
        static ulong Pat(ulong seed, ulong pos)
        {
            ulong z = (seed ^ pos) * 0x9E3779B97F4A7C15UL;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }
        /// <summary>Füllt einen Block für die Position <paramref name="offset"/>: jeder Sektor beginnt mit Kennung und eigener Position.</summary>
        public static void Fill(ulong[] w, ulong seed, long offset)
        {
            int per = Sector / 8;
            for (int s = 0; s < w.Length / per; s++)
            {
                ulong pos = (ulong)offset + (ulong)(s * Sector);
                int b = s * per;
                w[b] = Magic ^ pos; w[b + 1] = seed ^ pos;
                for (int i = 2; i < per; i++) w[b + i] = Pat(seed, pos + (ulong)(i * 8));
            }
        }
        /// <summary>Anzahl fehlerhafter Sektoren im Block und Position des ersten (relativ zum Block, -1 = keiner).</summary>
        public static int Check(ulong[] got, ulong[] expect, out int firstBadSector)
        {
            int per = Sector / 8, bad = 0; firstBadSector = -1;
            for (int s = 0; s < got.Length / per; s++)
            {
                int b = s * per; bool ok = true;
                for (int i = 0; i < per; i++) if (got[b + i] != expect[b + i]) { ok = false; break; }
                if (!ok) { bad++; if (firstBadSector < 0) firstBadSector = s; }
            }
            return bad;
        }

        // ---------------- Test ----------------
        /// <summary>
        /// Schreibt den freien Platz voll, prüft alles und löscht die Testdateien wieder.
        /// progress: (Phase 0 = Schreiben / 1 = Prüfen, Anteil 0..1, MB/s, verarbeitete Bytes).
        /// </summary>
        public static Task<FakeTestResult> RunAsync(RemovableDrive drive, Action<int, double, double, long> progress, CancellationToken ct, long limit = 0, string rootOverride = null)
        {
            return Task.Run(() =>
            {
                if (rootOverride == null && AppInfo.Fake) return Demo(drive, progress, ct);
                var root = rootOverride ?? drive.Letter + "\\";
                var res = new FakeTestResult { Drive = drive.Letter, Declared = drive.Total, UsedBefore = Math.Max(0, drive.Total - drive.Free) };
                var dir = Path.Combine(root, Dir);
                try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
                Directory.CreateDirectory(dir);
                long free = rootOverride != null ? limit : new DriveInfo(root).AvailableFreeSpace;
                long plan = Math.Max(0, free - (16L << 20)); if (limit > 0) plan = Math.Min(plan, limit);
                plan -= plan % Block;
                ulong seed = (ulong)DateTime.UtcNow.Ticks * 0x2545F4914F6CDD1DUL | 1;
                var files = new List<(string path, long size)>();
                var w = new ulong[Block / 8]; var bytes = new byte[Block];
                var sw = Stopwatch.StartNew();
                try
                {
                    // 1) Schreiben
                    long done = 0; int n = 0;
                    while (done < plan && res.WriteError == null)
                    {
                        ct.ThrowIfCancellationRequested();
                        long size = Math.Min(FileSize, plan - done);
                        var path = Path.Combine(dir, "CN" + (++n).ToString("0000") + ".bin");
                        files.Add((path, 0));
                        long written = 0;
                        try
                        {
                            using (var f = BlockIo.Open(path, true))
                                for (long o = 0; o < size; o += Block)
                                {
                                    ct.ThrowIfCancellationRequested();
                                    Fill(w, seed, done + o);
                                    Buffer.BlockCopy(w, 0, bytes, 0, Block);
                                    f.Write(bytes, o);
                                    written += Block;
                                    long total = done + written;
                                    progress(0, total / (double)plan, total / 1048576.0 / Math.Max(0.001, sw.Elapsed.TotalSeconds), total);
                                }
                        }
                        catch (OperationCanceledException) { throw; }
                        catch (Exception ex)
                        {
                            // Voll (112) ist bei falsch gemeldetem Platz normal – andere Fehler deuten auf einen defekten/gefälschten Stick
                            int code = Marshal.GetHRForException(ex) & 0xFFFF;
                            if (code != 112) res.WriteError = ex.Message;
                            Log.Write("Echtheitstest Schreiben: " + ex.Message);
                        }
                        files[files.Count - 1] = (path, written);
                        done += written;
                        if (written < size) break;
                    }
                    res.Tested = done;
                    res.WriteMBs = done / 1048576.0 / Math.Max(0.001, sw.Elapsed.TotalSeconds);

                    // 2) Prüfen (ohne Zwischenspeicher, damit wirklich vom Stick gelesen wird)
                    sw.Restart();
                    var ew = new ulong[Block / 8]; long read = 0, pos = 0;
                    foreach (var (path, size) in files)
                    {
                        try
                        {
                            using (var f = BlockIo.Open(path, false))
                                for (long o = 0; o < size; o += Block)
                                {
                                    ct.ThrowIfCancellationRequested();
                                    int got = 0;
                                    try { got = f.Read(bytes, o); } catch (IOException) { got = 0; }
                                    if (got < Block) Array.Clear(bytes, Math.Max(0, got), Block - Math.Max(0, got));
                                    Buffer.BlockCopy(bytes, 0, w, 0, Block);
                                    Fill(ew, seed, pos + o);
                                    int bad = Check(w, ew, out int fb);
                                    res.Bad += (long)bad * Sector; res.Ok += Block - (long)bad * Sector;
                                    if (bad > 0 && res.FirstBad < 0) res.FirstBad = pos + o + (long)fb * Sector;
                                    read += Block;
                                    progress(1, read / (double)Math.Max(1, res.Tested), read / 1048576.0 / Math.Max(0.001, sw.Elapsed.TotalSeconds), read);
                                }
                        }
                        catch (OperationCanceledException) { throw; }
                        catch (Exception ex)
                        {
                            // Datei nicht lesbar: alles darin als fehlerhaft zählen
                            Log.Write("Echtheitstest Lesen: " + ex.Message);
                            long rest = size - (read - pos); if (rest > 0) { res.Bad += rest; if (res.FirstBad < 0) res.FirstBad = read; read += rest; }
                        }
                        pos += size;
                    }
                    res.ReadMBs = read / 1048576.0 / Math.Max(0.001, sw.Elapsed.TotalSeconds);
                }
                catch (OperationCanceledException) { res.Cancelled = true; }
                finally
                {
                    foreach (var f in files) try { File.Delete(f.path); } catch { }
                    try { Directory.Delete(dir, true); } catch { }
                }
                Log.Write("Echtheitstest " + drive.Letter + ": geprüft " + Gb(res.Tested) + ", ok " + Gb(res.Ok) + ", fehlerhaft " + Gb(res.Bad) + (res.WriteError != null ? ", Schreibfehler" : "") + (res.Cancelled ? ", abgebrochen" : ""));
                return res;
            });
        }

        /// <summary>Datei blockweise lesen/schreiben – unter Windows ohne Zwischenspeicher.</summary>
        abstract class BlockIo : IDisposable
        {
            public static BlockIo Open(string path, bool create) => AppInfo.IsWindows ? (BlockIo)new Win(path, create) : new Portable(path, create);
            public abstract void Write(byte[] data, long offset);
            public abstract int Read(byte[] data, long offset);
            public abstract void Dispose();

            sealed class Win : BlockIo
            {
                [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFile(string n, uint a, uint s, IntPtr sec, uint d, uint f, IntPtr t);
                [DllImport("kernel32.dll", SetLastError = true)] static extern bool ReadFile(SafeFileHandle h, IntPtr buf, int n, out int read, ref NativeOverlapped ov);
                [DllImport("kernel32.dll", SetLastError = true)] static extern bool WriteFile(SafeFileHandle h, IntPtr buf, int n, out int written, ref NativeOverlapped ov);
                [DllImport("kernel32.dll", SetLastError = true)] static extern bool FlushFileBuffers(SafeFileHandle h);
                [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr VirtualAlloc(IntPtr a, UIntPtr size, uint type, uint protect);
                [DllImport("kernel32.dll", SetLastError = true)] static extern bool VirtualFree(IntPtr a, UIntPtr size, uint type);
                const uint GENERIC_READ = 0x80000000, GENERIC_WRITE = 0x40000000, CREATE_ALWAYS = 2, OPEN_EXISTING = 3, NO_BUFFERING = 0x20000000, WRITE_THROUGH = 0x80000000;
                readonly SafeFileHandle h; readonly IntPtr buf;
                public Win(string path, bool create)
                {
                    h = CreateFile(path, create ? GENERIC_WRITE : GENERIC_READ, 1, IntPtr.Zero, create ? CREATE_ALWAYS : OPEN_EXISTING, NO_BUFFERING | (create ? WRITE_THROUGH : 0), IntPtr.Zero);
                    if (h.IsInvalid) throw new IOException("Datei lässt sich nicht öffnen", Marshal.GetHRForLastWin32Error());
                    buf = VirtualAlloc(IntPtr.Zero, (UIntPtr)Block, 0x3000, 0x04);
                    if (buf == IntPtr.Zero) { h.Dispose(); throw new OutOfMemoryException(); }
                }
                static NativeOverlapped Ov(long off) => new NativeOverlapped { OffsetLow = (int)(off & 0xFFFFFFFF), OffsetHigh = (int)(off >> 32) };
                public override void Write(byte[] data, long offset)
                {
                    Marshal.Copy(data, 0, buf, Block); var ov = Ov(offset);
                    if (!WriteFile(h, buf, Block, out int n, ref ov) || n != Block) throw new IOException("Schreibfehler", Marshal.GetHRForLastWin32Error());
                }
                public override int Read(byte[] data, long offset)
                {
                    var ov = Ov(offset);
                    if (!ReadFile(h, buf, Block, out int n, ref ov)) throw new IOException("Lesefehler", Marshal.GetHRForLastWin32Error());
                    Marshal.Copy(buf, data, 0, Block); return n;
                }
                public override void Dispose() { try { FlushFileBuffers(h); } catch { } h.Dispose(); VirtualFree(buf, UIntPtr.Zero, 0x8000); }
            }
            sealed class Portable : BlockIo
            {
                readonly FileStream fs;
                public Portable(string path, bool create) { fs = new FileStream(path, create ? FileMode.Create : FileMode.Open, create ? FileAccess.Write : FileAccess.Read, FileShare.Read, 1, FileOptions.WriteThrough); }
                public override void Write(byte[] data, long offset) { fs.Position = offset; fs.Write(data, 0, Block); }
                public override int Read(byte[] data, long offset) { fs.Position = offset; int t = 0, n; while (t < Block && (n = fs.Read(data, t, Block - t)) > 0) t += n; return t; }
                public override void Dispose() { fs.Flush(true); fs.Dispose(); }
            }
        }

        // ---------------- Reparieren ----------------
        /// <summary>Größe der neuen Partition: etwas Sicherheitsabstand zur gefundenen Grenze.</summary>
        public static long SafeSize(FakeTestResult r) { long s = (long)(r.RealCapacity * 0.95); return s - s % (1L << 20); }

        /// <summary>
        /// Löscht den Datenträger und legt eine Partition mit der echten Größe an, damit Windows nur noch den
        /// tatsächlich vorhandenen Speicher anzeigt. Gibt null bei Erfolg zurück, sonst eine Fehlermeldung.
        /// </summary>
        public static string Fix(RemovableDrive drive, long bytes, Action<string> status)
        {
            if (AppInfo.Fake || !AppInfo.IsWindows) { status("Datenträger wird neu eingeteilt …"); Thread.Sleep(1500); status("Wird formatiert …"); Thread.Sleep(1500); DemoFixed = bytes; return null; }
            if (!Native.IsAdmin()) return "Dafür braucht Corenook Administratorrechte.";
            if (drive.DiskIndex < 0) return "Corenook konnte den Datenträger zu " + drive.Letter + " nicht eindeutig bestimmen. Zur Sicherheit wird nichts verändert.";
            // Sicherheit: kein Windows-Laufwerk, kein fest eingebauter Datenträger
            string sys = Path.GetPathRoot(Environment.SystemDirectory).Substring(0, 2).ToUpperInvariant();
            Dictionary<string, (int idx, string model, string iface, string media, long size)> map;
            try { map = DiskMap(); } catch (Exception ex) { return "Datenträger konnten nicht gelesen werden: " + ex.Message; }
            if (map.TryGetValue(sys, out var sd) && sd.idx == drive.DiskIndex) return "Das ist der Windows-Datenträger – abgebrochen.";
            if (!map.TryGetValue(drive.Letter, out var me) || me.idx != drive.DiskIndex) return "Der Datenträger hat sich verändert (abgesteckt?). Bitte neu einlesen.";
            bool removable = me.iface == "USB" || me.media.IndexOf("Removable", StringComparison.OrdinalIgnoreCase) >= 0 || me.media.IndexOf("External", StringComparison.OrdinalIgnoreCase) >= 0;
            if (!removable) return "Das ist kein USB-Stick und keine Speicherkarte – Corenook verändert nur Wechseldatenträger.";
            long mb = bytes >> 20;
            if (mb < 64) return "Der nutzbare Speicher ist zu klein (" + mb + " MB). Der Stick ist vermutlich defekt.";
            string fs = bytes <= 32L * 1024 * 1024 * 1024 ? "fat32" : "exfat";
            var label = new string((drive.Label ?? "").Where(c => char.IsLetterOrDigit(c) || c == ' ' || c == '_' || c == '-').ToArray()).Trim();
            if (label.Length == 0) label = "USB"; if (label.Length > 11) label = label.Substring(0, 11);
            var script = Path.Combine(Path.GetTempPath(), "corenook-diskpart.txt");
            File.WriteAllText(script, "select disk " + drive.DiskIndex + "\r\nattributes disk clear readonly noerr\r\nclean\r\ncreate partition primary size=" + mb + "\r\nformat fs=" + fs + " quick label=\"" + label + "\"\r\nassign letter=" + drive.Letter.Substring(0, 1) + "\r\nexit\r\n", Encoding.ASCII);
            status("Datenträger wird neu eingeteilt und formatiert …");
            Log.Write("Echtheitstest: diskpart für Datenträger " + drive.DiskIndex + " (" + drive.Letter + ", " + me.model + "), " + mb + " MB, " + fs);
            var r = Shell.Run("diskpart", "/s \"" + script + "\"", 600000);
            try { File.Delete(script); } catch { }
            Log.Write("diskpart: Exit " + r.Exit + "\n" + r.Output);
            if (!r.Ok) return "Diskpart meldet einen Fehler" + (r.TimedOut ? " (Zeitüberschreitung)" : "") + ". Details stehen im Protokoll von Corenook.";
            for (int i = 0; i < 20; i++) { try { var di = new DriveInfo(drive.Letter); if (di.IsReady) return null; } catch { } Thread.Sleep(500); }
            return null;
        }

        // ---------------- Demo ----------------
        public static long DemoFixed;
        static List<RemovableDrive> DemoDrives()
        {
            var fake = new RemovableDrive { Letter = "F:", Label = "ULTRA 2TB", FileSystem = "exFAT", Kind = "USB-Stick", Model = "USB DISK 3.0 USB Device", DiskIndex = 3 };
            if (DemoFixed > 0) { fake.Total = DemoFixed; fake.Free = DemoFixed - (2L << 20); fake.Label = "ULTRA"; fake.FileSystem = "FAT32"; }
            else { fake.Total = 2_000_000_000_000; fake.Free = 1_999_800_000_000; }
            return new List<RemovableDrive>
            {
                new RemovableDrive { Letter = "E:", Label = "SANDISK", FileSystem = "FAT32", Kind = "USB-Stick", Model = "SanDisk Ultra USB 3.0", DiskIndex = 2, Total = 30_752_000_000, Free = 28_100_000_000 },
                fake,
                new RemovableDrive { Letter = "G:", Label = "", FileSystem = "exFAT", Kind = "Speicherkarte", Model = "SD Card Reader", DiskIndex = 4, Total = 127_800_000_000, Free = 121_000_000_000 },
            };
        }

        static FakeTestResult Demo(RemovableDrive d, Action<int, double, double, long> progress, CancellationToken ct)
        {
            var res = new FakeTestResult { Drive = d.Letter, Declared = d.Total, UsedBefore = d.Total - d.Free };
            bool fake = d.Letter == "F:" && DemoFixed == 0;
            long plan = d.Free - (16L << 20), real = 15_380_000_000 - res.UsedBefore;
            double wSpeed = fake ? 9.5 : 38, rSpeed = fake ? 21 : 92;
            int steps = 60;
            try
            {
                for (int i = 1; i <= steps; i++) { ct.ThrowIfCancellationRequested(); Thread.Sleep(90); progress(0, i / (double)steps, wSpeed * (0.9 + 0.2 * Math.Sin(i)), plan * i / steps); }
                res.Tested = plan; res.WriteMBs = wSpeed;
                for (int i = 1; i <= steps; i++) { ct.ThrowIfCancellationRequested(); Thread.Sleep(60); progress(1, i / (double)steps, rSpeed * (0.92 + 0.15 * Math.Cos(i)), plan * i / steps); }
                res.ReadMBs = rSpeed;
                if (fake) { res.FirstBad = real; res.Ok = real; res.Bad = plan - real; } else res.Ok = plan;
            }
            catch (OperationCanceledException) { res.Cancelled = true; }
            return res;
        }
    }
}
