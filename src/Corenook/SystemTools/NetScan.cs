using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Corenook.Core;

namespace Corenook.SystemTools
{
    public sealed class NetDevice
    {
        public IPAddress Ip; public string Name = "", Mac = "", Vendor = ""; public long PingMs = -1;
        public readonly List<int> Ports = new List<int>();
        public bool IsSelf, IsGateway;
        public uint SortKey { get { var b = Ip.GetAddressBytes(); return (uint)(b[0] << 24 | b[1] << 16 | b[2] << 8 | b[3]); } }
    }

    public sealed class NetInterface
    {
        public string Name; public IPAddress Address, Mask, Gateway;
        public string Range => First + " – " + Last;
        public IPAddress First, Last; public int HostCount;
        /// <summary>Virtueller Adapter (VMware, VirtualBox, Hyper-V, WSL, Docker, VPN …).</summary>
        public bool Virtual;
    }

    /// <summary>Findet Geräte im lokalen Netzwerk (Ping + ARP + Namensauflösung + gängige Dienste).</summary>
    public static class NetScan
    {
        public static bool Demo;
        public static readonly (int port, string name)[] KnownPorts = { (80, "HTTP"), (443, "HTTPS"), (445, "Freigabe"), (3389, "Remotedesktop"), (22, "SSH"), (8080, "Web 8080"), (9100, "Drucker"), (554, "Kamera"), (5000, "Web 5000"), (32400, "Plex") };

        [DllImport("iphlpapi.dll")] static extern int SendARP(int destIp, int srcIp, byte[] mac, ref int len);

        public static List<NetInterface> Interfaces()
        {
            var list = new List<NetInterface>();
            if (Demo)
            {
                list.Add(Make("WLAN (Demo)", IPAddress.Parse("192.168.178.23"), IPAddress.Parse("255.255.255.0"), IPAddress.Parse("192.168.178.1")));
                var v1 = Make("VMware Network Adapter VMnet1", IPAddress.Parse("192.168.80.1"), IPAddress.Parse("255.255.255.0"), null); v1.Virtual = true; list.Add(v1);
                var v8 = Make("VMware Network Adapter VMnet8", IPAddress.Parse("192.168.133.1"), IPAddress.Parse("255.255.255.0"), null); v8.Virtual = true; list.Add(v8);
                return list;
            }
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType == NetworkInterfaceType.Loopback || ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                var props = ni.GetIPProperties();
                var gw = props.GatewayAddresses.Select(g => g.Address).FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork && !a.Equals(IPAddress.Any));
                foreach (var ua in props.UnicastAddresses)
                {
                    if (ua.Address.AddressFamily != AddressFamily.InterNetwork || ua.IPv4Mask == null) continue;
                    var b = ua.Address.GetAddressBytes(); if (b[0] == 169 && b[1] == 254) continue;
                    var item = Make(ni.Name, ua.Address, ua.IPv4Mask, gw);
                    item.Virtual = IsVirtual(ni);
                    list.Add(item);
                }
            }
            return list.OrderBy(i => i.Virtual ? 1 : 0).ThenBy(i => i.Gateway == null ? 1 : 0).ToList();
        }

        static readonly string[] VirtualWords = { "virtual", "vmware", "vmnet", "virtualbox", "hyper-v", "vethernet", "wsl", "docker", "tap-", "tap ", "wintun", "wireguard", "openvpn", "tailscale", "zerotier", "hamachi", "npcap", "loopback", "bluetooth", "vpn" };
        /// <summary>Erkennt virtuelle Adapter am Namen, an der Beschreibung oder an bekannten MAC-Herstellern (VMware, VirtualBox, Hyper-V).</summary>
        public static bool IsVirtual(NetworkInterface ni)
        {
            var t = (ni.Name + " " + ni.Description).ToLowerInvariant();
            if (VirtualWords.Any(w => t.Contains(w))) return true;
            try
            {
                var mac = ni.GetPhysicalAddress().GetAddressBytes();
                if (mac.Length >= 3)
                {
                    var p = mac[0].ToString("X2") + mac[1].ToString("X2") + mac[2].ToString("X2");
                    if (p == "005056" || p == "000C29" || p == "000569" || p == "001C14" || p == "0A0027" || p == "080027" || p == "00155D") return true;
                }
            }
            catch { }
            return false;
        }

        static uint U(IPAddress a) { var b = a.GetAddressBytes(); return (uint)(b[0] << 24 | b[1] << 16 | b[2] << 8 | b[3]); }
        static IPAddress A(uint v) => new IPAddress(new[] { (byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v });

        static NetInterface Make(string name, IPAddress ip, IPAddress mask, IPAddress gw)
        {
            uint m = U(mask), net = U(ip) & m, bc = net | ~m;
            // Große Netze auf das /22 um die eigene Adresse begrenzen (max. 1022 Adressen)
            if (bc - net > 1024) { m = 0xFFFFFC00; net = U(ip) & m; bc = net | ~m; }
            return new NetInterface { Name = name, Address = ip, Mask = mask, Gateway = gw, First = A(net + 1), Last = A(bc - 1), HostCount = (int)Math.Max(0, bc - net - 1) };
        }

        public static async Task<List<NetDevice>> ScanAsync(NetInterface ni, bool ports, Action<double, NetDevice> progress, CancellationToken ct)
        {
            if (Demo) return await DemoScan(progress, ct);
            var found = new ConcurrentBag<NetDevice>();
            uint first = U(ni.First), last = U(ni.Last); int total = (int)(last - first + 1), done = 0;
            using (var sem = new SemaphoreSlim(64))
            {
                var tasks = new List<Task>();
                for (uint a = first; a <= last; a++)
                {
                    ct.ThrowIfCancellationRequested();
                    await sem.WaitAsync(ct);
                    var ip = A(a);
                    tasks.Add(Task.Run(async () =>
                    {
                        try
                        {
                            var d = await Probe(ip, ni, ports, ct);
                            if (d != null) found.Add(d);
                            progress(Interlocked.Increment(ref done) / (double)total, d);
                        }
                        finally { sem.Release(); }
                    }, ct));
                }
                await Task.WhenAll(tasks);
            }
            return found.OrderBy(d => d.SortKey).ToList();
        }

        /// <summary>MAC-Adresse aus der ARP-Tabelle von Linux (/proc/net/arp) bzw. macOS (arp -n).</summary>
        static string UnixArp(IPAddress ip)
        {
            try
            {
                if (File.Exists("/proc/net/arp"))
                {
                    foreach (var l in File.ReadLines("/proc/net/arp").Skip(1))
                    {
                        var p = l.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                        if (p.Length >= 4 && p[0] == ip.ToString() && p[3] != "00:00:00:00:00:00") return p[3].ToUpperInvariant();
                    }
                    return "";
                }
                var o = Corenook.Sensors.UnixSource.Run("arp", "-n " + ip, 2000);
                var m = System.Text.RegularExpressions.Regex.Match(o, "at ([0-9a-f:]{11,17})", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                return m.Success ? string.Join(":", m.Groups[1].Value.Split(':').Select(x => x.PadLeft(2, '0'))).ToUpperInvariant() : "";
            }
            catch { return ""; }
        }

        static async Task<NetDevice> Probe(IPAddress ip, NetInterface ni, bool ports, CancellationToken ct)
        {
            long ms = -1;
            try { using (var p = new Ping()) { var r = await p.SendPingAsync(ip, 700); if (r.Status == IPStatus.Success) ms = r.RoundtripTime; } } catch { }
            // ARP findet auch Geräte, die Ping blockieren
            string mac = "";
            try
            {
                if (AppInfo.IsWindows)
                {
                    var buf = new byte[6]; int len = 6;
                    if (SendARP(BitConverter.ToInt32(ip.GetAddressBytes(), 0), 0, buf, ref len) == 0 && len == 6) mac = string.Join(":", buf.Select(x => x.ToString("X2")));
                }
                else if (ms >= 0) mac = UnixArp(ip);
            }
            catch { }
            bool self = ip.Equals(ni.Address);
            if (ms < 0 && mac == "" && !self) return null;
            var d = new NetDevice { Ip = ip, PingMs = self ? 0 : ms, Mac = mac, IsSelf = self, IsGateway = ip.Equals(ni.Gateway) };
            if (self) { d.Name = Environment.MachineName + " (dieser PC)"; try { d.Mac = NetworkInterface.GetAllNetworkInterfaces().Where(n => n.GetIPProperties().UnicastAddresses.Any(u => u.Address.Equals(ip))).Select(n => string.Join(":", n.GetPhysicalAddress().GetAddressBytes().Select(x => x.ToString("X2")))).FirstOrDefault() ?? ""; } catch { } }
            else
            {
                try { var t = Dns.GetHostEntryAsync(ip); if (await Task.WhenAny(t, Task.Delay(1500, ct)) == t && t.Status == TaskStatus.RanToCompletion) d.Name = t.Result.HostName; } catch { }
            }
            d.Vendor = Vendor(d.Mac);
            if (ports)
                await Task.WhenAll(KnownPorts.Select(async kp => { if (await Open(ip, kp.port)) lock (d.Ports) d.Ports.Add(kp.port); }));
            d.Ports.Sort();
            return d;
        }

        static async Task<bool> Open(IPAddress ip, int port)
        {
            try
            {
                using (var c = new TcpClient())
                {
                    var t = c.ConnectAsync(ip, port);
                    return await Task.WhenAny(t, Task.Delay(400)) == t && c.Connected;
                }
            }
            catch { return false; }
        }

        // Kleine Auswahl häufiger Hersteller-Präfixe (OUI)
        static readonly Dictionary<string, string> Oui = new Dictionary<string, string>
        {
            ["3C:A6:2F"] = "AVM (FRITZ!)", ["DC:39:6F"] = "AVM (FRITZ!)", ["2C:91:AB"] = "AVM (FRITZ!)", ["C8:0E:14"] = "AVM (FRITZ!)", ["44:4E:6D"] = "AVM (FRITZ!)", ["E0:28:6D"] = "AVM (FRITZ!)", ["98:9B:CB"] = "AVM (FRITZ!)", ["38:10:D5"] = "AVM (FRITZ!)",
            ["F0:9F:C2"] = "Ubiquiti", ["74:83:C2"] = "Ubiquiti", ["B8:27:EB"] = "Raspberry Pi", ["DC:A6:32"] = "Raspberry Pi", ["E4:5F:01"] = "Raspberry Pi", ["D8:3A:DD"] = "Raspberry Pi",
            ["00:11:32"] = "Synology", ["90:09:D0"] = "Synology", ["24:5E:BE"] = "QNAP", ["00:08:9B"] = "QNAP",
            ["F4:F5:D8"] = "Google", ["48:D6:D5"] = "Google", ["1C:F2:9A"] = "Google", ["44:07:0B"] = "Google", ["FC:A1:83"] = "Amazon", ["68:54:FD"] = "Amazon", ["74:C2:46"] = "Amazon",
            ["F0:18:98"] = "Apple", ["3C:22:FB"] = "Apple", ["A4:83:E7"] = "Apple", ["BC:D0:74"] = "Apple", ["8C:85:90"] = "Apple", ["F4:0F:24"] = "Apple", ["AC:BC:32"] = "Apple",
            ["8C:79:F5"] = "Samsung", ["5C:49:7D"] = "Samsung", ["F8:04:2E"] = "Samsung", ["CC:6E:A4"] = "Samsung",
            ["00:1A:11"] = "Google", ["B0:BE:76"] = "TP-Link", ["50:C7:BF"] = "TP-Link", ["98:DA:C4"] = "TP-Link", ["1C:3B:F3"] = "TP-Link", ["60:A4:B7"] = "TP-Link",
            ["00:0E:58"] = "Sonos", ["48:A6:B8"] = "Sonos", ["94:9F:3E"] = "Sonos", ["EC:B5:FA"] = "Philips Hue", ["00:17:88"] = "Philips Hue",
            ["3C:2A:F4"] = "Brother", ["00:80:77"] = "Brother", ["30:05:5C"] = "Brother", ["00:26:AB"] = "Epson", ["64:EB:8C"] = "Epson", ["A4:5D:36"] = "HP", ["9C:8E:99"] = "HP", ["00:9C:02"] = "HP",
            ["00:04:4B"] = "NVIDIA", ["04:D9:F5"] = "ASUS", ["2C:FD:A1"] = "ASUS", ["D8:BB:C1"] = "Micro-Star (MSI)", ["00:D8:61"] = "Micro-Star (MSI)", ["B4:2E:99"] = "Gigabyte", ["18:C0:4D"] = "Gigabyte",
            ["A0:36:BC"] = "ASUS", ["70:85:C2"] = "ASRock", ["7C:10:C9"] = "ASUS", ["00:E0:4C"] = "Realtek", ["3C:7C:3F"] = "ASUS", ["00:15:5D"] = "Microsoft (Hyper-V)", ["28:18:78"] = "Microsoft",
            ["E8:48:B8"] = "TP-Link", ["50:EC:50"] = "Xiaomi", ["64:90:C1"] = "Xiaomi", ["28:6D:CD"] = "Shelly", ["C4:5B:BE"] = "Espressif (Smart Home)", ["24:0A:C4"] = "Espressif (Smart Home)", ["A4:CF:12"] = "Espressif (Smart Home)",
        };
        public static string Vendor(string mac)
        {
            if (string.IsNullOrEmpty(mac) || mac.Length < 8) return "";
            if (Oui.TryGetValue(mac.Substring(0, 8), out var v)) return v;
            // lokal verwaltete (zufällige) Adresse, z. B. Handys mit privater WLAN-Adresse
            int first = Convert.ToInt32(mac.Substring(0, 2), 16);
            return (first & 2) != 0 ? "Private Adresse (Handy/Tablet?)" : "";
        }

        static async Task<List<NetDevice>> DemoScan(Action<double, NetDevice> progress, CancellationToken ct)
        {
            var demo = new List<NetDevice>
            {
                new NetDevice { Ip = IPAddress.Parse("192.168.178.1"), Name = "fritz.box", Mac = "3C:A6:2F:41:9B:02", PingMs = 1, IsGateway = true },
                new NetDevice { Ip = IPAddress.Parse("192.168.178.20"), Name = "DESKTOP-CORENOOK (dieser PC)", Mac = "D8:BB:C1:22:10:5A", PingMs = 0, IsSelf = true },
                new NetDevice { Ip = IPAddress.Parse("192.168.178.21"), Name = "iPhone", Mac = "F0:18:98:77:AA:01", PingMs = 34 },
                new NetDevice { Ip = IPAddress.Parse("192.168.178.24"), Name = "DiskStation", Mac = "00:11:32:AB:CD:EF", PingMs = 2 },
                new NetDevice { Ip = IPAddress.Parse("192.168.178.31"), Name = "BRN3C2AF4", Mac = "3C:2A:F4:01:02:03", PingMs = 5 },
                new NetDevice { Ip = IPAddress.Parse("192.168.178.40"), Name = "Wohnzimmer", Mac = "48:A6:B8:12:34:56", PingMs = 8 },
                new NetDevice { Ip = IPAddress.Parse("192.168.178.52"), Name = "", Mac = "C4:5B:BE:65:43:21", PingMs = 12 },
                new NetDevice { Ip = IPAddress.Parse("192.168.178.66"), Name = "Galaxy-S24", Mac = "DA:11:22:33:44:55", PingMs = 61 },
            };
            demo[0].Ports.AddRange(new[] { 80, 443 }); demo[1].Ports.AddRange(new[] { 445 }); demo[3].Ports.AddRange(new[] { 80, 443, 445, 5000 }); demo[4].Ports.AddRange(new[] { 80, 9100 }); demo[5].Ports.Add(1400 == 0 ? 0 : 80);
            for (int i = 1; i <= 254; i++)
            {
                await Task.Delay(8, ct);
                var d = demo.FirstOrDefault(x => x.Ip.GetAddressBytes()[3] == i);
                if (d != null) d.Vendor = Vendor(d.Mac);
                progress(i / 254.0, d);
            }
            return demo;
        }
    }
}
