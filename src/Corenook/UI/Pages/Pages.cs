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
    // ======================= Übersicht =======================
    public class OverviewPage : Page
    {
        readonly GaugeCard cpu = new GaugeCard("Prozessor", Metric.CpuTemp) { Extra1Label = "Auslastung" };
        readonly GaugeCard gpu = new GaugeCard("Grafikkarte", Metric.GpuTemp) { Extra1Label = "Auslastung" };
        readonly GaugeCard board = new GaugeCard("Mainboard", Metric.BoardTemp) { Extra1Label = "Lüfter" };
        readonly GaugeCard disk = new GaugeCard("SSD", Metric.DiskTemp);
        readonly LineChart chart = new LineChart("Temperaturverlauf", "Letzte 10 Minuten");
        readonly LoadCard load = new LoadCard();
        readonly TestTeaser teaser = new TestTeaser();
        readonly ListCard procs = new ListCard("Größte Verbraucher") { RowH = 34, ValueWidth = 90, Pad = 16 };

        public OverviewPage()
        {
            foreach (var m in Metrics.Temps) chart.Series.Add(new SeriesDef(m));
            chart.Window = TimeSpan.FromMinutes(10);
            chart.Data = new LiveChartData(App.Hub.Live);
            Controls.AddRange(new Control[] { cpu, gpu, board, disk, chart, load, teaser, procs });
            App.ViewModeChanged += () => { if (App.Advanced) App.Procs.Acquire(); else if (procsAcquired) App.Procs.Release(); procsAcquired = App.Advanced; PerformLayout(); };
            if (App.Advanced) { App.Procs.Acquire(); procsAcquired = true; }
            cpu.OnUnavailableClick = () => App.Main.ShowSettings();
            board.OnUnavailableClick = () => App.Main.ShowSettings();
        }

        bool procsAcquired;
        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int pad = (int)S(20), gap = (int)S(12);
            int w = Width - 2 * pad, h = Height - 2 * pad;
            board.Visible = disk.Visible = chart.Visible = App.Advanced;
            procs.Visible = App.Advanced;
            if (!App.Advanced)
            {
                // Einfach: zwei große Anzeigen, Auslastung und Langzeittest
                int gh = Math.Max((int)S(300), (int)(h * 0.6f));
                int gw2 = (w - gap) / 2;
                cpu.SetBounds(pad, pad, gw2, gh); gpu.SetBounds(pad + gw2 + gap, pad, w - gw2 - gap, gh);
                int y3 = pad + gh + gap, h3 = Height - pad - y3;
                load.SetBounds(pad, y3, gw2, h3); teaser.SetBounds(pad + gw2 + gap, y3, w - gw2 - gap, h3);
                return;
            }
            int top = Math.Max((int)S(262), Math.Min((int)S(320), (int)(h * 0.44f)));
            int gw = (w - 3 * gap) / 4;
            var gs = new[] { cpu, gpu, board, disk };
            for (int i = 0; i < 4; i++) gs[i].SetBounds(pad + i * (gw + gap), pad, i == 3 ? w - 3 * (gw + gap) : gw, top);
            int y2 = pad + top + gap, h2 = Height - pad - y2;
            int rw = Math.Max((int)S(300), (int)(w * 0.3f));
            chart.SetBounds(pad, y2, w - rw - gap, h2);
            int lh = Math.Min((int)S(204), (int)(h2 * 0.55f));
            if (App.Advanced)
            {
                // Erweitert: Auslastung + Live-Prozesse statt Langzeit-Teaser
                chart.SetBounds(pad, y2, w - rw - gap, h2);
                load.SetBounds(pad + w - rw, y2, rw, lh);
                procs.SetBounds(pad + w - rw, y2 + lh + gap, rw, h2 - lh - gap);
                teaser.Visible = false;
                return;
            }
            teaser.Visible = true;
            load.SetBounds(pad + w - rw, y2, rw, lh);
            teaser.SetBounds(pad + w - rw, y2 + lh + gap, rw, h2 - lh - gap);
        }

        public override void OnData()
        {
            var hub = App.Hub; var c = hub.Current;
            void G(GaugeCard g, Metric m, string hw)
            {
                g.Hardware = string.IsNullOrEmpty(hw) ? (hub.HasData ? "Kein Sensor lesbar" : "Sensoren werden gelesen …") : hw;
                g.Min = hub.SessionMin[(int)m]; g.Max = hub.SessionMax[(int)m];
                g.SetValue(c[(int)m]);
            }
            G(cpu, Metric.CpuTemp, hub.CpuName + (hub.CpuTempApprox && !string.IsNullOrEmpty(hub.CpuName) ? " · Windows-Messwert" : "")); G(gpu, Metric.GpuTemp, hub.GpuName + (hub.GpuTempShared && !string.IsNullOrEmpty(hub.GpuName) ? " · Chip-Temperatur" : "")); G(board, Metric.BoardTemp, hub.BoardName); G(disk, Metric.DiskTemp, hub.DiskName);
            cpu.Extra1 = Fmt.Metric(Metric.CpuLoad, c[(int)Metric.CpuLoad]);
            gpu.Extra1 = Fmt.Metric(Metric.GpuLoad, c[(int)Metric.GpuLoad]);
            board.Extra1 = Fmt.Metric(Metric.Fan, c[(int)Metric.Fan]).Replace(" U/min", "");
            bool needDriver = !hub.IsDemo && hub.HasData && PawnIO.Supported && !PawnIO.IsInstalledCached && float.IsNaN(c[(int)Metric.CpuTemp]);
            cpu.Unavailable = needDriver ? "Treiber fehlt – hier einrichten" : "Nicht verfügbar";
            board.Unavailable = needDriver ? "Treiber fehlt – hier einrichten" : "Nicht verfügbar";
            cpu.OnUnavailableClick = needDriver ? () => App.Main.ShowSettings() : (Action)null;
            board.OnUnavailableClick = cpu.OnUnavailableClick;

            load.Rows.Clear();
            load.Rows.Add(("Prozessor", Metric.CpuLoad, c[(int)Metric.CpuLoad], Fmt.Metric(Metric.CpuClock, c[(int)Metric.CpuClock])));
            load.Rows.Add(("Grafikkarte", Metric.GpuLoad, c[(int)Metric.GpuLoad], float.IsNaN(c[(int)Metric.GpuPower]) ? "" : Fmt.Metric(Metric.GpuPower, c[(int)Metric.GpuPower])));
            load.Rows.Add(("Arbeitsspeicher", Metric.RamLoad, c[(int)Metric.RamLoad], ""));
            load.Invalidate(); chart.Invalidate(); teaser.UpdateState();
            if (App.Advanced)
            {
                var ps = App.Procs.Latest;
                int n = Math.Max(1, (int)((procs.Height - S(80)) / S(40)));
                procs.SetRows(ps == null ? new List<ListRow>() : ps.Cpu.Take(n).Select(p => new ListRow { Title = p.name, Value = p.v.ToString("0", AppInfo.De) + " %" }));
                procs.EmptyText = "Wird gemessen …";
            }
            foreach (var g in new[] { cpu, gpu, board, disk }) g.Invalidate();
        }

        /// <summary>Karte, die zum Langzeittest einlädt bzw. den laufenden Test zeigt.</summary>
        class TestTeaser : Card
        {
            readonly TButton btn = new TButton("Langzeittest einrichten") { FontSize = 13.5f };
            public TestTeaser() : base("Langzeittest")
            {
                Controls.Add(btn);
                btn.Icon = Icons.Play;
                btn.Click += (s, e) => App.Main.ShowPage(Nav.LongTest);
            }
            public void UpdateState()
            {
                var t = App.Recorder.Running ? "Bericht ansehen" : "Langzeittest einrichten";
                if (btn.Text != t) { btn.Text = t; btn.Icon = App.Recorder.Running ? (Action<Graphics, RectangleF, Color>)Icons.Chart : Icons.Play; PerformLayout(); }
                Invalidate();
            }
            protected override float HeaderHeight => S(30);
            protected override void OnLayout(LayoutEventArgs e)
            {
                base.OnLayout(e);
                var c = Content; int bh = (int)S(40);
                btn.SetBounds((int)c.X, (int)(c.Bottom - bh), (int)c.Width, bh);
            }
            protected override void Draw(Graphics g)
            {
                var c = Content;
                var ir = new RectangleF(CardRect.Right - S(Pad) - S(36), CardRect.Y + S(Pad) - S(4), S(36), S(36));
                Theme.FillRound(g, ir, S(10), Theme.AccentSoft);
                Icons.Clock(g, RectangleF.Inflate(ir, -S(7), -S(7)), Theme.AccentText);
                var avail = new RectangleF(c.X, c.Y + S(4), c.Width, c.Height - S(52));
                if (App.Recorder.Running)
                {
                    var s = App.Recorder.Session;
                    var el = DateTime.Now - s.Start;
                    Theme.DrawText(g, Fmt.Clock(el), Theme.Font(26, true), Theme.Text, new RectangleF(avail.X, avail.Y, avail.Width, S(34)));
                    Theme.DrawText(g, s.PlannedMinutes > 0 ? "von " + Fmt.Duration(TimeSpan.FromMinutes(s.PlannedMinutes)) + " · " + s.Count + " Messwerte" : "unbegrenzt · " + s.Count + " Messwerte",
                        Theme.Font(12.5f), Theme.Text2, new RectangleF(avail.X, avail.Y + S(36), avail.Width, S(18)));
                    if (s.PlannedMinutes > 0)
                    {
                        var pr = new RectangleF(avail.X, avail.Y + S(64), avail.Width, S(8));
                        Theme.FillRound(g, pr, S(4), Theme.Surface3);
                        float f = (float)Math.Min(1, el.TotalMinutes / s.PlannedMinutes);
                        if (f > 0) using (var b = Theme.AccentBrush(pr)) using (var p = Theme.Round(new RectangleF(pr.X, pr.Y, Math.Max(S(8), pr.Width * f), pr.Height), S(4))) g.FillPath(b, p);
                    }
                }
                else
                    Theme.Wrap(g, "Zeichnet im Hintergrund auf, während du deinen PC ganz normal nutzt.", Theme.Font(13), Theme.Text2, avail);
            }
        }
    }

    // ======================= Sensoren =======================
    public class SensorsPage : Page
    {
        readonly ChipGroup filter = new ChipGroup("Alle", "Temperaturen", "Auslastung", "Takt", "Lüfter", "Leistung");
        readonly TButton reset = new TButton("Min/Max zurücksetzen", ButtonKind.Secondary) { FontSize = 13 };
        readonly TButton fanTest = new TButton("Lüftertest", ButtonKind.Secondary) { FontSize = 13, Icon = Icons.Fan };
        readonly SensorList list = new SensorList();
        public SensorsPage()
        {
            Controls.AddRange(new Control[] { filter, reset, fanTest, list });
            fanTest.Click += (s, e) => FanTestDialog.Run(App.Main);
            if (!AppInfo.IsWindows && !App.Hub.IsDemo) fanTest.Visible = false; // Lüfter lassen sich unter Linux/macOS nicht steuern
            filter.SelectedChanged += i => { list.Filter = i; list.ScrollY = 0; list.Invalidate(); };
            reset.Click += (s, e) => App.Hub.ResetMinMax();
        }
        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int pad = (int)S(20);
            filter.SetBounds(pad + (int)S(4), pad, filter.PreferredWidth(), (int)S(40));
            int rw = reset.PreferredWidth();
            reset.SetBounds(Width - pad - rw - (int)S(4), pad, rw, (int)S(40));
            int fw = fanTest.PreferredWidth();
            fanTest.SetBounds(reset.Left - (int)S(8) - fw, pad, fw, (int)S(40));
            list.SetBounds(pad, pad + (int)S(52), Width - 2 * pad, Height - 2 * pad - (int)S(52));
        }
        public override void OnData() { list.Invalidate(); }

        class SensorList : Card
        {
            public int Filter;
            public int ScrollY;
            int contentH, maxScroll;
            bool drag; int dragY, dragScroll;
            protected override bool HandlesWheel => true;
            public SensorList() { Pad = 8; }
            /// <summary>Setzt die Scrollposition – nie über das Ende hinaus (sonst springt die Liste kurz nach oben/unten).</summary>
            void ScrollTo(int v)
            {
                v = Math.Max(0, Math.Min(maxScroll, v));
                if (v == ScrollY) return;
                ScrollY = v; Invalidate();
            }
            static int Order(HwKind k) => k switch { HwKind.Cpu => 0, HwKind.Gpu => 1, HwKind.Board => 2, HwKind.Memory => 3, HwKind.Storage => 4, _ => 5 };
            bool Pass(SensorReading r) => !(!App.Advanced && r.Kind == SKind.Voltage) && Filter switch
            {
                1 => r.Kind == SKind.Temperature, 2 => r.Kind == SKind.Load, 3 => r.Kind == SKind.Clock, 4 => r.Kind == SKind.Fan, 5 => r.Kind == SKind.Power,
                _ => true
            };
            static string KindName(SKind k) => k switch { SKind.Temperature => "Temperaturen", SKind.Load => "Auslastung", SKind.Clock => "Takt", SKind.Fan => "Lüfter", SKind.Power => "Leistung", SKind.Voltage => "Spannung", _ => "Sonstiges" };

            protected override void Draw(Graphics g)
            {
                var c = Content;
                var groups = App.Hub.Readings.Where(Pass).GroupBy(r => r.Hardware).OrderBy(gr => Order(gr.First().HwKind)).ThenBy(gr => gr.Key).ToList();
                float colVal = c.Width * 0.46f, colMin = c.Width * 0.58f, colMax = c.Width * 0.7f, colBar = c.Width * 0.8f;
                var hf = Theme.Font(11.5f, true);
                float headerH = S(40);
                // Kopfzeile
                var hr = new RectangleF(c.X + S(16), c.Y, c.Width - S(32), headerH);
                Theme.DrawText(g, "SENSOR", hf, Theme.Text3, new RectangleF(hr.X, hr.Y, colVal, hr.Height));
                Theme.DrawText(g, "AKTUELL", hf, Theme.Text3, new RectangleF(hr.X + colVal - S(100), hr.Y, S(100), hr.Height), StringAlignment.Far);
                Theme.DrawText(g, "MIN", hf, Theme.Text3, new RectangleF(hr.X + colMin - S(100), hr.Y, S(100), hr.Height), StringAlignment.Far);
                Theme.DrawText(g, "MAX", hf, Theme.Text3, new RectangleF(hr.X + colMax - S(100), hr.Y, S(100), hr.Height), StringAlignment.Far);
                using (var p = new Pen(Theme.Grid)) g.DrawLine(p, c.X, c.Y + headerH, c.Right, c.Y + headerH);

                var view = new RectangleF(c.X, c.Y + headerH + 1, c.Width, c.Height - headerH - 1);
                var clip = g.Clip; g.SetClip(view);
                float y = view.Y - ScrollY + S(6);
                float rowH = S(34);
                if (groups.Count == 0)
                    Theme.DrawText(g, App.Hub.HasData ? "Keine Sensoren in dieser Kategorie" : "Sensoren werden gelesen …", Theme.Font(13.5f), Theme.Text3, view, StringAlignment.Center);
                foreach (var gr in groups)
                {
                    var first = gr.First();
                    var col = first.HwKind switch { HwKind.Cpu => Theme.SeriesCpu, HwKind.Gpu => Theme.SeriesGpu, HwKind.Board => Theme.SeriesBoard, HwKind.Storage => Theme.SeriesDisk, _ => Theme.Text3 };
                    var gh = new RectangleF(c.X + S(8), y, c.Width - S(16), S(40));
                    if (gh.Bottom > view.Y && gh.Y < view.Bottom)
                    {
                        Theme.FillRound(g, new RectangleF(gh.X, gh.Y + S(4), gh.Width, S(32)), S(9), Theme.Surface2);
                        Theme.FillRound(g, new RectangleF(gh.X + S(10), gh.Y + S(15), S(10), S(10)), S(3), col);
                        Theme.DrawText(g, gr.Key, Theme.Font(13.5f, true), Theme.Text, new RectangleF(gh.X + S(28), gh.Y + S(4), gh.Width - S(40), S(32)));
                    }
                    y += S(44);
                    foreach (var kg in gr.GroupBy(r => r.Kind).OrderBy(k => (int)k.Key))
                    {
                        if (Filter == 0)
                        {
                            if (y + S(24) > view.Y && y < view.Bottom)
                                Theme.DrawText(g, KindName(kg.Key), Theme.Font(12, true), Theme.Text3, new RectangleF(c.X + S(16), y, S(200), S(22)));
                            y += S(24);
                        }
                        foreach (var r in kg)
                        {
                            if (y + rowH > view.Y && y < view.Bottom)
                            {
                                var rr = new RectangleF(c.X + S(16), y, c.Width - S(32), rowH);
                                Theme.DrawText(g, r.Name, Theme.Font(13.5f), Theme.Text, new RectangleF(rr.X, rr.Y, colVal - S(120), rowH));
                                Theme.DrawText(g, Fmt.Value(r.Value, r.Kind), Theme.Font(13.5f, true), Theme.Text, new RectangleF(rr.X + colVal - S(120), rr.Y, S(120), rowH), StringAlignment.Far);
                                Theme.DrawText(g, Fmt.Value(r.Min, r.Kind), Theme.Font(13), Theme.Text2, new RectangleF(rr.X + colMin - S(110), rr.Y, S(110), rowH), StringAlignment.Far);
                                Theme.DrawText(g, Fmt.Value(r.Max, r.Kind), Theme.Font(13), Theme.Text2, new RectangleF(rr.X + colMax - S(110), rr.Y, S(110), rowH), StringAlignment.Far);
                                float frac = float.NaN; Color bc = col;
                                if (r.Kind == SKind.Temperature) { frac = (r.Value - 20) / 80f; var m = first.HwKind == HwKind.Gpu ? Metric.GpuTemp : first.HwKind == HwKind.Storage ? Metric.DiskTemp : first.HwKind == HwKind.Board ? Metric.BoardTemp : Metric.CpuTemp; bc = Palette.Heat(HeatScale.Classify(m, r.Value)); }
                                else if (r.Kind == SKind.Load) frac = r.Value / 100f;
                                if (!float.IsNaN(frac))
                                {
                                    var br = new RectangleF(rr.X + colBar, rr.Y + rowH / 2 - S(3), rr.Width - colBar, S(6));
                                    Theme.FillRound(g, br, S(3), Theme.Surface3);
                                    frac = Math.Max(0.02f, Math.Min(1, frac));
                                    Theme.FillRound(g, new RectangleF(br.X, br.Y, br.Width * frac, br.Height), S(3), bc);
                                }
                                using (var p = new Pen(Theme.Grid)) g.DrawLine(p, rr.X, rr.Bottom - 0.5f, rr.Right, rr.Bottom - 0.5f);
                            }
                            y += rowH;
                        }
                    }
                    y += S(10);
                }
                contentH = (int)(y + ScrollY - view.Y);
                g.Clip = clip;
                // Scrollleiste
                if (contentH > view.Height)
                {
                    float th = Math.Max(S(40), view.Height * view.Height / contentH);
                    float ty = view.Y + (view.Height - th) * ScrollY / (contentH - view.Height);
                    Theme.FillRound(g, new RectangleF(CardRect.Right - S(9), ty + S(2), S(4), th - S(4)), S(2), Theme.Alpha(Theme.Text3, 110));
                }
                maxScroll = Math.Max(0, contentH - (int)view.Height);
                if (ScrollY > maxScroll) { ScrollY = maxScroll; Invalidate(); }   // z. B. nach Filterwechsel oder Fenster vergrößert
            }
            protected override void OnMouseWheel(MouseEventArgs e) { ScrollTo(ScrollY - e.Delta / 2); }
            protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); Focus(); if (e.X > Width - S(24)) { drag = true; dragY = e.Y; dragScroll = ScrollY; Capture = true; } }
            protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); drag = false; Capture = false; }
            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                if (!drag) return;
                var c = Content; float vh = c.Height - S(41);
                float th = Math.Max(S(40), vh * vh / Math.Max(1, contentH));
                ScrollTo(dragScroll + (int)((e.Y - dragY) * (contentH - vh) / Math.Max(1, vh - th)));
            }
            protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); Focus(); }
        }
    }

    // ======================= Einstellungen =======================
    public class SettingsPage : Page
    {
        readonly ScrollHost scroll;
        public SettingsPage()
        {
            scroll = new ScrollHost(new Body()) { Dock = DockStyle.Fill };
            Controls.Add(scroll);
        }
        public override void OnShown() { (scroll.Inner as Body).Refresh2(); scroll.Relayout(); }

        /// <summary>Zeile: Titel/Beschreibung links, Steuerelement rechts.</summary>
        class Row : TControl
        {
            public string Title, Desc; public Control RightCtl; public int RightWidth;
            public Row(string title, string desc, Control right, int rightW) { Title = title; Desc = desc; RightCtl = right; RightWidth = rightW; if (right != null) Controls.Add(right); }
            protected override void OnLayout(LayoutEventArgs e)
            {
                base.OnLayout(e);
                if (RightCtl != null) RightCtl.SetBounds(Width - RightWidth, (Height - (int)S(38)) / 2, RightWidth, (int)S(38));
            }
            protected override void Draw(Graphics g)
            {
                float tw = Width - RightWidth - S(24);
                if (string.IsNullOrEmpty(Desc)) Theme.DrawText(g, Title, Theme.Font(14, true), Theme.Text, new RectangleF(0, 0, tw, Height));
                else
                {
                    Theme.DrawText(g, Title, Theme.Font(14, true), Theme.Text, new RectangleF(0, Height / 2 - S(21), tw, S(20)), StringAlignment.Near, StringAlignment.Far);
                    Theme.DrawText(g, Desc, Theme.Font(12.5f), Theme.Text2, new RectangleF(0, Height / 2 + S(1), tw, S(20)), StringAlignment.Near, StringAlignment.Near);
                }
            }
        }

        class Section : Card
        {
            public readonly List<Control> Rows = new List<Control>();
            public Section(string title, string sub = null) : base(title, sub) { Pad = 22; }
            public void Add(Control c) { Rows.Add(c); Controls.Add(c); }
            public int Arrange(int width)
            {
                float y = S(2) + S(Pad) + HeaderHeight + S(4);
                foreach (var r in Rows)
                {
                    if (!r.Visible && r.Tag as string == "aus") continue;
                    int h = r is Toggle t && t.Description != null || r is Row rw && rw.Desc != null ? (int)S(58) : (int)S(50);
                    if (r is DriverBox) h = (int)S(64);
                    if (r is IFlow fl) h = fl.MeasureHeight(width - (int)(S(8) + 2 * S(Pad)));
                    r.SetBounds((int)(S(4) + S(Pad)), (int)y, width - (int)(S(8) + 2 * S(Pad)), h);
                    y += h + S(2);
                }
                return (int)(y + S(Pad) + S(4));
            }
        }

        /// <summary>Status des PawnIO-Treibers mit Installationsknopf.</summary>
        class DriverBox : TControl
        {
            readonly TButton install = new TButton("Treiber installieren") { FontSize = 13 };
            public DriverBox() { Controls.Add(install); install.Click += (s, e) => Install(); }
            void Install()
            {
                install.Enabled = false; install.Text = "Wird installiert …";
                var ok = PawnIO.Install();
                PawnIO.Refresh();
                install.Text = "Treiber installieren"; install.Enabled = true;
                if (ok && TDialog.Ask(App.Main, "Treiber installiert", "Starte Corenook neu, damit die CPU- und Mainboard-Sensoren erkannt werden.", "Jetzt neu starten", "Später") == DialogResult.OK)
                {
                    try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Paths.ExePath, "--restart") { UseShellExecute = true }); App.Main.ExitApp(); }
                    catch (Exception ex) { Log.Write("Neustart fehlgeschlagen: " + ex.Message); }
                }
                Invalidate(); PerformLayout();
            }
            protected override void OnLayout(LayoutEventArgs e)
            {
                base.OnLayout(e);
                install.Visible = PawnIO.Supported && !PawnIO.IsInstalledCached && System.IO.File.Exists(PawnIO.SetupPath);
                int w = install.PreferredWidth();
                install.SetBounds(Width - w, (Height - (int)S(38)) / 2, w, (int)S(38));
            }
            protected override void Draw(Graphics g)
            {
                bool ok = PawnIO.IsInstalledCached || !PawnIO.Supported;
                var ir = new RectangleF(0, (Height - S(40)) / 2, S(40), S(40));
                Theme.FillRound(g, ir, S(12), ok ? Theme.Alpha(Theme.Good, 30) : Theme.Alpha(Theme.Warn, 45));
                if (ok) Icons.Check(g, RectangleF.Inflate(ir, -S(8), -S(8)), Theme.Mix(Theme.Good, Color.Black, 0.2f));
                else Icons.Warning(g, RectangleF.Inflate(ir, -S(9), -S(9)), Theme.Mix(Theme.Warn, Color.Black, 0.45f));
                float x = S(54);
                string t1 = !PawnIO.Supported ? (Platform.IsArm ? "ARM-Prozessor: Sensoren kommen von Windows" : "32-Bit-Windows: Sensoren kommen von Windows")
                          : ok ? "CPU-Sensortreiber ist installiert" : "CPU-Sensortreiber fehlt";
                string t2 = !PawnIO.Supported ? "Kein Treiber nötig – Temperaturen über die Windows-Thermalzonen (Näherungswerte)"
                          : ok ? "PawnIO – signierter Treiber für Prozessor- und Mainboard-Sensoren" : "Ohne PawnIO nutzt Corenook für den Prozessor nur Windows-Näherungswerte.";
                Theme.DrawText(g, t1, Theme.Font(14, true), Theme.Text, new RectangleF(x, Height / 2 - S(21), Width - x - S(200), S(20)), StringAlignment.Near, StringAlignment.Far);
                Theme.DrawText(g, t2, Theme.Font(12.5f), Theme.Text2, new RectangleF(x, Height / 2 + S(1), Width - x - S(200), S(20)), StringAlignment.Near, StringAlignment.Near);
            }
        }

        class Body : TControl, IArrange
        {
            readonly Section general = new Section("Allgemein");
            readonly Section display = new Section("Anzeige");
            readonly Section look = new Section("Darstellung");
            readonly Section overlay = new Section("In-Game-Overlay", "Zeigt Temperaturen und Auslastung über Spielen – durchklickbar und immer im Vordergrund");
            readonly Section updates = new Section("Updates");
            readonly Section warn = new Section("Warnungen", "Ab dieser Temperatur warnt Corenook und zeigt die Warnschwelle in den Diagrammen");
            readonly Section sensors = new Section("Sensoren");
            readonly Section about = new Section("Über Corenook");
            readonly Toggle autostart, closeTray, trayTemp, alerts;
            ChipGroup corner; OverlayPreview preview;
            readonly ChipGroup unit, interval, cpuWarn, gpuWarn;
            static readonly int[] CpuW = { 80, 85, 90, 95, 100 }, GpuW = { 75, 80, 85, 88, 92 }, Iv = { 500, 1000, 2000, 5000 };
            public override Color SurfaceColor => Theme.Bg;

            public Body()
            {
                var s = Settings.Current;
                autostart = new Toggle("Mit Windows starten", "Corenook startet unauffällig im Infobereich der Taskleiste");
                closeTray = new Toggle("Beim Schließen im Infobereich weiterlaufen", "Das X blendet Corenook nur aus – Warnungen und Tests laufen weiter", s.CloseToTray);
                trayTemp = new Toggle("Temperatur im Infobereich anzeigen", "Das Symbol zeigt die aktuelle CPU-Temperatur als Zahl", s.TrayTemperature);
                general.Add(autostart); general.Add(closeTray); general.Add(trayTemp);
                autostart.CheckedChanged += v => { if (!Autostart.Set(v)) autostart.SetChecked(Autostart.IsEnabled()); };
                closeTray.CheckedChanged += v => { s.CloseToTray = v; s.Save(); };
                trayTemp.CheckedChanged += v => { s.TrayTemperature = v; s.Save(); };

                unit = new ChipGroup("°C", "°F") { Selected = s.Fahrenheit ? 1 : 0 };
                unit.SelectedChanged += i => { s.Fahrenheit = i == 1; s.Save(); App.Main.Invalidate(true); };
                interval = new ChipGroup("0,5 s", "1 s", "2 s", "5 s") { Selected = Math.Max(0, Array.IndexOf(Iv, s.LiveIntervalMs)) };
                interval.SelectedChanged += i => { s.LiveIntervalMs = Iv[i]; s.Save(); };
                // Darstellung
                var theme = new ChipGroup("Dunkel", "Hell") { Selected = Theme.Dark ? 0 : 1 };
                theme.SelectedChanged += i => App.SetDark(i == 0);
                Theme.Changed += () => theme.Selected = Theme.Dark ? 0 : 1;
                var view = new ChipGroup("Einfach", "Erweitert") { Selected = App.View };
                view.SelectedChanged += i => App.SetView(i);
                App.ViewModeChanged += () => view.Selected = App.View;
                look.Add(new Row("Modus", "Dunkel ist Standard – Hell für helle Räume", theme, (int)S(200)));
                var pal = new ThemePicker(); pal.Picked += i => App.SetPalette(i, Settings.Current.AccentColor);
                var acc = new AccentPicker(); acc.Picked += i => App.SetPalette(Theme.PaletteIndex, i);
                look.Add(pal); look.Add(acc);
                look.Add(new Row("Ansicht", "Einfach: das Wichtigste und Sicherste · Erweitert: alle Funktionen, Rohdaten und Statistik", view, (int)S(260)));
                var animT = new Toggle("Animationen", "Weiche Übergänge beim Seitenwechsel, bei Schaltern und Knöpfen", s.Animations);
                animT.CheckedChanged += v => { s.Animations = v; Anim.Enabled = v; s.Save(); };
                look.Add(animT);
                var lang = new ChipGroup("Deutsch", "English") { Selected = Lang.En ? 1 : 0 };
                lang.SelectedChanged += i =>
                {
                    s.Language = i == 1 ? "en" : "de"; s.Save();
                    if ((i == 1) == Lang.En) return;
                    if (TDialog.Ask(App.Main, i == 1 ? "Restart Corenook?" : "Corenook neu starten?", i == 1 ? "The new language is used after a restart." : "Die neue Sprache gilt nach einem Neustart.", i == 1 ? "Restart now" : "Jetzt neu starten", i == 1 ? "Later" : "Später") == DialogResult.OK)
                    { Application.Restart(); Environment.Exit(0); }
                };
                look.Add(new Row("Sprache · Language", "Sprache der Oberfläche – gilt nach einem Neustart", lang, (int)S(220)));

                // Overlay
                var ovOn = new Toggle("Overlay einblenden", "Ein- und ausschalten auch mit Strg+Umschalt+T", s.OverlayEnabled);
                ovOn.CheckedChanged += v => { s.OverlayEnabled = v; s.Save(); Overlay.Apply(); };
                Overlay.StateChanged += () => { ovOn.SetChecked(s.OverlayEnabled); preview?.Invalidate(); corner.Selected = s.OverlayCorner; corner.Invalidate(); };
                corner = new ChipGroup("Oben links", "Oben rechts", "Unten links", "Unten rechts", "Frei") { Selected = s.OverlayCorner, FontSize = 12 };
                corner.SelectedChanged += i =>
                {
                    s.OverlayCorner = i; s.Save();
                    if (i == 4) { Overlay.SetEdit(true); if (!AppInfo.IsWindows) TDialog.Ask(App.Main, "Freie Position", "Unter Windows kannst du das Overlay jetzt mit der Maus verschieben. Rechtsklick beendet das Verschieben.", "OK", null); }
                    else Overlay.SetEdit(false);
                    Overlay.Apply(); preview.Invalidate();
                };
                var size = new ChipGroup("Klein", "Mittel", "Groß", "Sehr groß") { Selected = s.OverlaySize, FontSize = 12 };
                size.SelectedChanged += i => { s.OverlaySize = i; s.Save(); Overlay.Apply(); preview.Invalidate(); };
                var bg = new ChipGroup("Ohne", "Leicht", "Mittel", "Deckend") { Selected = s.OverlayBg, FontSize = 12 };
                bg.SelectedChanged += i => { s.OverlayBg = i; s.Save(); Overlay.Apply(); preview.Invalidate(); };
                var hot = new Toggle("Tastenkürzel Strg+Umschalt+T", "Overlay im Spiel ein- und ausblenden", s.OverlayHotkey);
                hot.CheckedChanged += v => { s.OverlayHotkey = v; s.Save(); App.Main.ReRegisterHotkey(); };
                var move = new TButton("Mit der Maus verschieben", ButtonKind.Secondary) { FontSize = 13 };
                move.Click += (o, e) => { corner.Selected = 4; s.OverlayCorner = 4; s.Save(); Overlay.SetEdit(true); preview.Invalidate(); };
                preview = new OverlayPreview();
                var items = new OverlayItemsGrid(); items.Changed += () => { Overlay.Apply(); preview.Invalidate(); };
                overlay.Add(preview); overlay.Add(ovOn);
                overlay.Add(new Row("Position", null, corner, (int)S(470)));
                overlay.Add(new Row("Größe", null, size, (int)S(330)));
                overlay.Add(new Row("Hintergrund", "Leicht durchsichtig stört im Spiel am wenigsten", bg, (int)S(330)));
                overlay.Add(items); overlay.Add(hot);
                overlay.Add(new Row("Freie Position", "Rechtsklick auf das Overlay beendet das Verschieben", move, move.PreferredWidth()));
                overlay.Add(new Row("Hinweis", "Spiele im exklusiven Vollbild verdecken das Overlay – nutze „Randloses Fenster“", null, 0));

                // Updates
                var auto = new Toggle("Automatisch nach Updates suchen", "Einmal am Tag – du entscheidest, wann installiert wird", s.AutoUpdateCheck);
                auto.CheckedChanged += v => { s.AutoUpdateCheck = v; s.Save(); };
                var chan = new ChipGroup("Stabil", "Beta") { Selected = s.UpdateChannel };
                chan.SelectedChanged += i => { s.UpdateChannel = i; s.Save(); };
                var stats = new Toggle("Anonyme Nutzungsstatistik senden", "Nur Corenook-Version, Windows-Version und eine zufällige ID – hilft bei der Weiterentwicklung", s.ShareStats);
                stats.CheckedChanged += v => { s.ShareStats = v; s.Save(); };
                updates.Add(new UpdateBox()); updates.Add(auto);
                updates.Add(new Row("Update-Kanal", "Beta: neue Funktionen früher, dafür evtl. noch mit Fehlern", chan, (int)S(200)));
                updates.Add(stats);

                display.Add(new Row("Temperatureinheit", null, unit, (int)S(140)));
                display.Add(new Row("Live-Messintervall", "Wie oft Corenook die Sensoren liest", interval, (int)S(260)));

                alerts = new Toggle("Bei Überhitzung benachrichtigen", "Hinweis im Infobereich, wenn eine Komponente 10 Sekunden über der Schwelle liegt", s.AlertsEnabled);
                alerts.CheckedChanged += v => { s.AlertsEnabled = v; s.Save(); };
                cpuWarn = new ChipGroup(CpuW.Select(v => v + "°").ToArray()) { Selected = Math.Max(0, Array.IndexOf(CpuW, (int)s.CpuWarn)) };
                cpuWarn.SelectedChanged += i => { s.CpuWarn = CpuW[i]; s.Save(); };
                gpuWarn = new ChipGroup(GpuW.Select(v => v + "°").ToArray()) { Selected = Math.Max(0, Array.IndexOf(GpuW, (int)s.GpuWarn)) };
                gpuWarn.SelectedChanged += i => { s.GpuWarn = GpuW[i]; s.Save(); };
                warn.Add(alerts);
                warn.Add(new Row("Prozessor", "Moderne CPUs dürfen unter Volllast bis etwa 95 °C warm werden", cpuWarn, (int)S(300)));
                warn.Add(new Row("Grafikkarte", "Für die meisten Grafikkarten sind 85–88 °C ein guter Wert", gpuWarn, (int)S(300)));

                sensors.Add(new DriverBox());
                var admin = new Row("Rechte", Native.IsAdmin() ? "Corenook läuft mit Administratorrechten – alle Sensoren sind lesbar" : "Ohne Administratorrechte fehlen CPU- und Mainboard-Werte", null, 0);
                sensors.Add(admin);

                var dataBtn = new TButton("Datenordner", ButtonKind.Secondary) { FontSize = 13, Icon = Icons.Folder };
                dataBtn.Click += (o, e) => Paths.Open(Paths.DataDir);
                var logBtn = new TButton("Protokoll", ButtonKind.Secondary) { FontSize = 13 };
                logBtn.Click += (o, e) => Paths.Open(Paths.LogFile);
                var introBtn = new TButton("Einführung", ButtonKind.Secondary) { FontSize = 13 };
                introBtn.Click += (o, e) => { App.Main.ShowPage(Nav.Overview); App.Main.ShowIntro(); };
                var discBtn = new TButton("Haftungsausschluss", ButtonKind.Secondary) { FontSize = 13 };
                discBtn.Click += (o, e) => SafetyNote.ShowDisclaimer();
                about.Add(new Row("Version " + AppInfo.Version, "Sensoren über LibreHardwareMonitor und Windows · " + Platform.Describe() + " · Alle Daten bleiben auf diesem PC", null, 0));
                var licBtn = new TButton("Open-Source-Lizenzen", ButtonKind.Secondary) { FontSize = 13 };
                licBtn.Click += (o, e) =>
                {
                    var dir = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "licenses");
                    if (System.IO.Directory.Exists(dir)) Paths.Open(dir);
                    else Paths.Open(Corenook.Online.Server.DefaultUrl + "/legal.php?p=lizenzen");
                };
                var btnRow = new ButtonRow(dataBtn, logBtn, introBtn, discBtn, licBtn);
                about.Add(btnRow);

                Controls.AddRange(new Control[] { look, general, display, overlay, warn, sensors, updates, about });
                if (!AppInfo.IsWindows && !App.Hub.IsDemo)
                {
                    // Linux/macOS: kein Windows-Autostart, kein Overlay, kein Sensortreiber
                    foreach (var t in new Control[] { autostart, closeTray, trayTemp }) { t.Visible = false; t.Tag = "aus"; }
                    overlay.Visible = false; sensors.Visible = false; general.Visible = false;
                }
            }
            public void Refresh2() { autostart.SetChecked(Autostart.IsEnabled()); PawnIO.Refresh(); foreach (Control c in sensors.Controls) c.PerformLayout(); }

            public int Arrange(int width)
            {
                int pad = (int)S(20);
                int w = Math.Min(width - 2 * pad, (int)S(860));
                int x = (width - w) / 2, y = pad;
                // Seitentitel
                y += (int)S(64);
                foreach (var sec in new[] { look, general, display, overlay, warn, sensors, updates, about })
                {
                    if (!AppInfo.IsWindows && !App.Hub.IsDemo && (sec == overlay || sec == sensors || sec == general)) continue;
                    int h = sec.Arrange(w);
                    sec.SetBounds(x, y, w, h);
                    y += h + (int)S(10);
                }
                return y + pad;
            }
            protected override void Draw(Graphics g)
            {
                int pad = (int)S(20);
                int w = Math.Min(Width - 2 * pad, (int)S(860)); int x = (Width - w) / 2;
                Theme.DrawText(g, "Einstellungen", Theme.Font(24, true), Theme.Text, new RectangleF(x + S(6), pad, w, S(36)));
                Theme.DrawText(g, "Passe Corenook an deinen PC an", Theme.Font(13.5f), Theme.Text2, new RectangleF(x + S(6), pad + S(36), w, S(22)));
            }
        }

        class ButtonRow : TControl
        {
            readonly TButton[] btns;
            public ButtonRow(params TButton[] b) { btns = b; Controls.AddRange(b); }
            protected override void OnLayout(LayoutEventArgs e)
            {
                base.OnLayout(e);
                int x = 0;
                foreach (var b in btns) { int w = b.PreferredWidth(); b.SetBounds(x, (Height - (int)S(38)) / 2, w, (int)S(38)); x += w + (int)S(8); }
            }
        }
    }

    // ======================= Einführung =======================
    public class IntroOverlay : Page
    {
        public event Action Done;
        int step;
        readonly TButton next = new TButton("Weiter");
        readonly TButton skip = new TButton("Überspringen", ButtonKind.Ghost);
        readonly TButton back = new TButton("Zurück", ButtonKind.Ghost);
        static (string title, string text, Action<Graphics, RectangleF, Color> icon)[] Steps => AppInfo.IsWindows || App.Hub.IsDemo ? WinSteps : UnixSteps;
        static readonly (string title, string text, Action<Graphics, RectangleF, Color> icon)[] UnixSteps =
        {
            ("Willkommen bei Corenook", "Corenook für " + AppInfo.OsName + " zeigt dir Temperaturen, Auslastung und Akku live, misst die Leistung mit dem Benchmark, prüft Laufwerke, räumt auf und scannt dein Netzwerk – an einem Ort.", Icons.Thermo),
            ("Langzeittest im Hintergrund", "Starte einen Test und nutze deinen Computer ganz normal weiter. Corenook zeichnet alles auf und zeigt dir danach Diagramme, Spitzenwerte und eine klare Bewertung.", Icons.Chart),
            ("Leise und privat", "Alle Messwerte bleiben auf deinem Computer – kein Konto, keine Cloud. Corenook braucht unter " + AppInfo.OsName + " keine Administratorrechte.", Icons.Shield),
            ("Sicher ändern", "Lies beim Aufräumen zuerst die Erklärung (das „i“) und sichere wichtige Dateien. Die Nutzung erfolgt auf eigene Verantwortung – Details unter Einstellungen → Haftungsausschluss.", Icons.Warning),
        };
        static readonly (string title, string text, Action<Graphics, RectangleF, Color> icon)[] WinSteps =
        {
            ("Willkommen bei Corenook", "Corenook bündelt alles, was dein PC braucht: Temperaturen und Lüfter live, Benchmarks, Laufwerke, Aufräumen, Treiber und Datenschutz – an einem Ort.", Icons.Thermo),
            ("Ein Klick: PC-Check", "Der PC-Check prüft in einer Minute Temperaturen, Laufwerke, Speicherplatz, Sicherheit und Updates und sagt dir, was zu tun ist. Dazu: Programme aktualisieren, Reparatur-Assistent und Hardware-Tests.", Icons.Stethoscope),
            ("Langzeittest im Hintergrund", "Starte einen Test und nutze deinen PC ganz normal weiter. Corenook zeichnet alles auf und zeigt dir danach Diagramme, Spitzenwerte und eine klare Bewertung.", Icons.Chart),
            ("Leise und privat", "Corenook wartet im Infobereich der Taskleiste und warnt dich, wenn etwas zu heiß wird. Alle Messwerte bleiben auf deinem PC – kein Konto, keine Cloud.", Icons.Shield),
            ("Sicher ändern", "Lies bei Einstellungen, bei denen du dir nicht sicher bist, zuerst die Erklärung und lege vorher einen Wiederherstellungspunkt an. Fast alles lässt sich in Corenook wieder zurücksetzen. Die Nutzung erfolgt auf eigene Verantwortung – Details unter Einstellungen → Haftungsausschluss.", Icons.Warning),
        };
        public IntroOverlay()
        {
            Controls.AddRange(new Control[] { next, skip, back });
            next.Click += (s, e) => { if (step < Steps.Length - 1) { step++; Update2(); } else Done?.Invoke(); };
            skip.Click += (s, e) => Done?.Invoke();
            back.Click += (s, e) => { if (step > 0) { step--; Update2(); } };
            Update2();
        }
        void Update2()
        {
            next.Text = step == Steps.Length - 1 ? "Los geht's" : "Weiter";
            back.Visible = step > 0; skip.Visible = step < Steps.Length - 1;
            PerformLayout(); Invalidate();
        }
        RectangleF CardR
        {
            get { float w = Math.Min(Width - S(80), S(620)), h = S(470); return new RectangleF((Width - w) / 2, Math.Max(S(10), (Height - h) / 2 - S(10)), w, h); }
        }
        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            var r = CardR; int bh = (int)S(44);
            int nw = Math.Max((int)S(150), next.PreferredWidth());
            next.SetBounds((int)(r.Right - S(32) - nw), (int)(r.Bottom - S(32) - bh), nw, bh);
            int sw = skip.PreferredWidth(); skip.SetBounds((int)(r.X + S(28)), next.Top, sw, bh);
            int bw = back.PreferredWidth(); back.SetBounds((int)(r.X + S(28)), next.Top, bw, bh);
        }
        public override Color SurfaceColor => Theme.Surface;
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Theme.Prepare(g);
            g.Clear(Theme.Bg);
            // dezente Farbflächen im Hintergrund
            Theme.Glow(g, new RectangleF(Width * 0.12f, Height * 0.1f, S(180), S(180)), Theme.AccentLight, 60);
            Theme.Glow(g, new RectangleF(Width * 0.78f, Height * 0.62f, S(220), S(220)), Theme.Accent, 40);
            var r = CardR;
            Theme.Card(g, r, S(24));
            var st = Steps[step];
            float ls = S(96);
            var lr = new RectangleF(r.X + (r.Width - ls) / 2, r.Y + S(44), ls, ls);
            if (step == 0) { Theme.Glow(g, lr, Theme.Accent, 70); g.DrawImage(Theme.Logo, lr); }
            else
            {
                Theme.Glow(g, lr, Theme.Accent, 45);
                using (var b = Theme.AccentBrush(lr)) using (var p = Theme.Round(lr, S(26))) g.FillPath(b, p);
                st.icon(g, RectangleF.Inflate(lr, -S(22), -S(22)), Color.White);
            }
            Theme.DrawText(g, st.title, Theme.Font(26, true), Theme.Text, new RectangleF(r.X + S(32), lr.Bottom + S(28), r.Width - S(64), S(38)), StringAlignment.Center);
            Theme.Wrap(g, st.text, Theme.Font(15), Theme.Text2, new RectangleF(r.X + S(64), lr.Bottom + S(80), r.Width - S(128), S(120)), StringAlignment.Center);
            // Punkte
            float dy = r.Bottom - S(32) - S(22);
            float total = Steps.Length * S(8) + (Steps.Length - 1) * S(8) + S(16);
            float dx = r.X + (r.Width - total) / 2;
            for (int i = 0; i < Steps.Length; i++)
            {
                float w = i == step ? S(24) : S(8);
                Theme.FillRound(g, new RectangleF(dx, dy - S(4), w, S(8)), S(4), i == step ? Theme.Accent : Theme.BorderStrong);
                dx += w + S(8);
            }
        }
    }
}
