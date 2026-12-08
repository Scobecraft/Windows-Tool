using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Corenook.Core;

namespace Corenook.Tools
{
    public sealed class AppUsage { public string Name, Id; public long Sent, Received; public long Total => Sent + Received; }

    /// <summary>Datenverbrauch pro Programm (aus der Windows-Netzwerknutzungsstatistik, wie unter Einstellungen → Datennutzung).</summary>
    public static class NetUsage
    {
        public static List<AppUsage> Read(int days, out string error)
        {
            error = null;
            if (AppInfo.Fake)
            {
                double f = days <= 1 ? 0.06 : days <= 7 ? 0.3 : 1;
                return new List<AppUsage>
                {
                    new AppUsage { Name = "Steam", Received = (long)(148e9 * f), Sent = (long)(1.2e9 * f) },
                    new AppUsage { Name = "Google Chrome", Received = (long)(31e9 * f), Sent = (long)(2.9e9 * f) },
                    new AppUsage { Name = "Netflix", Received = (long)(24e9 * f), Sent = (long)(0.3e9 * f) },
                    new AppUsage { Name = "Windows Update", Received = (long)(9.8e9 * f), Sent = (long)(0.1e9 * f) },
                    new AppUsage { Name = "Discord", Received = (long)(4.1e9 * f), Sent = (long)(2.2e9 * f) },
                    new AppUsage { Name = "OneDrive", Received = (long)(0.9e9 * f), Sent = (long)(5.4e9 * f) },
                    new AppUsage { Name = "Spotify", Received = (long)(2.6e9 * f), Sent = (long)(0.1e9 * f) },
                }.OrderByDescending(a => a.Total).ToList();
            }
            var start = "[DateTimeOffset]::Now.AddDays(-" + days + ")";
            var script = @"
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Runtime.WindowsRuntime
$null = [Windows.Networking.Connectivity.NetworkInformation,Windows.Networking.Connectivity,ContentType=WindowsRuntime]
$null = [Windows.Networking.Connectivity.AttributedNetworkUsage,Windows.Networking.Connectivity,ContentType=WindowsRuntime]
$asTask = ([System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object { $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1' })[0]
$t = [System.Collections.Generic.IReadOnlyList[Windows.Networking.Connectivity.AttributedNetworkUsage]]
$m = $asTask.MakeGenericMethod($t)
$st = New-Object Windows.Networking.Connectivity.NetworkUsageStates
$from = " + start + @"
$to = [DateTimeOffset]::Now
foreach ($p in [Windows.Networking.Connectivity.NetworkInformation]::GetConnectionProfiles()) {
  try {
    $task = $m.Invoke($null, @($p.GetAttributedNetworkUsageAsync($from, $to, $st)))
    if (-not $task.Wait(8000)) { continue }
    foreach ($u in $task.Result) { ""{0}`t{1}`t{2}`t{3}"" -f $u.AttributionName, $u.AttributionId, $u.BytesSent, $u.BytesReceived }
  } catch { }
}";
            var r = Shell.PowerShell(script, 90000);
            var map = new Dictionary<string, AppUsage>(StringComparer.OrdinalIgnoreCase);
            foreach (var line in (r.Output ?? "").Split('\n'))
            {
                var p = line.TrimEnd('\r').Split('\t');
                if (p.Length < 4 || !long.TryParse(p[2], out var sent) || !long.TryParse(p[3], out var recv)) continue;
                var name = Nice(p[0], p[1]);
                if (!map.TryGetValue(name, out var a)) map[name] = a = new AppUsage { Name = name, Id = p[1] };
                a.Sent += sent; a.Received += recv;
            }
            if (map.Count == 0 && !r.Ok) error = "Windows hat keine Statistik geliefert" + (string.IsNullOrWhiteSpace(r.Output) ? "." : ": " + r.Output.Trim().Split('\n').Last().Trim());
            return map.Values.Where(a => a.Total > 0).OrderByDescending(a => a.Total).ToList();
        }

        static string Nice(string name, string id)
        {
            if (!string.IsNullOrWhiteSpace(name)) return name.Trim();
            if (string.IsNullOrWhiteSpace(id)) return "Windows-System";
            var f = id.Trim();
            if (f.Contains("\\")) f = Path.GetFileNameWithoutExtension(f);
            else if (f.Contains("_")) f = f.Substring(0, f.IndexOf('_')); // Paketname einer Store-App
            var dot = f.LastIndexOf('.'); if (dot > 0 && dot < f.Length - 1 && !id.Contains("\\")) f = f.Substring(dot + 1);
            return f.Length == 0 ? "Windows-System" : f;
        }
    }

    public sealed class PortMapping
    {
        public string Protocol, Client, Description, Remote;
        public int External, Internal; public bool Enabled; public int Lease;
        public Level Level; public string Risk;
    }

    public sealed class UpnpResult
    {
        public bool Found; public string Router, ExternalIp, Error;
        public List<PortMapping> Mappings = new List<PortMapping>();
        internal string ControlUrl, ServiceType;
    }

    /// <summary>Router-Sicherheitscheck: Welche Ports haben Programme per UPnP am Router geöffnet?</summary>
    public static class Upnp
    {
        public static UpnpResult Scan()
        {
            if (AppInfo.Fake)
            {
                var d = new UpnpResult { Found = true, Router = "FRITZ!Box 7590 AX", ExternalIp = "84.152.xx.xx" };
                d.Mappings.Add(new PortMapping { Protocol = "UDP", External = 27036, Internal = 27036, Client = "192.168.178.24", Description = "Steam In-Home-Streaming", Enabled = true });
                d.Mappings.Add(new PortMapping { Protocol = "TCP", External = 3389, Internal = 3389, Client = "192.168.178.31", Description = "Remotedesktop", Enabled = true });
                d.Mappings.Add(new PortMapping { Protocol = "UDP", External = 3074, Internal = 3074, Client = "192.168.178.40", Description = "Xbox", Enabled = true });
                foreach (var m in d.Mappings) Rate(m);
                return d;
            }
            var res = new UpnpResult();
            try
            {
                var loc = Discover();
                if (loc.Count == 0) return res;
                foreach (var l in loc)
                {
                    if (Describe(l, res)) break;
                }
                if (res.ControlUrl == null) { res.Found = true; res.Error = "Der Router meldet UPnP, gibt aber keine Portfreigaben heraus."; return res; }
                res.Found = true;
                try { var x = Soap(res, "GetExternalIPAddress", ""); res.ExternalIp = Field(x, "NewExternalIPAddress"); } catch { }
                for (int i = 0; i < 128; i++)
                {
                    XDocument x;
                    try { x = Soap(res, "GetGenericPortMappingEntry", "<NewPortMappingIndex>" + i + "</NewPortMappingIndex>"); }
                    catch { break; } // Fehler 713 = keine weiteren Einträge
                    var m = new PortMapping
                    {
                        Remote = Field(x, "NewRemoteHost"), Protocol = Field(x, "NewProtocol"), Client = Field(x, "NewInternalClient"), Description = Field(x, "NewPortMappingDescription"),
                        Enabled = Field(x, "NewEnabled") != "0",
                    };
                    int.TryParse(Field(x, "NewExternalPort"), out m.External); int.TryParse(Field(x, "NewInternalPort"), out m.Internal); int.TryParse(Field(x, "NewLeaseDuration"), out m.Lease);
                    Rate(m); res.Mappings.Add(m);
                }
            }
            catch (Exception ex) { res.Error = ex.Message; Log.Write("UPnP: " + ex.Message); }
            return res;
        }

        static readonly Dictionary<int, string> Risky = new Dictionary<int, string>
        {
            [21] = "FTP – unverschlüsselte Dateiübertragung", [22] = "SSH – Fernzugriff", [23] = "Telnet – unverschlüsselter Fernzugriff",
            [135] = "Windows-RPC", [139] = "Windows-Dateifreigabe", [445] = "Windows-Dateifreigabe (SMB) – Angriffsziel Nr. 1",
            [1433] = "SQL-Datenbank", [3306] = "MySQL-Datenbank", [3389] = "Remotedesktop – wird ständig angegriffen",
            [5900] = "VNC-Fernsteuerung", [5901] = "VNC-Fernsteuerung", [8080] = "Web-Oberfläche", [80] = "Web-Oberfläche", [443] = "Web-Oberfläche",
        };

        static void Rate(PortMapping m)
        {
            if (Risky.TryGetValue(m.External, out var r) || Risky.TryGetValue(m.Internal, out r))
            {
                m.Risk = r; m.Level = m.External == 80 || m.External == 443 || m.External == 8080 ? Level.Warn : Level.Bad;
            }
            else { m.Level = Level.Info; m.Risk = "Meist von Spielen, Konsolen oder Chat-Programmen"; }
        }

        public static string Remove(UpnpResult r, PortMapping m)
        {
            if (AppInfo.Fake) { r.Mappings.Remove(m); return null; }
            try
            {
                Soap(r, "DeletePortMapping", "<NewRemoteHost>" + Esc(m.Remote) + "</NewRemoteHost><NewExternalPort>" + m.External + "</NewExternalPort><NewProtocol>" + Esc(m.Protocol) + "</NewProtocol>");
                r.Mappings.Remove(m); return null;
            }
            catch (Exception ex) { return "Der Router hat das Entfernen abgelehnt (" + ex.Message + "). Viele Router erlauben das nur dem Gerät, das die Freigabe angelegt hat – entferne sie dann in der Router-Oberfläche."; }
        }

        static string Esc(string s) => System.Security.SecurityElement.Escape(s ?? "");

        static List<string> Discover()
        {
            var found = new List<string>();
            using (var udp = new UdpClient(new IPEndPoint(IPAddress.Any, 0)))
            {
                udp.Client.ReceiveTimeout = 800;
                var ep = new IPEndPoint(IPAddress.Parse("239.255.255.250"), 1900);
                foreach (var st in new[] { "urn:schemas-upnp-org:device:InternetGatewayDevice:1", "urn:schemas-upnp-org:device:InternetGatewayDevice:2", "urn:schemas-upnp-org:service:WANIPConnection:1" })
                {
                    var msg = Encoding.ASCII.GetBytes("M-SEARCH * HTTP/1.1\r\nHOST: 239.255.255.250:1900\r\nMAN: \"ssdp:discover\"\r\nMX: 2\r\nST: " + st + "\r\n\r\n");
                    udp.Send(msg, msg.Length, ep);
                }
                var until = DateTime.Now.AddSeconds(3);
                while (DateTime.Now < until)
                {
                    try
                    {
                        var from = new IPEndPoint(IPAddress.Any, 0);
                        var data = Encoding.ASCII.GetString(udp.Receive(ref from));
                        var m = Regex.Match(data, @"^LOCATION:\s*(\S+)", RegexOptions.IgnoreCase | RegexOptions.Multiline);
                        if (m.Success && !found.Contains(m.Groups[1].Value)) found.Add(m.Groups[1].Value);
                    }
                    catch (SocketException) { if (found.Count > 0) break; }
                }
            }
            return found;
        }

        static bool Describe(string location, UpnpResult res)
        {
            string xml;
            using (var wc = new TimedWebClient()) xml = wc.DownloadString(location);
            var x = XDocument.Parse(xml);
            XElement E(XElement p, string n) => p.Elements().FirstOrDefault(e => e.Name.LocalName == n);
            var dev = x.Descendants().FirstOrDefault(e => e.Name.LocalName == "device");
            if (dev != null) res.Router = (string)E(dev, "friendlyName") ?? (string)E(dev, "modelName");
            var baseUrl = x.Descendants().FirstOrDefault(e => e.Name.LocalName == "URLBase")?.Value;
            foreach (var s in x.Descendants().Where(e => e.Name.LocalName == "service"))
            {
                var type = (string)E(s, "serviceType") ?? "";
                if (type.IndexOf("WANIPConnection", StringComparison.OrdinalIgnoreCase) < 0 && type.IndexOf("WANPPPConnection", StringComparison.OrdinalIgnoreCase) < 0) continue;
                var ctl = (string)E(s, "controlURL"); if (string.IsNullOrEmpty(ctl)) continue;
                res.ServiceType = type.Trim();
                res.ControlUrl = new Uri(new Uri(string.IsNullOrEmpty(baseUrl) ? location : baseUrl), ctl.Trim()).ToString();
                return true;
            }
            return false;
        }

        static XDocument Soap(UpnpResult r, string action, string args)
        {
            var body = "<?xml version=\"1.0\"?><s:Envelope xmlns:s=\"http://schemas.xmlsoap.org/soap/envelope/\" s:encodingStyle=\"http://schemas.xmlsoap.org/soap/encoding/\"><s:Body>" +
                       "<u:" + action + " xmlns:u=\"" + r.ServiceType + "\">" + args + "</u:" + action + "></s:Body></s:Envelope>";
            using (var wc = new TimedWebClient())
            {
                wc.Headers["Content-Type"] = "text/xml; charset=\"utf-8\"";
                wc.Headers["SOAPAction"] = "\"" + r.ServiceType + "#" + action + "\"";
                return XDocument.Parse(wc.UploadString(r.ControlUrl, body));
            }
        }

        static string Field(XDocument x, string n) => x.Descendants().FirstOrDefault(e => e.Name.LocalName == n)?.Value;

        sealed class TimedWebClient : WebClient
        {
            public TimedWebClient() { Proxy = null; Encoding = Encoding.UTF8; }
            protected override WebRequest GetWebRequest(Uri address) { var w = base.GetWebRequest(address); w.Timeout = 4000; return w; }
        }
    }
}
