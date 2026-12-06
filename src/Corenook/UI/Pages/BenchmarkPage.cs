using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Corenook.Bench;
using Corenook.Core;
using Corenook.Recording;
using Corenook.Sensors;

namespace Corenook.UI.Pages
{
    public class BenchmarkPage : Page
    {
        readonly StackBody setupBody = new StackBody("Benchmark", "Lastet alles nacheinander aus – zeigt, wie schnell dein PC ist und ob die Kühlung reicht");
        readonly ScrollHost setupHost, runHost, resultHost;
        readonly StackBody runBody = new StackBody("Benchmark läuft", "Bitte den PC währenddessen nicht benutzen – das verfälscht die Ergebnisse");
        readonly ReportView result = new ReportView();
        readonly ChipGroup mode = new ChipGroup("Schnell · ca. 5 Min.", "Gründlich · ca. 13 Min.");
        readonly Dictionary<PhaseKind, TCheck> checks = new Dictionary<PhaseKind, TCheck>();
        readonly ActionCard intro = new ActionCard { Heading = "So funktioniert der Benchmark", Icon = Icons.Speed };
        readonly ListCard phasesSetup = new ListCard("Ablauf") { RowH = 64 };
        readonly TextCard safety = new TextCard("Sicherheit", "Corenook überwacht die Temperaturen während des ganzen Tests. Wird Prozessor, Grafikkarte, Mainboard oder SSD 5 °C wärmer als deine Warnschwelle (" + Settings.Current.CpuWarn.ToString("0") + " / " + Settings.Current.GpuWarn.ToString("0") + " / " + Settings.Current.BoardWarn.ToString("0") + " / " + Settings.Current.DiskWarn.ToString("0") + " °C) oder bleibt " + HeatGuard.SoftSeconds + " Sekunden lang über der Warnschwelle, stoppt der Test automatisch. Laptops sollten am Netzteil hängen. Speichere offene Arbeit vorher – der PC wird einige Minuten voll ausgelastet.");
        readonly TButton start = new TButton("Benchmark starten") { FontSize = 15, Icon = Icons.Play, Radius = 12 };
        // Laufansicht
        readonly ActionCard now = new ActionCard { Heading = "", Icon = Icons.Speed };
        readonly ListCard phasesRun = new ListCard("Phasen") { RowH = 58, ValueWidth = 170 };
        readonly LineChart live = new LineChart("Temperaturen", "Seit Beginn des Benchmarks");
        readonly TButton cancel;
        readonly Timer tick = new Timer { Interval = 250 };
        bool showResult;

        public BenchmarkPage()
        {
            setupHost = new ScrollHost(setupBody) { Dock = DockStyle.Fill };
            runHost = new ScrollHost(runBody) { Dock = DockStyle.Fill, Visible = false };
            resultHost = new ScrollHost(result) { Dock = DockStyle.Fill, Visible = false };
            Controls.Add(resultHost); Controls.Add(runHost); Controls.Add(setupHost);
            setupBody.MaxW = runBody.MaxW = 980;

            intro.Text2 = "Corenook lastet Prozessor, Arbeitsspeicher und Grafikkarte nacheinander und am Ende gemeinsam voll aus. Dabei zeichnet es alle Temperaturen, Takte und Lüfter auf. Danach siehst du Punkte für jede Komponente und ob die Kühlung unter Dauerlast mithält.";
            intro.SetExtra(mode, 42);
            setupBody.Add(intro);
            foreach (var p in BenchmarkRunner.Plan(false).Where(p => p.Kind != PhaseKind.Cooldown)) checks[p.Kind] = new TCheck("", true);
            setupBody.Add(phasesSetup); setupBody.Add(safety);
            var fanCard = new ActionCard { Heading = "Lüftertest", Icon = Icons.Fan, IconFilled = false };
            fanCard.Text2 = "Stellt alle steuerbaren Lüfter 10 Sekunden lang auf 100 % und zeigt, ob jeder Lüfter hochdreht. Danach regelt wieder das System.";
            fanCard.AddButton("Lüftertest starten", ButtonKind.Secondary, Icons.Play).Click += (s, e) => FanTestDialog.Run(App.Main);
            setupBody.Add(fanCard);
            var startRow = new StartRow(start); setupBody.Add(startRow);
            mode.SelectedChanged += i => FillSetup();
            start.Click += (s, e) => Start();
            FillSetup();

            foreach (var m in Metrics.Temps) live.Series.Add(new SeriesDef(m));
            live.EmptyText = "Gleich geht's los …"; live.Height = (int)S(320);
            cancel = now.AddButton("Abbrechen", ButtonKind.Danger, Icons.Stop);
            cancel.Click += (s, e) => { if (TDialog.Ask(App.Main, "Benchmark abbrechen?", "Die bisherigen Ergebnisse werden gespeichert.", "Abbrechen", "Weiterlaufen lassen", true) == DialogResult.OK) App.Bench.Cancel(); };
            now.Progress.Visible = true;
            runBody.Add(now); runBody.Add(live); runBody.Add(phasesRun);

            App.Bench.Changed += OnBenchChanged;
            App.Bench.Finished += () => { showResult = true; result.Show(App.Bench.Session, ReportMode.Finished); Apply(); App.Main.History.Reload(); if (!App.Main.Visible) App.Main.Notify("Benchmark fertig", "Tippe hier, um das Ergebnis zu sehen.", Nav.Benchmark);
                var why = App.Bench.AbortReason;
                if (why != null && why.StartsWith("Sicherheitsabbruch"))
                {
                    if (App.Main.Visible) App.Main.BeginInvoke(new Action(() => TDialog.Ask(App.Main, "Benchmark gestoppt", why.Substring("Sicherheitsabbruch: ".Length) + ".\n\nCorenook hat den Test zum Schutz deines PCs beendet. Prüfe Lüfter und Luftzufuhr (Laptop auf eine harte, freie Fläche, Netzteil anschließen) und lass den PC abkühlen. Die Warnschwellen kannst du unter Einstellungen → Warnungen ändern.", "Verstanden", null)));
                    else App.Main.Notify("Benchmark gestoppt", why, Nav.Benchmark);
                }
            };
            result.NewTest += () => { showResult = false; Apply(); };
            tick.Tick += (s, e) => { if (App.Bench.Running && Visible) UpdateNow(); };
            tick.Start();
        }

        class StartRow : TControl
        {
            readonly TButton b;
            public StartRow(TButton b) { this.b = b; Controls.Add(b); Height = (int)S(70); }
            protected override void OnLayout(LayoutEventArgs e) { base.OnLayout(e); int w = (int)S(280); b.SetBounds((Width - w) / 2, (int)S(8), w, (int)S(52)); }
        }

        void FillSetup()
        {
            var plan = BenchmarkRunner.Plan(mode.Selected == 1);
            phasesSetup.Subtitle = "Gesamtdauer ca. " + Fmt.Duration(TimeSpan.FromSeconds(plan.Sum(p => p.Seconds) + plan.Count * 5)) + " · abwählbar";
            phasesSetup.SetRows(plan.Select(p =>
            {
                var r = new ListRow { Title = p.Name, Sub = p.Desc, Value = Fmt.Duration(TimeSpan.FromSeconds(p.Seconds)), Icon = IconOf(p.Kind) };
                if (checks.TryGetValue(p.Kind, out var c)) { var nc = new TCheck("", c.Checked); nc.CheckedChanged += v => { checks[p.Kind].Checked = v; start.Enabled = checks.Values.Any(x => x.Checked); }; r.Right.Add(nc); }
                else r.Badge = "immer";
                return r;
            }));
            setupHost.Relayout();
        }
        static Action<Graphics, RectangleF, Color> IconOf(PhaseKind k) => k switch
        {
            PhaseKind.CpuSingle or PhaseKind.CpuMulti => Icons.Chip, PhaseKind.Memory => Icons.Sensors, PhaseKind.Gpu => Icons.Speed, PhaseKind.Combined => Icons.Pulse, _ => Icons.Clock,
        };

        void Start()
        {
            if (App.Recorder.Running) { TDialog.Ask(App.Main, "Langzeittest läuft", "Beende zuerst den laufenden Langzeittest – beides gleichzeitig verfälscht die Ergebnisse.", "OK", null); return; }
            if (TDialog.Ask(App.Main, "Benchmark starten?", "Dein PC wird einige Minuten voll ausgelastet. Lüfter werden laut, das ist normal. Schließe Spiele und große Programme.", "Starten", "Abbrechen") != DialogResult.OK) return;
            App.Bench.Start(mode.Selected == 1, checks.Where(k => k.Value.Checked).Select(k => k.Key));
            live.Data = App.Bench.Session;
            live.FixedStart = () => App.Bench.Session.Start;
            live.FixedEnd = () => { var s = App.Bench.Session; var tot = App.Bench.Phases.Sum(p => p.Seconds) + App.Bench.Phases.Count * 5; var e = s.Start.AddSeconds(tot); return e > s.End ? e : s.End; };
            showResult = false; Apply();
        }

        void OnBenchChanged()
        {
            if (App.Bench.Running) { FillRun(); }
            Apply();
        }

        void FillRun()
        {
            var b = App.Bench;
            phasesRun.SetRows(b.Phases.Select(p =>
            {
                bool cur = b.Current == p;
                return new ListRow
                {
                    Icon = p.Done ? (Action<Graphics, RectangleF, Color>)Icons.Ok : IconOf(p.Kind),
                    IconColor = p.Done ? Theme.Good : cur ? Theme.Accent : Theme.Text3,
                    Title = p.Name, Sub = p.Skipped ? "übersprungen" : !string.IsNullOrEmpty(p.Note) ? p.Note : p.Desc, Dim = !p.Done && !cur,
                    Badge = cur ? "läuft" : null,
                    Value = double.IsNaN(p.Score) ? (cur ? "" : p.Done ? "–" : Fmt.Duration(TimeSpan.FromSeconds(p.Seconds))) : p.Kind == PhaseKind.Memory ? p.Score.ToString("0.0", AppInfo.De) + " GB/s" : p.Kind == PhaseKind.Gpu ? (p.Score / 10).ToString("0", AppInfo.De) + " Bilder/s" : p.Score.ToString("#,0", AppInfo.De) + " Punkte",
                };
            }));
            UpdateNow();
            runHost.Relayout();
        }

        void UpdateNow()
        {
            var b = App.Bench; var p = b.Current;
            if (p == null) { now.Heading = "Kurze Pause …"; now.Progress.Value = -1; now.Invalidate(); return; }
            double el = (DateTime.Now - b.PhaseStart).TotalSeconds;
            now.Heading = p.Name;
            now.Text2 = p.Desc;
            now.Progress.Value = (float)Math.Min(1, el / Math.Max(1, p.Seconds));
            var c = App.Hub.Current;
            string temps = "CPU " + Fmt.Temp(c[(int)Metric.CpuTemp]) + " · GPU " + Fmt.Temp(c[(int)Metric.GpuTemp]);
            string live2 = double.IsNaN(b.LiveScore) ? "" : " · aktuell " + (p.Kind == PhaseKind.Gpu ? b.LiveScore.ToString("0", AppInfo.De) + " Bilder/s" : p.Kind == PhaseKind.Memory ? b.LiveScore.ToString("0.0", AppInfo.De) + " GB/s" : b.LiveScore.ToString("#,0", AppInfo.De));
            int idx = b.Phases.IndexOf(p) + 1;
            now.ProgressText = "Phase " + idx + " von " + b.Phases.Count + " · noch " + Math.Max(0, (int)(p.Seconds - el)) + " s · " + temps + live2;
            now.Invalidate(); live.Invalidate();
        }

        void Apply()
        {
            bool running = App.Bench.Running;
            runHost.Visible = running; resultHost.Visible = !running && showResult; setupHost.Visible = !running && !showResult;
            if (running) runHost.Relayout(); else if (showResult) resultHost.Relayout(); else { start.Enabled = checks.Values.Any(x => x.Checked); setupHost.Relayout(); }
        }
        public override void OnShown() { Apply(); }
        public override void OnData() { if (showResult && resultHost.Visible) result.Invalidate(true); }
        protected override void Dispose(bool disposing) { if (disposing) tick.Dispose(); base.Dispose(disposing); }
    }
}
