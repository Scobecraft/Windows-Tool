using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using Corenook.Core;

namespace Corenook.Tools
{
    /// <summary>
    /// Kleiner Webserver im Heimnetz: zeigt die Live-Temperaturen auf dem Handy.
    /// Nur mit dem geheimen Schlüssel in der Adresse erreichbar; liefert nur Messwerte, nimmt keine Befehle an.
    /// </summary>
    public sealed class PhoneServer
    {
        /// <summary>Die laufende Instanz (eine pro Programm).</summary>
        public static PhoneServer Current;
        public const int DefaultPort = 8765;
        public int Port { get; private set; }
        public string Key { get; } = Guid.NewGuid().ToString("N").Substring(0, 10);
        public string Address { get; private set; }
        public bool Running => listener != null;
        public int Requests;
        public DateTime LastClient;
        /// <summary>Aktuelle Messwerte als JSON (vom UI-Thread gesetzt).</summary>
        public volatile string Json = "{}";
        TcpListener listener; Thread thread;
        const string RuleName = "Corenook Handy-Ansicht";

        public string Start()
        {
            if (listener != null) return null;
            var ip = LocalIp();
            if (ip == null) return "Kein Heimnetz gefunden – ist der PC per LAN oder WLAN verbunden?";
            for (int p = DefaultPort; p < DefaultPort + 10; p++)
            {
                try { var l = new TcpListener(IPAddress.Any, p); l.Start(); listener = l; Port = p; break; }
                catch (SocketException) { }
            }
            if (listener == null) return "Kein freier Netzwerk-Port gefunden.";
            Address = "http://" + ip + ":" + Port + "/?k=" + Key;
            Firewall(true);
            thread = new Thread(Loop) { IsBackground = true, Name = "Corenook-Handy" };
            thread.Start();
            Log.Write("Handy-Ansicht gestartet auf Port " + Port);
            return null;
        }

        public void Stop()
        {
            var l = listener; listener = null;
            try { l?.Stop(); } catch { }
            Firewall(false);
            Log.Write("Handy-Ansicht beendet");
        }

        /// <summary>Eingehende Verbindungen nur im privaten Netz erlauben (Regel wird beim Ausschalten entfernt).</summary>
        void Firewall(bool on)
        {
            if (!AppInfo.IsWindows || AppInfo.Demo) return;
            try
            {
                Shell.Run("netsh", "advfirewall firewall delete rule name=\"" + RuleName + "\"", 8000);
                if (on) Shell.Run("netsh", "advfirewall firewall add rule name=\"" + RuleName + "\" dir=in action=allow protocol=TCP localport=" + Port + " profile=private remoteip=localsubnet", 8000);
            }
            catch (Exception ex) { Log.Write("Firewall-Regel: " + ex.Message); }
        }

        public static string LocalIp()
        {
            try
            {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces()
                    .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback && n.NetworkInterfaceType != NetworkInterfaceType.Tunnel)
                    .OrderBy(n => n.GetIPProperties().GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork) ? 0 : 1)
                    .ThenBy(n => n.Description.IndexOf("virtual", StringComparison.OrdinalIgnoreCase) >= 0 || n.Description.IndexOf("vmware", StringComparison.OrdinalIgnoreCase) >= 0 || n.Description.IndexOf("hyper-v", StringComparison.OrdinalIgnoreCase) >= 0 ? 1 : 0))
                {
                    var a = ni.GetIPProperties().UnicastAddresses.FirstOrDefault(u => u.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(u.Address) && !u.Address.ToString().StartsWith("169.254."));
                    if (a != null) return a.Address.ToString();
                }
            }
            catch { }
            return AppInfo.Demo ? "192.168.178.20" : null;
        }

        void Loop()
        {
            while (listener != null)
            {
                TcpClient c;
                try { c = listener.AcceptTcpClient(); } catch { break; }
                ThreadPool.QueueUserWorkItem(_ => Handle(c));
            }
        }

        void Handle(TcpClient c)
        {
            try
            {
                using (c)
                {
                    c.ReceiveTimeout = 4000; c.SendTimeout = 4000;
                    var s = c.GetStream();
                    var buf = new byte[4096]; int n = 0;
                    while (n < buf.Length) { int r = s.Read(buf, n, buf.Length - n); if (r <= 0) break; n += r; if (Encoding.ASCII.GetString(buf, 0, n).Contains("\r\n\r\n")) break; }
                    var req = Encoding.ASCII.GetString(buf, 0, n);
                    var line = req.Split('\n')[0].Trim().Split(' ');
                    if (line.Length < 2 || line[0] != "GET") { Send(s, 405, "text/plain", "Nur GET"); return; }
                    var url = line[1]; string path = url, query = "";
                    int q = url.IndexOf('?'); if (q >= 0) { path = url.Substring(0, q); query = url.Substring(q + 1); }
                    bool ok = query.Split('&').Any(kv => kv == "k=" + Key);
                    if (!ok) { Send(s, 403, "text/html; charset=utf-8", "<meta name=viewport content='width=device-width'><body style='font-family:sans-serif;background:#0f1420;color:#ccd'><h3>Corenook</h3><p>Bitte den QR-Code in Corenook neu scannen.</p>"); return; }
                    Interlocked.Increment(ref Requests); LastClient = DateTime.Now;
                    if (path == "/data") Send(s, 200, "application/json; charset=utf-8", Json);
                    else if (path == "/") Send(s, 200, "text/html; charset=utf-8", Html.Replace("__KEY__", Key));
                    else Send(s, 404, "text/plain", "Nicht gefunden");
                }
            }
            catch { }
        }

        static void Send(Stream s, int code, string type, string body)
        {
            var b = Encoding.UTF8.GetBytes(body);
            var head = "HTTP/1.1 " + code + (code == 200 ? " OK" : code == 403 ? " Forbidden" : code == 404 ? " Not Found" : " Error") +
                       "\r\nContent-Type: " + type + "\r\nContent-Length: " + b.Length + "\r\nCache-Control: no-store\r\nConnection: close\r\nX-Content-Type-Options: nosniff\r\n\r\n";
            var h = Encoding.ASCII.GetBytes(head);
            s.Write(h, 0, h.Length); s.Write(b, 0, b.Length);
        }

        const string Html = @"<!DOCTYPE html><html lang=de><head><meta charset=utf-8><meta name=viewport content='width=device-width,initial-scale=1'>
<title>Corenook – Live</title><meta name=theme-color content='#0f1420'>
<style>
*{box-sizing:border-box}body{margin:0;font-family:-apple-system,Segoe UI,Roboto,sans-serif;background:#0f1420;color:#e8edf5;padding:18px}
h1{font-size:20px;margin:4px 0 2px}.sub{color:#8b96a8;font-size:13px;margin-bottom:16px}
.grid{display:grid;grid-template-columns:1fr 1fr;gap:12px}.card{background:#182030;border:1px solid #243049;border-radius:16px;padding:14px}
.k{color:#8b96a8;font-size:12px;text-transform:uppercase;letter-spacing:.04em}.v{font-size:34px;font-weight:600;margin-top:4px}.s{color:#8b96a8;font-size:12px;margin-top:2px}
.bar{height:6px;border-radius:3px;background:#243049;margin-top:10px;overflow:hidden}.bar i{display:block;height:100%;border-radius:3px;background:#3a8dff;transition:width .6s}
.dot{display:inline-block;width:8px;height:8px;border-radius:50%;margin-right:6px;background:#2fbf71}.off .dot{background:#e0a030}
.w{color:#f0b040}.c{color:#ff6b6b}.wide{grid-column:1/3}
</style></head><body>
<h1>Corenook Live</h1><div class=sub id=st><span class=dot></span><span id=stt>verbunden</span></div>
<div class=grid id=g></div>
<script>
const K='__KEY__';const g=document.getElementById('g');
function card(t,v,s,p,cls,wide){return `<div class='card${wide?' wide':''}'><div class=k>${t}</div><div class='v ${cls||''}'>${v}</div><div class=s>${s||''}</div>${p!=null?`<div class=bar><i style='width:${Math.max(0,Math.min(100,p))}%'></i></div>`:''}</div>`}
function e(s){return String(s||'').replace(/[&<>""']/g,c=>'&#'+c.charCodeAt(0)+';')}
function t(x){return x==null?'–':Math.round(x)+' °C'}function cl(x,w){return x==null?'':x>=w?'c':x>=w-10?'w':''}
async function tick(){try{const r=await fetch('/data?k='+K,{cache:'no-store'});const d=await r.json();
document.getElementById('st').className='sub';document.getElementById('stt').textContent='verbunden · '+e(d.time);
let h='';h+=card('CPU',t(d.cpu),e(d.cpuName)+(d.cpuLoad!=null?' · '+Math.round(d.cpuLoad)+' % Last':''),d.cpuLoad,cl(d.cpu,d.cpuWarn));
h+=card('Grafikkarte',t(d.gpu),e(d.gpuName)+(d.gpuLoad!=null?' · '+Math.round(d.gpuLoad)+' % Last':''),d.gpuLoad,cl(d.gpu,d.gpuWarn));
h+=card('Mainboard',t(d.board),'',null,'');h+=card('SSD',t(d.disk),'',null,'');
if(d.ram!=null)h+=card('Arbeitsspeicher',Math.round(d.ram)+' %','belegt',d.ram,'');
if(d.fan!=null)h+=card('CPU-Lüfter',Math.round(d.fan)+'','U/min',null,'');
if(d.cpuPower!=null||d.gpuPower!=null)h+=card('Leistung',Math.round((d.cpuPower||0)+(d.gpuPower||0))+' W','CPU + Grafikkarte',null,'',true);
g.innerHTML=h}catch(e){document.getElementById('st').className='sub off';document.getElementById('stt').textContent='keine Verbindung zum PC'}}
tick();setInterval(tick,1500);
</script></body></html>";
    }
}
