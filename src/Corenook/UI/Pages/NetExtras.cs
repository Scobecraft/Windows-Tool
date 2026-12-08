using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Corenook.Core;
using Corenook.Tools;

namespace Corenook.UI.Pages
{
    /// <summary>DNS-Test und -Umschalter (Netzwerk-Seite).</summary>
    public class DnsSection
    {
        public readonly ActionCard Head = new ActionCard { Heading = "DNS-Server testen und wechseln", Icon = Icons.Globe, IconFilled = false };
        public readonly ListCard List = new ListCard("DNS-Server im Vergleich") { RowH = 62, ValueWidth = 120, Visible = false };
        readonly TButton test, reset; readonly Action relayout;
        List<DnsServer> servers; bool busy;
        public DnsSection(Action relayout)
        {
            this.relayout = relayout;
            Head.Text2 = "Der DNS-Server übersetzt Webseitennamen in Adressen. Ein schneller Server lässt Seiten spürbar flotter starten, manche blockieren zusätzlich Werbung oder Schadseiten. Corenook misst, welcher bei dir am schnellsten antwortet.";
            test = Head.AddButton("Geschwindigkeit messen", ButtonKind.Primary, Icons.Speed);
            reset = Head.AddButton("Zurück auf automatisch", ButtonKind.Ghost, Icons.Refresh); reset.Visible = false;
            test.Click += (s, e) => Test();
            reset.Click += (s, e) => Apply(null);
            servers = Dns.Candidates(); reset.Visible = servers.Any(x => x.Active && !x.IsProvider);
            Fill();
        }

        async void Test()
        {
            if (busy) return; busy = true; test.Enabled = false;
            servers = await Task.Run(() => Dns.Candidates());
            Head.Progress.Visible = true; Head.Refresh2();
            for (int i = 0; i < servers.Count; i++)
            {
                Head.Progress.Value = (float)i / servers.Count; Head.ProgressText = "Teste " + servers[i].Name + " …"; Head.Invalidate();
                var s = servers[i]; await Task.Run(() => Dns.Measure(s, CancellationToken.None)); Fill();
            }
            busy = false; test.Enabled = true; test.Text = "Erneut messen"; test.Kind = ButtonKind.Secondary; Head.Progress.Visible = false; Head.ProgressText = null;
            var best = servers.Where(s => !double.IsNaN(s.Ms)).OrderBy(s => s.Ms).FirstOrDefault();
            var cur = servers.FirstOrDefault(s => s.Active);
            if (best != null)
            {
                Head.Heading = best.Active ? "Du nutzt bereits den schnellsten DNS-Server" : best.Name + " ist bei dir am schnellsten";
                Head.Text2 = best.Active ? best.Name + " antwortet in " + best.Ms.ToString("0", AppInfo.De) + " ms – nichts zu tun." : best.Name + " antwortet in " + best.Ms.ToString("0", AppInfo.De) + " ms" + (cur != null && !double.IsNaN(cur.Ms) ? ", dein aktueller in " + cur.Ms.ToString("0", AppInfo.De) + " ms" : "") + ". Mit „Verwenden“ stellst du um – rückgängig jederzeit über „Zurück auf automatisch“.";
            }
            Fill();
        }

        void Fill()
        {
            var best = servers.Where(s => !double.IsNaN(s.Ms)).OrderBy(s => s.Ms).FirstOrDefault();
            List.Visible = true;
            List.SetRows(servers.Where(s => !s.IsProvider || !string.IsNullOrEmpty(s.Primary) || s.Active).Select(s =>
            {
                var row = new ListRow
                {
                    Icon = Icons.Globe, IconColor = s == best ? Theme.Good : (Color?)null, Title = s.Name, Sub = s.Note + (s.IsProvider || !App.Advanced ? "" : " · " + s.Primary + ", " + s.Secondary),
                    Value = double.IsNaN(s.Ms) ? (s.Failed > 0 ? "keine Antwort" : "–") : s.Ms.ToString("0", AppInfo.De) + " ms",
                    Badge = s.Active ? "Aktiv" : s == best ? "Am schnellsten" : null, BadgeColor = s.Active ? Theme.Accent : Theme.Good,
                };
                if (!s.Active && !s.IsProvider) { var ss = s; row.Right.Add(Ui2.Btn("Verwenden", () => Apply(ss), s == best ? ButtonKind.Primary : ButtonKind.Secondary)); }
                else if (!s.Active && s.IsProvider) row.Right.Add(Ui2.Btn("Verwenden", () => Apply(null)));
                return row;
            }));
            List.Footer = "Gilt für alle aktiven Netzwerkadapter. VPN-Programme können eigene DNS-Server setzen.";
            reset.Visible = servers.Any(x => x.Active && !x.IsProvider);
            Head.Refresh2(); relayout();
        }

        async void Apply(DnsServer s)
        {
            if (s != null && TDialog.Ask(App.Main, "DNS-Server wechseln?", "Corenook stellt alle aktiven Netzwerkadapter auf " + s.Name + " (" + s.Primary + ") um. " + s.Note + ".\n\nRückgängig machen kannst du das jederzeit mit „Zurück auf automatisch“.", "Umstellen", "Abbrechen") != DialogResult.OK) return;
            string err = null; bool ok = await Task.Run(() => Dns.Set(s, out err));
            if (!ok) { TDialog.Ask(App.Main, "Nicht umgestellt", err, "OK", null); return; }
            foreach (var x in servers) x.Active = s == null ? x.IsProvider : x == s;
            Head.Heading = s == null ? "DNS steht wieder auf automatisch" : "DNS auf " + s.Name + " umgestellt";
            Fill();
        }
    }

    /// <summary>Gespeicherte WLAN-Passwörter (Netzwerk-Seite).</summary>
    public class WifiSection
    {
        public readonly ActionCard Head = new ActionCard { Heading = "Gespeicherte WLAN-Passwörter", Icon = Icons.Key, IconFilled = false };
        public readonly ListCard List = new ListCard("WLAN-Netzwerke auf diesem PC") { RowH = 58, ValueWidth = 260, Visible = false };
        readonly Action relayout; bool shown; List<WifiProfile> profiles;
        readonly HashSet<string> visible = new HashSet<string>();
        public WifiSection(Action relayout)
        {
            this.relayout = relayout;
            Head.Text2 = "Passwort vergessen, aber der PC war schon mal im Netz? Windows hat es gespeichert. Praktisch, um Handy oder Gäste zu verbinden. Die Passwörter werden erst angezeigt, wenn du es möchtest.";
            var b = Head.AddButton("Netzwerke anzeigen", ButtonKind.Secondary, Icons.Key);
            b.Click += async (s, e) =>
            {
                if (shown) { shown = false; visible.Clear(); List.Visible = false; b.Text = "Netzwerke anzeigen"; Head.Refresh2(); relayout(); return; }
                string err = null; profiles = await Task.Run(() => Wifi.Profiles(out err));
                shown = true; b.Text = "Ausblenden";
                List.EmptyText = err ?? "Keine gespeicherten WLAN-Netzwerke gefunden.";
                Fill();
            };
        }
        void Fill()
        {
            List.Visible = shown;
            List.SetRows(profiles.Select(p =>
            {
                bool vis = visible.Contains(p.Name);
                var row = new ListRow { Icon = Icons.Network, Title = p.Name, Sub = p.Open ? "Offenes Netz – kein Passwort" : AuthName(p.Auth), Value = p.Open ? "" : string.IsNullOrEmpty(p.Key) ? "nicht gespeichert" : vis ? p.Key : "••••••••••" };
                if (!string.IsNullOrEmpty(p.Key))
                {
                    var pp = p;
                    row.Right.Add(Ui2.Btn(vis ? "Verbergen" : "Zeigen", () => { if (!visible.Remove(pp.Name)) visible.Add(pp.Name); Fill(); }, ButtonKind.Ghost));
                    var copy = Ui2.Btn("Kopieren", null);
                    copy.Click += (s, e) => { if (Ui2.Copy(pp.Key)) { copy.Text = "Kopiert ✓"; var t = new System.Windows.Forms.Timer { Interval = 1500 }; t.Tick += (o, a) => { t.Dispose(); if (!copy.IsDisposed) { copy.Text = "Kopieren"; copy.Invalidate(); } }; t.Start(); } };
                    row.Right.Add(copy);
                }
                return row;
            }));
            List.Footer = shown && profiles.Count > 0 ? "Gib Passwörter nur an Personen weiter, denen du dein Netz anvertraust." : null;
            Head.Refresh2(); relayout();
        }
        static string AuthName(string a) => (a ?? "").ToUpperInvariant() switch { "WPA2PSK" => "WPA2", "WPA3SAE" => "WPA3", "WPAPSK" => "WPA (veraltet)", "WPA2" => "WPA2-Enterprise", "OPEN" => "Offen", _ => a };
    }

    /// <summary>Startzeit-Analyse (Autostart-Seite).</summary>
    public class BootSection
    {
        public readonly KpiCard Kpi = new KpiCard("Startzeit") { Visible = false };
        public readonly BootChart Chart = new BootChart { Visible = false };
        public readonly ListCard Slow = new ListCard("Bremser beim Start", "Laut Windows-Diagnose haben diese Programme und Dienste den Start verlangsamt") { RowH = 58, ValueWidth = 140, Visible = false };
        readonly Action relayout; bool loaded;
        public BootSection(Action relayout) { this.relayout = relayout; }
        public async void Load()
        {
            if (loaded) { Apply(); return; }
            loaded = true;
            List<BootSlow> slow = null; string err = null;
            List<BootRecord> recs;
            try { recs = await Task.Run(() => BootTime.Records(out slow, out err)); }
            catch (Exception ex) { recs = new List<BootRecord>(); err = "Konnte nicht gelesen werden: " + ex.Message; }
            data = recs; slowItems = slow; error = err; Apply();
        }
        List<BootRecord> data; List<BootSlow> slowItems; string error;
        void Apply()
        {
            if (data == null) return;
            var valid = data.Where(r => !double.IsNaN(r.Total) && r.Total > 0).OrderBy(r => r.Time).ToList();
            Kpi.Items.Clear();
            if (valid.Count > 0)
            {
                var last = valid.Last(); double avg = valid.Average(r => r.Total);
                Kpi.Items.Add(("Letzter Start", Sec(last.Total), last.Time.ToString("dd.MM. HH:mm", AppInfo.De) + " Uhr", Rate(last.Total)));
                Kpi.Items.Add(("Bis zum Desktop", Sec(last.MainPath), "danach " + Sec(last.PostBoot) + " Nachladen", (Color?)null));
                Kpi.Items.Add(("Durchschnitt", Sec(avg), valid.Count + " Starts", (Color?)null));
                if (valid.Count >= 4)
                {
                    double first = valid.Take(valid.Count / 2).Average(r => r.Total), second = valid.Skip(valid.Count / 2).Average(r => r.Total);
                    double d = (second - first) / first * 100;
                    Kpi.Items.Add(("Entwicklung", Math.Abs(d) < 8 ? "stabil" : d > 0 ? "langsamer" : "schneller", (d >= 0 ? "+" : "") + d.ToString("0", AppInfo.De) + " %", Math.Abs(d) < 8 ? (Color?)null : d > 0 ? Theme.Warn : Theme.Good));
                }
            }
            Kpi.Visible = valid.Count > 0 || error != null;
            if (valid.Count == 0) Kpi.Items.Add(("Startzeit", "–", error ?? "noch keine Daten", (Color?)null));
            Chart.Data = valid.Skip(Math.Max(0, valid.Count - 15)).ToList(); Chart.Visible = valid.Count >= 2 && App.Advanced;
            Slow.SetRows((slowItems ?? new List<BootSlow>()).Take(App.Advanced ? 10 : 5).Select(s => new ListRow { Icon = s.Kind == "Dienst" ? (Action<Graphics, RectangleF, Color>)Icons.Gear : s.Kind == "Treiber" ? Icons.Chip : Icons.Package, Title = s.Name, Sub = s.Kind + " · " + s.Count + "× aufgefallen", Value = "+" + Sec(s.AvgMs), ValueSub = "pro Start" }));
            Slow.Visible = slowItems != null && slowItems.Count > 0 && App.Advanced;
            Slow.Footer = Slow.Visible ? "Programme kannst du unten im Autostart ausschalten. Dienste und Treiber lieber nicht abschalten – hier hilft oft ein Treiber-Update." : null;
            relayout();
        }
        static string Sec(double ms) => double.IsNaN(ms) ? "–" : (ms / 1000).ToString(ms < 10000 ? "0.0" : "0", AppInfo.De) + " s";
        static Color? Rate(double ms) => ms < 30000 ? Theme.Good : ms < 60000 ? Theme.Warn : Theme.Critical;
    }

    /// <summary>Balken der letzten Startzeiten (bis Desktop + Nachladen).</summary>
    public class BootChart : Card, IFlow
    {
        public List<BootRecord> Data = new List<BootRecord>();
        public BootChart() : base("Startzeiten im Verlauf") { Pad = 20; }
        public int MeasureHeight(int width) => (int)S(230);
        protected override void Draw(Graphics g)
        {
            var c = Content; if (Data.Count == 0) return;
            // Legende
            float lx = c.X; var c1 = Theme.SeriesCpu; var c2 = Theme.Mix(Theme.SeriesCpu, Theme.Surface, 0.55f);
            foreach (var (name, col) in new[] { ("Bis zum Desktop", c1), ("Nachladen im Hintergrund", c2) })
            {
                Theme.FillRound(g, new RectangleF(lx, c.Y + S(5), S(10), S(10)), S(3), col);
                Theme.DrawText(g, name, Theme.Font(12), Theme.Text2, new RectangleF(lx + S(16), c.Y, S(220), S(20)));
                lx += S(16) + Theme.Measure(g, name, Theme.Font(12)).Width + S(20);
            }
            var plot = new RectangleF(c.X + S(40), c.Y + S(30), c.Width - S(40), c.Height - S(56));
            double max = Math.Max(10000, Data.Max(d => d.Total)); double step = max > 90000 ? 30000 : max > 40000 ? 15000 : max > 20000 ? 10000 : 5000; max = Math.Ceiling(max / step) * step;
            using (var pen = new Pen(Theme.Grid))
                for (double v = 0; v <= max + 1; v += step)
                {
                    float y = plot.Bottom - (float)(v / max) * plot.Height;
                    g.DrawLine(pen, plot.X, y, plot.Right, y);
                    Theme.DrawText(g, (v / 1000).ToString("0", AppInfo.De) + " s", Theme.Font(11), Theme.Text3, new RectangleF(c.X, y - S(9), S(36), S(18)), StringAlignment.Far);
                }
            float bw = Math.Min(S(28), plot.Width / Data.Count * 0.6f), gap = plot.Width / Data.Count;
            for (int i = 0; i < Data.Count; i++)
            {
                var d = Data[i]; float x = plot.X + gap * i + (gap - bw) / 2;
                float hm = (float)((double.IsNaN(d.MainPath) ? d.Total : d.MainPath) / max * plot.Height), hp = (float)((double.IsNaN(d.PostBoot) ? 0 : d.PostBoot) / max * plot.Height);
                Theme.FillRound(g, new RectangleF(x, plot.Bottom - hm, bw, hm), S(3), c1);
                if (hp > S(3)) Theme.FillRound(g, new RectangleF(x, plot.Bottom - hm - hp - S(2), bw, hp), S(3), c2);
                if (Data.Count <= 10 || i % 2 == 0) Theme.DrawText(g, d.Time.ToString("dd.MM.", AppInfo.De), Theme.Font(11), Theme.Text3, new RectangleF(x - S(14), plot.Bottom + S(4), bw + S(28), S(18)), StringAlignment.Center);
            }
        }
    }
}

namespace Corenook.UI.Pages
{
    /// <summary>Datenverbrauch pro Programm (Netzwerk-Seite).</summary>
    public class UsageSection
    {
        public readonly ActionCard Head = new ActionCard { Heading = "Datenverbrauch pro Programm", Icon = Icons.Download, IconFilled = false };
        public readonly ListCard List = new ListCard("Verbrauch") { RowH = 56, ValueWidth = 130, Visible = false };
        readonly ChipGroup range = new ChipGroup("Heute", "7 Tage", "30 Tage") { Selected = 2 };
        readonly Action relayout; bool busy;
        static readonly int[] Days = { 1, 7, 30 };

        public UsageSection(Action relayout)
        {
            this.relayout = relayout;
            Head.Text2 = "Welches Programm hat wie viel Internet verbraucht? Praktisch bei Datenvolumen (Hotspot, LTE-Router) oder wenn das Netz ständig ausgelastet ist. Die Zahlen stammen aus der Windows-Statistik.";
            var row = new HRow { MinCellWidth = 10 }; row.Add(range, 1f); row.Add(new Blank(), 1.2f);
            Head.SetExtra(row, 40);
            Head.AddButton("Anzeigen", ButtonKind.Primary, Icons.Refresh).Click += (s, e) => Load();
            range.SelectedChanged += i => { if (List.Visible) Load(); };
        }

        async void Load()
        {
            if (busy) return; busy = true;
            int days = Days[Math.Max(0, Math.Min(2, range.Selected))];
            Head.Progress.Visible = true; Head.Progress.Value = -1; Head.ProgressText = "Windows-Statistik wird gelesen …"; Head.Refresh2(); relayout();
            string err = null;
            var list = await Task.Run(() => { try { return NetUsage.Read(days, out err); } catch (Exception ex) { err = ex.Message; return new List<AppUsage>(); } });
            busy = false; Head.Progress.Visible = false; Head.ProgressText = null;
            long total = list.Sum(a => a.Total), max = list.Count > 0 ? list.Max(a => a.Total) : 1;
            List.Visible = true;
            List.EmptyText = err ?? "Keine Daten für diesen Zeitraum";
            var title = days == 1 ? "Heute" : "Letzte " + days + " Tage";
            List.SetRows(list.Take(25).Select(a => new ListRow
            {
                Icon = Icons.Download, IconColor = a.Total == max ? Theme.Accent : (Color?)null, Title = a.Name,
                Sub = "↓ " + Shell.Size(a.Received) + " empfangen · ↑ " + Shell.Size(a.Sent) + " gesendet",
                Value = Shell.Size(a.Total), ValueSub = total > 0 ? (a.Total * 100.0 / total).ToString("0", AppInfo.De) + " %" : null,
            }));
            List.Footer = list.Count > 0 ? title + " zusammen: " + Shell.Size(total) + (list.Count > 25 ? " · " + (list.Count - 25) + " weitere Programme ausgeblendet" : "") + ". Windows zählt alle Netzwerke (WLAN und Kabel)." : null;
            Head.Heading = list.Count > 0 ? "Datenverbrauch · " + title + ": " + Shell.Size(total) : "Datenverbrauch pro Programm";
            Head.Refresh2(); relayout();
        }
    }

    /// <summary>Router-Sicherheitscheck: UPnP-Portfreigaben (Netzwerk-Seite).</summary>
    public class UpnpSection
    {
        public readonly ActionCard Head = new ActionCard { Heading = "Router-Sicherheitscheck", Icon = Icons.Shield, IconFilled = false };
        public readonly ListCard List = new ListCard("Offene Ports am Router", "Von Programmen per UPnP automatisch freigegeben") { RowH = 62, ValueWidth = 110, Visible = false };
        readonly Action relayout; bool busy; UpnpResult res;

        public UpnpSection(Action relayout)
        {
            this.relayout = relayout;
            Head.Text2 = "Programme und Spielkonsolen können über UPnP heimlich Türen (Ports) in deinem Router öffnen – dann ist ein Gerät direkt aus dem Internet erreichbar. Corenook fragt den Router, welche Freigaben gerade bestehen.";
            Head.AddButton("Router prüfen", ButtonKind.Primary, Icons.Shield).Click += (s, e) => Scan();
        }

        async void Scan()
        {
            if (busy) return; busy = true;
            Head.Progress.Visible = true; Head.Progress.Value = -1; Head.ProgressText = "Router wird gesucht …"; Head.Refresh2(); relayout();
            res = await Task.Run(() => Upnp.Scan());
            busy = false; Head.Progress.Visible = false; Head.ProgressText = null;
            Fill();
        }

        void Fill()
        {
            if (!res.Found)
            {
                Head.Heading = "Kein UPnP am Router gefunden"; Head.IconColor = Theme.Good;
                Head.Text2 = "Dein Router beantwortet keine UPnP-Anfragen – entweder ist UPnP aus (sicherer) oder der Router unterstützt es nicht. Programme können dann keine Ports selbst öffnen.";
                List.Visible = false; Head.Refresh2(); relayout(); return;
            }
            int bad = res.Mappings.Count(m => m.Level == Level.Bad), warn = res.Mappings.Count(m => m.Level == Level.Warn);
            Head.Heading = (res.Router ?? "Router") + ": " + (res.Mappings.Count == 0 ? "keine offenen Ports" : res.Mappings.Count == 1 ? "1 offener Port" : res.Mappings.Count + " offene Ports");
            Head.IconColor = bad > 0 ? Theme.Critical : warn > 0 ? Theme.Warn : Theme.Good;
            Head.Text2 = (res.Error != null ? res.Error + " " : "") +
                (bad > 0 ? "Achtung: " + (bad == 1 ? "1 Freigabe ist" : bad + " Freigaben sind") + " riskant – diese Dienste werden aus dem Internet ständig angegriffen. Entferne sie, wenn du sie nicht bewusst brauchst. "
                         : res.Mappings.Count > 0 ? "Keine riskanten Freigaben. Spiele und Konsolen brauchen solche Ports oft für Online-Partien. " : "UPnP ist an, aber gerade ist nichts freigegeben. ") +
                "Brauchst du UPnP nicht, schalte es in der Router-Oberfläche aus." + (res.ExternalIp != null ? " Öffentliche IP: " + res.ExternalIp + "." : "");
            List.Visible = res.Mappings.Count > 0;
            var mine = new HashSet<string>(SafeLocalIps());
            List.SetRows(res.Mappings.Select(m =>
            {
                var row = new ListRow
                {
                    Icon = Ui2.LevelIcon(m.Level), IconColor = Ui2.LevelColor(m.Level),
                    Title = (string.IsNullOrWhiteSpace(m.Description) ? "Ohne Beschreibung" : m.Description) + (m.Enabled ? "" : " (inaktiv)"),
                    Sub = m.Risk + " · Ziel: " + m.Client + (mine.Contains(m.Client ?? "") ? " (dieser PC)" : "") + ":" + m.Internal,
                    Value = m.Protocol + " " + m.External, ValueSub = m.Lease > 0 ? "läuft ab" : "dauerhaft",
                };
                var mm = m;
                row.Right.Add(Ui2.Btn("Entfernen", () => Remove(mm), m.Level == Level.Bad ? ButtonKind.Primary : ButtonKind.Secondary));
                return row;
            }));
            Head.Refresh2(); relayout();
        }

        static IEnumerable<string> SafeLocalIps()
        {
            try { return System.Net.Dns.GetHostAddresses(System.Net.Dns.GetHostName()).Select(a => a.ToString()).ToList(); } catch { return new string[0]; }
        }

        async void Remove(PortMapping m)
        {
            if (TDialog.Ask(App.Main, "Portfreigabe entfernen?", "„" + (m.Description ?? "") + "“ (" + m.Protocol + " " + m.External + ") wird im Router gelöscht. Das Programm, das sie angelegt hat, kann sie beim nächsten Start wieder öffnen – schalte UPnP im Router aus, wenn du das verhindern willst.", "Entfernen", "Abbrechen") != DialogResult.OK) return;
            var err = await Task.Run(() => Upnp.Remove(res, m));
            if (err != null) TDialog.Ask(App.Main, "Nicht entfernt", err, "OK", null);
            Fill();
        }
    }
}

namespace Corenook.UI.Pages
{
    /// <summary>Leerer Platzhalter (zeichnet nur den Hintergrund des Elternelements).</summary>
    public class Blank : TControl { protected override void Draw(System.Drawing.Graphics g) { } }
}
