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
                var resp = await c.GetAsync(Server.Url + "/check.php" + q, ct);
                bool isJson = resp.Content.Headers.ContentType?.MediaType?.Contains("json") ?? false;
                if (resp.StatusCode == HttpStatusCode.NotFound && !isJson || (int)resp.StatusCode >= 500)
                {
                    // Älterer Server ohne check.php: statische Datei
                    resp.Dispose();
                    resp = await c.GetAsync(Server.Url + (beta ? "/latest-beta.json" : "/latest.json") + "?v=" + AppInfo.Version, ct);
                    if (beta && resp.StatusCode == HttpStatusCode.NotFound) { resp.Dispose(); resp = await c.GetAsync(Server.Url + "/latest.json?v=" + AppInfo.Version, ct); }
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
                using (var s = typeof(Updater).Assembly.GetManifestResourceStream("changelog.txt"))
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
            sb.AppendLine(Environment.OSVersion.VersionString + (Environment.Is64BitOperatingSystem ? " 64 Bit" : ""));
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
}
