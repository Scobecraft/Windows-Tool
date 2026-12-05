using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using Corenook.Recording;
using Corenook.Sensors;

namespace Corenook.UI
{
    public static class Palette
    {
        public static Color Heat(Heat h) => h switch { Sensors.Heat.Normal => Theme.Good, Sensors.Heat.Warm => Theme.Warn, Sensors.Heat.Hot => Theme.Serious, _ => Theme.Critical };
        public static Color Series(Metric m) => m switch
        {
            Metric.CpuTemp or Metric.CpuLoad or Metric.CpuPower or Metric.CpuClock => Theme.SeriesCpu,
            Metric.GpuTemp or Metric.GpuLoad or Metric.GpuPower or Metric.GpuHotspot => Theme.SeriesGpu,
            Metric.BoardTemp or Metric.RamLoad or Metric.Fan => Theme.SeriesBoard,
            _ => Theme.SeriesDisk
        };
        /// <summary>Status-Punkt + Text in Textfarbe (Farbe nie allein).</summary>
        public static float StatusPill(Graphics g, float x, float cy, Heat h, float size = 12.5f, bool pill = true)
        {
            var f = Theme.Font(size, true); var label = HeatScale.Label(h);
            var ts = Theme.Measure(g, label, f);
            float d = Theme.S(8), padX = pill ? Theme.S(10) : 0, w = padX * 2 + d + Theme.S(6) + ts.Width, hh = Theme.S(24);
            if (pill) Theme.FillRound(g, new RectangleF(x, cy - hh / 2, w, hh), hh / 2, Theme.Alpha(Heat(h), 30));
            using (var b = new SolidBrush(Heat(h))) g.FillEllipse(b, x + padX, cy - d / 2, d, d);
            Theme.DrawText(g, label, f, Theme.Text, new RectangleF(x + padX + d + Theme.S(6), cy - hh / 2, ts.Width + Theme.S(4), hh));
            return w;
        }
    }

    /// <summary>Weiße Karte mit Titelzeile.</summary>
    public class Card : TControl
    {
        public string Title, Subtitle;
        public float Pad = 20;
        public override Color SurfaceColor => Theme.Surface;
        public Card(string title = null, string subtitle = null) { Title = title; Subtitle = subtitle; }
        protected RectangleF CardRect => new RectangleF(S(4), S(2), Width - S(8), Height - S(8));
        protected virtual float HeaderHeight => string.IsNullOrEmpty(Title) ? 0 : string.IsNullOrEmpty(Subtitle) ? S(30) : S(50);
        protected RectangleF Content
        {
            get { var r = CardRect; float p = S(Pad); return new RectangleF(r.X + p, r.Y + p + HeaderHeight, r.Width - 2 * p, r.Height - 2 * p - HeaderHeight); }
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Theme.Prepare(g);
            g.Clear((Parent as TControl)?.SurfaceColor ?? Theme.Bg);
            Theme.Card(g, CardRect, S(16));
            var r = CardRect; float p = S(Pad);
            if (!string.IsNullOrEmpty(Title))
            {
                Theme.DrawText(g, Title, Theme.Font(16, true), Theme.Text, new RectangleF(r.X + p, r.Y + p - S(2), r.Width - 2 * p, S(24)));
                if (!string.IsNullOrEmpty(Subtitle))
                    Theme.DrawText(g, Subtitle, Theme.Font(12.5f), Theme.Text3, new RectangleF(r.X + p, r.Y + p + S(21), r.Width - 2 * p, S(20)));
            }
            Draw(g);
        }
        /// <summary>Platz für Kinder-Steuerelemente innerhalb der Karte (für Seitenlayout).</summary>
        public Rectangle ContentBounds => Rectangle.Round(Content);
    }

    /// <summary>Ringanzeige für eine Temperatur.</summary>
    public class GaugeCard : Card
    {
        public Metric Metric;
        public string Hardware = "";
        public float Value = float.NaN, Min = float.NaN, Max = float.NaN;
        public string Extra1Label, Extra1, Extra2Label, Extra2;
        public string Unavailable = "Nicht verfügbar";
        public Action OnUnavailableClick;
        float shown = float.NaN;
        readonly Timer anim = new Timer { Interval = 16 };
        public GaugeCard(string title, Metric m) : base(title)
        {
            Metric = m;
            anim.Tick += (s, e) =>
            {
                if (float.IsNaN(Value)) { anim.Stop(); return; }
                shown += (Value - shown) * 0.18f;
                if (Math.Abs(Value - shown) < 0.05f) { shown = Value; anim.Stop(); }
                Invalidate();
            };
        }
        public void SetValue(float v)
        {
            Value = v;
            if (float.IsNaN(v)) { shown = float.NaN; Invalidate(); return; }
            if (float.IsNaN(shown)) shown = v;
            anim.Start();
            Cursor = Cursors.Default;
        }
        protected override float HeaderHeight => S(46);
        protected override void Draw(Graphics g)
        {
            var r = CardRect; float p = S(Pad);
            Theme.DrawText(g, Hardware, Theme.Font(12.5f), Theme.Text3, new RectangleF(r.X + p, r.Y + p + S(21), r.Width - 2 * p, S(20)));
            var c = Content;
            float footer = S(46);
            float d = Math.Min(c.Width * 0.82f, c.Height - footer - S(4));
            d = Math.Max(S(60), d);
            var ring = new RectangleF(c.X + (c.Width - d) / 2, c.Y + S(2), d, d);
            float stroke = S(11);
            var rr = RectangleF.Inflate(ring, -stroke / 2, -stroke / 2);
            const float start = 135, sweep = 270;
            using (var pen = new Pen(Theme.Surface3, stroke) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawArc(pen, rr, start, sweep);
            bool has = !float.IsNaN(shown);
            float scaleMax = Metric == Metric.CpuTemp || Metric == Metric.GpuTemp ? 110 : 90;
            if (has)
            {
                var heat = HeatScale.Classify(Metric, Value);
                float frac = Math.Max(0.01f, Math.Min(1, (shown - 20) / (scaleMax - 20)));
                var col = Palette.Heat(heat);
                using (var glow = new Pen(Theme.Alpha(col, 40), stroke + S(8)) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawArc(glow, rr, start, sweep * frac);
                using (var pen = new Pen(col, stroke) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawArc(pen, rr, start, sweep * frac);
                // Warnschwelle als kleiner Strich
                float w = Metrics.Warn(Metric);
                float wa = (float)((start + sweep * Math.Min(1, (w - 20) / (scaleMax - 20))) * Math.PI / 180);
                float cx = rr.X + rr.Width / 2, cy = rr.Y + rr.Height / 2, R1 = rr.Width / 2 + stroke / 2 + S(3), R2 = R1 + S(6);
                using (var tp = new Pen(Theme.Text3, S(2)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawLine(tp, cx + (float)Math.Cos(wa) * R1, cy + (float)Math.Sin(wa) * R1, cx + (float)Math.Cos(wa) * R2, cy + (float)Math.Sin(wa) * R2);

                var num = Fmt.T(shown).ToString("0", Core.AppInfo.De);
                var nf = Theme.Font(Math.Max(22, d / Theme.Scale * 0.27f), true);
                var ns = Theme.Measure(g, num, nf); var uf = Theme.Font(15, true); var us = Theme.Measure(g, Fmt.TUnit, uf);
                float tx = ring.X + (ring.Width - ns.Width - us.Width - S(2)) / 2, ty = ring.Y + ring.Height / 2 - ns.Height * 0.62f;
                Theme.DrawText(g, num, nf, Theme.Text, tx, ty);
                Theme.DrawText(g, Fmt.TUnit, uf, Theme.Text2, tx + ns.Width + S(2), ty + S(6));
                float pw = 0; using (var mg = Graphics.FromHwnd(IntPtr.Zero)) { }
                var label = HeatScale.Label(heat); var lf = Theme.Font(12.5f, true);
                pw = S(10) * 2 + S(8) + S(6) + Theme.Measure(g, label, lf).Width;
                Palette.StatusPill(g, ring.X + (ring.Width - pw) / 2, ty + ns.Height + S(14), heat);
            }
            else
            {
                Theme.DrawText(g, "–", Theme.Font(30, true), Theme.Text3, ring, StringAlignment.Center);
                Theme.DrawText(g, Unavailable, Theme.Font(12.5f, true), OnUnavailableClick != null ? Theme.AccentText : Theme.Text3, new RectangleF(ring.X - S(20), ring.Y + ring.Height / 2 + S(22), ring.Width + S(40), S(20)), StringAlignment.Center);
            }
            // Fußzeile: Min / Max / Extra
            float fy = c.Bottom - footer + S(8);
            var cols = new List<(string, string)> { ("Min", Fmt.Temp(Min, false)), ("Max", Fmt.Temp(Max, false)) };
            if (Extra1Label != null) cols.Add((Extra1Label, Extra1 ?? "–"));
            if (Extra2Label != null) cols.Add((Extra2Label, Extra2 ?? "–"));
            using (var pen = new Pen(Theme.Grid, S(1))) g.DrawLine(pen, c.X, fy - S(6), c.Right, fy - S(6));
            float cw = c.Width / cols.Count;
            for (int i = 0; i < cols.Count; i++)
            {
                var cr = new RectangleF(c.X + i * cw, fy, cw, S(40));
                Theme.DrawText(g, cols[i].Item1, Theme.Font(11.5f), Theme.Text3, new RectangleF(cr.X, cr.Y, cr.Width, S(18)), StringAlignment.Center);
                Theme.DrawText(g, cols[i].Item2, Theme.Font(13.5f, true), Theme.Text, new RectangleF(cr.X, cr.Y + S(17), cr.Width, S(20)), StringAlignment.Center);
            }
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Cursor = float.IsNaN(Value) && OnUnavailableClick != null ? Cursors.Hand : Cursors.Default;
        }
        protected override void OnMouseClick(MouseEventArgs e) { base.OnMouseClick(e); if (float.IsNaN(Value)) OnUnavailableClick?.Invoke(); }
        protected override void Dispose(bool disposing) { if (disposing) anim.Dispose(); base.Dispose(disposing); }
    }

    public class SeriesDef
    {
        public Metric Metric; public string Name; public bool Visible = true;
        public SeriesDef(Metric m, string name = null) { Metric = m; Name = name ?? Metrics.Short(m); }
    }

    /// <summary>Liniendiagramm über die Zeit mit Legende, Warnlinie und Fadenkreuz-Tooltip.</summary>
    public class LineChart : Card
    {
        public IChartData Data;
        public readonly List<SeriesDef> Series = new List<SeriesDef>();
        public bool Percent;                 // Achse 0–100 %
        public TimeSpan? Window;              // z. B. letzte 10 Minuten
        public Func<DateTime> FixedStart, FixedEnd;
        public Metric? ThresholdMetric;
        public string EmptyText = "Noch keine Messwerte";
        Point? mouse;
        readonly List<(RectangleF r, SeriesDef s)> legendHits = new List<(RectangleF, SeriesDef)>();
        RectangleF plot;
        DateTime x0, x1;

        public LineChart(string title, string subtitle = null) : base(title, subtitle) { }
        bool legendBelow;
        protected override float HeaderHeight => legendBelow ? S(92) : S(56);

        float Conv(Metric m, float v) => Metrics.IsTemp(m) ? Fmt.T(v) : v;

        int LowerBound(DateTime t)
        {
            int lo = 0, hi = Data.Count;
            while (lo < hi) { int mid = (lo + hi) / 2; if (Data.Time(mid) < t) lo = mid + 1; else hi = mid; }
            return lo;
        }

        protected override void Draw(Graphics g)
        {
            bool below = NeedsLegendRow(g);
            if (below != legendBelow) { legendBelow = below; }
            var c = Content;
            DrawLegend(g);
            if (Data == null || Data.Count < 2)
            {
                Theme.DrawText(g, EmptyText, Theme.Font(13.5f), Theme.Text3, c, StringAlignment.Center);
                return;
            }
            x1 = FixedEnd?.Invoke() ?? Data.Time(Data.Count - 1);
            x0 = FixedStart?.Invoke() ?? (Window.HasValue ? x1 - Window.Value : Data.Time(0));
            if (x1 <= x0) x1 = x0.AddSeconds(1);
            int i0 = Math.Max(0, LowerBound(x0) - 1), i1 = Data.Count - 1;

            // Y-Bereich
            float lo, hi;
            if (Percent) { lo = 0; hi = 100; }
            else
            {
                float mn = float.MaxValue, mx = float.MinValue;
                foreach (var s in Series.Where(s => s.Visible))
                    for (int i = i0; i <= i1; i++) { var v = Data.Value(i, s.Metric); if (float.IsNaN(v)) continue; v = Conv(s.Metric, v); if (v < mn) mn = v; if (v > mx) mx = v; }
                if (mn == float.MaxValue) { mn = 30; mx = 60; }
                if (ThresholdMetric.HasValue) { var th = Fmt.T(Metrics.Warn(ThresholdMetric.Value)); if (th - mx < 12) mx = Math.Max(mx, th); }
                lo = (float)Math.Floor((mn - 3) / 10) * 10; hi = (float)Math.Ceiling((mx + 3) / 10) * 10;
                if (hi - lo < 20) hi = lo + 20;
                if (lo < 0 && mn >= 0) lo = 0;
            }

            var yf = Theme.Font(11.5f);
            float yLabelW = Theme.Measure(g, hi.ToString("0") + (Percent ? " %" : "°"), yf).Width + S(10);
            plot = new RectangleF(c.X + yLabelW, c.Y + S(6), c.Width - yLabelW - S(4), c.Height - S(30));
            float Y(float v) => plot.Bottom - (v - lo) / (hi - lo) * plot.Height;
            float X(DateTime t) => plot.X + (float)((t - x0).TotalSeconds / (x1 - x0).TotalSeconds) * plot.Width;

            // Gitter + Y-Beschriftung
            float step = Percent ? 25 : (hi - lo) > 60 ? 20 : 10;
            using (var gp = new Pen(Theme.Grid, S(1)))
                for (float v = lo; v <= hi + 0.01f; v += step)
                {
                    float y = Y(v);
                    g.DrawLine(gp, plot.X, y, plot.Right, y);
                    Theme.DrawText(g, v.ToString("0") + (Percent ? " %" : "°"), yf, Theme.Text3, new RectangleF(c.X, y - S(9), yLabelW - S(8), S(18)), StringAlignment.Far);
                }
            // X-Beschriftung
            var span = x1 - x0;
            int ticks = Math.Max(2, Math.Min(7, (int)(plot.Width / S(110))));
            string fmt = span.TotalHours >= 20 ? "dd.MM. HH:mm" : span.TotalMinutes >= 3 ? "HH:mm" : "HH:mm:ss";
            for (int k = 0; k <= ticks; k++)
            {
                var t = x0 + TimeSpan.FromTicks(span.Ticks * k / ticks);
                float x = X(t);
                var align = k == 0 ? StringAlignment.Near : k == ticks ? StringAlignment.Far : StringAlignment.Center;
                float w = S(100);
                var rx = align == StringAlignment.Near ? x : align == StringAlignment.Far ? x - w : x - w / 2;
                Theme.DrawText(g, t.ToString(fmt), yf, Theme.Text3, new RectangleF(rx, plot.Bottom + S(8), w, S(18)), align);
            }

            // Warnschwelle
            if (ThresholdMetric.HasValue)
            {
                float th = Fmt.T(Metrics.Warn(ThresholdMetric.Value));
                if (th >= lo && th <= hi)
                {
                    float y = Y(th);
                    using (var p = new Pen(Theme.Alpha(Theme.Critical, 170), S(1.3f)) { DashPattern = new[] { 4f, 3f } }) g.DrawLine(p, plot.X, y, plot.Right, y);
                    var lbl = "Warnschwelle " + Metrics.Short(ThresholdMetric.Value) + " " + Fmt.Temp(Metrics.Warn(ThresholdMetric.Value));
                    var lf = Theme.Font(11.5f, true); var ls = Theme.Measure(g, lbl, lf);
                    var lr = new RectangleF(plot.Right - ls.Width - S(14), y - S(22), ls.Width + S(12), S(18));
                    Theme.FillRound(g, lr, S(5), Theme.Alpha(Theme.Surface, 230));
                    Theme.DrawText(g, lbl, lf, Theme.Text2, lr, StringAlignment.Center);
                }
            }

            // Linien
            var visible = Series.Where(s => s.Visible).ToList();
            var clip = g.Clip;
            g.SetClip(new RectangleF(plot.X - S(2), plot.Y - S(4), plot.Width + S(4), plot.Height + S(6)));
            foreach (var s in visible)
            {
                var col = Palette.Series(s.Metric);
                var segments = BuildSegments(i0, i1, s.Metric, X, Y);
                if (visible.Count <= 2)
                    foreach (var seg in segments)
                    {
                        if (seg.Count < 2) continue;
                        using (var path = new GraphicsPath())
                        {
                            path.AddLines(seg.ToArray());
                            path.AddLine(seg[seg.Count - 1].X, seg[seg.Count - 1].Y, seg[seg.Count - 1].X, plot.Bottom);
                            path.AddLine(seg[seg.Count - 1].X, plot.Bottom, seg[0].X, plot.Bottom);
                            path.CloseFigure();
                            using (var b = new LinearGradientBrush(new RectangleF(plot.X, plot.Y - 1, plot.Width, plot.Height + 2), Theme.Alpha(col, visible.Count == 1 ? 60 : 34), Theme.Alpha(col, 0), LinearGradientMode.Vertical))
                                g.FillPath(b, path);
                        }
                    }
                using (var pen = new Pen(col, S(2)) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
                    foreach (var seg in segments) if (seg.Count >= 2) g.DrawLines(pen, seg.ToArray());
            }
            g.Clip = clip;

            // Fadenkreuz + Tooltip
            if (mouse.HasValue && plot.Contains(mouse.Value) && visible.Count > 0)
            {
                var t = x0 + TimeSpan.FromSeconds((mouse.Value.X - plot.X) / plot.Width * (x1 - x0).TotalSeconds);
                int idx = LowerBound(t);
                if (idx >= Data.Count) idx = Data.Count - 1;
                if (idx > 0 && (t - Data.Time(idx - 1)) < (Data.Time(idx) - t)) idx--;
                float x = X(Data.Time(idx));
                using (var p = new Pen(Theme.Alpha(Theme.Text2, 110), S(1))) g.DrawLine(p, x, plot.Y, x, plot.Bottom);
                var rows = new List<(Color, string, string)>();
                foreach (var s in visible)
                {
                    var v = Data.Value(idx, s.Metric);
                    rows.Add((Palette.Series(s.Metric), s.Name, Percent ? (float.IsNaN(v) ? "–" : v.ToString("0") + " %") : Fmt.Metric(s.Metric, v)));
                    if (float.IsNaN(v)) continue;
                    float y = Y(Conv(s.Metric, v));
                    using (var b = new SolidBrush(Theme.Surface)) g.FillEllipse(b, x - S(6), y - S(6), S(12), S(12));
                    using (var b = new SolidBrush(Palette.Series(s.Metric))) g.FillEllipse(b, x - S(4), y - S(4), S(8), S(8));
                }
                DrawTooltip(g, Data.Time(idx).ToString(span.TotalHours >= 20 ? "dd.MM. HH:mm:ss" : "HH:mm:ss"), rows, x);
            }
        }

        List<List<PointF>> BuildSegments(int i0, int i1, Metric m, Func<DateTime, float> X, Func<float, float> Y)
        {
            var segs = new List<List<PointF>>();
            var cur = new List<PointF>();
            int n = i1 - i0 + 1;
            bool decimate = n > plot.Width * 1.5f;
            int lastCol = int.MinValue; float bMin = 0, bMax = 0, bFirst = 0, bLast = 0; float bx = 0; bool open = false;
            double gapLimit = Math.Max(15, (x1 - x0).TotalSeconds / Math.Max(1, n) * 6);
            DateTime prevT = DateTime.MinValue;
            void Flush()
            {
                if (!open) return;
                cur.Add(new PointF(bx, Y(bFirst)));
                if (bMin != bFirst && bMin != bLast) cur.Add(new PointF(bx, Y(bMin)));
                if (bMax != bFirst && bMax != bLast) cur.Add(new PointF(bx, Y(bMax)));
                if (bLast != bFirst) cur.Add(new PointF(bx, Y(bLast)));
                open = false;
            }
            for (int i = i0; i <= i1; i++)
            {
                var v = Data.Value(i, m); var t = Data.Time(i);
                bool gap = float.IsNaN(v) || (prevT != DateTime.MinValue && (t - prevT).TotalSeconds > gapLimit);
                prevT = t;
                if (gap)
                {
                    Flush();
                    if (cur.Count > 0) { segs.Add(cur); cur = new List<PointF>(); }
                    if (float.IsNaN(v)) continue;
                }
                v = Conv(m, v);
                float x = X(t);
                if (!decimate) { cur.Add(new PointF(x, Y(v))); continue; }
                int col = (int)x;
                if (col != lastCol) { Flush(); lastCol = col; bx = x; bMin = bMax = bFirst = bLast = v; open = true; }
                else { bMin = Math.Min(bMin, v); bMax = Math.Max(bMax, v); bLast = v; }
            }
            Flush();
            if (cur.Count > 0) segs.Add(cur);
            return segs;
        }

        string LegendLabel(SeriesDef s)
        {
            string val = "";
            if (Data != null && Data.Count > 0 && FixedEnd == null)
            {
                var v = Data.Value(Data.Count - 1, s.Metric);
                val = Percent ? (float.IsNaN(v) ? "" : v.ToString("0") + " %") : (float.IsNaN(v) ? "" : Fmt.Temp(v));
            }
            return s.Name + (val.Length > 0 ? "  " + val : "");
        }
        float LegendWidth(Graphics g)
        {
            var f = Theme.Font(12.5f, true); float w = 0;
            foreach (var s in Series) w += Theme.Measure(g, LegendLabel(s), f).Width + S(42);
            return w;
        }
        bool NeedsLegendRow(Graphics g)
        {
            var r = CardRect; float p = S(Pad);
            float titleW = Math.Max(Theme.Measure(g, Title ?? "", Theme.Font(16, true)).Width, Theme.Measure(g, Subtitle ?? "", Theme.Font(12.5f)).Width);
            return LegendWidth(g) > r.Width - 2 * p - titleW - S(24);
        }
        void DrawLegend(Graphics g)
        {
            legendHits.Clear();
            var r = CardRect; float p = S(Pad);
            float x = r.Right - p; float y = r.Y + p + S(1);
            if (legendBelow) { x = r.X + p + LegendWidth(g) - S(6); y = r.Y + p + S(50); }
            var f = Theme.Font(12.5f, true);
            for (int i = Series.Count - 1; i >= 0; i--)
            {
                var s = Series[i];
                string label = LegendLabel(s);
                var ts = Theme.Measure(g, label, f);
                float w = ts.Width + S(36);
                var lr = new RectangleF(x - w, y, w, S(28));
                Theme.FillRound(g, lr, S(14), s.Visible ? Theme.Surface2 : Theme.Surface);
                Theme.StrokeRound(g, lr, S(14), s.Visible ? Theme.Border : Theme.Grid);
                var col = Palette.Series(s.Metric);
                using (var pen = new Pen(s.Visible ? col : Theme.Alpha(col, 70), S(3)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawLine(pen, lr.X + S(12), lr.Y + lr.Height / 2, lr.X + S(22), lr.Y + lr.Height / 2);
                Theme.DrawText(g, label, f, s.Visible ? Theme.Text : Theme.Text3, new RectangleF(lr.X + S(28), lr.Y, ts.Width + S(4), lr.Height));
                legendHits.Add((lr, s));
                x -= w + S(6);
            }
        }

        void DrawTooltip(Graphics g, string head, List<(Color c, string name, string val)> rows, float x)
        {
            var hf = Theme.Font(12.5f, true); var f = Theme.Font(12.5f); var vf = Theme.Font(12.5f, true);
            float nameW = rows.Max(r => Theme.Measure(g, r.name, f).Width), valW = rows.Max(r => Theme.Measure(g, r.val, vf).Width);
            float w = Math.Max(Theme.Measure(g, head, hf).Width, S(22) + nameW + S(18) + valW) + S(24);
            float h = S(34) + rows.Count * S(22);
            float tx = x + S(14); if (tx + w > plot.Right) tx = x - w - S(14);
            float ty = plot.Y + S(6);
            var tr = new RectangleF(tx, ty, w, h);
            Theme.FillRound(g, new RectangleF(tr.X, tr.Y + S(3), tr.Width, tr.Height), S(10), Color.FromArgb(24, 20, 50, 100));
            Theme.FillRound(g, tr, S(10), Theme.Surface);
            Theme.StrokeRound(g, tr, S(10), Theme.Border);
            Theme.DrawText(g, head, hf, Theme.Text, new RectangleF(tr.X + S(12), tr.Y + S(8), w, S(18)));
            for (int i = 0; i < rows.Count; i++)
            {
                float ry = tr.Y + S(32) + i * S(22);
                using (var b = new SolidBrush(rows[i].c)) g.FillEllipse(b, tr.X + S(12), ry + S(5), S(9), S(9));
                Theme.DrawText(g, rows[i].name, f, Theme.Text2, new RectangleF(tr.X + S(28), ry, nameW + S(4), S(19)));
                Theme.DrawText(g, rows[i].val, vf, Theme.Text, new RectangleF(tr.Right - S(12) - valW - S(4), ry, valW + S(4), S(19)), StringAlignment.Far);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            mouse = e.Location;
            Cursor = legendHits.Any(h => h.r.Contains(e.Location)) ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
        protected override void OnMouseLeave(EventArgs e) { mouse = null; base.OnMouseLeave(e); }
        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            foreach (var h in legendHits)
                if (h.r.Contains(e.Location))
                {
                    if (h.s.Visible && Series.Count(s => s.Visible) == 1) return; // mindestens eine Reihe sichtbar
                    h.s.Visible = !h.s.Visible; Invalidate(); return;
                }
        }
    }

    /// <summary>Horizontale Auslastungsbalken (CPU, GPU, RAM).</summary>
    public class LoadCard : Card
    {
        public readonly List<(string name, Metric m, float v, string extra)> Rows = new List<(string, Metric, float, string)>();
        public LoadCard() : base("Auslastung") { }
        protected override float HeaderHeight => S(36);
        protected override void Draw(Graphics g)
        {
            var c = Content;
            if (Rows.Count == 0) return;
            float rowH = S(42);
            for (int i = 0; i < Rows.Count; i++)
            {
                var (name, m, v, extra) = Rows[i];
                float y = c.Y + i * rowH;
                Theme.DrawText(g, name, Theme.Font(13.5f, true), Theme.Text, new RectangleF(c.X, y, c.Width * 0.6f, S(20)));
                var vs = float.IsNaN(v) ? "–" : v.ToString("0") + " %";
                Theme.DrawText(g, vs + (string.IsNullOrEmpty(extra) ? "" : "  ·  " + extra), Theme.Font(12.5f), Theme.Text2, new RectangleF(c.X, y, c.Width, S(20)), StringAlignment.Far);
                var br = new RectangleF(c.X, y + S(24), c.Width, S(7));
                Theme.FillRound(g, br, S(4), Theme.Surface3);
                if (!float.IsNaN(v) && v > 0.5f)
                {
                    var fr = new RectangleF(br.X, br.Y, Math.Max(S(8), br.Width * Math.Min(1, v / 100)), br.Height);
                    var col = Palette.Series(m);
                    using (var b = new LinearGradientBrush(new RectangleF(fr.X - 1, fr.Y, fr.Width + 2, fr.Height), Theme.Mix(col, Color.White, 0.35f), col, LinearGradientMode.Horizontal))
                    using (var p = Theme.Round(fr, S(4))) g.FillPath(b, p);
                }
            }
        }
    }

    /// <summary>Kennzahl-Kachel: Titel, große Zahl, Zusatz, Status.</summary>
    public class StatTile : Card
    {
        public Metric Metric; public float Max = float.NaN, Avg = float.NaN; public TimeSpan Above; public bool HasAbove;
        public StatTile(string title, Metric m) : base(title) { Metric = m; Pad = 18; }
        protected override float HeaderHeight => S(26);
        protected override void Draw(Graphics g)
        {
            var c = Content;
            var col = Palette.Series(Metric);
            using (var b = new SolidBrush(col)) g.FillEllipse(b, CardRect.Right - S(Pad) - S(10), CardRect.Y + S(Pad) + S(5), S(10), S(10));
            if (float.IsNaN(Max)) { Theme.DrawText(g, "Keine Daten", Theme.Font(13.5f), Theme.Text3, new RectangleF(c.X, c.Y, c.Width, S(40))); return; }
            var num = Fmt.T(Max).ToString("0", Core.AppInfo.De);
            var nf = Theme.Font(34, true); var ns = Theme.Measure(g, num, nf);
            Theme.DrawText(g, num, nf, Theme.Text, c.X - S(2), c.Y - S(4));
            Theme.DrawText(g, Fmt.TUnit + " max.", Theme.Font(13, true), Theme.Text2, c.X + ns.Width + S(2), c.Y + S(18));
            Theme.DrawText(g, "Ø " + Fmt.Temp(Avg) + (HasAbove && Above.TotalSeconds > 0 ? "  ·  " + Fmt.Duration(Above) + " über Schwelle" : ""), Theme.Font(12.5f), Theme.Text2, new RectangleF(c.X, c.Y + S(46), c.Width, S(18)));
            Palette.StatusPill(g, c.X, c.Y + S(80), HeatScale.Classify(Metric, Max));
        }
    }

    /// <summary>"Wie lange war es wie warm?" – 100-%-Balken je Komponente.</summary>
    public class HeatShareCard : Card
    {
        public TestSession Session;
        readonly List<(RectangleF r, string tip)> hits = new List<(RectangleF, string)>();
        Point? mouse;
        public HeatShareCard() : base("Wie lange war es wie warm?", "Zeitanteil je Temperaturbereich") { }
        protected override float HeaderHeight => S(56);
        protected override void Draw(Graphics g)
        {
            hits.Clear();
            var c = Content;
            // Legende
            float lx = c.X;
            foreach (Heat h in Enum.GetValues(typeof(Heat)))
            {
                using (var b = new SolidBrush(Palette.Heat(h))) Theme.FillRound(g, new RectangleF(lx, c.Y + S(4), S(10), S(10)), S(3), Palette.Heat(h));
                var l = HeatScale.Label(h); var lw = Theme.Measure(g, l, Theme.Font(12)).Width;
                Theme.DrawText(g, l, Theme.Font(12), Theme.Text2, new RectangleF(lx + S(15), c.Y, lw + S(4), S(18)));
                lx += lw + S(32);
            }
            if (Session == null) return;
            float y = c.Y + S(34);
            float labelW = S(100), rowH = S(42);
            foreach (var m in Metrics.Temps)
            {
                var shares = Session.HeatShares(m, out int n);
                if (n == 0) continue;
                Theme.DrawText(g, Metrics.Short(m), Theme.Font(13, true), Theme.Text, new RectangleF(c.X, y, labelW, S(22)));
                var bar = new RectangleF(c.X + labelW, y + S(3), c.Width - labelW - S(94), S(16));
                float x = bar.X; float gap = S(2);
                int segs = shares.Count(s => s > 0.0005);
                float usable = bar.Width - gap * Math.Max(0, segs - 1);
                int k = 0;
                for (int h = 0; h < 4; h++)
                {
                    if (shares[h] <= 0.0005) continue;
                    float w = Math.Max(S(3), (float)(usable * shares[h]));
                    var sr = new RectangleF(x, bar.Y, w, bar.Height);
                    using (var p = SegPath(sr, k == 0, k == segs - 1, S(5))) using (var b = new SolidBrush(Palette.Heat((Heat)h))) g.FillPath(b, p);
                    var dur = TimeSpan.FromSeconds(shares[h] * n * Session.IntervalSec);
                    hits.Add((sr, Metrics.Short(m) + " · " + HeatScale.Label((Heat)h) + ": " + (shares[h] * 100).ToString("0", Core.AppInfo.De) + " % (" + Fmt.Duration(dur) + ")"));
                    x += w + gap; k++;
                }
                Theme.DrawText(g, (shares[0] * 100).ToString("0", Core.AppInfo.De) + " % normal", Theme.Font(12), Theme.Text2, new RectangleF(bar.Right + S(6), y, S(88), S(22)), StringAlignment.Far);
                y += rowH;
            }
            if (mouse.HasValue)
                foreach (var hh in hits)
                    if (hh.r.Contains(mouse.Value))
                    {
                        var f = Theme.Font(12.5f, true); var ts = Theme.Measure(g, hh.tip, f);
                        var tr = new RectangleF(Math.Min(mouse.Value.X + S(10), Width - ts.Width - S(30)), hh.r.Bottom + S(6), ts.Width + S(20), S(28));
                        Theme.FillRound(g, tr, S(8), Theme.Surface); Theme.StrokeRound(g, tr, S(8), Theme.Border);
                        Theme.DrawText(g, hh.tip, f, Theme.Text, tr, StringAlignment.Center);
                    }
        }
        static GraphicsPath SegPath(RectangleF r, bool roundL, bool roundR, float rad)
        {
            var p = new GraphicsPath(); float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
            if (roundL) { p.AddArc(r.X, r.Y, d, d, 180, 90); } else p.AddLine(r.X, r.Y, r.X, r.Y);
            if (roundR) { p.AddArc(r.Right - d, r.Y, d, d, 270, 90); p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); }
            else { p.AddLine(r.Right, r.Y, r.Right, r.Bottom); }
            if (roundL) p.AddArc(r.X, r.Bottom - d, d, d, 90, 90); else p.AddLine(r.X, r.Bottom, r.X, r.Bottom);
            p.CloseFigure(); return p;
        }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); mouse = e.Location; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { mouse = null; base.OnMouseLeave(e); }
    }

    /// <summary>Temperaturverteilung als Histogramm, umschaltbar je Komponente.</summary>
    public class HistogramCard : Card
    {
        public TestSession Session;
        public readonly ChipGroup Chips = new ChipGroup("CPU", "GPU", "Board", "SSD") { FontSize = 12 };
        Point? mouse;
        readonly List<(RectangleF r, string tip)> hits = new List<(RectangleF, string)>();
        public HistogramCard() : base("Temperaturverteilung", "Wie oft welche Temperatur gemessen wurde")
        {
            Controls.Add(Chips);
            Chips.SelectedChanged += i => Invalidate();
        }
        protected override float HeaderHeight => S(56);
        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            var r = CardRect; int w = Math.Min(Chips.PreferredWidth(), (int)(r.Width * 0.5f));
            Chips.SetBounds((int)(r.Right - S(Pad) - w), (int)(r.Y + S(Pad) - S(4)), w, (int)S(34));
        }
        protected override void Draw(Graphics g)
        {
            hits.Clear();
            var c = Content;
            if (Session == null || Session.Count == 0) { Theme.DrawText(g, "Noch keine Messwerte", Theme.Font(13.5f), Theme.Text3, c, StringAlignment.Center); return; }
            var m = Metrics.Temps[Math.Max(0, Chips.Selected)];
            var vals = new List<float>();
            for (int i = 0; i < Session.Count; i++) { var v = Session.Value(i, m); if (!float.IsNaN(v)) vals.Add(Fmt.T(v)); }
            if (vals.Count == 0) { Theme.DrawText(g, "Für " + Metrics.Short(m) + " gibt es keine Messwerte", Theme.Font(13.5f), Theme.Text3, c, StringAlignment.Center); return; }
            float mn = vals.Min(), mx = vals.Max();
            int bw = (mx - mn) > 40 ? 5 : 2;
            int b0 = (int)Math.Floor(mn / bw) * bw, b1 = (int)Math.Floor(mx / bw) * bw;
            int nb = (b1 - b0) / bw + 1;
            var counts = new int[nb];
            foreach (var v in vals) counts[Math.Min(nb - 1, (int)((v - b0) / bw))]++;
            int cmax = counts.Max();
            var plot = new RectangleF(c.X, c.Y + S(4), c.Width, c.Height - S(30));
            float gap = S(2); float barW = Math.Max(S(2), (plot.Width - gap * (nb - 1)) / nb);
            float maxShare = (float)cmax / vals.Count;
            using (var gp = new Pen(Theme.Grid, S(1))) g.DrawLine(gp, plot.X, plot.Bottom, plot.Right, plot.Bottom);
            var col = Palette.Series(m);
            for (int i = 0; i < nb; i++)
            {
                float x = plot.X + i * (barW + gap);
                float h = counts[i] == 0 ? 0 : Math.Max(S(3), plot.Height * counts[i] / cmax);
                var br = new RectangleF(x, plot.Bottom - h, barW, h);
                bool hov = mouse.HasValue && mouse.Value.X >= x && mouse.Value.X < x + barW + gap && plot.Contains(mouse.Value);
                if (h > 0)
                    using (var p = TopRound(br, Math.Min(S(4), barW / 2))) using (var b = new SolidBrush(hov ? Theme.Mix(col, Color.Black, 0.12f) : col)) g.FillPath(b, p);
                hits.Add((new RectangleF(x, plot.Y, barW + gap, plot.Height),
                    (b0 + i * bw) + "–" + (b0 + (i + 1) * bw) + " " + Fmt.TUnit + ": " + ((float)counts[i] / vals.Count * 100).ToString("0.#", Core.AppInfo.De) + " % der Zeit"));
                int every = Math.Max(1, (int)Math.Ceiling(S(44) / (barW + gap)));
                if (i % every == 0)
                    Theme.DrawText(g, (b0 + i * bw) + "°", Theme.Font(11.5f), Theme.Text3, new RectangleF(x - S(10), plot.Bottom + S(6), barW + S(20), S(18)), StringAlignment.Center);
            }
            if (mouse.HasValue)
                foreach (var hh in hits)
                    if (hh.r.Contains(mouse.Value))
                    {
                        var f = Theme.Font(12.5f, true); var ts = Theme.Measure(g, hh.tip, f);
                        var tr = new RectangleF(Math.Max(c.X, Math.Min(mouse.Value.X - ts.Width / 2, c.Right - ts.Width - S(20))), plot.Y, ts.Width + S(20), S(28));
                        Theme.FillRound(g, tr, S(8), Theme.Surface); Theme.StrokeRound(g, tr, S(8), Theme.Border);
                        Theme.DrawText(g, hh.tip, f, Theme.Text, tr, StringAlignment.Center);
                    }
        }
        static GraphicsPath TopRound(RectangleF r, float rad)
        {
            var p = new GraphicsPath(); float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
            if (d < 1) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddLine(r.Right, r.Bottom, r.X, r.Bottom); p.CloseFigure(); return p;
        }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); mouse = e.Location; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { mouse = null; base.OnMouseLeave(e); }
    }
}
