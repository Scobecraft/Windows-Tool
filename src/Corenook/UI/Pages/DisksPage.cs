using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Corenook.Bench;
using Corenook.Core;
using Corenook.SystemTools;

namespace Corenook.UI.Pages
{
    /// <summary>Laufwerke: Gesundheit (wie CrystalDiskInfo) und Geschwindigkeit (wie CrystalDiskMark).</summary>
    public class DisksPage : StackPage
    {
        readonly ChipGroup mode = new ChipGroup("Gesundheit", "Geschwindigkeit", "Echtheitstest");
        ChipGroup diskChips;
        List<DiskInfo> disks = new List<DiskInfo>();
        readonly HealthCard health = new HealthCard();
        readonly TextCard verdict = new TextCard("Einschätzung", "");
        readonly ListCard attrs = new ListCard("SMART-Werte", "Die Rohdaten, die das Laufwerk über sich selbst meldet") { RowH = 50, ValueWidth = 190 };
        readonly BenchCard bench = new BenchCard();
        readonly FakeCard fake = new FakeCard { Visible = false };
        bool fakeLoaded;
        readonly ListCard hist = new ListCard("Frühere Messungen") { RowH = 54, ValueWidth = 520 };
        readonly TextCard loading = new TextCard("Laufwerke werden gelesen …", "Einen Moment – Corenook fragt die Gesundheitsdaten aller Laufwerke ab.");
        readonly TButton refresh = new TButton("Neu einlesen", ButtonKind.Secondary) { Icon = Icons.Refresh, FontSize = 13 };

        public DisksPage() : base("Laufwerke", "Gesundheit, Tempo und Echtheit deiner Laufwerke und Sticks")
        {
            Body.AddHeader(refresh); Body.AddHeader(mode);
            Body.Add(loading);
            mode.SelectedChanged += i => Apply();
            refresh.Click += (s, e) => Load();
            bench.Done += FillHist;
            Load();
        }

        async void Load()
        {
            refresh.Enabled = false;
            try { disks = await Task.Run(() => Disks.Read()); }
            catch (Exception ex) { Log.Write("Laufwerke: " + ex); disks = new List<DiskInfo>(); }
            refresh.Enabled = true;
            if (IsDisposed) return;
            int sel = diskChips?.Selected ?? 0;
            if (diskChips != null) { Body.Controls.Remove(diskChips); diskChips.Dispose(); }
            diskChips = new ChipGroup(disks.Select(Label).DefaultIfEmpty("Keine Laufwerke").ToArray()) { Selected = Math.Min(sel, Math.Max(0, disks.Count - 1)) };
            diskChips.SelectedChanged += i => Apply();
            Body.SetTopBar(diskChips);
            if (!Body.Items.Contains(health)) { Body.Items.Remove(loading); Body.Controls.Remove(loading); Body.Add(health); Body.Add(verdict); Body.Add(attrs); Body.Add(bench); Body.Add(hist); Body.Add(fake); }
            FillHist();
            Apply();
        }

        static string Label(DiskInfo d)
        {
            var dot = d.Health == DiskHealth.Good ? "● " : d.Health == DiskHealth.Caution ? "▲ " : d.Health == DiskHealth.Bad ? "✖ " : "";
            var name = d.Model.Length > 22 ? d.Model.Substring(0, 21) + "…" : d.Model;
            return dot + (string.IsNullOrEmpty(d.Letters) ? "" : d.Letters.Split(' ')[0] + "  ") + name + (double.IsNaN(d.TempC) ? "" : "  " + Recording.Fmt.Temp((float)d.TempC));
        }

        DiskInfo Current => disks.Count == 0 ? null : disks[Math.Min(diskChips?.Selected ?? 0, disks.Count - 1)];

        void Apply()
        {
            bool h = mode.Selected == 0, f = mode.Selected == 2; var d = Current;
            health.Visible = h && d != null; verdict.Visible = h && d != null;
            attrs.Visible = h && d != null && App.Advanced && d.Attrs.Count > 0;
            bench.Visible = mode.Selected == 1; hist.Visible = mode.Selected == 1 && hist.Rows.Count > 0;
            fake.Visible = f; refresh.Visible = !f; if (diskChips != null) diskChips.Visible = !f;
            if (f && !fakeLoaded) { fakeLoaded = true; fake.Reload(); }
            if (d != null)
            {
                health.Disk = d; health.Invalidate();
                verdict.Body = Disks.Explain(d) + (d.CrcErrors > 0 ? "\n\nHinweis: " + d.CrcErrors + " Übertragungsfehler deuten eher auf ein lockeres oder defektes SATA-Kabel hin als auf das Laufwerk selbst." : "");
                if (App.Advanced && (d.Health == DiskHealth.Caution || d.Health == DiskHealth.Bad)) verdict.Body += "\n\nCorenook bewertet wie CrystalDiskInfo: „Vorsicht“ heißt, das Laufwerk hat bereits defekte Bereiche ersetzt oder unsichere Stellen gefunden. Es kann noch lange laufen, sollte aber gut gesichert werden.";
                FillAttrs(d);
                bench.Disk = d;
            }
            bench.Invalidate(); bench.PerformLayout();
            Relayout();
        }

        void FillAttrs(DiskInfo d)
        {
            attrs.Subtitle = d.Nvme ? "NVMe-Gesundheitsprotokoll – so meldet die SSD ihren Zustand" : "Aktuell und Schlechtester sind Normwerte (höher = besser), unter der Grenze gilt der Wert als defekt";
            attrs.SetRows(d.Attrs.Where(a => App.Advanced || !d.Nvme || a.Id != 0x08 && a.Id != 0x09 && a.Id != 0x0A).Select(a => new ListRow
            {
                Title = a.Name,
                Sub = d.Nvme ? "ID " + a.Id.ToString("X2") : "ID " + a.Id.ToString("X2") + " · Aktuell " + a.Current + " · Schlechtester " + a.Worst + " · Grenze " + (a.Threshold > 0 ? a.Threshold.ToString() : "–"),
                Value = App.Advanced && !d.Nvme ? a.Raw.ToString("N0", AppInfo.De) + "  (0x" + a.Raw.ToString("X") + ")" : a.Raw.ToString("N0", AppInfo.De),
                ValueSub = "Rohwert",
                Badge = a.Failing ? "Defekt" : a.Watch ? "Achtung" : "",
                BadgeColor = a.Failing ? Theme.Critical : Theme.Warn,
            }));
        }

        void FillHist()
        {
            var h = DiskBench.History().Take(App.Advanced ? 12 : 5).ToList();
            string F(double v) => double.IsNaN(v) ? "–" : v >= 100 ? v.ToString("0", AppInfo.De) : v.ToString("0.0", AppInfo.De);
            hist.SetRows(h.Select(r => new ListRow
            {
                Icon = Icons.Speed, Title = r.Drive + " " + r.Model, Sub = Recording.Fmt.Date(r.Time) + " Uhr · " + (r.FileSize >> 20) + " MB",
                Value = "SEQ ↓ " + F(r.ReadMBs[0]) + " ↑ " + F(r.WriteMBs[0]) + "    4K ↓ " + F(r.ReadMBs[3]) + " ↑ " + F(r.WriteMBs[3]) + " MB/s",
            }));
            hist.Visible = mode.Selected == 1 && hist.Rows.Count > 0;
            Relayout();
        }

        public override void OnShown() { base.OnShown(); if (disks.Count > 0) Apply(); }

        // ---------------------------------------------------------------
        /// <summary>Statusfeld, Temperatur und Kenndaten wie im Kopf von CrystalDiskInfo.</summary>
        class HealthCard : Card, IFlow
        {
            public DiskInfo Disk;
            public HealthCard() { Pad = 22; }
            public int MeasureHeight(int width) => (int)S(!App.Advanced ? 210 : 262);
            static Color Col(DiskHealth h) => h == DiskHealth.Good ? Theme.Good : h == DiskHealth.Caution ? Theme.Warn : h == DiskHealth.Bad ? Theme.Critical : Theme.Text3;
            protected override void Draw(Graphics g)
            {
                var d = Disk; if (d == null) return;
                var c = Content;
                // Status
                var col = Col(d.Health);
                var sr = new RectangleF(c.X, c.Y, S(176), S(!App.Advanced ? 158 : 104));
                Theme.FillRound(g, sr, S(16), Theme.Alpha(col, Theme.Dark ? 46 : 30));
                using (var p = new Pen(Theme.Alpha(col, 160), S(1.5f))) using (var path = Theme.Round(sr, S(16))) g.DrawPath(p, path);
                var tc = Theme.Dark ? Theme.Mix(col, Color.White, 0.35f) : Theme.Mix(col, Color.Black, 0.35f);
                Theme.DrawText(g, "ZUSTAND", Theme.Font(11.5f, true), tc, new RectangleF(sr.X, sr.Y + S(12), sr.Width, S(18)), StringAlignment.Center);
                Theme.DrawText(g, Disks.HealthText(d.Health), Theme.Font(26, true), tc, new RectangleF(sr.X, sr.Y + S(30), sr.Width, S(38)), StringAlignment.Center);
                if (d.LifePercent >= 0) Theme.DrawText(g, d.LifePercent + " % Lebensdauer", Theme.Font(13, true), tc, new RectangleF(sr.X, sr.Y + S(70), sr.Width, S(20)), StringAlignment.Center);
                // Temperatur
                var tr = new RectangleF(c.X, sr.Bottom + S(12), S(176), S(!App.Advanced ? 0 : 92));
                if (App.Advanced)
                {
                    var tcol = double.IsNaN(d.TempC) ? Theme.Text3 : d.TempC >= Settings.Current.DiskWarn ? Theme.Critical : d.TempC >= Settings.Current.DiskWarn - 10 ? Theme.Warn : Theme.Good;
                    Theme.FillRound(g, tr, S(16), Theme.Surface2);
                    Theme.DrawText(g, "TEMPERATUR", Theme.Font(11.5f, true), Theme.Text3, new RectangleF(tr.X, tr.Y + S(10), tr.Width, S(18)), StringAlignment.Center);
                    Theme.DrawText(g, double.IsNaN(d.TempC) ? "–" : Recording.Fmt.Temp((float)d.TempC), Theme.Font(24, true), double.IsNaN(d.TempC) ? Theme.Text3 : Theme.Text, new RectangleF(tr.X, tr.Y + S(28), tr.Width, S(34)), StringAlignment.Center);
                    using (var b = new SolidBrush(tcol)) g.FillEllipse(b, tr.X + tr.Width / 2 - S(4), tr.Y + S(70), S(8), S(8));
                }
                // Kenndaten
                float x = sr.Right + S(28), w = c.Right - x;
                Theme.DrawText(g, d.Model, Theme.Font(19, true), Theme.Text, new RectangleF(x, c.Y - S(4), w, S(30)));
                Theme.DrawText(g, d.Kind + " · " + (d.Size >= 1_000_000_000_000 ? (d.Size / 1e12).ToString("0.0", AppInfo.De) + " TB" : Ui.Size(d.Size)) + (string.IsNullOrEmpty(d.Letters) ? "" : " · Laufwerk " + d.Letters), Theme.Font(13), Theme.Text2, new RectangleF(x, c.Y + S(26), w, S(20)));
                string H(long v) => v < 0 ? "–" : v.ToString("N0", AppInfo.De);
                string B(long v) => v <= 0 ? "–" : v >= 1_000_000_000_000 ? (v / 1e12).ToString("0.0", AppInfo.De) + " TB" : (v / 1e9).ToString("0", AppInfo.De) + " GB";
                var items = new List<(string, string)>
                {
                    ("Betriebsstunden", d.PowerOnHours < 0 ? "–" : H(d.PowerOnHours) + " h" + (d.PowerOnHours > 0 ? "  (≈ " + (d.PowerOnHours / 24.0).ToString("0", AppInfo.De) + " Tage)" : "")),
                    ("Einschaltvorgänge", H(d.PowerCycles)),
                    ("Geschrieben", B(d.WrittenBytes)), ("Gelesen", B(d.ReadBytes)),
                };
                if (App.Advanced)
                {
                    items.Add(("Schnittstelle", string.IsNullOrEmpty(d.Bus) ? "–" : d.Bus)); items.Add(("Firmware", string.IsNullOrEmpty(d.Firmware) ? "–" : d.Firmware));
                    items.Add(("Unerwartete Abschaltungen", H(d.UnsafeShutdowns)));
                    items.Add(("Seriennummer", string.IsNullOrEmpty(d.Serial) ? "–" : App.Advanced ? d.Serial : Mask(d.Serial)));
                }
                float y = c.Y + S(62), colW = w / 2, rowH = S(38);
                for (int i = 0; i < items.Count; i++)
                {
                    float ix = x + (i % 2) * colW, iy = y + (i / 2) * rowH;
                    Theme.DrawText(g, items[i].Item1, Theme.Font(12), Theme.Text3, new RectangleF(ix, iy, colW - S(14), S(16)));
                    Theme.DrawText(g, items[i].Item2, Theme.Font(14, true), Theme.Text, new RectangleF(ix, iy + S(16), colW - S(14), S(20)));
                }
            }
            static string Mask(string s) => s.Length <= 4 ? s : new string('•', s.Length - 4) + s.Substring(s.Length - 4);
        }

        // ---------------------------------------------------------------
        /// <summary>Geschwindigkeitstest im Stil von CrystalDiskMark.</summary>
        class BenchCard : Card, IFlow
        {
            public event Action Done;
            public DiskInfo Disk;
            readonly TButton go = new TButton("Alle Tests starten") { FontSize = 14, Icon = Icons.Play, Radius = 12 };
            readonly ChipGroup size = new ChipGroup("256 MB", "1 GB", "4 GB") { Selected = 1, FontSize = 12.5f };
            readonly ChipGroup dur = new ChipGroup("Schnell", "Gründlich") { FontSize = 12.5f };
            DiskBenchResult res; bool running; int active = -1; bool activeWrite; double live = double.NaN, prog; string status, error;
            CancellationTokenSource cts;
            public BenchCard() : base("Geschwindigkeitstest", "Misst, wie schnell das Laufwerk liest und schreibt – ohne Windows-Zwischenspeicher, wie CrystalDiskMark")
            {
                Pad = 22; Controls.Add(go); Controls.Add(size); Controls.Add(dur);
                go.Click += (s, e) => Run();
            }
            float GridTop => S(Pad) + HeaderHeight + S(56);
            public int MeasureHeight(int width) => (int)(GridTop + S(36) + 4 * S(App.Advanced ? 84 : 74) + S(96) + S(10));
            protected override void OnLayout(LayoutEventArgs e)
            {
                base.OnLayout(e);
                var c = Content;
                int gw = go.PreferredWidth() + (int)S(24);
                go.SetBounds((int)(c.Right - gw), (int)c.Y, gw, (int)S(42));
                int sw = size.PreferredWidth(), dw = dur.PreferredWidth();
                size.SetBounds((int)c.X, (int)c.Y + (int)S(2), sw, (int)S(38));
                dur.SetBounds((int)c.X + sw + (int)S(10), (int)c.Y + (int)S(2), dw, (int)S(38));
            }
            string Drive => Disk == null || string.IsNullOrEmpty(Disk.Letters) ? null : Disk.Letters.Split(' ')[0];
            async void Run()
            {
                if (running) { cts?.Cancel(); return; }
                if (Drive == null) { error = "Dieses Laufwerk hat keinen Laufwerksbuchstaben – Corenook kann darauf keine Testdatei anlegen."; Invalidate(); return; }
                long bytes = size.Selected == 0 ? 256L << 20 : size.Selected == 1 ? 1L << 30 : 4L << 30;
                double secs = dur.Selected == 0 ? 2.5 : 5;
                running = true; error = null; res = new DiskBenchResult(); cts = new CancellationTokenSource();
                var guard = new HeatGuard(); string hot = null; var myCts = cts;
                Action<DateTime, float[]> watch = (t, row) => { if (hot == null && (hot = guard.Check(row, t)) != null) { Log.Write("Laufwerkstest: " + hot); try { myCts.Cancel(); } catch (ObjectDisposedException) { } } };
                App.Hub.RawSampled += watch;
                go.Text = "Abbrechen"; go.Kind = ButtonKind.Secondary; go.Icon = Icons.Stop; size.Enabled = dur.Enabled = false; PerformLayout(); Invalidate();
                try
                {
                    var partial = res;
                    res = await DiskBench.RunAsync(Drive, Disk.Model, bytes, secs, (t, w, mbs, p, txt) => BeginInvoke(new Action(() =>
                    {
                        active = t; activeWrite = w; live = mbs; prog = p; if (!string.IsNullOrEmpty(txt)) status = txt;
                        if (t >= 0 && string.IsNullOrEmpty(txt)) { if (w) partial.WriteMBs[t] = mbs; else partial.ReadMBs[t] = mbs; }
                        Invalidate();
                    })), cts.Token);
                    Done?.Invoke();
                }
                catch (OperationCanceledException) { error = hot != null ? hot + " – der Test wurde gestoppt, die Testdatei gelöscht." : "Abgebrochen – die Testdatei wurde gelöscht."; }
                catch (Exception ex) { Log.Write("Laufwerkstest: " + ex); error = ex.Message; }
                finally { App.Hub.RawSampled -= watch; }
                running = false; active = -1; status = null;
                go.Text = "Erneut testen"; go.Kind = ButtonKind.Primary; go.Icon = Icons.Refresh; size.Enabled = dur.Enabled = true; PerformLayout(); Invalidate();
            }
            static string F(double v) => double.IsNaN(v) ? "–" : v >= 1000 ? v.ToString("N0", AppInfo.De) : v >= 100 ? v.ToString("0", AppInfo.De) : v.ToString("0.00", AppInfo.De);
            protected override void Draw(Graphics g)
            {
                var c = Content; var r = CardRect;
                float y = r.Y + GridTop, labelW = Math.Min(S(260), c.Width * 0.36f), gap = S(10);
                float cellW = (c.Width - labelW - 2 * gap) / 2, rowH = S(App.Advanced ? 84 : 74);
                Theme.DrawText(g, "LESEN (MB/s)", Theme.Font(12, true), Theme.Text3, new RectangleF(c.X + labelW + gap, y, cellW, S(24)), StringAlignment.Center);
                Theme.DrawText(g, "SCHREIBEN (MB/s)", Theme.Font(12, true), Theme.Text3, new RectangleF(c.X + labelW + 2 * gap + cellW, y, cellW, S(24)), StringAlignment.Center);
                y += S(30);
                for (int t = 0; t < 4; t++)
                {
                    var tst = DiskBench.Tests[t]; float ry = y + t * rowH;
                    var lr = new RectangleF(c.X, ry, labelW, rowH - gap);
                    using (var b = Theme.AccentBrush(lr)) using (var p = Theme.Round(lr, S(12))) g.FillPath(b, p);
                    Theme.DrawText(g, tst.Key, Theme.Font(15, true), Color.White, new RectangleF(lr.X + S(14), lr.Y + S(8), lr.Width - S(20), S(22)));
                    Theme.DrawText(g, tst.Plain, Theme.Font(11.5f), Color.FromArgb(225, 255, 255, 255), new RectangleF(lr.X + S(14), lr.Y + S(30), lr.Width - S(20), S(32)));
                    for (int w = 0; w < 2; w++)
                    {
                        var cr = new RectangleF(c.X + labelW + gap + w * (cellW + gap), ry, cellW, rowH - gap);
                        bool act = running && active == t && activeWrite == (w == 1);
                        Theme.FillRound(g, cr, S(12), act ? Theme.AccentSoft : Theme.Surface2);
                        double v = act ? live : res == null ? double.NaN : w == 0 ? res.ReadMBs[t] : res.WriteMBs[t];
                        Theme.DrawText(g, F(v), Theme.Font(!App.Advanced ? 24 : 26, true), double.IsNaN(v) ? Theme.Text3 : act ? Theme.AccentText : Theme.Text,
                            new RectangleF(cr.X, cr.Y, cr.Width - S(18), App.Advanced ? cr.Height - S(20) : cr.Height), StringAlignment.Far);
                        if (App.Advanced && res != null && !act)
                        {
                            double iops = w == 0 ? res.ReadIops[t] : res.WriteIops[t], lat = w == 0 ? res.ReadLatUs[t] : res.WriteLatUs[t];
                            if (iops > 0) Theme.DrawText(g, iops.ToString("N0", AppInfo.De) + " IOPS · " + lat.ToString("N0", AppInfo.De) + " µs", Theme.Font(11.5f), Theme.Text3, new RectangleF(cr.X, cr.Bottom - S(26), cr.Width - S(18), S(18)), StringAlignment.Far);
                        }
                    }
                }
                float by = y + 4 * rowH + S(4);
                if (running)
                {
                    var pr = new RectangleF(c.X, by, c.Width, S(6));
                    Theme.FillRound(g, pr, S(3), Theme.Surface3);
                    using (var b = Theme.AccentBrush(pr)) using (var p = Theme.Round(new RectangleF(pr.X, pr.Y, Math.Max(S(6), pr.Width * (float)prog), pr.Height), S(3))) g.FillPath(b, p);
                    by += S(14);
                }
                string txt = error ?? (running ? (status ?? "Läuft …") + " · " + (int)(prog * 100) + " %" : res != null && !double.IsNaN(res.ReadMBs[0]) ? DiskBench.Verdict(res) :
                    Drive == null ? "Wähle oben ein Laufwerk mit Laufwerksbuchstaben." : "Testet Laufwerk " + Drive + ". Dauert je nach Einstellung 30–60 Sekunden. Corenook legt dafür kurz eine Testdatei an und löscht sie danach wieder. Andere Programme währenddessen am besten schließen.");
                Theme.Wrap(g, txt, Theme.Font(13.5f), error != null ? Theme.CriticalText : Theme.Text2, new RectangleF(c.X, by, c.Width, S(60)));
            }
        }
    }
}
