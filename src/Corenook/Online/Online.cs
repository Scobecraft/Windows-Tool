using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Corenook.Core;

namespace Corenook.Online
{
    /// <summary>Adresse des eigenen Update-/Feedback-Servers.</summary>
    public static class Server
    {
        /// <summary>Fest eingebaute Server-Adresse. Optional überschreibbar per CORENOOK_SERVER beim Bauen oder server.txt neben Corenook.exe.</summary>
        public const string DefaultUrl = "https://wintool.scobecraft.pro/corenook";
        static string url;
        public static string Url
        {
            get
            {
                if (url != null) return url;
                url = DefaultUrl;
                try
                {
                    var f = Path.Combine(Paths.AppDir, "server.txt");
                    if (File.Exists(f)) { var t = File.ReadAllText(f).Trim(); if (t.StartsWith("http")) url = t; }
                }
                catch { }
                url = url.TrimEnd('/');
                return url;
            }
        }
        public static bool Configured => !Url.Contains("DEINE-DOMAIN");
        public static bool DemoServer;
        static Server() { try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; } catch { } }
        internal static HttpClient Http(TimeSpan timeout)
        {
            var c = new HttpClient { Timeout = timeout };
            c.DefaultRequestHeaders.UserAgent.ParseAdd("Corenook/" + AppInfo.Version);
            return c;
        }
    }

    public sealed class UpdateInfo
    {
        public string Version, Url, Sha256, Notes, Date; public long Size;
        public bool IsNewer => Updater.Compare(Version, AppInfo.Version) > 0;
    }

    public static class Updater
    {
        public static int Compare(string a, string b)
        {
            Version.TryParse(Norm(a), out var va); Version.TryParse(Norm(b), out var vb);
            return (va ?? new Version(0, 0)).CompareTo(vb ?? new Version(0, 0));
        }
        static string Norm(string v) { v = (v ?? "").Trim().TrimStart('v', 'V'); return v.Count(c => c == '.') == 0 ? v + ".0" : v; }

        /// <summary>Lädt latest.json vom Server. Wirft bei Netzwerkfehlern.</summary>
        public static async Task<UpdateInfo> CheckAsync(CancellationToken ct)
        {
            if (Server.DemoServer)
            {
                await Task.Delay(1200, ct);
                // Demo: nur mit CORENOOK_DEMO_UPDATE=1 eine neuere Version vortäuschen (sonst ist alles aktuell)
                var cur = System.Version.Parse(Norm(AppInfo.Version));
                bool offer = Environment.GetEnvironmentVariable("CORENOOK_DEMO_UPDATE") == "1";
                return new UpdateInfo { Version = offer ? cur.Major + "." + (cur.Minor + 1) + ".0" : AppInfo.Version, Date = DateTime.Today.ToString("yyyy-MM-dd"), Size = 5_400_000, Url = "demo", Sha256 = "",
                    Notes = "- Neu: Echtheitstest für USB-Sticks und SD-Karten\n- Virtuelle Netzwerkadapter lassen sich ausblenden\n- Corenook sucht beim Start automatisch nach Updates\n- Fehlerbehebungen" };
            }
            using (var c = Server.Http(TimeSpan.FromSeconds(20)))
            {
                var st = Settings.Current;
                bool beta = st.UpdateChannel == 1;
                string q = "?v=" + Uri.EscapeDataString(AppInfo.Version) + "&ch=" + (beta ? "beta" : "stable") + "&os=" + Uri.EscapeDataString(Environment.OSVersion.Version.ToString());
                if (st.ShareStats && st.InstallId.Length == 32) q += "&id=" + st.InstallId; // zufällige ID, ohne Bezug zu Person oder Hardware
                if (!AppInfo.IsWindows) q += "&platform=" + AppInfo.PlatformId;  // Linux/macOS: eigenes Paket
                var resp = await c.GetAsync(Server.Url + "/check.php" + q, ct);
                bool isJson = resp.Content.Headers.ContentType?.MediaType?.Contains("json") ?? false;
                if (resp.StatusCode == HttpStatusCode.NotFound && !isJson || (int)resp.StatusCode >= 500)
                {
                    // Älterer Server ohne check.php: statische Datei
                    resp.Dispose();
                    resp = await c.GetAsync(Server.Url + (!AppInfo.IsWindows ? "/latest-" + AppInfo.PlatformId + ".json" : beta ? "/latest-beta.json" : "/latest.json") + "?v=" + AppInfo.Version, ct);
                    if (beta && AppInfo.IsWindows && resp.StatusCode == HttpStatusCode.NotFound) { resp.Dispose(); resp = await c.GetAsync(Server.Url + "/latest.json?v=" + AppInfo.Version, ct); }
                }
                if (resp.StatusCode == HttpStatusCode.NotFound) throw new InvalidDataException("Auf dem Server ist noch keine Version veröffentlicht.");
                resp.EnsureSuccessStatusCode();
                var json = await resp.Content.ReadAsStringAsync();
                var d = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json);
                string S(string k) => d.TryGetValue(k, out var v) && v != null ? Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture) : "";
                var info = new UpdateInfo { Version = S("version"), Url = S("url"), Sha256 = S("sha256").ToLowerInvariant(), Notes = S("notes"), Date = S("date") };
                long.TryParse(S("size"), out info.Size);
                if (string.IsNullOrEmpty(info.Version) || string.IsNullOrEmpty(info.Url)) throw new InvalidDataException("latest.json ist unvollständig");
                if (!info.Url.StartsWith("http")) info.Url = Server.Url + "/" + info.Url.TrimStart('/');
                return info;
            }
        }

        /// <summary>Lädt das Setup herunter und prüft die SHA-256-Prüfsumme.</summary>
        public static async Task<string> DownloadAsync(UpdateInfo info, Action<double> progress, CancellationToken ct)
        {
            var dir = Path.Combine(Path.GetTempPath(), "Corenook-Update"); Directory.CreateDirectory(dir);
            var file = Path.Combine(dir, "Corenook-Setup-" + info.Version + ".exe");
            if (Server.DemoServer)
            {
                for (int i = 0; i <= 20; i++) { ct.ThrowIfCancellationRequested(); progress(i / 20.0); await Task.Delay(120, ct); }
                return null;
            }
            using (var c = Server.Http(TimeSpan.FromMinutes(30)))
            using (var resp = await c.GetAsync(info.Url, HttpCompletionOption.ResponseHeadersRead, ct))
            {
                resp.EnsureSuccessStatusCode();
                long total = resp.Content.Headers.ContentLength ?? info.Size;
                using (var src = await resp.Content.ReadAsStreamAsync())
                using (var dst = File.Create(file))
                using (var sha = SHA256.Create())
                {
                    var buf = new byte[81920]; long done = 0; int n;
                    while ((n = await src.ReadAsync(buf, 0, buf.Length, ct)) > 0)
                    {
                        await dst.WriteAsync(buf, 0, n, ct); sha.TransformBlock(buf, 0, n, null, 0);
                        done += n; if (total > 0) progress(Math.Min(1, done / (double)total));
                    }
                    sha.TransformFinalBlock(new byte[0], 0, 0);
                    var hex = BitConverter.ToString(sha.Hash).Replace("-", "").ToLowerInvariant();
                    if (!string.IsNullOrEmpty(info.Sha256) && hex != info.Sha256)
                    {
                        dst.Close(); try { File.Delete(file); } catch { }
                        throw new InvalidDataException("Die Prüfsumme des Downloads stimmt nicht. Das Update wurde verworfen.");
                    }
                }
            }
            // Änderungen merken, damit sie nach dem Neustart angezeigt werden können
            try { File.WriteAllText(Path.Combine(Paths.DataDir, "update-notes.txt"), info.Version + "\n" + info.Notes, Encoding.UTF8); } catch { }
            return file;
        }

        /// <summary>Startet das Setup im Update-Modus. Corenook beendet sich danach.</summary>
        public static bool RunSetup(string file)
        {
            try { Process.Start(new ProcessStartInfo(file, "--update") { UseShellExecute = true }); return true; }
            catch (Exception ex) { Log.Write("Update-Setup konnte nicht gestartet werden: " + ex.Message); return false; }
        }

        // ---------- Änderungsprotokoll ----------
        public sealed class ChangelogEntry { public string Version, Date; public List<string> Items = new List<string>(); }

        public static List<ChangelogEntry> Changelog()
        {
            var list = new List<ChangelogEntry>();
            try
            {
                string text;
                // Englische Oberfläche: eigenes Änderungsprotokoll (ältere Versionen gibt es nur auf Deutsch)
                using (var s = typeof(Updater).Assembly.GetManifestResourceStream(Lang.En ? "changelog-en.txt" : "changelog.txt"))
                using (var r = new StreamReader(s, Encoding.UTF8)) text = r.ReadToEnd();
                ChangelogEntry cur = null;
                foreach (var raw in text.Split('\n'))
                {
                    var l = raw.Trim();
                    if (l.StartsWith("## ")) { var parts = l.Substring(3).Split(new[] { ' ' }, 2); cur = new ChangelogEntry { Version = parts[0], Date = parts.Length > 1 ? parts[1].Trim('(', ')', ' ') : "" }; list.Add(cur); }
                    else if (cur != null && (l.StartsWith("- ") || l.StartsWith("* "))) cur.Items.Add(l.Substring(2).Trim());
                }
            }
            catch (Exception ex) { Log.Write("Änderungsprotokoll: " + ex.Message); }
            return list;
        }

        /// <summary>Einträge, die seit der zuletzt gestarteten Version neu sind (nach einem Update).</summary>
        public static List<ChangelogEntry> NewSince(string lastVersion)
        {
            var all = Changelog().Where(e => Compare(e.Version, lastVersion) > 0 && Compare(e.Version, AppInfo.Version) <= 0).ToList();
            if (all.Count == 0)
            {
                // Fallback: vom Server mitgelieferte Notizen
                try
                {
                    var f = Path.Combine(Paths.DataDir, "update-notes.txt");
                    if (File.Exists(f))
                    {
                        var lines = File.ReadAllLines(f, Encoding.UTF8);
                        if (lines.Length > 0 && Compare(lines[0], AppInfo.Version) == 0)
                            all.Add(new ChangelogEntry { Version = lines[0], Items = lines.Skip(1).Select(x => x.Trim().TrimStart('-', '*', ' ')).Where(x => x.Length > 0).ToList() });
                    }
                }
                catch { }
            }
            return all;
        }
    }

    public sealed class FeedbackForm
    {
        public string Category = "Idee", Subject = "", Message = "", Email = "", Name = "";
        public bool IncludeSystem = true;
        public readonly List<(string name, byte[] data)> Images = new List<(string, byte[])>();
        public const int MaxImages = 5;
        public const int MaxImageBytes = 8 * 1024 * 1024;
    }

    public static class Feedback
    {
        public static string SystemSummary()
        {
            var sb = new StringBuilder();
            sb.AppendLine("Corenook " + AppInfo.Version);
            sb.AppendLine(Environment.OSVersion.VersionString + " · " + Platform.Describe());
            try
            {
                var h = Corenook.UI.App.Hub;
                if (h != null) { sb.AppendLine("CPU: " + h.CpuName); sb.AppendLine("GPU: " + h.GpuName); sb.AppendLine("Board: " + h.BoardName); }
            }
            catch { }
            sb.AppendLine("Admin: " + (Native.IsAdmin() ? "ja" : "nein") + ", PawnIO: " + (PawnIO.IsInstalledCached ? "ja" : "nein"));
            return sb.ToString();
        }

        /// <summary>Sendet das Feedback als multipart/form-data an feedback.php.</summary>
        public static async Task<string> SendAsync(FeedbackForm f, CancellationToken ct)
        {
            if (Server.DemoServer) { await Task.Delay(1500, ct); return "Demo – nichts gesendet"; }
            using (var c = Server.Http(TimeSpan.FromMinutes(3)))
            using (var form = new MultipartFormDataContent())
            {
                form.Add(new StringContent(f.Category, Encoding.UTF8), "category");
                form.Add(new StringContent(f.Subject, Encoding.UTF8), "subject");
                form.Add(new StringContent(f.Message, Encoding.UTF8), "message");
                form.Add(new StringContent(f.Email ?? "", Encoding.UTF8), "email");
                form.Add(new StringContent(f.Name ?? "", Encoding.UTF8), "name");
                form.Add(new StringContent(AppInfo.Version), "version");
                if (f.IncludeSystem) form.Add(new StringContent(SystemSummary(), Encoding.UTF8), "system");
                int i = 0;
                foreach (var img in f.Images)
                {
                    var bc = new ByteArrayContent(img.data);
                    var ext = Path.GetExtension(img.name).ToLowerInvariant();
                    bc.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(ext == ".png" ? "image/png" : ext == ".gif" ? "image/gif" : ext == ".webp" ? "image/webp" : "image/jpeg");
                    form.Add(bc, "images[]", "bild" + (++i) + ext);
                }
                var resp = await c.PostAsync(Server.Url + "/feedback.php", form, ct);
                var body = await resp.Content.ReadAsStringAsync();
                if (!resp.IsSuccessStatusCode) throw new HttpRequestException(string.IsNullOrWhiteSpace(body) ? "Server antwortet mit " + (int)resp.StatusCode : body.Length > 200 ? body.Substring(0, 200) : body);
                return body;
            }
        }
    }

    /// <summary>Ergebnis eines Hochladens: Platz je Wertung und Link zur Rangliste.</summary>
    public sealed class BenchRank
    {
        public string Id = "", Url = "";
        public readonly Dictionary<string, (int place, int of)> Ranks = new Dictionary<string, (int, int)>();
    }

    /// <summary>Lädt ein Benchmark-Ergebnis (nur auf Wunsch) auf die Webseite hoch, damit man es mit anderen vergleichen kann.</summary>
    public static class BenchUpload
    {
        /// <summary>Wertungen auf dem Server: Schlüssel, Benchmark-Phase, Umrechnung.</summary>
        public static readonly (string key, string phase, string label)[] Kinds =
        {
            ("cpun", "CpuMulti", "Prozessor (alle Kerne)"), ("cpu1", "CpuSingle", "Prozessor (ein Kern)"),
            ("gpu_fps", "Gpu", "Grafik"), ("mem", "Memory", "Arbeitsspeicher"), ("combined", "Combined", "Kombiniert"),
        };
        public static string BoardUrl => Server.Url + "/benchmarks.php";

        /// <summary>Kann dieses Ergebnis hochgeladen werden? (fertig, echte Messung, mindestens ein Wert)</summary>
        public static bool CanUpload(Recording.TestSession s, out string why)
        {
            why = "";
            var ini = s?.BenchIni;
            if (ini == null) { why = "Kein Ergebnis vorhanden."; return false; }
            if (s.Simulated && !Server.DemoServer) { why = "Simulierte Messungen können nicht hochgeladen werden."; return false; }
            if (ini.Get("abort", "") != "") { why = "Der Benchmark wurde vorzeitig beendet – nur vollständige Läufe kommen in die Rangliste."; return false; }
            foreach (var k in Kinds) if (!float.IsNaN(Value(ini, k))) return true;
            why = "Das Ergebnis enthält keine Werte."; return false;
        }
        static float Value(Ini ini, (string key, string phase, string label) k)
        {
            if (ini.GetBool("skipped_" + k.phase, false)) return float.NaN;
            var v = ini.GetFloat("score_" + k.phase, float.NaN);
            if (float.IsNaN(v) || v <= 0) return float.NaN;
            return k.key == "gpu_fps" ? v / 10 : v;
        }
        public static bool Uploaded(Recording.TestSession s) => (s?.BenchIni?.Get("upload_id", "") ?? "") != "";
        static string IniPath(Recording.TestSession s) => Path.Combine(s.Dir, "benchmark.ini");

        public static int RamGb()
        {
            try
            {
                if (AppInfo.IsWindows) { var m = new MEMORYSTATUSEX(); m.dwLength = (uint)System.Runtime.InteropServices.Marshal.SizeOf(m); if (GlobalMemoryStatusEx(ref m)) return (int)Math.Round(m.ullTotalPhys / 1073741824.0); }
                else if (AppInfo.IsMac) return (int)Math.Round(long.Parse(Corenook.Sensors.UnixSource.Run("sysctl", "-n hw.memsize").Trim()) / 1073741824.0);
                else if (File.Exists("/proc/meminfo")) { var l = File.ReadLines("/proc/meminfo").First(); return (int)Math.Round(long.Parse(new string(l.Where(char.IsDigit).ToArray())) / 1048576.0); }
            }
            catch { }
            return 0;
        }
        public static string OsName()
        {
            var v = Environment.OSVersion.Version;
            if (!AppInfo.IsWindows) return AppInfo.Demo ? "Windows 11" : AppInfo.OsName;
            return v.Major >= 10 ? (v.Build >= 22000 ? "Windows 11" : "Windows 10") : "Windows " + v.Major + "." + v.Minor;
        }
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        struct MEMORYSTATUSEX { public uint dwLength, dwMemoryLoad; public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual; }
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX m);

        static string Key(Recording.TestSession s)
        {
            var ini = s.BenchIni; var k = ini.Get("upload_key", "");
            if (!System.Text.RegularExpressions.Regex.IsMatch(k, "^[0-9a-f]{32}$")) { k = Guid.NewGuid().ToString("N"); ini.Set("upload_key", k); try { ini.Save(IniPath(s)); } catch { } }
            return k;
        }

        /// <summary>Lädt hoch (oder ersetzt ein früheres Hochladen desselben Laufs, z. B. mit neuem Namen).</summary>
        public static async Task<BenchRank> UploadAsync(Recording.TestSession s, string name, CancellationToken ct)
        {
            if (!CanUpload(s, out var why)) throw new InvalidOperationException(why);
            var ini = s.BenchIni; name = (name ?? "").Trim(); if (name.Length > 30) name = name.Substring(0, 30);
            var key = Key(s);
            BenchRank r;
            if (Server.DemoServer)
            {
                await Task.Delay(1200, ct);
                r = new BenchRank { Id = "demo000001", Url = BoardUrl + "?id=demo000001" };
                int n = 0; foreach (var k in Kinds) if (!float.IsNaN(Value(ini, k))) r.Ranks[k.key] = (37 + 11 * n++, 412);
            }
            else
            {
                var f = new Dictionary<string, string>
                {
                    ["key"] = key, ["name"] = name, ["cpu"] = s.CpuName ?? "", ["gpu"] = s.GpuName ?? "",
                    ["ram"] = RamGb().ToString(), ["cores"] = ini.GetInt("cores", Environment.ProcessorCount).ToString(),
                    ["os"] = OsName(), ["version"] = AppInfo.Version,
                };
                foreach (var k in Kinds) { var v = Value(ini, k); if (!float.IsNaN(v)) f[k.key] = v.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture); }
                // Für die Detailansicht auf der Webseite: Höchstwerte während des Laufs (Temperaturen, Takt, Leistung)
                foreach (var (fk, m) in new[] { ("t_cpu", Corenook.Sensors.Metric.CpuTemp), ("t_gpu", Corenook.Sensors.Metric.GpuTemp), ("clk_cpu", Corenook.Sensors.Metric.CpuClock), ("p_cpu", Corenook.Sensors.Metric.CpuPower), ("p_gpu", Corenook.Sensors.Metric.GpuPower) })
                { var v = s.MaxOf(m); if (!float.IsNaN(v) && v > 0) f[fk] = v.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture); }
                using (var c = Server.Http(TimeSpan.FromSeconds(30)))
                {
                    var resp = await c.PostAsync(Server.Url + "/bench.php", new FormUrlEncodedContent(f), ct);
                    var body = await resp.Content.ReadAsStringAsync();
                    if (!resp.IsSuccessStatusCode) throw new HttpRequestException(string.IsNullOrWhiteSpace(body) || body.TrimStart().StartsWith("<") ? "Server antwortet mit " + (int)resp.StatusCode : body.Length > 200 ? body.Substring(0, 200) : body);
                    r = Parse(body);
                }
            }
            ini.Set("upload_id", r.Id); ini.Set("upload_name", name); ini.Set("upload_url", r.Url);
            ini.Set("upload_time", DateTime.Now.ToString("s"));
            ini.Set("upload_ranks", string.Join(";", r.Ranks.Select(x => x.Key + "=" + x.Value.place + "/" + x.Value.of)));
            try { ini.Save(IniPath(s)); } catch (Exception ex) { Log.Write("Benchmark speichern: " + ex.Message); }
            return r;
        }

        static BenchRank Parse(string json)
        {
            var d = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json);
            var r = new BenchRank { Id = Convert.ToString(d["id"]), Url = d.TryGetValue("url", out var u) ? Convert.ToString(u) : "" };
            if (!System.Text.RegularExpressions.Regex.IsMatch(r.Id, "^[0-9a-f]{10}$")) throw new HttpRequestException("Unerwartete Antwort vom Server.");
            if (!r.Url.StartsWith(Server.Url)) r.Url = BoardUrl + "?id=" + r.Id;
            if (d.TryGetValue("ranks", out var ro) && ro is Dictionary<string, object> rd)
                foreach (var kv in rd) if (kv.Value is Dictionary<string, object> x) r.Ranks[kv.Key] = (Convert.ToInt32(x["place"]), Convert.ToInt32(x["of"]));
            return r;
        }

        /// <summary>Gespeicherter Stand des letzten Hochladens (ohne Server-Anfrage).</summary>
        public static BenchRank Saved(Recording.TestSession s)
        {
            var ini = s?.BenchIni; if (ini == null || ini.Get("upload_id", "") == "") return null;
            var r = new BenchRank { Id = ini.Get("upload_id"), Url = ini.Get("upload_url", BoardUrl) };
            foreach (var part in ini.Get("upload_ranks", "").Split(';'))
            {
                var kv = part.Split('='); if (kv.Length != 2) continue; var po = kv[1].Split('/');
                if (po.Length == 2 && int.TryParse(po[0], out var p) && int.TryParse(po[1], out var o)) r.Ranks[kv[0]] = (p, o);
            }
            return r;
        }

        /// <summary>Entfernt das hochgeladene Ergebnis wieder von der Webseite.</summary>
        public static async Task RemoveAsync(Recording.TestSession s, CancellationToken ct)
        {
            var ini = s.BenchIni; var key = ini.Get("upload_key", "");
            if (!Server.DemoServer && key != "")
                using (var c = Server.Http(TimeSpan.FromSeconds(30)))
                {
                    var resp = await c.PostAsync(Server.Url + "/bench.php", new FormUrlEncodedContent(new Dictionary<string, string> { ["key"] = key, ["action"] = "delete" }), ct);
                    if (!resp.IsSuccessStatusCode) { var body = await resp.Content.ReadAsStringAsync(); throw new HttpRequestException(string.IsNullOrWhiteSpace(body) || body.TrimStart().StartsWith("<") ? "Server antwortet mit " + (int)resp.StatusCode : body); }
                }
            else await Task.Delay(800, ct);
            foreach (var k in new[] { "upload_id", "upload_name", "upload_url", "upload_time", "upload_ranks" }) ini.Remove(k);
            try { ini.Save(IniPath(s)); } catch { }
        }
    }
}
