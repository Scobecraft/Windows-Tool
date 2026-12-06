using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Corenook.Core;
using Corenook.Online;
using Corenook.Recording;

namespace Corenook.UI.Pages
{
    /// <summary>Automatische und manuelle Update-Prüfung.</summary>
    public static class UpdateCheck
    {
        public static UpdateInfo Available;
        public static string Status = "";
        public static bool Busy;
        public static double Progress = -1;
        public static event Action Changed;
        static bool scheduled;
        static System.Windows.Forms.Timer timer;

        static string promptedVersion;   // pro Programmstart nur einmal je Version nachfragen
        static bool pendingPopup;

        /// <summary>Prüft kurz nach dem Start auf Updates (danach alle 6 Stunden) und zeigt bei einer neuen Version ein Fenster.</summary>
        public static void Schedule()
        {
            if (scheduled) return; scheduled = true;
            timer = new System.Windows.Forms.Timer { Interval = Environment.GetEnvironmentVariable("CORENOOK_UPDATE_DELAY") == "0" ? 500 : 4000 };
            timer.Tick += (s, e) =>
            {
                timer.Interval = 6 * 3600 * 1000;
                if (Settings.Current.AutoUpdateCheck && (Server.Configured || Server.DemoServer)) Check(true);
            };
            timer.Start();
            // Fenster erst zeigen, wenn Corenook sichtbar ist und gerade kein anderer Dialog offen ist
            var poll = new System.Windows.Forms.Timer { Interval = 2500 };
            poll.Tick += (s, e) => { if (pendingPopup) TryPopup(); };
            poll.Start();
        }

        static void TryPopup()
        {
            var f = App.Main;
            if (Available == null || f == null || f.IsDisposed) { pendingPopup = false; return; }
            if (Busy || !f.Visible || f.WindowState == FormWindowState.Minimized || f.OwnedForms.Any(o => o.Visible) || Form.ActiveForm is TDialog || App.Bench.Running) return;
            pendingPopup = false; promptedVersion = Available.Version;
            using (var d = new UpdateDialog(Available)) d.ShowDialog(f);
        }

        public static async void Check(bool silent)
        {
            if (Busy) return;
            if (!Server.Configured && !Server.DemoServer) { Status = "Kein Update-Server eingerichtet."; Changed?.Invoke(); return; }
            Busy = true; Status = "Suche nach Updates …"; Changed?.Invoke();
            try
            {
                var info = await Updater.CheckAsync(CancellationToken.None);
                Settings.Current.LastUpdateCheck = DateTime.Now; Settings.Current.Save();
                if (info.IsNewer)
                {
                    Available = info; Status = "Version " + info.Version + " ist verfügbar.";
                    if (silent && promptedVersion != info.Version)
                    {
                        pendingPopup = true;
                        var f = App.Main;
                        if (f == null || !f.Visible || f.WindowState == FormWindowState.Minimized) f?.Notify("Corenook " + info.Version + " ist da", "Öffne Corenook, um das Update zu installieren.", Nav.Settings);
                        else f.BeginInvoke(new Action(TryPopup));   // erst nach dem Ende der Prüfung (sonst ist Busy noch gesetzt)
                    }
                }
                else { Available = null; Status = "Corenook ist auf dem neuesten Stand (" + AppInfo.Version + ")."; }
            }
            catch (Exception ex) { Log.Write("Update-Prüfung: " + ex.Message); Status = silent ? "" : "Update-Server nicht erreichbar: " + ex.Message; }
            finally { Busy = false; Changed?.Invoke(); }
        }

        public static async void Install()
        {
            if (Available == null || Busy) return;
            if (!AppInfo.IsWindows && !App.Hub.IsDemo)
            {
                // Linux/macOS: kein Setup – das neue Paket gibt es auf der Download-Seite
                Status = "Lade Corenook " + Available.Version + " für " + AppInfo.OsName + " von der Download-Seite und ersetze den Programmordner.";
                try { System.Diagnostics.Process.Start(AppInfo.IsMac ? "open" : "xdg-open", Server.Url + "/#download"); } catch (Exception ex) { Log.Write("Download-Seite öffnen: " + ex.Message); }
                Changed?.Invoke(); return;
            }
            if (App.Recorder.Running && TDialog.Ask(App.Main, "Langzeittest läuft", "Für das Update wird Corenook beendet und der laufende Test gestoppt.", "Trotzdem aktualisieren", "Abbrechen", true) != DialogResult.OK) return;
            Busy = true; Progress = 0; Status = "Update wird heruntergeladen …"; Changed?.Invoke();
            try
            {
                var file = await Updater.DownloadAsync(Available, p => { Progress = p; Status = "Wird heruntergeladen … " + (int)(p * 100) + " %"; App.Main?.BeginInvoke(new Action(() => Changed?.Invoke())); }, CancellationToken.None);
                if (file == null) { Status = "Demo: Download simuliert – in der echten Version startet jetzt das Setup und Corenook startet danach neu."; return; }
                Status = "Setup wird gestartet …"; Changed?.Invoke();
                if (Updater.RunSetup(file)) App.Main.ExitApp(true);
                else Status = "Das Setup konnte nicht gestartet werden.";
            }
            catch (Exception ex) { Log.Write("Update: " + ex); Status = "Update fehlgeschlagen: " + ex.Message; }
            finally { Busy = false; Progress = -1; Changed?.Invoke(); }
        }
    }

    /// <summary>Fenster „Neue Version verfügbar“ mit Neuerungen, Download-Fortschritt und Installation.</summary>
    public class UpdateDialog : BorderlessForm
    {
        readonly UpdateInfo info;
        readonly TButton install = new TButton("Jetzt aktualisieren") { Icon = Icons.Download };
        readonly TButton later = new TButton("Später", ButtonKind.Secondary);
        readonly TProgress bar = new TProgress { Visible = false };
        readonly List<string> items;
        readonly Action changed;
        static float S(float v) => Theme.S(v);

        public UpdateDialog(UpdateInfo i)
        {
            info = i; Resizable = false; ShowInTaskbar = false; StartPosition = FormStartPosition.CenterParent; BackColor = Theme.Surface;
            items = (i.Notes ?? "").Replace("\r", "").Split('\n').Select(l => l.Trim().TrimStart('-', '*', '•').Trim()).Where(l => l.Length > 0).ToList();
            float listH = items.Take(10).Sum(t => Theme.WrapHeight(t, Theme.Font(13.5f), S(430)) + S(8));
            if (items.Count > 10) listH += S(26);
            ClientSize = new Size((int)S(540), (int)Math.Min(S(700), S(214) + (items.Count > 0 ? S(34) + listH : 0) + S(90)));
            Controls.Add(install); Controls.Add(later); Controls.Add(bar);
            int bw = install.PreferredWidth() + (int)S(28), lw = later.PreferredWidth() + (int)S(28), by = ClientSize.Height - (int)S(66);
            install.SetBounds(ClientSize.Width - (int)S(28) - bw, by, bw, (int)S(42));
            later.SetBounds(install.Left - (int)S(10) - lw, by, lw, (int)S(42));
            bar.SetBounds((int)S(28), by - (int)S(26), ClientSize.Width - (int)S(56), (int)S(12));
            install.Click += (s, e) => { UpdateCheck.Install(); };
            later.Click += (s, e) => Close();
            MouseDown += (s, e) => BeginDrag();
            changed = () => { if (!IsDisposed && IsHandleCreated) BeginInvoke(new Action(Sync)); };
            UpdateCheck.Changed += changed;
            KeyPreview = true;
        }
        protected override void OnFormClosed(FormClosedEventArgs e) { UpdateCheck.Changed -= changed; base.OnFormClosed(e); }
        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Escape && !UpdateCheck.Busy) Close(); base.OnKeyDown(e); }

        void Sync()
        {
            bool busy = UpdateCheck.Busy;
            install.Enabled = !busy; later.Enabled = !busy;
            install.Text = busy ? "Wird geladen …" : UpdateCheck.Status.StartsWith("Update fehlgeschlagen") || UpdateCheck.Status.StartsWith("Das Setup") ? "Erneut versuchen" : "Jetzt aktualisieren";
            bar.Visible = UpdateCheck.Progress >= 0; bar.Value = (float)Math.Max(0, UpdateCheck.Progress);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Theme.Prepare(g); g.Clear(Theme.Surface);
            float p = S(28), w = ClientSize.Width - 2 * p;
            var ir = new RectangleF(p, p, S(52), S(52));
            g.DrawImage(Theme.Logo, ir);
            Theme.DrawText(g, "Neue Version verfügbar", Theme.Font(20, true), Theme.Text, new RectangleF(ir.Right + S(14), p - S(2), w, S(30)));
            Theme.DrawText(g, "Corenook " + info.Version + "  ·  installiert ist " + AppInfo.Version, Theme.Font(13.5f), Theme.Text2, new RectangleF(ir.Right + S(14), p + S(30), w, S(22)));
            float y = ir.Bottom + S(20);
            string meta = (info.Size > 0 ? (info.Size / 1e6).ToString("0.0", AppInfo.De) + " MB" : "") +
                          (DateTime.TryParse(info.Date, out var dt) ? (info.Size > 0 ? " · " : "") + "veröffentlicht am " + dt.ToString("d. MMMM yyyy", AppInfo.De) : "");
            const string keep = "Deine Einstellungen und Aufzeichnungen bleiben erhalten. Corenook lädt das Setup, installiert es und startet danach neu.";
            var mr = new RectangleF(p, y, w, Theme.WrapHeight(keep, Theme.Font(12.5f), w - S(28)) + S(22));
            Theme.FillRound(g, mr, S(12), Theme.Surface2);
            Theme.Wrap(g, keep, Theme.Font(12.5f), Theme.Text2, new RectangleF(mr.X + S(14), mr.Y + S(11), mr.Width - S(28), mr.Height));
            y = mr.Bottom + S(18);
            if (meta.Length > 0) { Theme.DrawText(g, meta, Theme.Font(12.5f), Theme.Text3, new RectangleF(p, y - S(10), w, S(18)), StringAlignment.Far); }
            if (items.Count > 0)
            {
                Theme.DrawText(g, "Das ist neu", Theme.Font(14, true), Theme.Text, new RectangleF(p, y, w, S(22))); y += S(32);
                float limit = (bar.Visible ? bar.Top : install.Top) - S(30);
                int shown = 0;
                foreach (var it in items.Take(10))
                {
                    float h = Theme.WrapHeight(it, Theme.Font(13.5f), w - S(22));
                    if (y + h > limit) break;
                    using (var b = Theme.AccentBrush(new RectangleF(p, y + S(6), S(8), S(8)))) g.FillEllipse(b, p + S(2), y + S(6), S(7), S(7));
                    y += Theme.Wrap(g, it, Theme.Font(13.5f), Theme.Text, new RectangleF(p + S(20), y, w - S(22), S(200))) + S(8);
                    shown++;
                }
                if (shown < items.Count) Theme.DrawText(g, "… und " + (items.Count - shown) + " weitere Neuerungen", Theme.Font(12.5f), Theme.Text3, new RectangleF(p + S(20), y, w, S(20)));
            }
            var st = UpdateCheck.Status ?? "";
            if (UpdateCheck.Busy || st.StartsWith("Update fehlgeschlagen") || st.StartsWith("Demo") || st.StartsWith("Das Setup") || st.StartsWith("Setup"))
            {
                bool err = st.StartsWith("Update fehlgeschlagen") || st.StartsWith("Das Setup");
                Theme.Wrap(g, st, Theme.Font(12.5f), err ? Theme.CriticalText : Theme.Text2, new RectangleF(p, install.Top - S(bar.Visible ? 60 : 34), w, S(34)));
            }
            using (var pen = new Pen(Theme.BorderStrong)) g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }
    }

    /// <summary>Update-Bereich in den Einstellungen.</summary>
    public class UpdateBox : TControl, IFlow
    {
        readonly TButton check = new TButton("Nach Updates suchen", ButtonKind.Secondary) { FontSize = 13, Icon = Icons.Refresh };
        readonly TButton install = new TButton("Jetzt installieren") { FontSize = 13, Icon = Icons.Download };
        readonly TButton news = new TButton("Was ist neu?", ButtonKind.Ghost) { FontSize = 13 };
        readonly TProgress bar = new TProgress();
        public UpdateBox()
        {
            Controls.AddRange(new Control[] { check, install, news, bar });
            check.Click += (s, e) => UpdateCheck.Check(false);
            install.Click += (s, e) => UpdateCheck.Install();
            news.Click += (s, e) => App.Main.ShowWhatsNew(Updater.Changelog().Take(3).ToList());
            UpdateCheck.Changed += () => { if (IsHandleCreated) { PerformLayout(); Invalidate(); var p = Parent; while (p != null && !(p is ScrollHost)) p = p.Parent; (p as ScrollHost)?.Relayout(); } };
        }
        string Notes => UpdateCheck.Available?.Notes ?? "";
        public int MeasureHeight(int width) => (int)(S(110) + (Notes.Length > 0 ? Theme.WrapHeight(Notes, Theme.Font(13), width - S(10)) + S(16) : 0) + (UpdateCheck.Progress >= 0 ? S(24) : 0));
        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int x = 0, y = Height - (int)S(42);
            install.Visible = UpdateCheck.Available != null;
            check.Enabled = install.Enabled = !UpdateCheck.Busy;
            foreach (var b in new[] { install, check, news }) { if (!b.Visible) continue; int w = b.PreferredWidth(); b.SetBounds(x, y, w, (int)S(38)); x += w + (int)S(8); }
            bar.Visible = UpdateCheck.Progress >= 0; bar.Value = (float)Math.Max(0, UpdateCheck.Progress);
            bar.SetBounds(0, y - (int)S(26), Width, (int)S(14));
        }
        protected override void Draw(Graphics g)
        {
            var a = UpdateCheck.Available;
            Theme.DrawText(g, a != null ? "Update auf Version " + a.Version + " verfügbar" : "Installiert: Version " + AppInfo.Version, Theme.Font(14, true), Theme.Text, new RectangleF(0, S(2), Width, S(22)));
            string sub = UpdateCheck.Status;
            if (string.IsNullOrEmpty(sub)) sub = Settings.Current.LastUpdateCheck > DateTime.MinValue ? "Zuletzt geprüft: " + Fmt.Date(Settings.Current.LastUpdateCheck) + " Uhr" : (Server.Configured || Server.DemoServer ? "Noch nicht geprüft" : "Kein Update-Server eingerichtet (server.txt)");
            if (a != null && a.Size > 0) sub += " · " + (a.Size / 1e6).ToString("0.0", AppInfo.De) + " MB";
            Theme.DrawText(g, sub, Theme.Font(12.5f), Theme.Text2, new RectangleF(0, S(26), Width, S(20)));
            if (Notes.Length > 0)
            {
                var r = new RectangleF(0, S(54), Width, Theme.WrapHeight(Notes, Theme.Font(13), Width - S(10)) + S(8));
                Theme.Paragraphs(g, Notes, Theme.Font(13), Theme.Text, new RectangleF(S(4), r.Y, Width - S(10), r.Height));
            }
        }
    }

    /// <summary>Vorschau: Bildschirm mit Overlay an der gewählten Position.</summary>
    public class OverlayPreview : TControl, IFlow
    {
        public int MeasureHeight(int width) => (int)S(220);
        public override Color SurfaceColor => Theme.Surface;
        protected override void Draw(Graphics g)
        {
            var s = Settings.Current;
            float h = Height - S(10), w = h * 16f / 9;
            var scr = new RectangleF((Width - w) / 2, S(4), w, h);
            using (var b = new LinearGradientBrushEx(scr)) g.FillPath(b.Brush, b.Path);
            // stilisierte Spielszene
            using (var hill = new SolidBrush(Color.FromArgb(60, 255, 255, 255)))
                g.FillPolygon(hill, new[] { new PointF(scr.X, scr.Bottom), new PointF(scr.X + w * 0.3f, scr.Y + h * 0.55f), new PointF(scr.X + w * 0.55f, scr.Y + h * 0.75f), new PointF(scr.X + w * 0.8f, scr.Y + h * 0.5f), new PointF(scr.Right, scr.Y + h * 0.7f), new PointF(scr.Right, scr.Bottom) });
            float k = w / Screen.PrimaryScreen.Bounds.Width * 1.7f;
            using (var bmp = OverlayRenderer.Render(App.Hub.Current, s.OverlaySize, s.OverlayBg, (OverlayItem)s.OverlayItems, Theme.Scale))
            {
                float ow = bmp.Width * k, oh = bmp.Height * k, m = s.OverlayMargin * Theme.Scale * k;
                float ox, oy;
                switch (s.OverlayCorner)
                {
                    case 1: ox = scr.Right - ow - m; oy = scr.Y + m; break;
                    case 2: ox = scr.X + m; oy = scr.Bottom - oh - m; break;
                    case 3: ox = scr.Right - ow - m; oy = scr.Bottom - oh - m; break;
                    case 4: var sb = Screen.PrimaryScreen.Bounds; ox = scr.X + (s.OverlayX - sb.X) / (float)sb.Width * w; oy = scr.Y + (s.OverlayY - sb.Y) / (float)sb.Height * h; break;
                    default: ox = scr.X + m; oy = scr.Y + m; break;
                }
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.DrawImage(bmp, new RectangleF(Math.Max(scr.X, Math.Min(scr.Right - ow, ox)), Math.Max(scr.Y, Math.Min(scr.Bottom - oh, oy)), ow, oh));
            }
            Theme.StrokeRound(g, scr, S(10), Theme.BorderStrong, S(1.5f));
            if (!s.OverlayEnabled) Theme.DrawText(g, "Overlay ist ausgeschaltet", Theme.Font(13, true), Color.FromArgb(220, 255, 255, 255), new RectangleF(scr.X, scr.Bottom - S(30), scr.Width, S(24)), StringAlignment.Center);
        }
        sealed class LinearGradientBrushEx : IDisposable
        {
            public readonly System.Drawing.Drawing2D.LinearGradientBrush Brush; public readonly System.Drawing.Drawing2D.GraphicsPath Path;
            public LinearGradientBrushEx(RectangleF r)
            {
                Brush = new System.Drawing.Drawing2D.LinearGradientBrush(r, Color.FromArgb(0x1D, 0x3B, 0x63), Color.FromArgb(0x4A, 0x2A, 0x5E), 35f);
                Path = Theme.Round(r, Theme.S(10));
            }
            public void Dispose() { Brush.Dispose(); Path.Dispose(); }
        }
    }

    /// <summary>Auswahl der Overlay-Werte als Kästchen in zwei/drei Spalten.</summary>
    public class OverlayItemsGrid : TControl, IFlow
    {
        readonly List<TCheck> checks = new List<TCheck>();
        public event Action Changed;
        public OverlayItemsGrid()
        {
            foreach (var it in OverlayRenderer.Items)
            {
                var c = new TCheck(it.name, (Settings.Current.OverlayItems & (int)it.item) != 0);
                var item = it.item;
                c.CheckedChanged += v => { var s = Settings.Current; s.OverlayItems = v ? s.OverlayItems | (int)item : s.OverlayItems & ~(int)item; s.Save(); Changed?.Invoke(); };
                checks.Add(c); Controls.Add(c);
            }
        }
        int Cols(int w) => w > S(600) ? 3 : 2;
        public int MeasureHeight(int width) => (int)(S(30) + Math.Ceiling(checks.Count / (double)Cols(width)) * S(36));
        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int cols = Cols(Width), cw = Width / cols;
            for (int i = 0; i < checks.Count; i++) checks[i].SetBounds((i % cols) * cw, (int)S(28) + (i / cols) * (int)S(36), cw - (int)S(8), (int)S(32));
        }
        protected override void Draw(Graphics g) => Theme.DrawText(g, "Angezeigte Werte", Theme.Font(14, true), Theme.Text, new RectangleF(0, 0, Width, S(24)));
    }

    /// <summary>Auswahl der Themes als kleine Vorschau-Kacheln (✦ = animierter Verlauf).</summary>
    public class ThemePicker : TControl, IFlow
    {
        int hover = -1;
        public event Action<int> Picked;
        public ThemePicker() { Cursor = Cursors.Hand; Theme.Changed += Invalidate; }
        protected override void Dispose(bool d) { if (d) Theme.Changed -= Invalidate; base.Dispose(d); }
        int Cols(int w) => w > S(640) ? 4 : 2;
        float TileH => S(96);
        public int MeasureHeight(int width) => (int)(S(30) + Math.Ceiling(Theme.Palettes.Length / (double)Cols(width)) * (TileH + S(10)));
        RectangleF Tile(int i)
        {
            int cols = Cols(Width); float gap = S(10), w = (Width - gap * (cols - 1)) / cols;
            return new RectangleF((i % cols) * (w + gap), S(30) + (i / cols) * (TileH + gap), w, TileH);
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int h = -1; for (int i = 0; i < Theme.Palettes.Length; i++) if (Tile(i).Contains(e.Location)) h = i;
            if (h != hover) { hover = h; Invalidate(); }
        }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = -1; Invalidate(); }
        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            for (int i = 0; i < Theme.Palettes.Length; i++) if (Tile(i).Contains(e.Location)) { Picked?.Invoke(i); return; }
        }
        protected override void Draw(Graphics g)
        {
            Theme.DrawText(g, "Theme", Theme.Font(14, true), Theme.Text, new RectangleF(0, 0, Width, S(24)));
            Theme.DrawText(g, "✦ = animierter Farbverlauf", Theme.Font(12), Theme.Text3, new RectangleF(0, 0, Width, S(24)), StringAlignment.Far);
            for (int i = 0; i < Theme.Palettes.Length; i++)
            {
                var r = Tile(i); var p = Theme.Palettes[i]; var c = Theme.Preview(i);
                bool sel = i == Theme.PaletteIndex;
                Theme.FillRound(g, r, S(12), c.bg);
                Theme.StrokeRound(g, r, S(12), sel ? Theme.Accent : i == hover ? Theme.BorderStrong : Theme.Border, sel ? S(2) : S(1));
                // Mini-Fenster: Seitenleiste, Karte mit Kurve
                var win = new RectangleF(r.X + S(10), r.Y + S(10), r.Width - S(20), S(46));
                var side = new RectangleF(win.X, win.Y, S(18), win.Height);
                Theme.FillRound(g, side, S(5), c.surface);
                using (var b = new SolidBrush(c.accent)) g.FillRectangle(b, side.X + S(5), side.Y + S(8), S(8), S(3));
                using (var b = new SolidBrush(c.line)) { g.FillRectangle(b, side.X + S(5), side.Y + S(16), S(8), S(3)); g.FillRectangle(b, side.X + S(5), side.Y + S(24), S(8), S(3)); }
                var card = new RectangleF(side.Right + S(6), win.Y, win.Right - side.Right - S(6), win.Height);
                Theme.FillRound(g, card, S(6), c.surface);
                var pts = new[] { 0.75f, 0.6f, 0.68f, 0.4f, 0.48f, 0.25f, 0.35f };
                var pp = new PointF[pts.Length];
                for (int k = 0; k < pts.Length; k++) pp[k] = new PointF(card.X + S(8) + k * (card.Width - S(16)) / (pts.Length - 1), card.Y + S(8) + pts[k] * (card.Height - S(16)));
                if (p.Grad != null)
                {
                    // Verlauf: Schein im Hintergrund und bunte Kurve
                    var gcol = p.Grad.Select(x => ColorTranslator.FromHtml(x)).ToArray();
                    using (var gb = new System.Drawing.Drawing2D.LinearGradientBrush(card, gcol[0], gcol[gcol.Length - 1], 0f))
                    {
                        gb.InterpolationColors = new System.Drawing.Drawing2D.ColorBlend { Colors = gcol.Select(x => Theme.Alpha(x, 46)).ToArray(), Positions = Enumerable.Range(0, gcol.Length).Select(k => k / (float)(gcol.Length - 1)).ToArray() };
                        using (var path = Theme.Round(card, S(6))) g.FillPath(gb, path);
                    }
                    using (var gb = new System.Drawing.Drawing2D.LinearGradientBrush(card, gcol[0], gcol[gcol.Length - 1], 0f))
                    {
                        gb.InterpolationColors = new System.Drawing.Drawing2D.ColorBlend { Colors = gcol, Positions = Enumerable.Range(0, gcol.Length).Select(k => k / (float)(gcol.Length - 1)).ToArray() };
                        using (var pen = new Pen(gb, S(2.2f)) { LineJoin = System.Drawing.Drawing2D.LineJoin.Round }) g.DrawLines(pen, pp);
                    }
                }
                else using (var pen = new Pen(c.accent, S(2)) { LineJoin = System.Drawing.Drawing2D.LineJoin.Round }) g.DrawLines(pen, pp);
                var dot = new RectangleF(card.Right - S(20), card.Y + S(6), S(12), S(12));
                using (var b = new System.Drawing.Drawing2D.LinearGradientBrush(dot, c.accentL, c.accentD, 45f)) g.FillEllipse(b, dot);
                // Name
                Theme.DrawText(g, p.Name, Theme.Font(13, true), sel ? Theme.AccentText : Theme.Text, new RectangleF(r.X + S(12), r.Bottom - S(32), r.Width - S(40), S(24)));
                if (p.Animated && !sel) Theme.DrawText(g, "✦", Theme.Font(12, true), Theme.Text3, new RectangleF(r.Right - S(30), r.Bottom - S(32), S(20), S(24)), StringAlignment.Center);
                if (sel) { var ck = new RectangleF(r.Right - S(28), r.Bottom - S(29), S(18), S(18)); using (var b = Theme.AccentBrush(ck)) g.FillEllipse(b, ck); Icons.Ok(g, RectangleF.Inflate(ck, -S(4), -S(4)), Color.White); }
            }
        }
    }

    /// <summary>Akzentfarbe: automatisch (passend zum Theme) oder eine von acht Farben.</summary>
    public class AccentPicker : TControl, IFlow
    {
        int hover = -2;
        public event Action<int> Picked;
        public AccentPicker() { Cursor = Cursors.Hand; Theme.Changed += Invalidate; }
        protected override void Dispose(bool d) { if (d) Theme.Changed -= Invalidate; base.Dispose(d); }
        public int MeasureHeight(int width) => (int)S(96);
        RectangleF Auto => new RectangleF(0, S(34), S(150), S(36));
        RectangleF Dot(int i) => new RectangleF(S(166) + i * S(48), S(34), S(36), S(36));
        int Hit(Point p) { if (Auto.Contains(p)) return -1; for (int i = 0; i < Theme.Accents.Length; i++) if (RectangleF.Inflate(Dot(i), S(5), S(5)).Contains(p)) return i; return -2; }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); int h = Hit(e.Location); if (h != hover) { hover = h; Invalidate(); } }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = -2; Invalidate(); }
        protected override void OnMouseClick(MouseEventArgs e) { base.OnMouseClick(e); int h = Hit(e.Location); if (h >= -1) Picked?.Invoke(h); }
        protected override void Draw(Graphics g)
        {
            Theme.DrawText(g, "Akzentfarbe", Theme.Font(14, true), Theme.Text, new RectangleF(0, 0, Width, S(22)));
            Theme.DrawText(g, "Farbe für Knöpfe, Kurven und Markierungen – unabhängig vom Theme wählbar", Theme.Font(12.5f), Theme.Text3, new RectangleF(0, S(18), Width, S(16)));
            int cur = Theme.AccentOverride;
            var a = Auto; bool asel = cur < 0;
            Theme.FillRound(g, a, a.Height / 2, asel ? Theme.AccentSoft : hover == -1 ? Theme.Surface3 : Theme.Surface2);
            Theme.StrokeRound(g, a, a.Height / 2, asel ? Theme.Accent : Theme.Border, asel ? S(1.5f) : S(1));
            Theme.DrawText(g, "Passend zum Theme", Theme.Font(13, true), asel ? Theme.AccentText : Theme.Text2, a, StringAlignment.Center);
            for (int i = 0; i < Theme.Accents.Length; i++)
            {
                var d = Dot(i); var ac = Theme.Accents[i];
                bool sel = cur == i;
                if (sel || hover == i) using (var pen = new Pen(sel ? Theme.Text : Theme.BorderStrong, S(2))) g.DrawEllipse(pen, RectangleF.Inflate(d, S(4), S(4)));
                using (var b = new System.Drawing.Drawing2D.LinearGradientBrush(d, ColorTranslator.FromHtml(ac.L), ColorTranslator.FromHtml(ac.Dk), 45f)) g.FillEllipse(b, d);
                if (sel) Icons.Ok(g, RectangleF.Inflate(d, -S(10), -S(10)), Color.White);
                if (sel || hover == i) Theme.DrawText(g, ac.Name, Theme.Font(12), Theme.Text2, new RectangleF(d.X - S(20), d.Bottom + S(6), d.Width + S(40), S(18)), StringAlignment.Center);
            }
        }
    }
}
