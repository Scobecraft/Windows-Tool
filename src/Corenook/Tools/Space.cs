using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using Corenook.Core;

namespace Corenook.Tools
{
    public sealed class SpaceNode
    {
        public string Name, Path; public long Size; public int Files; public SpaceNode Parent;
        public List<SpaceNode> Children = new List<SpaceNode>();
        public long OwnFiles; // Dateien direkt in diesem Ordner
    }
    public sealed class BigFile { public string Path; public long Size; public DateTime Modified; }
    public sealed class DupGroup { public long Size; public List<string> Paths = new List<string>(); public long Waste => Size * (Paths.Count - 1); }

    public sealed class SpaceResult
    {
        public SpaceNode Root; public List<BigFile> Big = new List<BigFile>(); public List<DupGroup> Dups = new List<DupGroup>();
        public long Total, Free, Used; public int Denied; public bool Cancelled;
    }

    /// <summary>Speicherplatz-Analyse: größte Ordner, große Dateien und doppelte Dateien.</summary>
    public static class Space
    {
        public const long DupMin = 5_000_000; // Doppelte erst ab 5 MB suchen (schnell und lohnend)

        public static List<DriveInfo> Drives()
        {
            try { return DriveInfo.GetDrives().Where(d => { try { return d.IsReady && (d.DriveType == DriveType.Fixed || d.DriveType == DriveType.Removable) && d.TotalSize > 0; } catch { return false; } }).ToList(); }
            catch { return new List<DriveInfo>(); }
        }

        public static SpaceResult Scan(string root, Action<string, long> progress, CancellationToken ct)
        {
            if (AppInfo.Demo) return DemoResult(root, progress, ct);
            var res = new SpaceResult();
            try { var di = new DriveInfo(root); res.Total = di.TotalSize; res.Free = di.AvailableFreeSpace; res.Used = res.Total - di.TotalFreeSpace; } catch { }
            var big = new List<BigFile>(); long bigMin = 0;
            var bySize = new Dictionary<long, List<string>>();
            long seen = 0; var lastReport = DateTime.MinValue;
            res.Root = new SpaceNode { Name = root, Path = root };
            var stack = new Stack<SpaceNode>(); stack.Push(res.Root);
            var order = new List<SpaceNode>();
            while (stack.Count > 0)
            {
                if (ct.IsCancellationRequested) { res.Cancelled = true; break; }
                var node = stack.Pop(); order.Add(node);
                if ((DateTime.Now - lastReport).TotalMilliseconds > 150) { lastReport = DateTime.Now; progress?.Invoke(node.Path, seen); }
                IEnumerable<FileSystemInfo> items;
                try { items = new DirectoryInfo(node.Path).EnumerateFileSystemInfos(); }
                catch { res.Denied++; continue; }
                try
                {
                    foreach (var it in items)
                    {
                        try
                        {
                            if ((it.Attributes & FileAttributes.ReparsePoint) != 0) continue; // Verknüpfungen/Junctions nicht doppelt zählen
                            if (it is DirectoryInfo d) { var c = new SpaceNode { Name = d.Name, Path = d.FullName, Parent = node }; node.Children.Add(c); stack.Push(c); }
                            else if (it is FileInfo f)
                            {
                                long len = f.Length; node.OwnFiles += len; node.Files++; seen += len;
                                if (len > bigMin || big.Count < 60)
                                {
                                    big.Add(new BigFile { Path = f.FullName, Size = len, Modified = f.LastWriteTime });
                                    if (big.Count > 120) { big = big.OrderByDescending(b => b.Size).Take(60).ToList(); bigMin = big.Last().Size; }
                                }
                                if (len >= DupMin) { if (!bySize.TryGetValue(len, out var l)) bySize[len] = l = new List<string>(); l.Add(f.FullName); }
                            }
                        }
                        catch { }
                    }
                }
                catch { res.Denied++; }
            }
            // Größen von unten nach oben aufsummieren
            for (int i = order.Count - 1; i >= 0; i--)
            {
                var n = order[i]; n.Size = n.OwnFiles + n.Children.Sum(c => c.Size);
                n.Files += n.Children.Sum(c => c.Files);
                n.Children.Sort((a, b) => b.Size.CompareTo(a.Size));
            }
            res.Big = big.OrderByDescending(b => b.Size).Take(60).ToList();
            if (!res.Cancelled) res.Dups = FindDups(bySize, progress, ct);
            return res;
        }

        static List<DupGroup> FindDups(Dictionary<long, List<string>> bySize, Action<string, long> progress, CancellationToken ct)
        {
            var groups = new List<DupGroup>();
            foreach (var kv in bySize.Where(k => k.Value.Count > 1).OrderByDescending(k => k.Key).Take(400))
            {
                if (ct.IsCancellationRequested) break;
                progress?.Invoke("Vergleiche gleich große Dateien …", -1);
                // Erst Anfang+Ende vergleichen, dann die ganze Datei
                foreach (var g1 in kv.Value.GroupBy(p => Hash(p, true)).Where(g => g.Key != null && g.Count() > 1))
                    foreach (var g2 in g1.GroupBy(p => Hash(p, false)).Where(g => g.Key != null && g.Count() > 1))
                        groups.Add(new DupGroup { Size = kv.Key, Paths = g2.ToList() });
            }
            return groups.OrderByDescending(g => g.Waste).ToList();
        }

        static string Hash(string path, bool quick)
        {
            try
            {
                using (var md5 = MD5.Create())
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 16))
                {
                    if (!quick) return Convert.ToBase64String(md5.ComputeHash(fs));
                    var buf = new byte[1 << 16]; int n = fs.Read(buf, 0, buf.Length);
                    md5.TransformBlock(buf, 0, n, null, 0);
                    if (fs.Length > buf.Length * 2) { fs.Seek(-buf.Length, SeekOrigin.End); n = fs.Read(buf, 0, buf.Length); }
                    else n = 0;
                    md5.TransformFinalBlock(buf, 0, n);
                    return Convert.ToBase64String(md5.Hash);
                }
            }
            catch { return null; }
        }

        static SpaceResult DemoResult(string root, Action<string, long> progress, CancellationToken ct)
        {
            for (int i = 0; i < 12 && !ct.IsCancellationRequested; i++) { progress?.Invoke(root + "Users\\Max\\" + new[] { "Videos", "Documents", "AppData\\Local", "Downloads", "Pictures" }[i % 5], i * 9_000_000_000L); Thread.Sleep(150); }
            const long G = 1_000_000_000;
            SpaceNode N(string name, long size, params SpaceNode[] ch) { var n = new SpaceNode { Name = name, Size = size, Children = ch.ToList(), Files = (int)(size / 3_000_000) }; foreach (var c in ch) c.Parent = n; n.OwnFiles = size - ch.Sum(c => c.Size); return n; }
            var users = N("Users", 182 * G, N("Max", 180 * G, N("Videos", 64 * G), N("AppData", 41 * G, N("Local", 33 * G), N("Roaming", 8 * G)), N("Downloads", 38 * G), N("Pictures", 21 * G), N("Documents", 12 * G), N("Desktop", 3 * G)));
            var root2 = N(root, 412 * G, users, N("Program Files", 96 * G, N("Steam", 61 * G), N("Adobe", 9 * G), N("NVIDIA Corporation", 4 * G)), N("Windows", 38 * G), N("Program Files (x86)", 31 * G), N("ProgramData", 18 * G), N("$Recycle.Bin", 6 * G));
            void Paths(SpaceNode n, string p) { n.Path = p; foreach (var c in n.Children) Paths(c, p.TrimEnd('\\') + "\\" + c.Name); }
            Paths(root2, root);
            return new SpaceResult
            {
                Root = root2, Total = 1000 * G, Free = 560 * G, Used = 440 * G,
                Big = new List<BigFile>
                {
                    new BigFile { Path = root + @"Users\Max\Videos\Urlaub 2025.mp4", Size = 14_200_000_000, Modified = DateTime.Now.AddDays(-120) },
                    new BigFile { Path = root + @"Users\Max\Downloads\Win11_24H2_German_x64.iso", Size = 5_800_000_000, Modified = DateTime.Now.AddDays(-300) },
                    new BigFile { Path = root + @"hiberfil.sys", Size = 6_400_000_000, Modified = DateTime.Now },
                    new BigFile { Path = root + @"Users\Max\Videos\Hochzeit Rohmaterial.mov", Size = 4_100_000_000, Modified = DateTime.Now.AddDays(-700) },
                    new BigFile { Path = root + @"Users\Max\Downloads\Spiel-Setup.exe", Size = 2_300_000_000, Modified = DateTime.Now.AddDays(-40) },
                },
                Dups = new List<DupGroup>
                {
                    new DupGroup { Size = 2_300_000_000, Paths = { root + @"Users\Max\Downloads\Spiel-Setup.exe", root + @"Users\Max\Desktop\Spiel-Setup (1).exe" } },
                    new DupGroup { Size = 420_000_000, Paths = { root + @"Users\Max\Pictures\Backup\Fotos.zip", root + @"Users\Max\Documents\Fotos.zip", root + @"Users\Max\Downloads\Fotos.zip" } },
                },
            };
        }
    }
}
