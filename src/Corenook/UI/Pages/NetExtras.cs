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
                    Icon = Icons.Globe, IconColor = s == best ? Theme.Good : (Color?)null, Title = s.Name, Sub = s.Note + (s.IsProvider || App.View < 2 ? "" : " · " + s.Primary + ", " + s.Secondary),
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
            Chart.Data = valid.Skip(Math.Max(0, valid.Count - 15)).ToList(); Chart.Visible = valid.Count >= 2 && App.View > 0;
            Slow.SetRows((slowItems ?? new List<BootSlow>()).Take(App.View == 2 ? 10 : 5).Select(s => new ListRow { Icon = s.Kind == "Dienst" ? (Action<Graphics, RectangleF, Color>)Icons.Gear : s.Kind == "Treiber" ? Icons.Chip : Icons.Package, Title = s.Name, Sub = s.Kind + " · " + s.Count + "× aufgefallen", Value = "+" + Sec(s.AvgMs), ValueSub = "pro Start" }));
            Slow.Visible = slowItems != null && slowItems.Count > 0 && App.View > 0;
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
