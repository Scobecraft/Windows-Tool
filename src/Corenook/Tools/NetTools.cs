using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading;
using System.Xml;
using Corenook.Core;

namespace Corenook.Tools
{
    public sealed class DnsServer
    {
        public string Name, Note, Primary, Secondary; public bool IsProvider;
        public double Ms = double.NaN; public int Failed; public bool Active;
    }

    /// <summary>DNS-Server vergleichen und umschalten.</summary>
    public static class Dns
    {
        public static List<DnsServer> Candidates()
        {
            var cur = Current();
            var list = new List<DnsServer>
            {
                new DnsServer { Name = "Cloudflare", Note = "Sehr schnell, speichert kaum Daten", Primary = "1.1.1.1", Secondary = "1.0.0.1" },
                new DnsServer { Name = "Google", Note = "Schnell und zuverlässig", Primary = "8.8.8.8", Secondary = "8.8.4.4" },
                new DnsServer { Name = "Quad9", Note = "Blockiert bekannte Schadseiten, Sitz in der Schweiz", Primary = "9.9.9.9", Secondary = "149.112.112.112" },
                new DnsServer { Name = "AdGuard", Note = "Blockiert Werbung und Tracker", Primary = "94.140.14.14", Secondary = "94.140.15.15" },
                new DnsServer { Name = "Cloudflare Familie", Note = "Blockiert Schadseiten und Inhalte für Erwachsene", Primary = "1.1.1.3", Secondary = "1.0.0.3" },
            };
            var known = list.FirstOrDefault(d => cur.Contains(d.Primary));
            if (known != null) known.Active = true;
            var prov = cur.Where(a => list.All(d => d.Primary != a && d.Secondary != a)).ToList();
            list.Insert(0, new DnsServer { Name = known == null ? "Aktuell (Router/Anbieter)" : "Router/Anbieter", Note = known == null ? "Automatisch vom Router bezogen" + (prov.Count > 0 ? ": " + string.Join(", ", prov.Take(2)) : "") : "Standard – automatisch vom Router", Primary = prov.FirstOrDefault(), IsProvider = true, Active = known == null });
            return list;
        }

        /// <summary>DNS-Server der aktiven Netzwerkadapter (IPv4).</summary>
        public static List<string> Current()
        {
            if (AppInfo.Fake) return new List<string> { "192.168.178.1" };
            try
            {
                return NetworkInterface.GetAllNetworkInterfaces()
                    .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback && n.GetIPProperties().GatewayAddresses.Count > 0)
                    .SelectMany(n => n.GetIPProperties().DnsAddresses).Where(a => a.AddressFamily == AddressFamily.InterNetwork).Select(a => a.ToString()).Distinct().ToList();
            }
            catch { return new List<string>(); }
        }

        static readonly string[] Names = { "www.wikipedia.org", "www.amazon.de", "github.com", "www.microsoft.com", "www.youtube.com", "www.spiegel.de", "www.ebay.de", "www.reddit.com" };

        /// <summary>Antwortzeit messen (Median über mehrere Anfragen, ohne Zwischenspeicher des PCs).</summary>
        public static void Measure(DnsServer s, CancellationToken ct)
        {
            if (string.IsNullOrEmpty(s.Primary)) return;
            if (AppInfo.Fake) { Thread.Sleep(300); s.Ms = s.Name.StartsWith("Cloudflare") ? 11 : s.Name == "Google" ? 16 : s.Name == "Quad9" ? 19 : s.Name == "AdGuard" ? 27 : 23; return; }
            var times = new List<double>(); s.Failed = 0;
            var rnd = new Random();
            foreach (var n in Names)
            {
                if (ct.IsCancellationRequested) break;
                var t = Query(s.Primary, n, (ushort)rnd.Next(1, 65000));
                if (t < 0) s.Failed++; else times.Add(t);
            }
            times.Sort();
            s.Ms = times.Count == 0 ? double.NaN : times[times.Count / 2];
        }

        static double Query(string server, string name, ushort id)
        {
            try
            {
                var q = new List<byte> { (byte)(id >> 8), (byte)id, 1, 0, 0, 1, 0, 0, 0, 0, 0, 0 };
                foreach (var part in name.Split('.')) { q.Add((byte)part.Length); q.AddRange(System.Text.Encoding.ASCII.GetBytes(part)); }
                q.AddRange(new byte[] { 0, 0, 1, 0, 1 });
                using (var u = new UdpClient())
                {
                    u.Client.ReceiveTimeout = 1500;
                    var ep = new IPEndPoint(IPAddress.Parse(server), 53);
                    var sw = Stopwatch.StartNew();
                    u.Send(q.ToArray(), q.Count, ep);
                    var from = new IPEndPoint(IPAddress.Any, 0);
                    var r = u.Receive(ref from);
                    sw.Stop();
                    return r.Length > 3 && r[0] == q[0] && r[1] == q[1] ? sw.Elapsed.TotalMilliseconds : -1;
                }
            }
            catch { return -1; }
        }

        /// <summary>DNS für alle aktiven Adapter setzen (null = zurück auf automatisch).</summary>
        public static bool Set(DnsServer s, out string error)
        {
            error = null;
            if (AppInfo.Fake) { Thread.Sleep(600); return true; }
            var target = s == null || s.IsProvider ? "-ResetServerAddresses" : "-ServerAddresses (" + Shell.Q(s.Primary) + "," + Shell.Q(s.Secondary) + ")";
            var r = Shell.PowerShell("$a = Get-NetAdapter | Where-Object { $_.Status -eq 'Up' -and $_.HardwareInterface }; foreach ($x in $a) { Set-DnsClientServerAddress -InterfaceIndex $x.ifIndex " + target + " -ErrorAction Stop }; Clear-DnsClientCache; 'ok'", 60000);
            if (r.Exit != 0 || !r.Output.Contains("ok")) { error = "Umschalten fehlgeschlagen (Administratorrechte nötig?). " + r.Output.Trim().Split('\n').LastOrDefault(); return false; }
            Log.Write("DNS gesetzt: " + (s == null || s.IsProvider ? "automatisch" : s.Name));
            return true;
        }
    }

    public sealed class WifiProfile { public string Name, Key, Auth; public bool Open => string.IsNullOrEmpty(Key) && (Auth ?? "").StartsWith("open", StringComparison.OrdinalIgnoreCase); }

    /// <summary>Gespeicherte WLAN-Netzwerke mit Passwort (über netsh).</summary>
    public static class Wifi
    {
        public static List<WifiProfile> Profiles(out string error)
        {
            error = null;
            if (AppInfo.Fake) return new List<WifiProfile>
            {
                new WifiProfile { Name = "FRITZ!Box 7590 XY", Key = "4711 0815 2342 1337", Auth = "WPA2PSK" },
                new WifiProfile { Name = "Oma & Opa", Key = "Sonnenblume1952", Auth = "WPA2PSK" },
                new WifiProfile { Name = "WIFIonICE", Key = null, Auth = "open" },
                new WifiProfile { Name = "Büro-Gast", Key = "Willkommen2026!", Auth = "WPA3SAE" },
            };
            var dir = Path.Combine(Path.GetTempPath(), "corenook-wlan-" + Guid.NewGuid().ToString("N"));
            var res = new List<WifiProfile>();
            try
            {
                Directory.CreateDirectory(dir);
                var r = Shell.Run("netsh.exe", "wlan export profile key=clear folder=\"" + dir + "\"", 30000);
                if (Directory.GetFiles(dir, "*.xml").Length == 0)
                {
                    error = r.Output.IndexOf("wlansvc", StringComparison.OrdinalIgnoreCase) >= 0 || r.Exit != 0 ? "Auf diesem PC ist kein WLAN eingerichtet (oder der WLAN-Dienst läuft nicht)." : null;
                    return res;
                }
                foreach (var f in Directory.GetFiles(dir, "*.xml"))
                {
                    try
                    {
                        var x = new XmlDocument(); x.Load(f);
                        var ns = new XmlNamespaceManager(x.NameTable); ns.AddNamespace("w", x.DocumentElement.NamespaceURI);
                        res.Add(new WifiProfile
                        {
                            Name = x.SelectSingleNode("/w:WLANProfile/w:name", ns)?.InnerText ?? Path.GetFileNameWithoutExtension(f),
                            Key = x.SelectSingleNode("//w:keyMaterial", ns)?.InnerText,
                            Auth = x.SelectSingleNode("//w:authentication", ns)?.InnerText,
                        });
                    }
                    catch { }
                }
            }
            catch (Exception ex) { error = ex.Message; }
            finally { try { Directory.Delete(dir, true); } catch { } } // Datei mit Klartext-Passwörtern sofort löschen
            return res.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }
    }

    public sealed class BootRecord { public DateTime Time; public double Total, MainPath, PostBoot; }
    public sealed class BootSlow { public string Name, Kind; public double AvgMs; public int Count; }

    /// <summary>Startzeit-Analyse aus dem Ereignisprotokoll „Diagnostics-Performance“.</summary>
    public static class BootTime
    {
        public static List<BootRecord> Records(out List<BootSlow> slow, out string error)
        {
            error = null; slow = new List<BootSlow>();
            if (AppInfo.Fake)
            {
                var now = DateTime.Now; var rnd = new Random(4);
                var recs = Enumerable.Range(0, 12).Select(i => { double m = 14000 + rnd.Next(0, 9000) - i * 300; double p = 9000 + rnd.Next(0, 12000); return new BootRecord { Time = now.AddDays(-i * 2.3).AddHours(-rnd.Next(0, 8)), MainPath = m, PostBoot = p, Total = m + p }; }).ToList();
                slow = new List<BootSlow>
                {
                    new BootSlow { Name = "Microsoft Teams", Kind = "Programm", AvgMs = 6400, Count = 7 },
                    new BootSlow { Name = "OneDrive", Kind = "Programm", AvgMs = 3100, Count = 9 },
                    new BootSlow { Name = "Realtek Audio Universal Service", Kind = "Dienst", AvgMs = 2200, Count = 4 },
                    new BootSlow { Name = "NVIDIA Display Container LS", Kind = "Dienst", AvgMs = 1300, Count = 3 },
                };
                return recs;
            }
            return RecordsReal(ref slow, ref error);
        }

        // Eigene Methode, damit die Eventlog-Typen nur auf Windows geladen werden
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static List<BootRecord> RecordsReal(ref List<BootSlow> slow, ref string error)
        {
            var res = new List<BootRecord>();
            var agg = new Dictionary<string, (string kind, double sum, int n)>();
            try
            {
                var q = new EventLogQuery("Microsoft-Windows-Diagnostics-Performance/Operational", PathType.LogName, "*[System[(EventID>=100 and EventID<=110)]]") { ReverseDirection = true };
                using (var rd = new EventLogReader(q))
                {
                    int n = 0;
                    for (var ev = rd.ReadEvent(); ev != null && n < 400; ev = rd.ReadEvent(), n++)
                        using (ev)
                        {
                            var data = Data(ev);
                            if (ev.Id == 100)
                            {
                                if (res.Count >= 30) continue;
                                res.Add(new BootRecord { Time = ev.TimeCreated ?? DateTime.MinValue, Total = Num(data, "BootTime"), MainPath = Num(data, "MainPathBootTime"), PostBoot = Num(data, "BootPostBootTime") });
                            }
                            else if (ev.TimeCreated > DateTime.Now.AddDays(-60))
                            {
                                string name = Str(data, "FriendlyName"); if (string.IsNullOrEmpty(name)) name = Str(data, "Name");
                                if (string.IsNullOrEmpty(name)) continue;
                                double deg = Num(data, "DegradationTime"); if (double.IsNaN(deg)) deg = Num(data, "TotalTime");
                                string kind = ev.Id == 101 ? "Programm" : ev.Id == 102 ? "Treiber" : ev.Id == 103 ? "Dienst" : ev.Id == 109 ? "Gerät" : "Sonstiges";
                                agg.TryGetValue(name, out var a); agg[name] = (kind, a.sum + (double.IsNaN(deg) ? 0 : deg), a.n + 1);
                            }
                        }
                }
            }
            catch (EventLogNotFoundException) { error = "Windows zeichnet die Startzeit auf diesem PC nicht auf."; }
            catch (UnauthorizedAccessException) { error = "Zum Lesen der Startzeiten sind Administratorrechte nötig."; }
            catch (Exception ex) { error = ex.Message; }
            slow = agg.Select(k => new BootSlow { Name = k.Key, Kind = k.Value.kind, Count = k.Value.n, AvgMs = k.Value.sum / Math.Max(1, k.Value.n) }).Where(b => b.AvgMs >= 500).OrderByDescending(b => b.AvgMs).Take(10).ToList();
            return res;
        }

        static Dictionary<string, string> Data(EventRecord ev)
        {
            var d = new Dictionary<string, string>();
            try
            {
                var x = new XmlDocument(); x.LoadXml(ev.ToXml());
                foreach (XmlNode n in x.GetElementsByTagName("Data")) { var nm = n.Attributes?["Name"]?.Value; if (nm != null) d[nm] = n.InnerText; }
            }
            catch { }
            return d;
        }
        static double Num(Dictionary<string, string> d, string k) => d.TryGetValue(k, out var v) && double.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var x) ? x : double.NaN;
        static string Str(Dictionary<string, string> d, string k) => d.TryGetValue(k, out var v) ? v : null;

        public static DateTime LastBoot()
        {
            try { return DateTime.Now - TimeSpan.FromMilliseconds(Environment.TickCount & int.MaxValue); } catch { return DateTime.MinValue; }
        }
    }
}
