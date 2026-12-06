using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using Corenook.Core;
using Corenook.Sensors;

namespace Corenook.UI.Pages
{
    /// <summary>Lüftersteuerung mit Profilen und eigenen Kurven.</summary>
    public class FansPage : StackPage
    {
        readonly ActionCard head = new ActionCard { Heading = "Lüftersteuerung", Icon = Icons.Fan };
        readonly ChipGroup profiles = new ChipGroup();
        readonly CurveCard cpuCard = new CurveCard("CPU- und Gehäuselüfter", "folgen der CPU-Temperatur", false);
        readonly CurveCard gpuCard = new CurveCard("Grafikkarte", "folgt der GPU-Temperatur", true);
        readonly HRow curves;
        readonly ListCard fans = new ListCard("Steuerbare Lüfter", "Live-Drehzahl und aktueller Steuerwert") { RowH = 58, ValueWidth = 130, EmptyText = "Wird gesucht …" };
        readonly TextCard none = new TextCard("Keine steuerbaren Lüfter gefunden", !Platform.X86Hardware
            ? "Auf Laptops mit ARM-Prozessor (z. B. Snapdragon im Galaxy Book 4 Edge) regelt die Firmware die Lüfter selbst und gibt weder Drehzahl noch Steuerung an Windows weiter – kein Programm kann sie dort auslesen. " +
              "Leiser oder kühler stellst du beim Hersteller ein, z. B. Samsung Settings → Leistungsmodus (Leise, Optimiert, Leistung)."
            : "Auf diesem PC lassen sich die Lüfter nicht per Software steuern – oft sperrt das Mainboard den Zugriff oder es fehlen Administratorrechte. " +
            "Die Lüfter regelt dann weiter das BIOS/UEFI. Viele Mainboards bieten dort eigene Kurven (meist „Smart Fan“ oder „Q-Fan“ genannt).") { Visible = false };
        readonly List<FanProfile> chipMap = new List<FanProfile>();
        DateTime lastList;

        public FansPage() : base("Lüfter", "Leiser oder kühler – du entscheidest, wie deine Lüfter drehen")
        {
            head.SetExtra(profiles, 44);
            profiles.SelectedChanged += i => { if (i >= 0 && i < chipMap.Count) Choose(chipMap[i]); };
            curves = new HRow(cpuCard, gpuCard) { MinCellWidth = 380 };
            cpuCard.Changed += c => { Settings.Current.FanCurveCpu = c.Format(); Settings.Current.Save(); FanSetup.Apply(App.Hub, FanProfile.Custom); };
            gpuCard.Changed += c => { Settings.Current.FanCurveGpu = c.Format(); Settings.Current.Save(); FanSetup.Apply(App.Hub, FanProfile.Custom); };
            Body.Add(head); Body.Add(new SafetyNote("Eigene Lüfterkurven steuern die Kühlung direkt – zu niedrige Drehzahlen lassen Bauteile heiß werden.")); Body.Add(none); Body.Add(curves); Body.Add(fans);
            fans.Footer = "Sicherheit: Beim Beenden von Corenook, bei einem Fehler oder wenn keine Temperatur gelesen werden kann, übernimmt sofort wieder das BIOS. Kurz vor der Warnschwelle laufen die Lüfter immer auf 100 %.";
            App.ViewModeChanged += () => { BuildChips(); Fill(); };
            BuildChips(); Fill();
        }

        FanProfile Current => (FanProfile)Settings.Current.FanProfile;

        void BuildChips()
        {
            chipMap.Clear(); profiles.Items.Clear();
            foreach (FanProfile p in Enum.GetValues(typeof(FanProfile)))
            {
                if (p == FanProfile.Custom && !App.Advanced && Current != FanProfile.Custom) continue;
                chipMap.Add(p); profiles.Items.Add(p == FanProfile.Auto ? "Automatisch" : FanProfiles.Name(p));
            }
            profiles.Selected = Math.Max(0, chipMap.IndexOf(Current));
            profiles.Invalidate();
        }

        void Choose(FanProfile p)
        {
            if (p == Current) return;
            if (p != FanProfile.Auto && App.Hub.FanControls.Count == 0 && !App.Hub.IsDemo)
            {
                TDialog.Ask(App.Main, "Nicht möglich", "Corenook hat keine steuerbaren Lüfter gefunden. Die Lüfter regelt weiter das BIOS.", "OK", null);
                profiles.Selected = chipMap.IndexOf(Current); profiles.Invalidate(); return;
            }
            Settings.Current.FanProfile = (int)p; Settings.Current.Save();
            FanSetup.Apply(App.Hub, p);
            Log.Write("Lüfterprofil: " + FanProfiles.Name(p));
            Fill();
        }

        void Fill()
        {
            var p = Current;
            head.Text2 = FanProfiles.Describe(p) + (p == FanProfile.Auto ? "" : " Die Kurve gilt, solange Corenook läuft (auch im Infobereich).") +
                         (App.Hub.Fans.LastError != null ? "\n\nDie Steuerung wurde wegen eines Fehlers abgeschaltet: " + App.Hub.Fans.LastError : "");
            head.IconColor = p == FanProfile.Auto ? Color.Empty : Theme.Good;
            bool custom = p == FanProfile.Custom;
            cpuCard.Curve = p == FanProfile.Auto ? null : custom ? FanSetup.CustomCpu : FanProfiles.Cpu(p);
            gpuCard.Curve = p == FanProfile.Auto ? null : custom ? FanSetup.CustomGpu : FanProfiles.Gpu(p);
            cpuCard.Editable = gpuCard.Editable = custom && App.Advanced;
            cpuCard.Reference = FanProfiles.Cpu(FanProfile.Balanced); gpuCard.Reference = FanProfiles.Gpu(FanProfile.Balanced);
            curves.Visible = App.Advanced || p != FanProfile.Auto;
            FillList(); head.Refresh2(); Relayout();
        }

        void FillList()
        {
            var ctl = App.Hub.FanControls;
            bool hasCpu = ctl.Any(c => !c.Gpu), hasGpu = ctl.Any(c => c.Gpu);
            none.Visible = App.Hub.HasData && ctl.Count == 0;
            cpuCard.Visible = hasCpu || ctl.Count == 0; gpuCard.Visible = hasGpu;
            var p = Current;
            fans.SetRows(ctl.Select(c => new ListRow
            {
                Icon = Icons.Fan, IconColor = p == FanProfile.Auto ? (Color?)null : Theme.Good,
                Title = c.Name, Sub = c.Hardware + " · " + (p == FanProfile.Auto ? "BIOS regelt" : c.Gpu ? "folgt GPU-Temperatur" : "folgt CPU-Temperatur"),
                Value = float.IsNaN(c.Rpm) ? "–" : c.Rpm < 50 ? "steht" : c.Rpm.ToString("0") + " U/min",
                ValueSub = float.IsNaN(c.Percent) ? null : "Steuerung " + c.Percent.ToString("0") + " %",
            }));
            fans.Visible = ctl.Count > 0;
            lastList = DateTime.Now;
        }

        public override void OnData()
        {
            var row = App.Hub.Current;
            cpuCard.Temp = row[(int)Metric.CpuTemp]; gpuCard.Temp = row[(int)Metric.GpuTemp];
            cpuCard.Invalidate(); gpuCard.Invalidate();
            bool visBefore = none.Visible || fans.Visible;
            if ((DateTime.Now - lastList).TotalSeconds >= 1) { FillList(); if (!visBefore || fans.Rows.Count != App.Hub.FanControls.Count) Relayout(); else fans.Invalidate(); }
        }
        public override void OnShown() { BuildChips(); Fill(); }
    }

    /// <summary>Diagramm einer Lüfterkurve (Temperatur → %), auf Wunsch mit ziehbaren Punkten.</summary>
    public class CurveCard : Card, IFlow
    {
        public FanCurve Curve, Reference;
        public bool Editable;
        public float Temp = float.NaN;
        public event Action<FanCurve> Changed;
        readonly bool gpu;
        int drag = -1, hover = -1;
        public CurveCard(string title, string sub, bool gpu) : base(title, sub) { this.gpu = gpu; Pad = 20; }
        public int MeasureHeight(int width) => (int)S(300);
        Color Col => gpu ? Theme.SeriesGpu : Theme.SeriesCpu;
        RectangleF Plot { get { var c = Content; return new RectangleF(c.X + S(34), c.Y + S(10), c.Width - S(44), c.Height - S(40)); } }
        PointF ToScreen(PointF p) { var r = Plot; return new PointF(r.X + (p.X - 20) / 80f * r.Width, r.Bottom - p.Y / 100f * r.Height); }
        PointF FromScreen(Point s) { var r = Plot; return new PointF((float)Math.Round(20 + (s.X - r.X) / r.Width * 80), (float)Math.Round((r.Bottom - s.Y) / r.Height * 100)); }

        protected override void Draw(Graphics g)
        {
            var r = Plot;
            var f = Theme.Font(11);
            for (int y = 0; y <= 100; y += 25)
            {
                float yy = r.Bottom - y / 100f * r.Height;
                using (var pen = new Pen(Theme.Grid)) g.DrawLine(pen, r.X, yy, r.Right, yy);
                Theme.DrawText(g, y + " %", f, Theme.Text3, new RectangleF(r.X - S(40), yy - S(8), S(36), S(16)), StringAlignment.Far);
            }
            for (int t = 20; t <= 100; t += 20)
            {
                float xx = r.X + (t - 20) / 80f * r.Width;
                Theme.DrawText(g, t + " °C", f, Theme.Text3, new RectangleF(xx - S(24), r.Bottom + S(6), S(48), S(16)), StringAlignment.Center);
            }
            if (Curve == null)
            {
                Theme.DrawText(g, "Das BIOS regelt diese Lüfter", Theme.Font(13), Theme.Text3, new RectangleF(r.X, r.Y + r.Height / 2 - S(10), r.Width, S(20)), StringAlignment.Center);
                return;
            }
            g.SmoothingMode = SmoothingMode.AntiAlias;
            // Warnschwelle
            float warn = Metrics.Warn(gpu ? Metric.GpuTemp : Metric.CpuTemp);
            if (!float.IsNaN(warn) && warn > 20 && warn < 100)
            {
                float wx = ToScreen(new PointF(warn - 2, 0)).X;
                using (var b = new SolidBrush(Theme.Alpha(Theme.Critical, 22))) g.FillRectangle(b, wx, r.Y, r.Right - wx, r.Height);
                if (r.Right - wx > S(80)) Theme.DrawText(g, "100 % ab hier", Theme.Font(10.5f), Theme.Text3, new RectangleF(wx + S(4), r.Y + S(2), r.Right - wx, S(16)));
            }
            var pts = Curve.Points.OrderBy(p => p.X).ToList();
            var line = new List<PointF> { ToScreen(new PointF(20, pts[0].Y)) };
            line.AddRange(pts.Select(ToScreen)); line.Add(ToScreen(new PointF(100, pts.Last().Y)));
            using (var path = new GraphicsPath())
            {
                path.AddLines(line.ToArray()); path.AddLine(line.Last(), new PointF(r.Right, r.Bottom)); path.AddLine(new PointF(r.Right, r.Bottom), new PointF(r.X, r.Bottom));
                using (var b = new SolidBrush(Theme.Alpha(Col, 28))) g.FillPath(b, path);
            }
            using (var pen = new Pen(Col, S(2)) { LineJoin = LineJoin.Round }) g.DrawLines(pen, line.ToArray());
            if (Editable)
                for (int i = 0; i < pts.Count; i++)
                {
                    var sp = ToScreen(pts[i]); float rad = S(i == hover || i == drag ? 7 : 5.5f);
                    using (var b = new SolidBrush(Theme.Surface)) g.FillEllipse(b, sp.X - rad - S(2), sp.Y - rad - S(2), (rad + S(2)) * 2, (rad + S(2)) * 2);
                    using (var b = new SolidBrush(Col)) g.FillEllipse(b, sp.X - rad, sp.Y - rad, rad * 2, rad * 2);
                    if (i == hover || i == drag)
                        Theme.DrawText(g, pts[i].X.ToString("0") + " °C → " + pts[i].Y.ToString("0") + " %", Theme.Font(11.5f, true), Theme.Text, new RectangleF(sp.X - S(60), sp.Y - S(28), S(120), S(18)), StringAlignment.Center);
                }
            // aktuelle Temperatur
            if (!float.IsNaN(Temp))
            {
                float pct = Curve.Eval(Temp); if (Temp >= warn - 2) pct = 100;
                var sp = ToScreen(new PointF(Math.Max(20, Math.Min(100, Temp)), pct));
                using (var pen = new Pen(Theme.Alpha(Theme.Text2, 120), S(1)) { DashStyle = DashStyle.Dash }) g.DrawLine(pen, sp.X, r.Y, sp.X, r.Bottom);
                using (var b = new SolidBrush(Theme.Surface)) g.FillEllipse(b, sp.X - S(8), sp.Y - S(8), S(16), S(16));
                using (var b = new SolidBrush(Theme.Text)) g.FillEllipse(b, sp.X - S(5), sp.Y - S(5), S(10), S(10));
                var label = Temp.ToString("0") + " °C · " + pct.ToString("0") + " %";
                bool left = sp.X > r.X + r.Width * 0.7f;
                Theme.DrawText(g, label, Theme.Font(12, true), Theme.Text, new RectangleF(left ? sp.X - S(150) : sp.X + S(10), r.Y + S(2), S(140), S(18)), left ? StringAlignment.Far : StringAlignment.Near);
            }
            if (Editable && drag < 0 && hover < 0)
                Theme.DrawText(g, "Punkte mit der Maus ziehen", Theme.Font(11), Theme.Text3, new RectangleF(r.X, r.Bottom - S(20), r.Width - S(6), S(16)), StringAlignment.Far);
        }

        int Hit(Point p)
        {
            if (Curve == null || !Editable) return -1;
            var pts = Curve.Points.OrderBy(x => x.X).ToList();
            for (int i = 0; i < pts.Count; i++) { var sp = ToScreen(pts[i]); if (Math.Abs(sp.X - p.X) < S(12) && Math.Abs(sp.Y - p.Y) < S(12)) return i; }
            return -1;
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            drag = Hit(e.Location);
            if (drag >= 0) Curve.Points = Curve.Points.OrderBy(x => x.X).ToList();
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (drag >= 0)
            {
                var pts = Curve.Points; var np = FromScreen(e.Location);
                float lo = drag > 0 ? pts[drag - 1].X + 3 : 20, hi = drag < pts.Count - 1 ? pts[drag + 1].X - 3 : 100;
                float ylo = drag > 0 ? pts[drag - 1].Y : 0, yhi = drag < pts.Count - 1 ? pts[drag + 1].Y : 100;
                if (drag == pts.Count - 1) ylo = Math.Max(ylo, 60); // ganz oben muss kräftig gekühlt werden
                pts[drag] = new PointF(Math.Max(lo, Math.Min(hi, np.X)), Math.Max(ylo, Math.Min(yhi, np.Y)));
                Invalidate(); return;
            }
            int h = Hit(e.Location);
            if (h != hover) { hover = h; Cursor = h >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (drag >= 0) { drag = -1; Curve.Normalize(); Changed?.Invoke(Curve.Clone()); Invalidate(); }
        }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); if (hover >= 0) { hover = -1; Invalidate(); } }
    }
}
