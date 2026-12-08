using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Corenook.Core;
using Corenook.Sensors;
using Corenook.Tools;

namespace Corenook.UI.Pages
{
    /// <summary>Werkzeuge: Prozess-Erklärer, „Datei in Benutzung“, Handy-Ansicht.</summary>
    public partial class ToolsPage : StackPage
    {
        readonly ChipGroup tabs = (AppInfo.IsWindows || App.Hub.IsDemo) ? new ChipGroup("Prozesse", "Datei in Benutzung", "Handy-Ansicht", "Standby", "Rechtsklick-Menü", "PC verkaufen") : new ChipGroup("Prozesse", "Datei in Benutzung", "Handy-Ansicht");
        int tab;

        // ---- Prozesse ----
        readonly ActionCard pHead = new ActionCard { Heading = "Was läuft auf meinem PC?", Icon = Icons.Info };
        readonly TTextBox pSearch = new TTextBox { Placeholder = "Prozess suchen …" };
        readonly ChipGroup pFilter = new ChipGroup("Alle", "Ohne Windows", "Auffällige");
        readonly ListCard pList = new ListCard("Laufende Programme", "Gleichnamige Prozesse sind zusammengefasst · Fahre über einen Eintrag und klicke auf „i“") { RowH = 62, ValueWidth = 110, EmptyText = "Wird gelesen …" };
        List<ProcGroup> procs; bool pBusy;

        // ---- Datei in Benutzung ----
        readonly ActionCard lHead = new ActionCard { Heading = "Datei lässt sich nicht löschen?", Icon = Icons.Lock };
        readonly TTextBox lPath = new TTextBox { Placeholder = @"Pfad, z. B. C:\Users\…\Dokument.docx" };
        readonly ListCard lList = new ListCard("Programme, die darauf zugreifen") { RowH = 60, ValueWidth = 90, Visible = false };
        readonly TButton lCheck;

        // ---- Handy ----
        readonly ActionCard hHead = new ActionCard { Heading = "Temperaturen auf dem Handy", Icon = Icons.Phone };
        readonly QrCard qr = new QrCard { Visible = false };
        readonly TButton hToggle;

        public ToolsPage() : base("Werkzeuge", AppInfo.IsWindows || App.Hub.IsDemo ? "Prozesse verstehen, gesperrte Dateien freigeben, Standby-Probleme finden, Rechtsklick-Menü aufräumen, PC verkaufen" : "Prozesse verstehen, gesperrte Dateien freigeben, Werte aufs Handy holen")
        {
            Body.SetTopBar(tabs);
            tabs.SelectedChanged += i => { tab = i; ShowTab(); };

            pHead.Text2 = "Corenook erklärt die laufenden Prozesse: was sie tun, woher sie kommen und ob sie digital signiert sind. Unsignierte Programme aus Temp- oder Download-Ordnern werden als auffällig markiert.";
            var bar = new HRow { MinCellWidth = 10 }; bar.Add(pSearch, 1.3f); bar.Add(pFilter, 1f);
            pHead.SetExtra(bar, 40);
            pHead.AddButton("Aktualisieren", ButtonKind.Secondary, Icons.Refresh).Click += (s, e) => LoadProcs();
            pSearch.Box.TextChanged += (s, e) => FillProcs();
            pFilter.SelectedChanged += i => FillProcs();
            Body.Add(pHead); Body.Add(pList);

            lHead.Text2 = "„Die Datei ist in einem anderen Programm geöffnet“? Corenook findet heraus, welches Programm die Datei oder einen Ordner festhält – und kann es beenden. Du kannst eine Datei auch einfach hierher ziehen.";
            lHead.SetExtra(lPath, 40);
            lCheck = lHead.AddButton("Prüfen", ButtonKind.Primary, Icons.Lock);
            lHead.AddButton("Datei wählen", ButtonKind.Secondary).Click += (s, e) => { using (var d = new OpenFileDialog { CheckFileExists = true }) if (d.ShowDialog(App.Main) == DialogResult.OK) { lPath.Box.Text = d.FileName; CheckLocks(); } };
            lHead.AddButton("Ordner wählen", ButtonKind.Secondary).Click += (s, e) => { using (var d = new FolderBrowserDialog()) if (d.ShowDialog(App.Main) == DialogResult.OK) { lPath.Box.Text = d.SelectedPath; CheckLocks(); } };
            lCheck.Click += (s, e) => CheckLocks();
            lPath.Box.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; CheckLocks(); } };
            lHead.AllowDrop = true;
            lHead.DragEnter += (s, e) => { if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy; };
            lHead.DragDrop += (s, e) => { if (e.Data.GetData(DataFormats.FileDrop) is string[] f && f.Length > 0) { lPath.Box.Text = f[0]; CheckLocks(); } };
            Body.Add(lHead); Body.Add(lList);

            hHead.Text2 = "Schalte die Handy-Ansicht ein und scanne den QR-Code mit der Handy-Kamera. Dann siehst du CPU- und GPU-Temperatur live auf dem Handy – praktisch beim Spielen im Vollbild. Funktioniert nur im selben WLAN/Heimnetz; die Adresse enthält einen geheimen Schlüssel.";
            hToggle = hHead.AddButton("Einschalten", ButtonKind.Primary, Icons.Phone);
            hToggle.Click += (s, e) => TogglePhone();
            Body.Add(hHead); Body.Add(qr);
            if (AppInfo.IsWindows || App.Hub.IsDemo) { BuildStandby(); BuildMenu(); BuildSell(); }
            ShowTab();
        }

        void ShowTab()
        {
            pHead.Visible = pList.Visible = tab == 0;
            lHead.Visible = tab == 1; lList.Visible = tab == 1 && lList.Rows.Count > 0;
            hHead.Visible = tab == 2; qr.Visible = tab == 2 && PhoneServer.Current?.Running == true;
            if (tab == 0 && procs == null) LoadProcs();
            ShowExtraTabs();
            UpdatePhoneUi();
            Relayout();
        }

        // ================= Prozesse =================
        async void LoadProcs()
        {
            if (pBusy) return; pBusy = true;
            pHead.Progress.Visible = true; pHead.Progress.Value = -1; pHead.ProgressText = "Prozesse und Signaturen werden geprüft …"; pHead.Refresh2();
            var res = await Task.Run(() => { try { return ProcExplain.List(); } catch (Exception ex) { Log.Write("Prozesse: " + ex); return new List<ProcGroup>(); } });
            procs = res; pBusy = false; pHead.Progress.Visible = false; pHead.ProgressText = null;
            int sus = res.Count(p => p.Trust == ProcTrust.Suspicious);
            pHead.Heading = res.Sum(p => p.Pids.Count) + " Prozesse laufen" + (sus > 0 ? " – " + sus + " auffällig" : "");
            pHead.IconColor = sus > 0 ? Theme.Warn : Color.Empty;
            pHead.Refresh2(); FillProcs();
        }

        static string TrustLabel(ProcTrust t) => t switch
        {
            ProcTrust.Windows => "Windows", ProcTrust.Known => "Bekannt", ProcTrust.Signed => "Signiert",
            ProcTrust.Unsigned => "Unsigniert", ProcTrust.Suspicious => "Prüfen", _ => "Geschützt"
        };
        static Color TrustColor(ProcTrust t) => t switch
        {
            ProcTrust.Windows => Theme.Accent, ProcTrust.Known => Theme.Good, ProcTrust.Signed => Theme.Good,
            ProcTrust.Unsigned => Theme.Text3, ProcTrust.Suspicious => Theme.Warn, _ => Theme.Text3
        };

        void FillProcs()
        {
            if (procs == null) return;
            string q = pSearch.Box.Text.Trim();
            IEnumerable<ProcGroup> list = procs;
            if (pFilter.Selected == 1) list = list.Where(p => p.Trust != ProcTrust.Windows);
            if (pFilter.Selected == 2) list = list.Where(p => p.Trust == ProcTrust.Suspicious || p.Trust == ProcTrust.Unsigned);
            if (q != "") list = list.Where(p => p.Name.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 || (p.Title ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 || (p.Path ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0);
            var all = list.OrderBy(p => p.Trust == ProcTrust.Suspicious ? 0 : 1).ThenByDescending(p => p.Memory).ToList();
            int max = App.Advanced ? 120 : 60;
            pList.SetRows(all.Take(max).Select(p =>
            {
                var row = new ListRow
                {
                    Icon = p.Trust == ProcTrust.Suspicious ? (Action<Graphics, RectangleF, Color>)Icons.Warning : p.Trust == ProcTrust.Windows ? Icons.Shield : Icons.Package,
                    IconColor = p.Trust == ProcTrust.Suspicious ? Theme.Warn : (Color?)null,
                    Title = p.Title + (p.Pids.Count > 1 ? "  ×" + p.Pids.Count : ""),
                    Sub = (p.Title != p.Name ? p.Name + ".exe · " : "") + (p.Publisher != null && p.Trust != ProcTrust.Windows ? p.Publisher : p.Path ?? "Pfad geschützt"),
                    Badge = TrustLabel(p.Trust), BadgeColor = TrustColor(p.Trust),
                    Value = Shell.Size(p.Memory), ValueSub = "Arbeitsspeicher",
                };
                var pp = p;
                row.Info = () => TDialog.Ask(App.Main, p.Title, (p.Explain ?? "") + "\n\nDatei: " + (p.Path ?? "nicht lesbar (geschützter Prozess)") + (p.Publisher != null ? "\nHerausgeber: " + p.Publisher : "") + "\nProzess-IDs: " + string.Join(", ", p.Pids.Take(12)) + (p.Pids.Count > 12 ? " …" : ""), "OK", null);
                if (p.Path != null && App.Advanced) row.Right.Add(Ui2.Btn("Ordner", () => Ui2.Explorer(pp.Path)));
                if (!p.System && !p.Name.Equals("Corenook", StringComparison.OrdinalIgnoreCase))
                    row.Right.Add(Ui2.Btn("Beenden", () => KillGroup(pp), ButtonKind.Secondary));
                return row;
            }));
            pList.Footer = all.Count > max ? (all.Count - max) + " weitere mit wenig Arbeitsspeicher – nutze die Suche." : "Windows-Kernprozesse lassen sich hier nicht beenden. Beenden heißt: ungespeicherte Daten des Programms gehen verloren.";
            Relayout();
        }

        void KillGroup(ProcGroup p)
        {
            if (TDialog.Ask(App.Main, p.Title + " beenden?", "Das Programm wird sofort geschlossen" + (p.Pids.Count > 1 ? " (alle " + p.Pids.Count + " Prozesse)" : "") + ". Ungespeicherte Daten gehen verloren.", "Beenden", "Abbrechen", true) != DialogResult.OK) return;
            var err = ProcExplain.Kill(p.Pids);
            if (err != null) TDialog.Ask(App.Main, "Nicht beendet", "Windows hat das Beenden verweigert: " + err, "OK", null);
            if (AppInfo.Fake) { procs.Remove(p); FillProcs(); } else LoadProcs();
        }

        // ================= Datei in Benutzung =================
        async void CheckLocks()
        {
            var path = lPath.Box.Text.Trim().Trim('"');
            if (path == "") { lPath.Error = true; lPath.Invalidate(); return; }
            lPath.Error = false; lCheck.Enabled = false;
            lHead.Progress.Visible = true; lHead.Progress.Value = -1; lHead.ProgressText = "Wird geprüft …"; lHead.Refresh2();
            string err = null;
            var res = await Task.Run(() => FileLocks.Find(path, out err));
            lCheck.Enabled = true; lHead.Progress.Visible = false; lHead.ProgressText = null;
            lList.Title = res.Count == 0 ? (err != null ? "Prüfung nicht möglich" : "Kein Programm greift darauf zu") : res.Count == 1 ? "1 Programm greift darauf zu" : res.Count + " Programme greifen darauf zu";
            lList.EmptyText = err ?? "Die Datei ist frei. Lässt sie sich trotzdem nicht löschen, fehlen eventuell Rechte oder sie ist schreibgeschützt.";
            lList.SetRows(res.Select(l =>
            {
                var row = new ListRow { Icon = l.Service ? (Action<Graphics, RectangleF, Color>)Icons.Gear : Icons.Package, Title = string.IsNullOrEmpty(l.App) ? l.Name : l.App, Sub = (l.Name != "" ? l.Name + ".exe · " : "") + (l.Service ? "Windows-Dienst" : l.Path ?? "Prozess " + l.Pid), Value = "PID " + l.Pid };
                var ll = l;
                row.Right.Add(Ui2.Btn("Beenden", () =>
                {
                    if (TDialog.Ask(App.Main, row.Title + " beenden?", "Ungespeicherte Daten in diesem Programm gehen verloren." + (ll.Service ? " Es ist ein Windows-Dienst – er startet meist von selbst neu." : ""), "Beenden", "Abbrechen", true) != DialogResult.OK) return;
                    var e2 = ProcExplain.Kill(new[] { ll.Pid }); if (e2 != null) TDialog.Ask(App.Main, "Nicht beendet", e2, "OK", null);
                    if (!AppInfo.Fake) CheckLocks(); else { lList.Rows.Remove(row); lList.SetRows(lList.Rows.ToList()); Relayout(); }
                }, ButtonKind.Danger));
                return row;
            }));
            lList.Visible = true; lHead.Refresh2(); Relayout();
        }

        // ================= Handy-Ansicht =================
        void TogglePhone()
        {
            var cur = PhoneServer.Current;
            if (cur?.Running == true) { cur.Stop(); App.Hub.Updated -= PushData; PhoneServer.Current = null; }
            else
            {
                var srv = new PhoneServer(); var err = srv.Start();
                if (err != null) { TDialog.Ask(App.Main, "Handy-Ansicht", err, "OK", null); return; }
                PhoneServer.Current = srv; App.Hub.Updated += PushData; PushData();
            }
            UpdatePhoneUi(); Relayout();
        }

        static void PushData()
        {
            var srv = PhoneServer.Current; if (srv == null) return;
            var row = App.Hub.Current; var inv = CultureInfo.InvariantCulture;
            string N(Metric m) { var v = row[(int)m]; return float.IsNaN(v) ? "null" : v.ToString("0.#", inv); }
            string S(string s) => "\"" + (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
            var sb = new StringBuilder("{");
            sb.Append("\"time\":").Append(S(DateTime.Now.ToString("HH:mm:ss"))).Append(',');
            sb.Append("\"cpu\":").Append(N(Metric.CpuTemp)).Append(",\"gpu\":").Append(N(Metric.GpuTemp)).Append(",\"board\":").Append(N(Metric.BoardTemp)).Append(",\"disk\":").Append(N(Metric.DiskTemp));
            sb.Append(",\"cpuLoad\":").Append(N(Metric.CpuLoad)).Append(",\"gpuLoad\":").Append(N(Metric.GpuLoad)).Append(",\"ram\":").Append(N(Metric.RamLoad)).Append(",\"fan\":").Append(N(Metric.Fan));
            sb.Append(",\"cpuPower\":").Append(N(Metric.CpuPower)).Append(",\"gpuPower\":").Append(N(Metric.GpuPower));
            sb.Append(",\"cpuWarn\":").Append(Metrics.Warn(Metric.CpuTemp).ToString("0", inv)).Append(",\"gpuWarn\":").Append(Metrics.Warn(Metric.GpuTemp).ToString("0", inv));
            sb.Append(",\"cpuName\":").Append(S(App.Hub.CpuName)).Append(",\"gpuName\":").Append(S(App.Hub.GpuName)).Append('}');
            srv.Json = sb.ToString();
        }

        void UpdatePhoneUi()
        {
            var srv = PhoneServer.Current; bool on = srv?.Running == true;
            hToggle.Text = on ? "Ausschalten" : "Einschalten"; hToggle.Kind = on ? ButtonKind.Secondary : ButtonKind.Primary;
            hHead.IconColor = on ? Theme.Good : Color.Empty;
            qr.Server = srv; qr.Visible = tab == 2 && on;
            hHead.Refresh2(); qr.Invalidate();
        }

        public override void OnData() { if (tab == 2 && qr.Visible) qr.Invalidate(); }
    }

    /// <summary>QR-Code mit Adresse und Verbindungsstatus.</summary>
    public class QrCard : Card, IFlow
    {
        PhoneServer server; Qr code;
        public PhoneServer Server { get => server; set { if (value != server) { server = value; code = value != null ? Qr.Encode(value.Address) : null; } } }
        public QrCard() : base("Mit dem Handy verbinden") { Pad = 22; }
        public int MeasureHeight(int width) => (int)S(320);
        protected override void Draw(Graphics g)
        {
            var c = Content; if (code == null) return;
            float box = Math.Min(c.Height, S(250)); var r = new RectangleF(c.X, c.Y + S(4), box, box);
            Theme.FillRound(g, r, S(12), Color.White);
            float m = S(14), cell = (box - 2 * m) / code.Size;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.None;
            using (var b = new SolidBrush(Color.Black))
                for (int y = 0; y < code.Size; y++) for (int x = 0; x < code.Size; x++) if (code[x, y]) g.FillRectangle(b, r.X + m + x * cell, r.Y + m + y * cell, cell + 0.6f, cell + 0.6f);
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            float tx = r.Right + S(28), tw = c.Right - tx;
            Theme.DrawText(g, "1. Handy ins selbe WLAN wie den PC", Theme.Font(13.5f), Theme.Text, new RectangleF(tx, c.Y + S(6), tw, S(22)));
            Theme.DrawText(g, "2. Kamera-App öffnen und den Code scannen", Theme.Font(13.5f), Theme.Text, new RectangleF(tx, c.Y + S(32), tw, S(22)));
            Theme.DrawText(g, "3. Seite öffnen – die Werte laufen live mit", Theme.Font(13.5f), Theme.Text, new RectangleF(tx, c.Y + S(58), tw, S(22)));
            Theme.DrawText(g, "Oder Adresse im Handy-Browser eingeben:", Theme.Font(12.5f), Theme.Text3, new RectangleF(tx, c.Y + S(100), tw, S(20)));
            Theme.DrawText(g, server.Address, Theme.Font(14, true), Theme.AccentText, new RectangleF(tx, c.Y + S(122), tw, S(24)));
            bool active = (DateTime.Now - server.LastClient).TotalSeconds < 5;
            using (var b = new SolidBrush(active ? Theme.Good : Theme.Text3)) g.FillEllipse(b, tx, c.Y + S(172), S(10), S(10));
            Theme.DrawText(g, active ? "Ein Handy ist verbunden" : server.Requests > 0 ? "Zuletzt verbunden um " + server.LastClient.ToString("HH:mm") + " Uhr" : "Warte auf das Handy …", Theme.Font(13, true), Theme.Text, new RectangleF(tx + S(18), c.Y + S(165), tw, S(22)));
            Theme.Paragraphs(g, "Die Handy-Ansicht zeigt nur Messwerte und nimmt keine Befehle an. Sie läuft weiter, auch wenn du die Seite wechselst – zum Beenden hier ausschalten.", Theme.Font(12), Theme.Text3, new RectangleF(tx, c.Y + S(200), tw, S(60)));
        }
    }
}
