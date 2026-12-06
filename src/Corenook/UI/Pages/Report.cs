using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Corenook.Core;
using Corenook.Recording;
using Corenook.Sensors;

namespace Corenook.UI.Pages
{
    public enum ReportMode { Running, Finished, History }

    /// <summary>Bericht eines Langzeittests: Kopf, Kennzahlen, Bewertung, Diagramme.</summary>
    public class ReportView : TControl, IArrange
    {
        public TestSession Session { get; private set; }
        public ReportMode Mode { get; private set; }
        public event Action Back, NewTest, Deleted;

        readonly HeaderCard header = new HeaderCard();
        readonly StatTile[] tiles = Metrics.Temps.Select(m => new StatTile(Metrics.Short(m), m)).ToArray();
        readonly VerdictCard verdict = new VerdictCard();
        readonly LineChart temps = new LineChart("Temperaturen", "Über den gesamten Test") { ThresholdMetric = Metric.CpuTemp };
        readonly LineChart loads = new LineChart("Auslastung", "Gleiche Zeitachse – zeigt, was die Wärme ausgelöst hat") { Percent = true };
        readonly HeatShareCard shares = new HeatShareCard();
        readonly HistogramCard histo = new HistogramCard();
        readonly TButton backBtn = new TButton("Zurück zum Verlauf", ButtonKind.Ghost) { FontSize = 13.5f, Icon = Icons.Back };
        readonly TimelineCard timeline = new TimelineCard();
        readonly ListCard events = new ListCard("Auffälligkeiten", "Klicke auf einen Eintrag, um auf der Zeitachse dorthin zu springen") { RowH = 66, ValueWidth = 90 };
        readonly BenchResultCard bench = new BenchResultCard();
        readonly BenchShareCard share = new BenchShareCard();
        readonly StatsTableCard stats = new StatsTableCard();
        int lastEventCount = -1;
        public override Color SurfaceColor => Theme.Bg;

        public ReportView()
        {
            foreach (var m in Metrics.Temps) temps.Series.Add(new SeriesDef(m));
            loads.Series.Add(new SeriesDef(Metric.CpuLoad)); loads.Series.Add(new SeriesDef(Metric.GpuLoad));
            temps.FixedStart = loads.FixedStart = () => Session.Start;
            temps.FixedEnd = loads.FixedEnd = () => Mode == ReportMode.Running && Session.PlannedMinutes > 0 ? Session.PlannedEnd : (Session.End > Session.Start.AddSeconds(30) ? Session.End : Session.Start.AddSeconds(30));
            temps.EmptyText = loads.EmptyText = "Die ersten Messwerte kommen gleich …";
            Controls.AddRange(new Control[] { backBtn, header, verdict, temps, loads, shares, histo, timeline, events, bench, share, stats });
            Controls.AddRange(tiles);
            backBtn.Click += (s, e) => Back?.Invoke();
            header.Action += OnHeaderAction;
        }

        public void Show(TestSession s, ReportMode mode)
        {
            Session = s; Mode = mode;
            s.EnsureLoaded();
            header.Set(s, mode);
            backBtn.Visible = mode == ReportMode.History;
            temps.Data = loads.Data = s;
            shares.Session = histo.Session = s;
            timeline.SetSession(s); stats.Set(s);
            if (s.IsBenchmark && mode != ReportMode.Running) { bench.Set(s); share.Set(s); }
            lastEventCount = -1;
            RefreshData();
        }

        public void RefreshData()
        {
            if (Session == null) return;
            var s = Session;
            for (int i = 0; i < tiles.Length; i++)
            {
                var st = s.GetStat(tiles[i].Metric);
                tiles[i].Max = st.Has ? st.Max : float.NaN; tiles[i].Avg = st.Has ? st.Avg : float.NaN;
                tiles[i].HasAbove = true; tiles[i].Above = s.TimeAbove(tiles[i].Metric, Metrics.Warn(tiles[i].Metric));
            }
            verdict.Verdict = s.Count > 0 ? s.GetVerdict() : null;
            verdict.Running = Mode == ReportMode.Running;
            if (Mode == ReportMode.Running) timeline.DataAdded();
            if (s.Events.Count != lastEventCount)
            {
                lastEventCount = s.Events.Count;
                events.SetRows(s.Events.OrderBy(e => e.Time).Select(e => new ListRow
                {
                    Icon = e.Severity == Severity.Info ? (Action<Graphics, RectangleF, Color>)Icons.Info : Icons.Warning,
                    IconColor = e.Severity == Severity.Critical ? Theme.Critical : e.Severity == Severity.Warning ? Theme.Serious : Theme.Accent,
                    Title = e.Title, Sub = e.Text, Value = e.Time.ToString("HH:mm:ss"), ValueSub = e.Time.Date != s.Start.Date ? e.Time.ToString("d. MMM", AppInfo.De) : "",
                    Click = () => { timeline.JumpTo(e.Time); var sh = Parent as ScrollHost; sh?.ScrollTo(Math.Max(0, timeline.Top - (int)S(20))); },
                }));
                events.EmptyText = Mode == ReportMode.Running ? "Bisher nichts Auffälliges – Corenook warnt dich, falls etwas passiert." : "Nichts Auffälliges – alles lief normal.";
                if (Parent is ScrollHost host) host.Relayout();
            }
            foreach (Control c in Controls) c.Invalidate();
        }

        void OnHeaderAction(string a)
        {
            switch (a)
            {
                case "stop":
                    if (TDialog.Ask(App.Main, "Langzeittest beenden?", "Die bisherigen Messwerte bleiben gespeichert und du siehst sofort den Bericht.", "Test beenden", "Weiterlaufen lassen", true) == DialogResult.OK)
                        App.Main.StopTest();
                    break;
                case "hide": App.Main.HideToTray(); break;
                case "new": NewTest?.Invoke(); break;
                case "folder": Paths.Open(Session.Dir); break;
                case "csv": Paths.Open(Path.Combine(Session.Dir, "messwerte.csv")); break;
                case "pdf": ExportPdf(); break;
                case "delete":
                    if (TDialog.Ask(App.Main, "Langzeittest löschen?", "Der Test vom " + Fmt.Date(Session.Start) + " wird mit allen Messwerten gelöscht.", "Löschen", "Abbrechen", true) == DialogResult.OK)
                    {
                        try { Directory.Delete(Session.Dir, true); } catch (Exception ex) { Log.Write("Löschen fehlgeschlagen: " + ex.Message); }
                        Deleted?.Invoke();
                    }
                    break;
            }
        }

        /// <summary>Speichert den Bericht als PDF (helles Design, A4).</summary>
        public void ExportPdf()
        {
            if (Session == null) return;
            var kind = Session.IsBenchmark ? "Benchmark" : "Langzeittest";
            string path = Environment.GetEnvironmentVariable("CORENOOK_PDF_OUT");
            bool open = string.IsNullOrEmpty(path);
            if (open)
                using (var d = new SaveFileDialog { Filter = "PDF-Dokument (*.pdf)|*.pdf", Title = "Bericht als PDF speichern", FileName = "Corenook-" + kind + "-" + Session.Start.ToString("yyyy-MM-dd_HH-mm") + ".pdf",
                    InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) })
                {
                    if (d.ShowDialog(FindForm()) != DialogResult.OK) return;
                    path = d.FileName;
                }
            var title = kind + " vom " + Session.Start.ToString("d. MMMM yyyy, HH:mm", AppInfo.De) + " Uhr";
            var sub = "Dauer " + Fmt.Duration(Session.End - Session.Start) + "  |  " + Session.Count.ToString("#,0", AppInfo.De) + " Messwerte  |  " +
                      string.Join("  |  ", new[] { Session.CpuName, Session.GpuName }.Where(x => !string.IsNullOrEmpty(x)));
            var old = Cursor.Current; Cursor.Current = Cursors.WaitCursor;
            try
            {
                int pages = PdfExport.Export(this, path, title, sub, new Control[] { backBtn, header }, new Control[0]);
                Log.Write("PDF erstellt: " + path + " (" + pages + " Seiten)");
                if (open) Paths.Open(path);
            }
            catch (Exception ex)
            {
                Log.Write("PDF-Export: " + ex);
                TDialog.Ask(App.Main, "PDF konnte nicht erstellt werden", ex.Message, "OK", null);
            }
            finally { Cursor.Current = old; (Parent as ScrollHost)?.Relayout(); }
        }

        public int Arrange(int width)
        {
            int pad = (int)S(20), gap = (int)S(12);
            int w = width - 2 * pad - (int)S(6), x = pad, y = pad;
            int view = App.View;
            bool isBench = Session != null && Session.IsBenchmark && Mode != ReportMode.Running;
            if (backBtn.Visible) { backBtn.SetBounds(x, y - (int)S(6), backBtn.PreferredWidth() + (int)S(8), (int)S(36)); y += (int)S(36); }
            header.SetBounds(x, y, w, (int)S(Mode == ReportMode.Running ? 172 : 136)); y += header.Height + gap;
            void Put(Control c, int h) { c.Visible = true; c.SetBounds(x, y, w, h); c.PerformLayout(); y += h + gap; }
            foreach (Control c in new Control[] { verdict, temps, loads, shares, histo, timeline, events, bench, share, stats }) c.Visible = false;
            foreach (var t in tiles) t.Visible = true;
            int tw = (w - 3 * gap) / 4;
            if (view == 0)
            {
                Put(verdict, (int)S(104));
                if (isBench) { Put(bench, bench.MeasureHeight(w)); if (share.Available) { share.Visible = true; Put(share, share.MeasureHeight(w)); } }
                for (int i = 0; i < 4; i++) tiles[i].SetBounds(x + i * (tw + gap), y, i == 3 ? w - 3 * (tw + gap) : tw, (int)S(150));
                y += (int)S(150) + gap;
                Put(temps, (int)S(340));
                Put(events, events.MeasureHeight(w));
                return y + pad;
            }
            for (int i = 0; i < 4; i++) tiles[i].SetBounds(x + i * (tw + gap), y, i == 3 ? w - 3 * (tw + gap) : tw, (int)S(150));
            y += (int)S(150) + gap;
            Put(verdict, (int)S(104));
            if (isBench) { Put(bench, bench.MeasureHeight(w)); if (share.Available) { share.Visible = true; Put(share, share.MeasureHeight(w)); } }
            Put(timeline, timeline.MeasureHeight(w));
            Put(events, events.MeasureHeight(w));
            int hw = (w - gap) / 2;
            shares.Visible = histo.Visible = true;
            shares.SetBounds(x, y, hw, (int)S(290));
            histo.SetBounds(x + hw + gap, y, w - hw - gap, (int)S(290));
            y += (int)S(290) + gap;
            if (view == 1) Put(stats, stats.MeasureHeight(w));
            return y + pad;
        }

        class VerdictCard : Card
        {
            public Verdict Verdict; public bool Running;
            protected override void Draw(Graphics g)
            {
                var r = CardRect; float p = S(Pad);
                var ir = new RectangleF(r.X + p, r.Y + (r.Height - S(52)) / 2, S(52), S(52));
                if (Verdict == null)
                {
                    Theme.FillRound(g, ir, S(16), Theme.AccentSoft);
                    Icons.Clock(g, RectangleF.Inflate(ir, -S(12), -S(12)), Theme.AccentText);
                    Theme.DrawText(g, "Bewertung folgt", Theme.Font(17, true), Theme.Text, new RectangleF(ir.Right + S(16), ir.Y, r.Width - S(120), S(26)));
                    Theme.DrawText(g, "Sobald genug Messwerte da sind, siehst du hier, wie dein PC abschneidet.", Theme.Font(13.5f), Theme.Text2, new RectangleF(ir.Right + S(16), ir.Y + S(28), r.Width - S(120), S(22)));
                    return;
                }
                var col = Palette.Heat(Verdict.Level);
                Theme.FillRound(g, ir, S(16), Theme.Alpha(col, 34));
                var ic = RectangleF.Inflate(ir, -S(12), -S(12));
                if (Verdict.Level <= Heat.Warm) Icons.Check(g, ic, Theme.Mix(col, Color.Black, 0.3f), 2.4f); else Icons.Warning(g, ic, Theme.Mix(col, Color.Black, 0.3f));
                float tx = ir.Right + S(16);
                var title = (Running ? "Bisher: " : "") + Verdict.Title;
                var tf = Theme.Font(17, true); var ts = Theme.Measure(g, title, tf);
                Theme.DrawText(g, title, tf, Theme.Text, new RectangleF(tx, ir.Y - S(2), ts.Width + S(4), S(26)));
                Palette.StatusPill(g, tx + ts.Width + S(12), ir.Y + S(11), Verdict.Level, 12);
                Theme.Wrap(g, Verdict.Text, Theme.Font(13.5f), Theme.Text2, new RectangleF(tx, ir.Y + S(28), r.Right - tx - p, S(44)));
            }
        }

        /// <summary>Kopf mit Status, Zeit, Fortschritt und Aktionen.</summary>
        class HeaderCard : Card
        {
            public event Action<string> Action;
            TestSession s; ReportMode mode;
            readonly List<TButton> buttons = new List<TButton>();
            readonly TProgress progress = new TProgress();
            float pulse;
            readonly Timer timer = new Timer { Interval = 50 };
            public HeaderCard()
            {
                Controls.Add(progress);
                timer.Tick += (o, e) => { pulse = (pulse + 0.04f) % 1; if (mode == ReportMode.Running && s != null) { progress.Value = s.PlannedMinutes > 0 ? (float)Math.Min(1, (DateTime.Now - s.Start).TotalMinutes / s.PlannedMinutes) : -1; Invalidate(); } };
                timer.Start();
            }
            public void Set(TestSession session, ReportMode m)
            {
                s = session; mode = m;
                foreach (var b in buttons) { Controls.Remove(b); b.Dispose(); }
                buttons.Clear();
                void Add(string text, ButtonKind k, string action, Action<Graphics, RectangleF, Color> icon = null)
                {
                    var b = new TButton(text, k) { FontSize = 13.5f, Icon = icon };
                    b.Click += (o, e) => Action?.Invoke(action);
                    buttons.Add(b); Controls.Add(b);
                }
                if (m == ReportMode.Running) { Add("Im Hintergrund weiter", ButtonKind.Secondary, "hide"); Add("Test beenden", ButtonKind.Danger, "stop", Icons.Stop); }
                else if (m == ReportMode.Finished) { Add("Als PDF", ButtonKind.Secondary, "pdf", Icons.Pdf); Add("Ordner öffnen", ButtonKind.Secondary, "folder", Icons.Folder); Add("Neuer Test", ButtonKind.Primary, "new", Icons.Play); }
                else { Add("Löschen", ButtonKind.Danger, "delete", Icons.Trash); Add("Messwerte (CSV)", ButtonKind.Secondary, "csv", Icons.Download); Add("Als PDF", ButtonKind.Primary, "pdf", Icons.Pdf); }
                progress.Visible = m == ReportMode.Running;
                PerformLayout(); Invalidate();
            }
            protected override void OnLayout(LayoutEventArgs e)
            {
                base.OnLayout(e);
                var r = CardRect; float p = S(Pad);
                int bh = (int)S(40); float x = r.Right - p;
                for (int i = buttons.Count - 1; i >= 0; i--)
                {
                    int w = buttons[i].PreferredWidth() + (int)S(6);
                    x -= w; buttons[i].SetBounds((int)x, (int)(r.Y + p), w, bh); x -= S(8);
                }
                progress.SetBounds((int)(r.X + p), (int)(r.Bottom - p - S(14)), (int)(r.Width - 2 * p), (int)S(14));
            }
            protected override void Draw(Graphics g)
            {
                if (s == null) return;
                var r = CardRect; float p = S(Pad);
                float x = r.X + p, y = r.Y + p;
                string title = mode == ReportMode.Running ? "Langzeittest läuft" : s.EndReason == "Abgeschlossen" ? "Langzeittest abgeschlossen" : "Langzeittest beendet";
                if (s.IsBenchmark) title = mode == ReportMode.Running ? "Benchmark läuft" : "Benchmark";
                if (mode == ReportMode.History) title = s.Kind + " vom " + s.Start.ToString("d. MMMM yyyy", AppInfo.De);
                if (mode == ReportMode.Running)
                {
                    float d = S(10), cx = x + d / 2, cy = y + S(14);
                    float pr = d / 2 + S(8) * pulse;
                    using (var b = new SolidBrush(Theme.Alpha(Theme.Critical, (int)(110 * (1 - pulse))))) g.FillEllipse(b, cx - pr, cy - pr, pr * 2, pr * 2);
                    using (var b = new SolidBrush(Theme.Critical)) g.FillEllipse(b, cx - d / 2, cy - d / 2, d, d);
                    x += S(22);
                }
                float btnLeft = buttons.Count > 0 ? buttons[0].Left - S(16) : r.Right - p;
                Theme.DrawText(g, title, Theme.Font(21, true), Theme.Text, new RectangleF(x, y - S(2), btnLeft - x, S(32)));
                var end = mode == ReportMode.Running ? DateTime.Now : s.End;
                string sub = s.Start.ToString("ddd, d. MMM · HH:mm", AppInfo.De) + (mode == ReportMode.Running ? " Uhr gestartet" : " – " + s.End.ToString("HH:mm") + " Uhr")
                    + "  ·  Messung alle " + s.IntervalSec + " s  ·  " + s.Count.ToString("#,0", AppInfo.De) + " Messwerte";
                if (s.Simulated) sub += "  ·  Simulierte Demo-Daten";
                Theme.DrawText(g, sub, Theme.Font(13), Theme.Text2, new RectangleF(r.X + p, y + S(32), btnLeft - r.X - p, S(20)));
                // Dauer groß
                var el = end - s.Start;
                string big = mode == ReportMode.Running ? Fmt.Clock(el) : Fmt.Duration(el);
                var bf = Theme.Font(mode == ReportMode.Running ? 28 : 22, true);
                var bs = Theme.Measure(g, big, bf);
                float by = r.Bottom - p - (mode == ReportMode.Running ? S(58) : S(40));
                Theme.DrawText(g, big, bf, Theme.Text, r.X + p, by);
                string tail = mode == ReportMode.Running
                    ? (s.PlannedMinutes > 0 ? "von " + Fmt.Duration(TimeSpan.FromMinutes(s.PlannedMinutes)) + "  ·  noch " + Fmt.Duration(s.PlannedEnd - DateTime.Now) : "unbegrenzt – beende den Test, wann du willst")
                    : "Dauer" + (s.PlannedMinutes > 0 && s.EndReason != "Abgeschlossen" ? " (geplant: " + Fmt.Duration(TimeSpan.FromMinutes(s.PlannedMinutes)) + ")" : "");
                Theme.DrawText(g, tail, Theme.Font(13), Theme.Text2, r.X + p + bs.Width + S(10), by + bs.Height - S(22));
            }
            protected override void Dispose(bool disposing) { if (disposing) timer.Dispose(); base.Dispose(disposing); }
        }
    }

    // ======================= Langzeittest =======================
    public class LongTestPage : Page
    {
        readonly SetupView setup = new SetupView();
        readonly ScrollHost reportHost;
        readonly ReportView report = new ReportView();
        bool showReport;

        public LongTestPage()
        {
            reportHost = new ScrollHost(report) { Dock = DockStyle.Fill, Visible = false };
            setup.Dock = DockStyle.Fill;
            Controls.Add(reportHost); Controls.Add(setup);
            report.NewTest += () => { showReport = false; Apply(); };
            App.Recorder.Sampled += () => { if (showReport && Visible && report.Mode == ReportMode.Running) report.RefreshData(); };
        }

        public void OnRecorderChanged()
        {
            if (App.Recorder.Running) { report.Show(App.Recorder.Session, ReportMode.Running); showReport = true; }
            else if (App.Recorder.Session != null) { report.Show(App.Recorder.Session, ReportMode.Finished); showReport = true; }
            Apply();
        }
        void Apply()
        {
            reportHost.Visible = showReport; setup.Visible = !showReport;
            if (showReport) reportHost.Relayout(); else setup.Refresh2();
        }
        public override void OnShown() { Apply(); }
        public override void OnData() { if (showReport) report.Invalidate(true); }

        class SetupView : Page
        {
            static readonly int[] Durations = { 30, 60, 120, 240, 480, 0 };
            static readonly int[] Intervals = { 1, 2, 5, 10 };
            readonly ChipGroup duration = new ChipGroup("30 Min.", "1 Std.", "2 Std.", "4 Std.", "8 Std.", "Unbegrenzt");
            readonly ChipGroup interval = new ChipGroup("1 s", "2 s", "5 s", "10 s");
            readonly Toggle alerts, minimize;
            readonly TButton start = new TButton("Langzeittest starten") { FontSize = 15, Icon = Icons.Play, Radius = 12 };
            readonly TButton last = new TButton("Letzte Berichte ansehen", ButtonKind.Link) { FontSize = 13.5f, BgOverride = Theme.Bg };
            public override Color SurfaceColor => Theme.Surface;
            public SetupView()
            {
                var s = Settings.Current;
                duration.Selected = Math.Max(0, Array.IndexOf(Durations, s.TestDurationMin));
                interval.Selected = Math.Max(0, Array.IndexOf(Intervals, s.TestIntervalSec));
                alerts = new Toggle("Bei Überhitzung benachrichtigen", "Hinweis im Infobereich, wenn etwas zu heiß wird", s.AlertsEnabled);
                minimize = new Toggle("Fenster nach dem Start ausblenden", "Corenook läuft im Infobereich weiter, du arbeitest ganz normal", s.TestMinimizeToTray);
                Controls.AddRange(new Control[] { duration, interval, alerts, minimize, start, last });
                duration.SelectedChanged += i => { s.TestDurationMin = Durations[i]; s.Save(); Invalidate(); };
                interval.SelectedChanged += i => { s.TestIntervalSec = Intervals[i]; s.Save(); Invalidate(); };
                alerts.CheckedChanged += v => { s.AlertsEnabled = v; s.Save(); };
                minimize.CheckedChanged += v => { s.TestMinimizeToTray = v; s.Save(); };
                start.Click += (o, e) => App.Main.StartTest(Durations[duration.Selected], Intervals[interval.Selected]);
                last.Click += (o, e) => App.Main.ShowPage(Nav.History);
            }
            public void Refresh2() { last.Visible = Directory.Exists(Paths.TestsDir) && Directory.GetDirectories(Paths.TestsDir).Length > 0; PerformLayout(); Invalidate(); }

            RectangleF CardR { get { float w = Math.Min(Width - S(48), S(760)); float h = S(560); return new RectangleF((Width - w) / 2, Math.Max(S(16), (Height - h) / 2), w, h); } }

            protected override void OnLayout(LayoutEventArgs e)
            {
                base.OnLayout(e);
                var r = CardR; float p = S(36);
                float x = r.X + p, w = r.Width - 2 * p;
                float y = r.Y + S(150);
                duration.SetBounds((int)x, (int)(y + S(26)), (int)w, (int)S(42));
                y += S(84);
                interval.SetBounds((int)x, (int)(y + S(26)), (int)Math.Min(w, S(320)), (int)S(42));
                y += S(90);
                alerts.SetBounds((int)x, (int)y, (int)w, (int)S(52)); y += S(56);
                minimize.SetBounds((int)x, (int)y, (int)w, (int)S(52));
                int bw = (int)S(270), bh = (int)S(50);
                start.SetBounds((int)(r.X + (r.Width - bw) / 2), (int)(r.Bottom - S(30) - bh), bw, bh);
                int lw = last.PreferredWidth();
                last.SetBounds((int)(r.X + (r.Width - lw) / 2), (int)(r.Bottom + S(14)), lw, (int)S(28));
            }
            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics; Theme.Prepare(g); g.Clear(Theme.Bg);
                var r = CardR; float p = S(36);
                Theme.Card(g, r, S(22));
                // Kopf
                var ir = new RectangleF(r.X + p, r.Y + p, S(56), S(56));
                Theme.Glow(g, ir, Theme.Accent, 40);
                using (var b = Theme.AccentBrush(ir)) using (var path = Theme.Round(ir, S(16))) g.FillPath(b, path);
                Icons.Chart(g, RectangleF.Inflate(ir, -S(13), -S(13)), Color.White);
                float tx = ir.Right + S(18);
                Theme.DrawText(g, "Langzeittest", Theme.Font(24, true), Theme.Text, new RectangleF(tx, ir.Y - S(4), r.Right - tx - p, S(34)));
                Theme.Wrap(g, "Nutze deinen PC ganz normal weiter – Corenook zeichnet im Hintergrund alle Temperaturen auf und zeigt dir danach genau, wie warm es wurde.", Theme.Font(14), Theme.Text2, new RectangleF(tx, ir.Y + S(32), r.Right - tx - p, S(60)));
                float y = r.Y + S(150);
                Theme.DrawText(g, "Dauer", Theme.Font(13.5f, true), Theme.Text, new RectangleF(r.X + p, y, S(200), S(20)));
                y += S(84);
                Theme.DrawText(g, "Messintervall", Theme.Font(13.5f, true), Theme.Text, new RectangleF(r.X + p, y, S(200), S(20)));
                // Hinweis zur Datenmenge
                var iv = Intervals[interval.Selected]; var dm = Durations[duration.Selected];
                string hint = dm > 0 ? "≈ " + (dm * 60 / iv).ToString("#,0", AppInfo.De) + " Messwerte" : "≈ " + (3600 / iv).ToString("#,0", AppInfo.De) + " Messwerte pro Stunde";
                Theme.DrawText(g, hint, Theme.Font(12.5f), Theme.Text3, new RectangleF(interval.Right + S(16), interval.Top, S(260), interval.Height));
                using (var pen = new Pen(Theme.Grid)) g.DrawLine(pen, r.X + p, y + S(80), r.Right - p, y + S(80));
            }
        }
    }

    // ======================= Verlauf =======================
    public class HistoryPage : Page
    {
        readonly ScrollHost listHost, reportHost;
        readonly ListBody body = new ListBody();
        readonly ReportView report = new ReportView();
        public HistoryPage()
        {
            listHost = new ScrollHost(body) { Dock = DockStyle.Fill };
            reportHost = new ScrollHost(report) { Dock = DockStyle.Fill, Visible = false };
            Controls.Add(reportHost); Controls.Add(listHost);
            body.Open += s => { report.Show(s, ReportMode.History); reportHost.ScrollTo(0); listHost.Visible = false; reportHost.Visible = true; reportHost.Relayout(); };
            report.Back += () => { reportHost.Visible = false; listHost.Visible = true; Reload(); };
            report.Deleted += () => { reportHost.Visible = false; listHost.Visible = true; Reload(); };
        }
        public void Reload() { body.Load(); listHost.Relayout(); }
        public override void OnShown() { if (listHost.Visible) Reload(); else reportHost.Relayout(); }

        class ListBody : TControl, IArrange
        {
            public event Action<TestSession> Open;
            List<TestSession> items = new List<TestSession>();
            readonly List<Row> rows = new List<Row>();
            readonly TButton folder = new TButton("Ordner öffnen", ButtonKind.Secondary) { FontSize = 13, Icon = Icons.Folder };
            readonly TButton first = new TButton("Ersten Langzeittest starten") { FontSize = 14, Icon = Icons.Play };
            public override Color SurfaceColor => Theme.Bg;
            public ListBody()
            {
                Controls.Add(folder); Controls.Add(first);
                folder.Click += (s, e) => Paths.Open(Paths.TestsDir);
                first.Click += (s, e) => App.Main.ShowPage(Nav.LongTest);
            }
            public void Load()
            {
                items = TestSession.All().Where(s => !(App.Recorder.Running && App.Recorder.Session?.Dir == s.Dir)).ToList();
                foreach (var r in rows) { Controls.Remove(r); r.Dispose(); }
                rows.Clear();
                foreach (var s in items) { var r = new Row(s); r.Click += (o, e) => Open?.Invoke(s); rows.Add(r); Controls.Add(r); }
                first.Visible = items.Count == 0;
                Invalidate();
            }
            public int Arrange(int width)
            {
                int pad = (int)S(20);
                int w = Math.Min(width - 2 * pad - (int)S(6), (int)S(980)); int x = (width - w) / 2;
                int fw = folder.PreferredWidth();
                folder.SetBounds(x + w - fw, pad + (int)S(8), fw, (int)S(38));
                int y = pad + (int)S(76);
                foreach (var r in rows) { r.SetBounds(x, y, w, (int)S(96)); y += (int)S(104); }
                if (items.Count == 0) { int bw = first.PreferredWidth() + (int)S(20); first.SetBounds((width - bw) / 2, y + (int)S(250), bw, (int)S(46)); y += (int)S(320); }
                return y + pad;
            }
            protected override void Draw(Graphics g)
            {
                int pad = (int)S(20);
                int w = Math.Min(Width - 2 * pad - (int)S(6), (int)S(980)); int x = (Width - w) / 2;
                Theme.DrawText(g, "Verlauf", Theme.Font(24, true), Theme.Text, new RectangleF(x + S(4), pad, w, S(36)));
                Theme.DrawText(g, items.Count == 0 ? "Hier erscheinen deine Langzeittests und Benchmarks" : items.Count + (items.Count == 1 ? " Aufzeichnung" : " Aufzeichnungen") + " auf diesem PC (Langzeittests und Benchmarks)", Theme.Font(13.5f), Theme.Text2, new RectangleF(x + S(4), pad + S(36), w, S(22)));
                if (items.Count == 0)
                {
                    float y = pad + S(110);
                    var lr = new RectangleF((Width - S(96)) / 2, y, S(96), S(96));
                    Theme.Glow(g, lr, Theme.Accent, 50);
                    g.DrawImage(Theme.Logo, lr);
                    Theme.DrawText(g, "Noch keine Langzeittests", Theme.Font(19, true), Theme.Text, new RectangleF(0, y + S(116), Width, S(28)), StringAlignment.Center);
                    Theme.DrawText(g, "Starte einen Test und nutze deinen PC ganz normal – der Bericht landet automatisch hier.", Theme.Font(14), Theme.Text2, new RectangleF(0, y + S(150), Width, S(24)), StringAlignment.Center);
                }
            }

            class Row : Card
            {
                readonly TestSession s;
                public Row(TestSession s) { this.s = s; Cursor = Cursors.Hand; Pad = 18; }
                protected override void OnPaint(PaintEventArgs e)
                {
                    var g = e.Graphics; Theme.Prepare(g);
                    g.Clear(Theme.Bg);
                    var r = CardRect;
                    Theme.Card(g, r, S(18));
                    if (Hover) Theme.StrokeRound(g, r, S(18), Theme.Accent, S(1.5f));
                    float p = S(Pad);
                    var ir = new RectangleF(r.X + p, r.Y + (r.Height - S(48)) / 2, S(48), S(48));
                    Theme.FillRound(g, ir, S(14), Theme.AccentSoft);
                    if (s.IsBenchmark) Icons.Speed(g, RectangleF.Inflate(ir, -S(11), -S(11)), Theme.AccentText);
                    else Icons.Chart(g, RectangleF.Inflate(ir, -S(11), -S(11)), Theme.AccentText);
                    float x = ir.Right + S(16);
                    Theme.DrawText(g, (s.IsBenchmark ? "Benchmark · " : "") + Fmt.Date(s.Start) + " Uhr", Theme.Font(15.5f, true), Theme.Text, new RectangleF(x, r.Y + S(18), S(360), S(24)));
                    string sub = Fmt.Duration(s.End - s.Start) + "  ·  " + s.SummarySamples.ToString("#,0", AppInfo.De) + " Messwerte" + (s.Simulated ? "  ·  Simuliert" : "") + (s.EndReason == "Abgeschlossen" ? "" : "  ·  " + s.EndReason);
                    Theme.DrawText(g, sub, Theme.Font(13), Theme.Text2, new RectangleF(x, r.Y + S(46), S(420), S(20)));
                    // Spitzenwerte
                    float cx = r.Right - p - S(30);
                    foreach (var m in Enumerable.Reverse(Metrics.Temps))
                    {
                        var v = s.SummaryMax[(int)m];
                        if (float.IsNaN(v)) continue;
                        float cw = S(104);
                        cx -= cw;
                        if (cx < x + S(380)) break;
                        var h = HeatScale.Classify(m, v);
                        Theme.DrawText(g, Metrics.Short(m) + " max.", Theme.Font(12), Theme.Text3, new RectangleF(cx, r.Y + S(18), cw, S(18)));
                        using (var b = new SolidBrush(Palette.Heat(h))) g.FillEllipse(b, cx, r.Y + S(46), S(9), S(9));
                        Theme.DrawText(g, Fmt.Temp(v), Theme.Font(15, true), Theme.Text, new RectangleF(cx + S(14), r.Y + S(38), cw - S(14), S(24)));
                    }
                    Icons.Chevron(g, new RectangleF(r.Right - p - S(22), r.Y + (r.Height - S(22)) / 2, S(22), S(22)), Hover ? Theme.AccentText : Theme.Text3);
                }
            }
        }
    }
}
