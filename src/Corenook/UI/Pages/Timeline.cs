using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using Corenook.Core;
using Corenook.Recording;
using Corenook.Sensors;

namespace Corenook.UI.Pages
{
    /// <summary>
    /// Zeitachse eines Tests: gestapelte Diagramme (Temperaturen, Auslastung, Lüfter, Leistung),
    /// Übersichtsleiste mit Ausschnitt, Ereignis-Markierungen und Detailspalte am Cursor.
    /// Mausrad = zoomen, Ziehen = verschieben, Doppelklick = alles zeigen, Klick = Cursor festhalten.
    /// </summary>
    public class TimelineCard : Card, IFlow
    {
        TestSession s;
        DateTime viewStart, viewEnd;
        int cursor = -1; bool pinned;
        bool dragPlot, dragNav; int dragX; DateTime dragViewStart; bool moved;
        RectangleF plotArea, navArea, detailArea;
        readonly List<(RectangleF r, string name)> plots = new List<(RectangleF, string)>();
        protected override bool HandlesWheel => true;

        public TimelineCard() : base("Zeitachse", "Strg + Mausrad zoomt · ziehen verschiebt · Klick hält den Cursor fest · Doppelklick zeigt alles") { Pad = 20; }

        public void SetSession(TestSession session) { s = session; ResetView(); cursor = -1; pinned = false; Invalidate(); }
        void ResetView()
        {
            if (s == null) return;
            viewStart = s.Start; viewEnd = s.End > s.Start.AddSeconds(30) ? s.End : s.Start.AddSeconds(30);
        }
        /// <summary>Für den laufenden Test: Ansicht wächst mit, wenn sie am Ende klebt.</summary>
        public void DataAdded()
        {
            if (s == null) return;
            var full = viewStart <= s.Start.AddSeconds(1);
            if (full || (s.End - viewEnd).TotalSeconds < s.IntervalSec * 3) { var span = viewEnd - viewStart; if (full) ResetView(); else { viewEnd = s.End; viewStart = viewEnd - span; } }
            Invalidate();
        }
        public void JumpTo(DateTime t)
        {
            if (s == null) return;
            var span = viewEnd - viewStart; if (span.TotalMinutes > 20) span = TimeSpan.FromMinutes(10);
            viewStart = t - TimeSpan.FromTicks(span.Ticks / 2); viewEnd = viewStart + span; Clamp();
            cursor = Index(t); pinned = true; Invalidate();
        }

        bool Profi => App.Advanced;
        bool HasFans => s != null && s.FanNames.Count > 0 && s.FanRows.Count > 0;
        public int MeasureHeight(int width)
        {
            int n = 2 + (HasFans ? 1 : 0) + (Profi ? 1 : 0);
            return (int)(S(Pad) * 2 + HeaderHeight + S(14) + n * S(132) + S(64));
        }

        int Index(DateTime t)
        {
            if (s == null || s.Count == 0) return -1;
            int lo = 0, hi = s.Count - 1;
            while (lo < hi) { int mid = (lo + hi) / 2; if (s.Times[mid] < t) lo = mid + 1; else hi = mid; }
            if (lo > 0 && (t - s.Times[lo - 1]) < (s.Times[lo] - t)) lo--;
            return lo;
        }
        float X(DateTime t) => plotArea.X + (float)((t - viewStart).TotalSeconds / Math.Max(1, (viewEnd - viewStart).TotalSeconds)) * plotArea.Width;
        DateTime T(float x) => viewStart + TimeSpan.FromSeconds((x - plotArea.X) / Math.Max(1, plotArea.Width) * (viewEnd - viewStart).TotalSeconds);
        void Clamp()
        {
            var span = viewEnd - viewStart; var full = (s.End > s.Start ? s.End : s.Start.AddSeconds(30)) - s.Start;
            if (span > full) span = full;
            if (span.TotalSeconds < Math.Max(30, s.IntervalSec * 10)) span = TimeSpan.FromSeconds(Math.Max(30, s.IntervalSec * 10));
            if (viewStart < s.Start) viewStart = s.Start;
            viewEnd = viewStart + span;
            var end = s.End > s.Start ? s.End : s.Start.AddSeconds(30);
            if (viewEnd > end) { viewEnd = end; viewStart = end - span; if (viewStart < s.Start) viewStart = s.Start; }
        }

        protected override void Draw(Graphics g)
        {
            var c = Content;
            if (s == null || s.Count < 2)
            {
                Theme.DrawText(g, "Sobald genug Messwerte da sind, erscheint hier die Zeitachse.", Theme.Font(13.5f), Theme.Text3, c, StringAlignment.Center);
                return;
            }
            float detailW = Math.Min(S(300), c.Width * 0.3f);
            detailArea = new RectangleF(c.Right - detailW, c.Y + S(10), detailW, c.Height - S(10));
            float axisW = S(48);
            plotArea = new RectangleF(c.X + axisW, c.Y + S(14), c.Width - detailW - axisW - S(20), c.Height - S(14) - S(64));
            navArea = new RectangleF(plotArea.X, plotArea.Bottom + S(26), plotArea.Width, S(34));

            var defs = new List<(string name, string unit, Func<int, float>[] vals, Color[] cols, string[] names, float min, float max)>();
            defs.Add(("Temperaturen", "°", Metrics.Temps.Select(m => (Func<int, float>)(i => s.Rows[i][(int)m])).ToArray(), Metrics.Temps.Select(Palette.Series).ToArray(), Metrics.Temps.Select(Metrics.Short).ToArray(), float.NaN, float.NaN));
            defs.Add(("Auslastung", "%", new Func<int, float>[] { i => s.Rows[i][(int)Metric.CpuLoad], i => s.Rows[i][(int)Metric.GpuLoad], i => s.Rows[i][(int)Metric.RamLoad] }, new[] { Theme.SeriesCpu, Theme.SeriesGpu, Theme.SeriesDisk }, new[] { "CPU", "GPU", "RAM" }, 0, 100));
            if (HasFans)
            {
                var fanCols = new[] { Theme.SeriesCpu, Theme.SeriesGpu, Theme.SeriesBoard, Theme.SeriesDisk };
                int nf = Math.Min(4, s.FanNames.Count);
                defs.Add(("Lüfter", "U/min", Enumerable.Range(0, nf).Select(f => (Func<int, float>)(i => s.Fan(i, f))).ToArray(), fanCols.Take(nf).ToArray(), s.FanNames.Take(nf).ToArray(), 0, float.NaN));
            }
            if (Profi) defs.Add(("Leistung", "W", new Func<int, float>[] { i => s.Rows[i][(int)Metric.CpuPower], i => s.Rows[i][(int)Metric.GpuPower] }, new[] { Theme.SeriesCpu, Theme.SeriesGpu }, new[] { "CPU", "GPU" }, 0, float.NaN));

            int i0 = Math.Max(0, Index(viewStart) - 1), i1 = Math.Min(s.Count - 1, Index(viewEnd) + 1);
            float ph = (plotArea.Height - (defs.Count - 1) * S(12)) / defs.Count;
            plots.Clear();
            // Benchmark-Phasen als Hintergrundbänder
            for (int k = 0; k < s.Phases.Count; k++)
            {
                var p = s.Phases[k]; float a = Math.Max(plotArea.X, X(p.start)), b = Math.Min(plotArea.Right, X(p.end));
                if (b <= a) continue;
                using (var br = new SolidBrush(Theme.Alpha(Theme.Accent, k % 2 == 0 ? 16 : 8))) g.FillRectangle(br, a, plotArea.Y - S(14), b - a, plotArea.Height + S(14));
                Theme.DrawText(g, p.name, Theme.Font(11, true), Theme.AccentText, new RectangleF(a + S(4), plotArea.Y - S(16), b - a - S(6), S(16)));
            }
            for (int d = 0; d < defs.Count; d++)
            {
                var def = defs[d];
                var r = new RectangleF(plotArea.X, plotArea.Y + d * (ph + S(12)), plotArea.Width, ph);
                plots.Add((r, def.name));
                // Wertebereich
                float lo = float.MaxValue, hi = float.MinValue;
                int step = Math.Max(1, (i1 - i0) / 2000);
                for (int i = i0; i <= i1; i += step) foreach (var f in def.vals) { var v = f(i); if (!float.IsNaN(v)) { lo = Math.Min(lo, v); hi = Math.Max(hi, v); } }
                if (lo > hi) { lo = 0; hi = 1; }
                if (!float.IsNaN(def.min)) lo = def.min; else lo = (float)Math.Floor(lo / 5) * 5 - 5;
                if (!float.IsNaN(def.max)) hi = def.max; else hi = (float)Math.Ceiling(hi * 1.08f / 5) * 5 + (def.unit == "°" ? 5 : 0);
                if (hi - lo < 1) hi = lo + 1;
                float Y(float v) => r.Bottom - (v - lo) / (hi - lo) * r.Height;
                // Raster
                using (var gp = new Pen(Theme.Grid))
                    for (int k = 0; k <= 2; k++)
                    {
                        float v = lo + (hi - lo) * k / 2f, y = Y(v);
                        g.DrawLine(gp, r.X, y, r.Right, y);
                        string lab = def.unit == "U/min" ? (v >= 1000 ? (v / 1000).ToString("0.#", AppInfo.De) + "k" : v.ToString("0")) : def.unit == "°" ? Fmt.T(v).ToString("0") + "°" : v.ToString("0") + (def.unit == "%" ? " %" : "");
                        Theme.DrawText(g, lab, Theme.Font(11), Theme.Text3, new RectangleF(c.X, y - S(8), S(44), S(16)), StringAlignment.Far);
                    }
                Theme.DrawText(g, def.name, Theme.Font(12, true), Theme.Text2, new RectangleF(r.X + S(6), r.Y + S(2), S(120), S(16)));
                // Warnschwelle CPU bei Temperaturen
                if (def.unit == "°")
                    using (var wp = new Pen(Theme.Alpha(Theme.Critical, 150), S(1)) { DashStyle = DashStyle.Dash }) { float wy = Y(Settings.Current.CpuWarn); if (wy > r.Y) g.DrawLine(wp, r.X, wy, r.Right, wy); }
                // Linien (je Pixelspalte Min/Max, damit Spitzen nicht verschwinden)
                var clip = g.Clip; g.SetClip(RectangleF.Inflate(r, 0, S(2)));
                for (int sIdx = 0; sIdx < def.vals.Length; sIdx++)
                {
                    var f = def.vals[sIdx];
                    var pts = new List<PointF>();
                    int bucket = Math.Max(1, (int)((i1 - i0) / Math.Max(1, r.Width)));
                    for (int i = i0; i <= i1; i += bucket)
                    {
                        float mx = float.NaN; int mi = i;
                        for (int k = i; k < Math.Min(i1 + 1, i + bucket); k++) { var v = f(k); if (!float.IsNaN(v) && (float.IsNaN(mx) || v > mx)) { mx = v; mi = k; } }
                        if (float.IsNaN(mx)) { if (pts.Count > 1) using (var p = new Pen(def.cols[sIdx], S(1.8f)) { LineJoin = LineJoin.Round }) g.DrawLines(p, pts.ToArray()); pts.Clear(); continue; }
                        pts.Add(new PointF(X(s.Times[mi]), Y(mx)));
                    }
                    if (pts.Count > 1) using (var p = new Pen(def.cols[sIdx], S(1.8f)) { LineJoin = LineJoin.Round }) g.DrawLines(p, pts.ToArray());
                }
                g.Clip = clip;
            }
            // Ereignisse
            foreach (var e in s.Events)
            {
                if (e.Time < viewStart || e.Time > viewEnd) continue;
                float x = X(e.Time);
                var col = e.Severity == Severity.Critical ? Theme.Critical : e.Severity == Severity.Warning ? Theme.Serious : Theme.Accent;
                using (var p = new Pen(Theme.Alpha(col, 120), S(1)) { DashStyle = DashStyle.Dot }) g.DrawLine(p, x, plotArea.Y, x, plotArea.Bottom);
                using (var b = new SolidBrush(col)) g.FillPolygon(b, new[] { new PointF(x - S(5), plotArea.Y - S(1)), new PointF(x + S(5), plotArea.Y - S(1)), new PointF(x, plotArea.Y + S(7)) });
            }
            // Zeitachse
            var span = viewEnd - viewStart;
            int ticks = Math.Max(2, (int)(plotArea.Width / S(110)));
            for (int k = 0; k <= ticks; k++)
            {
                var t = viewStart + TimeSpan.FromTicks(span.Ticks * k / ticks);
                float x = plotArea.X + plotArea.Width * k / ticks;
                string lab = span.TotalHours > 20 ? t.ToString("ddd HH:mm", AppInfo.De) : span.TotalMinutes > 5 ? t.ToString("HH:mm") : t.ToString("HH:mm:ss");
                Theme.DrawText(g, lab, Theme.Font(11), Theme.Text3, new RectangleF(x - S(50), plotArea.Bottom + S(2), S(100), S(18)), k == 0 ? StringAlignment.Near : k == ticks ? StringAlignment.Far : StringAlignment.Center);
            }
            // Übersicht mit Ausschnitt
            DrawNavigator(g);
            // Cursor
            if (cursor >= 0 && cursor < s.Count && s.Times[cursor] >= viewStart && s.Times[cursor] <= viewEnd)
            {
                float x = X(s.Times[cursor]);
                using (var p = new Pen(pinned ? Theme.Accent : Theme.Alpha(Theme.Text, 120), S(pinned ? 1.6f : 1))) g.DrawLine(p, x, plotArea.Y - S(4), x, plotArea.Bottom);
                var lab = s.Times[cursor].ToString("HH:mm:ss"); var lf = Theme.Font(11.5f, true); var ls = Theme.Measure(g, lab, lf);
                var lr = new RectangleF(x - ls.Width / 2 - S(6), plotArea.Bottom + S(1), ls.Width + S(12), S(19));
                Theme.FillRound(g, lr, S(6), pinned ? Theme.Accent : Theme.Text);
                Theme.DrawText(g, lab, lf, pinned ? Color.White : Theme.Surface, lr, StringAlignment.Center);
            }
            DrawDetails(g);
        }

        void DrawNavigator(Graphics g)
        {
            var r = navArea;
            Theme.FillRound(g, r, S(6), Theme.Surface2);
            var end = s.End > s.Start ? s.End : s.Start.AddSeconds(30);
            double total = Math.Max(1, (end - s.Start).TotalSeconds);
            float NX(DateTime t) => r.X + (float)((t - s.Start).TotalSeconds / total) * r.Width;
            float lo = 20, hi = 105;
            var pts = new List<PointF>();
            int step = Math.Max(1, s.Count / (int)Math.Max(1, r.Width));
            for (int i = 0; i < s.Count; i += step)
            {
                float v = s.Rows[i][(int)Metric.CpuTemp]; if (float.IsNaN(v)) v = s.Rows[i][(int)Metric.GpuTemp]; if (float.IsNaN(v)) continue;
                pts.Add(new PointF(NX(s.Times[i]), r.Bottom - S(3) - Math.Max(0, Math.Min(1, (v - lo) / (hi - lo))) * (r.Height - S(6))));
            }
            if (pts.Count > 1) using (var p = new Pen(Theme.Alpha(Theme.SeriesCpu, 170), S(1.2f))) g.DrawLines(p, pts.ToArray());
            foreach (var e in s.Events) { float x = NX(e.Time); using (var b = new SolidBrush(e.Severity == Severity.Critical ? Theme.Critical : e.Severity == Severity.Warning ? Theme.Serious : Theme.Accent)) g.FillEllipse(b, x - S(3), r.Y - S(3), S(6), S(6)); }
            float a = NX(viewStart), b2 = NX(viewEnd);
            var wr = new RectangleF(a, r.Y, Math.Max(S(6), b2 - a), r.Height);
            using (var br = new SolidBrush(Theme.Alpha(Theme.Accent, 40))) g.FillRectangle(br, wr);
            Theme.StrokeRound(g, wr, S(4), Theme.Accent, S(1.5f));
            Theme.DrawText(g, "Übersicht", Theme.Font(11), Theme.Text3, new RectangleF(r.X - S(52), r.Y, S(48), r.Height), StringAlignment.Far);
        }

        void DrawDetails(Graphics g)
        {
            var r = detailArea;
            Theme.FillRound(g, r, S(12), Theme.Surface2);
            float x = r.X + S(14), w = r.Width - S(28), y = r.Y + S(12);
            int i = cursor >= 0 ? cursor : s.Count - 1;
            var hf = Theme.Font(11.5f, true);
            Theme.DrawText(g, (cursor >= 0 ? (pinned ? "Festgehalten · " : "") : "Letzter Messwert · ") + s.Times[i].ToString("HH:mm:ss"), Theme.Font(13, true), Theme.Text, new RectangleF(x, y, w, S(20))); y += S(26);
            void Line(string name, string val, Color? col)
            {
                if (col.HasValue) using (var b = new SolidBrush(col.Value)) g.FillEllipse(b, x, y + S(5), S(8), S(8));
                Theme.DrawText(g, name, Theme.Font(12.5f), Theme.Text2, new RectangleF(x + (col.HasValue ? S(14) : 0), y, w * 0.6f, S(18)));
                Theme.DrawText(g, val, Theme.Font(12.5f, true), Theme.Text, new RectangleF(x + w * 0.45f, y, w * 0.55f, S(18)), StringAlignment.Far);
                y += S(19);
            }
            void Head(string t) { y += S(5); Theme.DrawText(g, Core.Lang.Tr(t).ToUpperInvariant(), hf, Theme.Text3, new RectangleF(x, y, w, S(16))); y += S(18); }
            Head("Temperaturen");
            foreach (var m in Metrics.Temps) { var v = s.Rows[i][(int)m]; if (!float.IsNaN(v)) Line(Metrics.Short(m), Fmt.Temp(v), Palette.Series(m)); }
            Head("Auslastung");
            Line("CPU", Fmt.Metric(Metric.CpuLoad, s.Rows[i][(int)Metric.CpuLoad]), Theme.SeriesCpu);
            Line("GPU", Fmt.Metric(Metric.GpuLoad, s.Rows[i][(int)Metric.GpuLoad]), Theme.SeriesGpu);
            Line("RAM", Fmt.Metric(Metric.RamLoad, s.Rows[i][(int)Metric.RamLoad]), Theme.SeriesDisk);
            if (HasFans && y < r.Bottom - S(120))
            {
                Head("Lüfter");
                var fanCols = new[] { Theme.SeriesCpu, Theme.SeriesGpu, Theme.SeriesBoard, Theme.SeriesDisk };
                for (int f = 0; f < Math.Min(4, s.FanNames.Count); f++) { var v = s.Fan(i, f); Line(s.FanNames[f], float.IsNaN(v) ? "–" : v.ToString("#,0", AppInfo.De) + " U/min", fanCols[f]); }
            }
            // Prozesse: nächster Schnappschuss
            ProcSnap ps = null;
            for (int k = i; k >= Math.Max(0, i - 30) && ps == null; k--) { var p = s.Proc(k); if (p != null && !p.IsEmpty) ps = p; }
            if (ps != null && y < r.Bottom - S(70))
            {
                void Procs(string title, List<(string name, float v)> l, string unit)
                {
                    if (l.Count == 0 || y > r.Bottom - S(40)) return;
                    Head(title);
                    foreach (var p in l.Take(App.Advanced ? 3 : 2)) { if (y > r.Bottom - S(22)) break; Line(p.name, unit == "MB" ? (p.v >= 1024 ? (p.v / 1024).ToString("0.0", AppInfo.De) + " GB" : p.v.ToString("0") + " MB") : p.v.ToString("0") + " %", null); }
                }
                Procs("Größter CPU-Verbrauch", ps.Cpu, "%");
                Procs("Größter GPU-Verbrauch", ps.Gpu, "%");
                Procs("Größter RAM-Verbrauch", ps.Ram, "MB");
            }
            // Ereignis in der Nähe
            var ev = s.Events.Where(e => Math.Abs((e.Time - s.Times[i]).TotalSeconds) <= Math.Max(30, s.IntervalSec * 5)).OrderBy(e => Math.Abs((e.Time - s.Times[i]).TotalSeconds)).FirstOrDefault();
            if (ev != null && y < r.Bottom - S(40))
            {
                y += S(6);
                var er = new RectangleF(r.X + S(8), y, r.Width - S(16), r.Bottom - y - S(8));
                Theme.FillRound(g, er, S(8), Theme.Alpha(ev.Severity == Severity.Critical ? Theme.Critical : Theme.Serious, 36));
                Theme.DrawText(g, ev.Title, Theme.Font(12.5f, true), Theme.Text, new RectangleF(er.X + S(8), er.Y + S(4), er.Width - S(16), S(18)));
                Theme.Wrap(g, ev.Text, Theme.Font(11.5f), Theme.Text2, new RectangleF(er.X + S(8), er.Y + S(24), er.Width - S(16), er.Height - S(26)));
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (s == null || s.Count < 2 || (ModifierKeys & Keys.Control) == 0 || !plotArea.Contains(e.Location) && !navArea.Contains(e.Location)) { ScrollPage(e.Delta); return; }
            var anchor = T(e.X); double f = e.Delta > 0 ? 0.75 : 1 / 0.75;
            viewStart = anchor - TimeSpan.FromTicks((long)((anchor - viewStart).Ticks * f));
            viewEnd = anchor + TimeSpan.FromTicks((long)((viewEnd - anchor).Ticks * f));
            Clamp(); Invalidate();
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e); Focus();
            if (s == null || e.Button != MouseButtons.Left) return;
            moved = false; dragX = e.X; dragViewStart = viewStart;
            if (navArea.Contains(e.Location)) { dragNav = true; CenterNav(e.X); }
            else if (plotArea.Contains(e.Location)) dragPlot = true;
            Capture = dragNav || dragPlot;
        }
        void CenterNav(int x)
        {
            var end = s.End > s.Start ? s.End : s.Start.AddSeconds(30);
            var t = s.Start + TimeSpan.FromSeconds((x - navArea.X) / navArea.Width * (end - s.Start).TotalSeconds);
            var span = viewEnd - viewStart; viewStart = t - TimeSpan.FromTicks(span.Ticks / 2); viewEnd = viewStart + span; Clamp(); Invalidate();
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (s == null || s.Count < 2) return;
            if (dragNav) { CenterNav(e.X); return; }
            if (dragPlot)
            {
                if (Math.Abs(e.X - dragX) > 3) moved = true;
                if (moved)
                {
                    var span = viewEnd - viewStart;
                    var dt = TimeSpan.FromSeconds(-(e.X - dragX) / Math.Max(1, plotArea.Width) * span.TotalSeconds);
                    viewStart = dragViewStart + dt; viewEnd = viewStart + span; Clamp(); Invalidate(); Cursor = Cursors.SizeWE; return;
                }
            }
            Cursor = navArea.Contains(e.Location) ? Cursors.Hand : plotArea.Contains(e.Location) ? Cursors.Cross : Cursors.Default;
            if (!pinned && plotArea.Contains(e.Location)) { var ni = Index(T(e.X)); if (ni != cursor) { cursor = ni; Invalidate(); } }
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (dragPlot && !moved && plotArea.Contains(e.Location)) { cursor = Index(T(e.X)); pinned = !pinned || true; Invalidate(); }
            dragPlot = dragNav = false; Capture = false;
        }
        protected override void OnMouseDoubleClick(MouseEventArgs e) { base.OnMouseDoubleClick(e); if (s == null) return; ResetView(); pinned = false; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); if (!pinned) { cursor = -1; Invalidate(); } }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (s == null || cursor < 0) return;
            if (e.KeyCode == Keys.Left) cursor = Math.Max(0, cursor - 1); else if (e.KeyCode == Keys.Right) cursor = Math.Min(s.Count - 1, cursor + 1); else if (e.KeyCode == Keys.Escape) { pinned = false; cursor = -1; }
            Invalidate();
        }
        protected override bool IsInputKey(Keys k) => k == Keys.Left || k == Keys.Right || base.IsInputKey(k);
    }

    /// <summary>Ergebnis eines Benchmarks: Punkte je Phase und Bewertung der Kühlung.</summary>
    public class BenchResultCard : Card, IFlow
    {
        TestSession s; List<Bench.CoolingResult> cool = new List<Bench.CoolingResult>();
        readonly List<(string name, string val, string sub, string best)> scores = new List<(string, string, string, string)>();
        public BenchResultCard() : base("Benchmark-Ergebnis") { Pad = 22; }
        public void Set(TestSession session)
        {
            s = session; scores.Clear();
            cool = Bench.BenchmarkRunner.AnalyzeCooling(s);
            var ini = s.BenchIni ?? new Ini();
            var prev = TestSession.All().Where(x => x.IsBenchmark && x.Dir != s.Dir).ToList();
            foreach (var k in new[] { "CpuSingle", "CpuMulti", "Memory", "Gpu", "Combined" })
            {
                var name = ini.Get("phase_" + k, ""); if (name == "") continue;
                float v = ini.GetFloat("score_" + k, float.NaN);
                bool skipped = ini.GetBool("skipped_" + k, false);
                string val = skipped ? "übersprungen" : float.IsNaN(v) ? "–" : k == "Memory" ? v.ToString("0.0", AppInfo.De) + " GB/s" : k == "Gpu" ? (v / 10).ToString("0", AppInfo.De) + " Bilder/s" : v.ToString("#,0", AppInfo.De);
                string sub = ini.Get("note_" + k, k == "Gpu" ? "3D-Szene, 1280 × 720" : k == "Memory" ? "Kopiergeschwindigkeit" : "Punkte");
                float best = float.NaN;
                foreach (var p in prev) { var pv = p.BenchIni?.GetFloat("score_" + k, float.NaN) ?? float.NaN; if (!float.IsNaN(pv) && (float.IsNaN(best) || pv > best)) best = pv; }
                string bs = float.IsNaN(best) || float.IsNaN(v) ? "" : (v >= best ? "Bestwert auf diesem PC" : "Bestwert: " + (k == "Gpu" ? (best / 10).ToString("0", AppInfo.De) : k == "Memory" ? best.ToString("0.0", AppInfo.De) : best.ToString("#,0", AppInfo.De)));
                scores.Add((name, val, sub, bs));
            }
            Invalidate();
        }
        public int MeasureHeight(int width) => (int)(S(Pad) * 2 + HeaderHeight + S(16) + S(96) + (cool.Count > 0 ? S(20) + cool.Count * S(86) : 0) + (s?.BenchIni?.Get("abort", "") != "" ? S(40) : 0));
        protected override void Draw(Graphics g)
        {
            if (s == null) return;
            var c = Content; float y = c.Y + S(6);
            var abort = s.BenchIni?.Get("abort", "") ?? "";
            if (abort != "")
            {
                var ar = new RectangleF(c.X, y, c.Width, S(32));
                Theme.FillRound(g, ar, S(8), Theme.CriticalSoft);
                Theme.DrawText(g, "Benchmark vorzeitig beendet: " + abort, Theme.Font(13, true), Theme.CriticalText, new RectangleF(ar.X + S(12), ar.Y, ar.Width - S(24), ar.Height));
                y += S(40);
            }
            if (scores.Count > 0)
            {
                float w = c.Width / scores.Count;
                for (int i = 0; i < scores.Count; i++)
                {
                    float x = c.X + i * w;
                    var r = new RectangleF(x + (i > 0 ? S(6) : 0), y, w - S(6), S(88));
                    Theme.FillRound(g, r, S(12), Theme.Surface2);
                    Theme.DrawText(g, scores[i].name, Theme.Font(12, true), Theme.Text3, new RectangleF(r.X + S(12), r.Y + S(8), r.Width - S(20), S(18)));
                    Theme.DrawText(g, scores[i].val, Theme.Font(20, true), Theme.Text, new RectangleF(r.X + S(12), r.Y + S(26), r.Width - S(20), S(30)));
                    Theme.DrawText(g, scores[i].best != "" ? scores[i].best : scores[i].sub, Theme.Font(11.5f), scores[i].best.StartsWith("Bestwert auf") ? Theme.AccentText : Theme.Text2, new RectangleF(r.X + S(12), r.Y + S(60), r.Width - S(20), S(18)));
                }
            }
            y += S(96);
            if (cool.Count == 0) return;
            y += S(12);
            Theme.DrawText(g, "Reicht die Kühlung?", Theme.Font(14, true), Theme.Text, new RectangleF(c.X, y, c.Width, S(20))); y += S(26);
            foreach (var cr in cool)
            {
                var col = Palette.Heat(cr.Level);
                var ir = new RectangleF(c.X, y + S(6), S(42), S(42));
                Theme.FillRound(g, ir, S(12), Theme.Alpha(col, 36));
                if (cr.Level <= Heat.Warm) Icons.Check(g, RectangleF.Inflate(ir, -S(10), -S(10)), Theme.Mix(col, Theme.Dark ? Color.White : Color.Black, 0.25f), 2.2f);
                else Icons.Warning(g, RectangleF.Inflate(ir, -S(10), -S(10)), Theme.Mix(col, Theme.Dark ? Color.White : Color.Black, 0.25f));
                float tx = ir.Right + S(14);
                var title = cr.Component + ": " + cr.Title;
                var ts = Theme.Measure(g, title, Theme.Font(14.5f, true));
                Theme.DrawText(g, title, Theme.Font(14.5f, true), Theme.Text, new RectangleF(tx, y + S(2), ts.Width + S(4), S(22)));
                Palette.StatusPill(g, tx + ts.Width + S(12), y + S(13), cr.Level, 11.5f);
                Theme.Wrap(g, cr.Text, Theme.Font(13), Theme.Text2, new RectangleF(tx, y + S(26), c.Right - tx, S(40)));
                if (App.Advanced)
                {
                    string det = "Max. " + Fmt.Temp(cr.Max) + (float.IsNaN(cr.SlopePerMin) ? "" : " · Anstieg am Ende " + cr.SlopePerMin.ToString("0.0", AppInfo.De) + " °C/min") + (float.IsNaN(cr.ClockDropPct) ? "" : " · Taktverlust " + cr.ClockDropPct.ToString("0", AppInfo.De) + " %");
                    Theme.DrawText(g, det, Theme.Font(11.5f), Theme.Text3, new RectangleF(tx, y + S(64), c.Right - tx, S(16)));
                }
                y += S(86);
            }
        }
    }

    /// <summary>Ansicht Erweitert: Statistik-Tabelle aller Messgrößen.</summary>
    public class StatsTableCard : Card, IFlow
    {
        TestSession s;
        static readonly Metric[] Ms = { Metric.CpuTemp, Metric.GpuTemp, Metric.GpuHotspot, Metric.BoardTemp, Metric.DiskTemp, Metric.CpuLoad, Metric.GpuLoad, Metric.RamLoad, Metric.CpuPower, Metric.GpuPower, Metric.CpuClock, Metric.Fan };
        public StatsTableCard() : base("Statistik", "Minimum, Durchschnitt, 95. Perzentil und Maximum über den ganzen Test") { Pad = 20; }
        public void Set(TestSession session) { s = session; Invalidate(); }
        List<(Metric m, Stat st)> Rows() => s == null ? new List<(Metric, Stat)>() : Ms.Select(m => (m, s.GetStat(m))).Where(x => x.Item2.Has).ToList();
        public int MeasureHeight(int width) => (int)(S(Pad) * 2 + HeaderHeight + S(44) + Rows().Count * S(32));
        protected override void Draw(Graphics g)
        {
            var c = Content; var rows = Rows(); float y = c.Y + S(8);
            string[] heads = { "MESSGRÖSSE", "MIN", "Ø", "P95", "MAX" };
            float[] xs = { 0, 0.4f, 0.55f, 0.7f, 0.85f };
            for (int k = 0; k < heads.Length; k++) Theme.DrawText(g, heads[k], Theme.Font(11.5f, true), Theme.Text3, new RectangleF(c.X + c.Width * xs[k], y, c.Width * 0.15f - S(8), S(22)), k == 0 ? StringAlignment.Near : StringAlignment.Far);
            y += S(30);
            foreach (var (m, st) in rows)
            {
                using (var p = new Pen(Theme.Grid)) g.DrawLine(p, c.X, y, c.Right, y);
                string F(float v) => Fmt.Metric(m, v);
                var vals = new[] { Metrics.Short(m) + " " + MetricName(m), F(st.Min), F(st.Avg), F(st.P95), F(st.Max) };
                for (int k = 0; k < vals.Length; k++)
                    Theme.DrawText(g, vals[k], Theme.Font(13, k == 4), k == 0 ? Theme.Text2 : Theme.Text, new RectangleF(c.X + c.Width * xs[k], y, k == 0 ? c.Width * 0.4f : c.Width * 0.15f - S(8), S(32)), k == 0 ? StringAlignment.Near : StringAlignment.Far);
                y += S(32);
            }
        }
        static string MetricName(Metric m) => m switch
        {
            Metric.CpuLoad or Metric.GpuLoad or Metric.RamLoad => "Last", Metric.CpuPower or Metric.GpuPower => "Leistung", Metric.CpuClock => "Takt", Metric.Fan => "Drehzahl", Metric.GpuHotspot => "Temperatur", _ => "Temperatur",
        };
    }
}
