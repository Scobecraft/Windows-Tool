using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using Corenook.Core;
using Corenook.Recording;
using Corenook.Sensors;
using Corenook.UI.Pages;

namespace Corenook.UI
{
    public enum Nav { Overview, Sensors, LongTest, Benchmark, History, Info, Drivers, Autostart, Privacy, Feedback, Settings, Network, Logs, Disks, Cleanup, Check, Programs, Space, Security, Repair, Fans, Tests, Tools, Optimize, Battery, Updates }

    public static class App
    {
        public static SensorHub Hub;
        public static Recorder Recorder;
        public static MainForm Main;
        public static ProcessMonitor Procs;
        public static AnomalyDetector Detector = new AnomalyDetector();
        public static Corenook.Bench.BenchmarkRunner Bench;
        public static event Action ViewModeChanged;
        /// <summary>0 = Einfach (das Wichtigste und Sicherste), 1 = Erweitert (alles)</summary>
        public static int View => Settings.Current.ViewMode;
        public static bool Advanced => Settings.Current.ViewMode >= 1;
        public static void SetView(int v)
        {
            v = Math.Max(0, Math.Min(1, v));
            if (Settings.Current.ViewMode == v) return;
            Settings.Current.ViewMode = v; Settings.Current.Save();
            ViewModeChanged?.Invoke();
        }
        public static void SetDark(bool dark)
        {
            Settings.Current.Dark = dark; Settings.Current.Save();
            PageTransition.CrossFade(Main, () => Theme.SetDark(dark));
        }
        public static void SetPalette(int palette, int accent)
        {
            Settings.Current.Palette = palette; Settings.Current.AccentColor = accent; Settings.Current.Save();
            PageTransition.CrossFade(Main, () => Theme.SetPalette(palette, accent));
        }
    }

    public abstract class Page : TControl
    {
        public virtual void OnData() { }
        public virtual void OnShown() { }
        public override Color SurfaceColor => Theme.Bg;
    }

    public class MainForm : BorderlessForm
    {
        readonly TitleBar title;
        readonly SideBar side;
        public SideBar Side => side;
        readonly Panel host;
        readonly Dictionary<Nav, Func<Page>> factories = new Dictionary<Nav, Func<Page>>();
        readonly Dictionary<Nav, Page> pages = new Dictionary<Nav, Page>();
        Page current;
        public Nav CurrentNav { get; private set; } = Nav.Overview;
        IntroOverlay intro;
        readonly TrayManager tray;
        readonly bool startHidden;
        bool exiting;

        public OverviewPage Overview => (OverviewPage)Get(Nav.Overview);
        public LongTestPage LongTest => (LongTestPage)Get(Nav.LongTest);
        public HistoryPage History => (HistoryPage)Get(Nav.History);

        public MainForm(bool startInTray)
        {
            startHidden = startInTray;
            Application.AddMessageFilter(new WheelFilter(this));
            Text = "Corenook";
            BackColor = Theme.Bg;
            // Für den automatischen Mac-Test: nach dem Start einmal maximieren
            if (Environment.GetEnvironmentVariable("CORENOOK_TEST_MAXIMIZE") == "1")
                Load += (s, e) => { var t = new Timer { Interval = 15000 }; t.Tick += (s2, e2) => { t.Stop(); t.Dispose(); ToggleMaximize(); }; t.Start(); };
            var wa = Screen.PrimaryScreen.WorkingArea;
            // Mindestgröße nie größer als der Bildschirm (kleine Mac- und Linux-Bildschirme)
            MinimumSize = new Size(Math.Min((int)Theme.S(1100), Math.Max(640, wa.Width - 20)), Math.Min((int)Theme.S(740), Math.Max(480, wa.Height - 20)));
            Size = new Size(Math.Min(wa.Width - 40, (int)Theme.S(1320)), Math.Min(wa.Height - 40, (int)Theme.S(860)));

            // Für den automatischen Mac-Test: feste Fenstergröße (z. B. 800x600)
            var ts = Environment.GetEnvironmentVariable("CORENOOK_TEST_SIZE");
            if (!string.IsNullOrEmpty(ts) && ts.Contains("x")) { MinimumSize = new Size(200, 200); Size = new Size(int.Parse(ts.Split('x')[0]), int.Parse(ts.Split('x')[1])); }
            title = new TitleBar(this) { Dock = DockStyle.Top, Height = (int)Theme.S(56) };
            side = new SideBar(this) { Dock = DockStyle.Left, Width = (int)Theme.S(228) };
            host = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Bg };
            Controls.Add(host);
            Controls.Add(side);
            Controls.Add(title);

            factories[Nav.Overview] = () => new OverviewPage();
            factories[Nav.Sensors] = () => new SensorsPage();
            factories[Nav.LongTest] = () => new LongTestPage();
            factories[Nav.Benchmark] = () => new BenchmarkPage();
            factories[Nav.History] = () => new HistoryPage();
            factories[Nav.Info] = () => new InfoPage();
            factories[Nav.Disks] = () => new DisksPage();
            factories[Nav.Cleanup] = () => new CleanupPage();
            factories[Nav.Drivers] = () => new DriversPage();
            factories[Nav.Network] = () => new NetworkPage();
            factories[Nav.Logs] = () => new LogsPage();
            factories[Nav.Autostart] = () => new AutostartPage();
            factories[Nav.Privacy] = () => new PrivacyPage();
            factories[Nav.Feedback] = () => new FeedbackPage();
            factories[Nav.Updates] = () => new UpdatesPage();
            factories[Nav.Settings] = () => new SettingsPage();
            factories[Nav.Check] = () => new CheckPage();
            factories[Nav.Programs] = () => new ProgramsPage();
            factories[Nav.Space] = () => new SpacePage();
            factories[Nav.Security] = () => new SecurityPage();
            factories[Nav.Repair] = () => new RepairPage();
            factories[Nav.Fans] = () => new FansPage();
            factories[Nav.Tests] = () => new TestsPage();
            factories[Nav.Tools] = () => new ToolsPage();
            factories[Nav.Optimize] = () => new OptimizePage();
            factories[Nav.Battery] = () => new InfoPage(true);
            // Linux/macOS: nur Bereiche, die dort echte Werte liefern
            if (!AppInfo.IsWindows && !App.Hub.IsDemo)
                foreach (var n in new[] { Nav.Fans, Nav.Check, Nav.Space, Nav.Programs, Nav.Drivers, Nav.Autostart, Nav.Optimize, Nav.Security, Nav.Privacy, Nav.Repair, Nav.Logs, Nav.Tools })
                    factories.Remove(n);
            Get(Nav.Overview); Get(Nav.LongTest); Get(Nav.History);
            ShowPage(Nav.Overview);

            App.Hub.Updated += OnData;
            App.Recorder.Changed += () => { title.Invalidate(); side.Invalidate(); tray.UpdateMenu(); LongTest.OnRecorderChanged(); Overview.OnData(); };
            App.Detector.Detected += OnAnomaly;
            App.Bench.Changed += () => { side.Invalidate(); title.Invalidate(); };
            UpdateCheck.Changed += () => { if (IsHandleCreated) BeginInvoke(new Action(side.Invalidate)); };
            Theme.Changed += OnThemeChanged;
            App.ViewModeChanged += () =>
            {
                if (!SideBar.IsShown(CurrentNav)) ShowPage(Nav.Overview);
                side.Invalidate();
                foreach (var pg in pages.Values) { pg.PerformLayout(); pg.OnShown(); pg.Invalidate(true); }
            };
            tray = new TrayManager(this);
            Overlay.StateChanged += () => tray.UpdateMenu();

            if (!Settings.Current.IntroSeen) ShowIntro();
            // Start-Animation (nicht beim stillen Start im Infobereich)
            if (!startHidden && Environment.GetEnvironmentVariable("CORENOOK_NO_SPLASH") != "1") Splash.Play(this);
        }

        public Page PageOf(Nav n) => Get(n);
        public bool Has(Nav n) => factories.ContainsKey(n);
        Page Get(Nav n)
        {
            if (pages.TryGetValue(n, out var p)) return p;
            p = factories[n]();
            p.Dock = DockStyle.Fill; p.Visible = false;
            host.Controls.Add(p); pages[n] = p;
            return p;
        }

        public bool SettingsOpen => CurrentNav == Nav.Settings;
        public void ShowTab(int i) => ShowPage((Nav)i);
        public void ShowSettings() => ShowPage(Nav.Settings);
        public void ShowPage(Nav n)
        {
            if (!factories.ContainsKey(n)) n = Nav.Overview; // Bereich gibt es auf diesem System nicht (z. B. unter Linux/macOS)
            var p = Get(n);
            CurrentNav = n;
            if (current == p) { side.Invalidate(); return; }
            bool animate = current != null && Anim.Enabled && Visible && WindowState != FormWindowState.Minimized && intro == null;
            host.SuspendLayout();
            if (current != null) current.Visible = false;
            current = p; p.Visible = true; p.BringToFront();
            if (intro != null) intro.BringToFront();
            host.ResumeLayout();
            p.OnShown(); p.OnData();
            title.Invalidate(); side.Invalidate();
            if (animate) PageTransition.Run(host, p);
        }

        void OnThemeChanged()
        {
            BackColor = Theme.Bg; host.BackColor = Theme.Bg;
            foreach (var pg in pages.Values) { pg.OnShown(); }
            Invalidate(true);
        }

        public void ShowIntro()
        {
            if (intro != null) return;
            intro = new IntroOverlay { Dock = DockStyle.Fill };
            intro.Done += () =>
            {
                host.Controls.Remove(intro); intro.Dispose(); intro = null;
                Settings.Current.IntroSeen = true; Settings.Current.Save();
                side.Enabled = true; side.Invalidate();
            };
            host.Controls.Add(intro); intro.BringToFront();
            side.Enabled = false; side.Invalidate();
        }

        /// <summary>Nach einem Update: Änderungen der neuen Version zeigen.</summary>
        public void ShowWhatsNew(List<Online.Updater.ChangelogEntry> entries)
        {
            if (entries == null || entries.Count == 0) return;
            using (var d = new ChangelogDialog(entries)) d.ShowDialog(this);
        }

        DateTime lastPageDraw;
        void OnData()
        {
            // Zeitpunkt der Messung verwenden: Hängt das Fenster kurz (z. B. im Grafiktest), gehen keine Messwerte verloren
            var now = App.Hub.LastTime == default(DateTime) ? DateTime.Now : App.Hub.LastTime;
            App.Recorder.OnSample(now, App.Hub.Current, App.Hub);
            App.Detector.Feed(now, App.Hub.Current, App.Hub.Readings, App.Procs.Latest);
            // Während des Grafiktests seltener neu zeichnen – die Grafikkarte ist dann voll ausgelastet
            bool drawNow = !App.Bench.GpuBusy || (DateTime.Now - lastPageDraw).TotalSeconds >= 2;
            if (drawNow && Visible && WindowState != FormWindowState.Minimized) { current?.OnData(); lastPageDraw = DateTime.Now; }
            tray.UpdateIcon();
            Overlay.Tick();
            if (App.Recorder.Running) title.Invalidate();
        }

        public void Notify(string title, string text, Nav? target = null)
        {
            tray.PendingNav = target;
            tray.Balloon(title, text, ToolTipIcon.Info);
        }

        void OnAnomaly(TestEvent e)
        {
            if (App.Recorder.Running) App.Recorder.Session.AddEvent(e);
            Log.Write("Auffälligkeit: " + e.Title + " – " + e.Text);
            if (Settings.Current.AlertsEnabled && e.Severity >= Severity.Warning)
                tray.Balloon(e.Title, e.Text, e.Severity == Severity.Critical ? ToolTipIcon.Error : ToolTipIcon.Warning);
        }

        public void StartTest(int minutes, int intervalSec)
        {
            if (App.Bench.Running) { TDialog.Ask(this, "Benchmark läuft", "Warte, bis der Benchmark fertig ist, oder brich ihn ab.", "OK", null); return; }
            App.Recorder.Start(minutes, intervalSec, App.Hub);
            ShowPage(Nav.LongTest);
            if (Settings.Current.TestMinimizeToTray)
            {
                var t = new Timer { Interval = 1600 };
                t.Tick += (s, e) => { t.Stop(); t.Dispose(); HideToTray(true); };
                t.Start();
            }
        }

        public void StopTest()
        {
            App.Recorder.Stop("Beendet");
            History.Reload();
        }

        // ---------- Fenster / Infobereich ----------
        protected override void SetVisibleCore(bool value)
        {
            if (startHidden && !IsHandleCreated) { CreateHandle(); value = false; }
            base.SetVisibleCore(value);
        }
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (AppInfo.IsWindows)
            {
                try
                {
                    Native.ChangeWindowMessageFilterEx(Handle, Native.ShowMessage, 1, IntPtr.Zero);
                    Native.ChangeWindowMessageFilterEx(Handle, Native.QuitMessage, 1, IntPtr.Zero);
                }
                catch { }
                Overlay.RegisterHotkey(Handle);
            }
        }
        public void ReRegisterHotkey() { if (IsHandleCreated) Overlay.RegisterHotkey(Handle); }
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            // Diagnose: Strg+Umschalt+F12 schreibt den Steuerelement-Baum ins Protokoll
            if (keyData == (Keys.Control | Keys.Shift | Keys.F12))
            {
                var sb = new System.Text.StringBuilder();
                void Dump(Control c, int d) { sb.AppendLine(new string(' ', d * 2) + c.GetType().Name + " '" + c.Text + "' " + c.Bounds + (c.Visible ? "" : " (unsichtbar)")); foreach (Control k in c.Controls) Dump(k, d + 1); }
                Dump(this, 0); Core.Log.Write(sb.ToString()); return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }
        protected override void WndProc(ref Message m)
        {
            if (AppInfo.IsWindows && m.Msg != 0)
            {
                if (m.Msg == Native.ShowMessage) { ShowFromTray(); return; }
                if (m.Msg == Native.QuitMessage) { ExitApp(true); return; }
                if (m.Msg == 0x0312 && (int)m.WParam == Overlay.HotkeyId) { Overlay.Toggle(); return; }
            }
            base.WndProc(ref m);
        }
        public void ShowFromTray()
        {
            Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
            if (AppInfo.IsWindows) Native.SetForegroundWindow(Handle);
            current?.OnData();
        }

        public void HideToTray(bool fromTest = false)
        {
            // Linux/macOS: Infobereich gibt es nicht überall – dort nur minimieren, damit das Fenster erreichbar bleibt
            if (!AppInfo.IsWindows) { WindowState = FormWindowState.Minimized; return; }
            Hide();
            if (!Settings.Current.TrayHintShown || fromTest)
            {
                if (fromTest) tray.Balloon("Langzeittest läuft", "Nutze deinen PC ganz normal weiter. Corenook zeichnet im Hintergrund auf – Doppelklick auf das Symbol öffnet den Bericht.", ToolTipIcon.Info);
                else tray.Balloon("Corenook läuft weiter", "Corenook behält die Temperaturen im Blick. Doppelklick auf das Symbol öffnet Corenook wieder.", ToolTipIcon.Info);
                Settings.Current.TrayHintShown = true; Settings.Current.Save();
            }
        }

        public void CloseRequested()
        {
            if (Settings.Current.CloseToTray && AppInfo.IsWindows) { HideToTray(); return; }
            ExitApp();
        }

        public void ExitApp(bool force = false)
        {
            if (exiting) return;
            if (App.Bench.Running) App.Bench.Cancel("Abgebrochen, weil Corenook beendet wurde");
            if (!force && App.Recorder.Running && Visible)
            {
                if (TDialog.Ask(this, "Langzeittest läuft", "Wenn du Corenook beendest, wird der laufende Langzeittest gestoppt. Die bisherigen Messwerte bleiben gespeichert.", "Beenden", "Weiterlaufen lassen", true) != DialogResult.OK)
                    return;
            }
            exiting = true;
            if (App.Recorder.Running) App.Recorder.Stop("Beendet, weil Corenook geschlossen wurde");
            tray.Dispose();
            Overlay.Shutdown();
            Close();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!exiting && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; CloseRequested(); return; }
            if (!exiting && App.Recorder.Running) App.Recorder.Stop("Beendet, weil Windows heruntergefahren wurde");
            if (!exiting) tray.Dispose();
            base.OnFormClosing(e);
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); title?.Invalidate(); }
    }

    /// <summary>Schmale Titelleiste: Logo, Aufnahme-Anzeige, Hell/Dunkel und Fensterknöpfe.</summary>
    /// <summary>
    /// Seitenwechsel: Die neue Seite wird einmal als Bild aufgenommen und kurz eingeblendet (leicht von unten),
    /// danach liegt die echte Seite frei. So bleibt die Animation flüssig, egal wie viele Elemente die Seite hat.
    /// </summary>
    sealed class PageTransition : Control
    {
        static PageTransition currentOverlay;
        readonly Bitmap shot;
        bool fadeOut;   // true: altes Bild wird über dem neuen ausgeblendet (Theme-Wechsel)

        /// <summary>Theme-Wechsel weich überblenden: altes Aussehen aufnehmen, ändern, altes Bild ausblenden.</summary>
        public static void CrossFade(Form form, Action change)
        {
            if (form == null || !Anim.Enabled || !form.Visible || form.WindowState == FormWindowState.Minimized || form.ClientSize.Width < 10) { change(); return; }
            currentOverlay?.Finish();
            var bmp = ShotOf(form, null);
            change();
            if (bmp == null) return;
            var o = new PageTransition(bmp) { Bounds = new Rectangle(Point.Empty, form.ClientSize), fadeOut = true };
            form.Controls.Add(o); o.BringToFront();
            currentOverlay = o;
        }
        readonly System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
        readonly Timer timer = new Timer { Interval = 15 };
        const double Duration = 0.22;

        public static void Run(Control host, Control page)
        {
            currentOverlay?.Finish();
            if (page.Width < 10 || page.Height < 10) return;
            Bitmap bmp;
            try
            {
                page.PerformLayout();
                bmp = new Bitmap(page.Width, page.Height);
                using (var g = Graphics.FromImage(bmp)) { g.Clear(Theme.Bg); Snap(page, g, Point.Empty, new Rectangle(0, 0, page.Width, page.Height)); }
            }
            catch { return; }   // Aufnahme nicht möglich → ohne Animation
            var o = new PageTransition(bmp) { Bounds = page.Bounds };
            host.Controls.Add(o); o.BringToFront();
            currentOverlay = o;
        }

        /// <summary>Aufnahme des ganzen Fensterinhalts (ohne <paramref name="skip"/>).</summary>
        internal static Bitmap ShotOf(Form form, Control skip)
        {
            Bitmap bmp = null;
            try
            {
                bmp = new Bitmap(Math.Max(1, form.ClientSize.Width), Math.Max(1, form.ClientSize.Height));
                using (var g = Graphics.FromImage(bmp))
                {
                    g.Clear(Theme.Bg);
                    var all = new Rectangle(Point.Empty, form.ClientSize);
                    for (int i = form.Controls.Count - 1; i >= 0; i--)
                    {
                        var c = form.Controls[i];
                        if (c.Visible && c != skip && !(c is PageTransition)) Snap(c, g, c.Location, all);
                    }
                }
                return bmp;
            }
            catch { bmp?.Dispose(); return null; }
        }

        /// <summary>Zeichnet ein Steuerelement samt Kindern über die eigenen Zeichenroutinen (schneller und zuverlässiger als DrawToBitmap).</summary>
        static void Snap(Control c, Graphics g, Point at, Rectangle clip)
        {
            var bounds = new Rectangle(at, c.Size);
            var vis = Rectangle.Intersect(bounds, clip);
            if (vis.Width <= 0 || vis.Height <= 0) return;
            var st = g.Save();
            g.SetClip(vis); g.TranslateTransform(at.X, at.Y);
            if (c is TControl t) t.PaintInto(g);
            else if (Core.AppInfo.IsWindows)
                try { using (var b = new Bitmap(c.Width, c.Height)) { c.DrawToBitmap(b, new Rectangle(0, 0, c.Width, c.Height)); g.DrawImage(b, 0, 0); } } catch { }
            g.Restore(st);
            // Hinterstes Kind zuerst (Index 0 liegt vorne)
            for (int i = c.Controls.Count - 1; i >= 0; i--)
            {
                var ch = c.Controls[i];
                if (!ch.Visible) continue;
                Snap(ch, g, new Point(at.X + ch.Left, at.Y + ch.Top), vis);
            }
        }

        PageTransition(Bitmap bmp)
        {
            shot = bmp;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            timer.Tick += (s, e) => { if (sw.Elapsed.TotalSeconds >= (fadeOut ? Duration * 1.4 : Duration)) Finish(); else Invalidate(); };
            timer.Start();
        }
        // Klicks gehen nicht verloren: Overlay verschwindet beim ersten Mauskontakt
        protected override void OnMouseDown(MouseEventArgs e) { Finish(); }
        protected override void OnMouseWheel(MouseEventArgs e) { Finish(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            float t = Anim.EaseOut((float)(sw.Elapsed.TotalSeconds / (fadeOut ? Duration * 1.4 : Duration)));
            if (fadeOut)
            {
                // Overlay ist nicht durchsichtig: neues Aussehen aus dem Elternfenster darunter nachzeichnen ist zu teuer,
                // daher wird das alte Bild über einer Aufnahme des neuen ausgeblendet.
                if (newShot == null) newShot = TakeShot(Parent);
                if (newShot != null) g.DrawImageUnscaled(newShot, 0, 0); else g.Clear(Theme.Bg);
                t = 1 - t;
            }
            else g.Clear(Theme.Bg);
            float dy = fadeOut ? 0 : (1 - t) * Theme.S(14);
            using (var ia = new System.Drawing.Imaging.ImageAttributes())
            {
                var cm = new System.Drawing.Imaging.ColorMatrix { Matrix33 = t };
                ia.SetColorMatrix(cm);
                g.DrawImage(shot, new Rectangle(0, (int)dy, shot.Width, shot.Height), 0, 0, shot.Width, shot.Height, GraphicsUnit.Pixel, ia);
            }
        }

        Bitmap newShot;
        Bitmap TakeShot(Control host)
        {
            if (host == null) return null;
            try
            {
                var b = new Bitmap(Width, Height);
                using (var g = Graphics.FromImage(b))
                {
                    g.Clear(Theme.Bg);
                    var all = new Rectangle(Point.Empty, Size);
                    for (int i = host.Controls.Count - 1; i >= 0; i--)
                    {
                        var c = host.Controls[i];
                        if (c != this && c.Visible) Snap(c, g, c.Location, all);
                    }
                }
                return b;
            }
            catch { return null; }
        }

        void Finish()
        {
            if (IsDisposed) return;
            timer.Stop();
            if (currentOverlay == this) currentOverlay = null;
            Parent?.Controls.Remove(this);
            Dispose();
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing) { timer.Dispose(); shot.Dispose(); newShot?.Dispose(); }
            base.Dispose(disposing);
        }
    }

    public class TitleBar : TControl
    {
        readonly MainForm form;
        RectangleF rMin, rMax, rClose, rTheme, rRec;
        string hot; int ambientTick;
        float pulse;
        readonly Timer timer = new Timer { Interval = 50 };
        public TitleBar(MainForm f)
        {
            form = f;
            timer.Tick += (s, e) =>
            {
                if (App.Recorder.Running) { pulse = (pulse + 0.05f) % 1; Invalidate(new Rectangle((int)rRec.X - 2, (int)rRec.Y - 2, (int)rRec.Width + 4, (int)rRec.Height + 4)); }
                // Animierte Verlaufs-Themes: Lichtschein in Titel- und Seitenleiste ca. 15-mal pro Sekunde neu zeichnen
                if (Theme.Animated && form.Visible && form.WindowState != FormWindowState.Minimized && ++ambientTick % 3 == 0) { Invalidate(); form.Side?.Invalidate(); }
            };
            timer.Start();
        }
        public override Color SurfaceColor => Theme.Bg;

        protected override void Draw(Graphics g)
        {
            Theme.Ambient(g, form.PointToClient(PointToScreen(Point.Empty)), form.ClientSize, form.PointToClient(form.Side.PointToScreen(new Point(form.Side.Width, 0))).X);
            float h = Height;
            float ls = S(28);
            g.DrawImage(Theme.Logo, new RectangleF(S(22), (h - ls) / 2, ls, ls));
            Theme.DrawText(g, "Corenook", Theme.Font(18, true), Theme.Text, new RectangleF(S(58), 0, S(170), h));

            float bw = S(46), bh = S(34), by = (h - bh) / 2;
            rClose = new RectangleF(Width - bw - S(10), by, bw, bh);
            rMax = new RectangleF(rClose.X - bw, by, bw, bh);
            rMin = new RectangleF(rMax.X - bw, by, bw, bh);
            rTheme = new RectangleF(rMin.X - S(48), by, S(38), bh);
            if (hot == "close") Theme.FillRound(g, rClose, S(8), Theme.Critical);
            else if (hot == "max") Theme.FillRound(g, rMax, S(8), Theme.Surface3);
            else if (hot == "min") Theme.FillRound(g, rMin, S(8), Theme.Surface3);
            if (hot == "theme") Theme.FillRound(g, rTheme, S(10), Theme.Surface3);
            var iconBox = S(16);
            RectangleF IB(RectangleF r, float sz) => new RectangleF(r.X + (r.Width - sz) / 2, r.Y + (r.Height - sz) / 2, sz, sz);
            Icons.Close(g, IB(rClose, iconBox), hot == "close" ? Color.White : Theme.Text2);
            Icons.Maximize(g, IB(rMax, iconBox), Theme.Text2, form.IsMaximized);
            Icons.Minimize(g, IB(rMin, iconBox), Theme.Text2);
            if (Theme.Dark) Icons.Sun(g, IB(rTheme, S(20)), Theme.Text2); else Icons.Moon(g, IB(rTheme, S(19)), Theme.Text2);

            rRec = RectangleF.Empty;
            string txt = null;
            if (App.Bench != null && App.Bench.Running) txt = "Benchmark  " + (App.Bench.Current?.Name ?? "");
            else if (App.Recorder.Running) txt = "Aufnahme  " + Fmt.Clock(DateTime.Now - App.Recorder.Session.Start);
            if (txt != null)
            {
                var f = Theme.Font(13, true); var ts = Theme.Measure(g, txt, f);
                float w = ts.Width + S(44);
                rRec = new RectangleF(rTheme.X - w - S(12), by, w, bh);
                Theme.FillRound(g, rRec, bh / 2, hot == "rec" ? Theme.Mix(Theme.CriticalSoft, Theme.Critical, 0.08f) : Theme.CriticalSoft);
                float d = S(9); float cx = rRec.X + S(18), cy = rRec.Y + bh / 2;
                float pr = d / 2 + S(7) * pulse;
                using (var b = new SolidBrush(Theme.Alpha(Theme.Critical, (int)(110 * (1 - pulse))))) g.FillEllipse(b, cx - pr, cy - pr, pr * 2, pr * 2);
                using (var b = new SolidBrush(Theme.Critical)) g.FillEllipse(b, cx - d / 2, cy - d / 2, d, d);
                Theme.DrawText(g, txt, f, Theme.CriticalText, new RectangleF(rRec.X + S(30), rRec.Y, ts.Width + S(6), bh));
            }
        }

        string HitTest(Point p)
        {
            if (rClose.Contains(p)) return "close";
            if (rMax.Contains(p)) return "max";
            if (rMin.Contains(p)) return "min";
            if (rTheme.Contains(p)) return "theme";
            if (!rRec.IsEmpty && rRec.Contains(p)) return "rec";
            return null;
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var h = HitTest(e.Location);
            Cursor = h == "rec" || h == "theme" ? Cursors.Hand : Cursors.Default;
            if (h != hot) { hot = h; Invalidate(); }
        }
        protected override void OnMouseLeave(EventArgs e) { hot = null; base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && HitTest(e.Location) == null)
            {
                if (e.Clicks == 2) form.ToggleMaximize(); else form.BeginDrag();
            }
        }
        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            switch (HitTest(e.Location))
            {
                case "close": form.CloseRequested(); break;
                case "max": form.ToggleMaximize(); break;
                case "min": form.WindowState = FormWindowState.Minimized; break;
                case "theme": App.SetDark(!Theme.Dark); break;
                case "rec": form.ShowPage(App.Bench.Running ? Nav.Benchmark : Nav.LongTest); break;
            }
        }
        protected override void Dispose(bool disposing) { if (disposing) timer.Dispose(); base.Dispose(disposing); }
    }

    /// <summary>Navigation links mit Gruppen und Ansichtswahl unten.</summary>
    public class SideBar : TControl
    {
        readonly MainForm form;
        // Einträge mit Gruppe und kleinster Ansicht (0 = Einfach, 1 = nur Erweitert)
        static readonly (Nav nav, string name, Action<Graphics, RectangleF, Color> icon, string group, int view)[] Items =
        {
            (Nav.Overview, "Übersicht", Icons.Thermo, "Überwachen", 0),
            (Nav.Sensors, "Sensoren", Icons.Sensors, "Überwachen", 1),
            (Nav.Fans, "Lüfter", Icons.Fan, "Überwachen", 1),
            (Nav.LongTest, "Langzeittest", Icons.Clock, "Überwachen", 0),
            (Nav.Benchmark, "Benchmark", Icons.Speed, "Überwachen", 0),
            (Nav.History, "Verlauf", Icons.Chart, "Überwachen", 1),
            (Nav.Check, "PC-Check", Icons.Stethoscope, "Pflege", 0),
            (Nav.Cleanup, "Aufräumen", Icons.Broom, "Pflege", 0),
            (Nav.Space, "Speicherplatz", Icons.Pie, "Pflege", 0),
            (Nav.Programs, "Programme", Icons.Package, "Pflege", 0),
            (Nav.Drivers, "Treiber", Icons.Download, "Pflege", 0),
            (Nav.Autostart, "Autostart", Icons.Power, "Pflege", 1),
            (Nav.Optimize, "Optimieren", Icons.Rocket, "Pflege", 0),
            (Nav.Security, "Sicherheit", Icons.Lock, "Schutz & Reparatur", 0),
            (Nav.Privacy, "Datenschutz", Icons.Shield, "Schutz & Reparatur", 0),
            (Nav.Repair, "Reparatur", Icons.Restore, "Schutz & Reparatur", 1),
            (Nav.Logs, "Fehlerprotokoll", Icons.Warning, "Schutz & Reparatur", 1),
            (Nav.Info, "PC-Info", Icons.Chip, "System", 0),
            (Nav.Battery, "Akku", Icons.Battery, "System", 0),
            (Nav.Disks, "Laufwerke", Icons.Disk, "System", 0),
            (Nav.Network, "Netzwerk", Icons.Network, "System", 1),
            (Nav.Tests, "Hardware-Tests", Icons.Monitor, "System", 1),
            (Nav.Tools, "Werkzeuge", Icons.Toolbox, "System", 1),
            (Nav.Feedback, "Feedback", Icons.Chat, "", 0),
            (Nav.Updates, "Updates", Icons.Refresh, "", 0),
            (Nav.Settings, "Einstellungen", Icons.Gear, "", 0),
        };
        /// <summary>Ist die Seite in der aktuellen Ansicht sichtbar?</summary>
        public static bool IsShown(Nav n) { foreach (var i in Items) if (i.nav == n) return App.View >= i.view; return true; }
        float scroll, contentH, listTop, listBottom, bottomY; Nav shownNav = (Nav)(-1);
        RectangleF topClip, bottomClip;
        readonly HashSet<Nav> bottomNavs = new HashSet<Nav> { Nav.Feedback, Nav.Updates, Nav.Settings };
        void ClipFor(Graphics g, RectangleF r, Nav n) => g.SetClip(bottomNavs.Contains(n) ? bottomClip : topClip);
        protected override bool HandlesWheel => true;
        protected override void OnMouseWheel(MouseEventArgs e) { scroll -= e.Delta * 0.4f; Invalidate(); }
        bool Clickable(RectangleF r, Nav n) => bottomNavs.Contains(n) || r.Bottom > listTop + S(4) && r.Y < listBottom - S(4);
        readonly List<(RectangleF r, Nav n)> rects = new List<(RectangleF, Nav)>();
        readonly List<RectangleF> viewRects = new List<RectangleF>();
        int hot = -1, hotView = -1;
        // Animierter Auswahl-Anzeiger (gleitet zum gewählten Eintrag) und Hover-Einblendung
        readonly Tween selY, selH, hoverA, viewT;
        bool selInit; int shownView = -1;
        public SideBar(MainForm f)
        {
            form = f;
            selY = new Tween(this, 0, 15); selH = new Tween(this, 0, 15); hoverA = new Tween(this, 0, 20); viewT = new Tween(this, 0, 16);
        }
        public override Color SurfaceColor => Theme.Bg;
        static readonly string[] ViewNames = { "Einfach", "Erweitert" };

        protected override void Draw(Graphics g)
        {
            Theme.Ambient(g, form.PointToClient(PointToScreen(Point.Empty)), form.ClientSize, form.PointToClient(PointToScreen(new Point(Width, 0))).X);
            rects.Clear(); viewRects.Clear();
            var visible = Items.Where(i => App.View >= i.view && form.Has(i.nav)).ToList();
            var topItems = visible.Where(i => i.group != "").ToList(); var bottomItems = visible.Where(i => i.group == "").ToList();
            int groups = topItems.Select(i => i.group).Distinct().Count();
            float x = S(14), w = Width - S(26), gh = S(28);
            // Ansicht unten, darüber Feedback/Einstellungen, darüber die scrollbare Liste
            float vh = S(36), vy = Height - S(18) - vh;
            float ihb = S(36);
            float bottomStart = vy - S(30) - bottomItems.Count * (ihb + S(2)) - S(8);
            listTop = S(8); listBottom = bottomStart - S(6);
            float avail = Math.Max(S(60), listBottom - listTop);
            float ih = Math.Max(S(31), Math.Min(S(38), (avail - groups * gh) / Math.Max(1, topItems.Count) - S(2)));
            contentH = groups * gh + topItems.Count * (ih + S(2)) + S(4);
            float maxScroll = Math.Max(0, contentH - avail);
            // Gewählte Seite ins Bild holen
            if (form.CurrentNav != shownNav)
            {
                shownNav = form.CurrentNav;
                int ti = topItems.FindIndex(i => i.nav == shownNav);
                if (ti >= 0)
                {
                    float iy = topItems.Take(ti + 1).Select(i => i.group).Distinct().Count() * gh + ti * (ih + S(2));
                    if (iy - scroll < 0) scroll = iy - gh; else if (iy + ih - scroll > avail) scroll = iy + ih - avail + S(8);
                }
            }
            scroll = Math.Max(0, Math.Min(maxScroll, scroll));
            topClip = new RectangleF(0, listTop, Width, avail); bottomClip = new RectangleF(0, bottomStart - S(2), Width, Height - bottomStart + S(2)); bottomY = bottomStart - S(1);
            g.SetClip(topClip);
            float y = listTop - scroll;
            string group = null;
            var layout = new List<(RectangleF r, int idx)>();
            for (int k = 0; k < visible.Count; k++)
            {
                var it = visible[k];
                if (it.group == "") { if (group != "") { y = bottomStart; group = ""; } }
                else if (it.group != group)
                {
                    g.SetClip(topClip);
                    Theme.DrawText(g, Core.Lang.Tr(it.group).ToUpperInvariant(), Theme.Font(11, true), Theme.Text3, new RectangleF(x + S(12), y + S(4), w, S(22)));
                    y += gh; group = it.group;
                }
                float h = it.group == "" ? ihb : ih;
                var r = new RectangleF(x, y, w, h);
                rects.Add((r, it.nav)); layout.Add((r, k));
                y += h + S(2);
            }
            // Hinweis, dass die Liste weitergeht (weicher Rand)
            if (maxScroll > 0)
            {
                if (scroll > 1 && Theme.GradColors == null) using (var lb = new System.Drawing.Drawing2D.LinearGradientBrush(new RectangleF(0, listTop - 1, Width, S(22)), Theme.Bg, Color.FromArgb(0, Theme.Bg), 90f)) g.FillRectangle(lb, 0, listTop, Width, S(20));
            }
            // Hover-Hintergrund (eingeblendet)
            if (hot >= 0 && hot < rects.Count && Enabled && rects[hot].n != form.CurrentNav && hoverA.Value > 0.01f)
            {
                ClipFor(g, rects[hot].r, rects[hot].n);
                Theme.FillRound(g, rects[hot].r, S(10), Theme.Alpha(Theme.Surface3, (int)(150 * hoverA.Value)));
            }
            // Auswahl-Anzeiger
            int selIdx = rects.FindIndex(rr => rr.n == form.CurrentNav);
            if (selIdx >= 0 && Enabled)
            {
                var target = rects[selIdx].r;
                if (!selInit) { selY.Set(target.Y); selH.Set(target.Height); selInit = true; }
                else { selY.To(target.Y); selH.To(target.Height); }
                ClipFor(g, target, rects[selIdx].n);
                var sr = new RectangleF(x, selY.Value, w, selH.Value);
                Theme.FillRound(g, new RectangleF(sr.X, sr.Y + S(1), sr.Width, sr.Height), S(10), Theme.Alpha(Theme.ShadowTint, Theme.Dark ? 34 : 12));
                Theme.FillRound(g, sr, S(10), Theme.Surface); Theme.StrokeRound(g, sr, S(10), Theme.Border);
                var bar = new RectangleF(sr.X + S(1), sr.Y + S(10), S(3.5f), sr.Height - S(20));
                using (var b = Theme.AccentBrush(bar)) using (var pth = Theme.Round(bar, S(1.7f))) g.FillPath(b, pth);
            }
            foreach (var (r, k) in layout)
            {
                var it = visible[k];
                ClipFor(g, r, it.nav);
                int ri = layout.FindIndex(l => l.idx == k);
                // Wie nah ist der gleitende Anzeiger an diesem Eintrag? (für weichen Farbwechsel)
                float near = selIdx >= 0 && Enabled ? Math.Max(0, 1 - Math.Abs(selY.Value - r.Y) / Math.Max(1, r.Height)) : 0;
                bool hv = hot == ri && Enabled;
                var baseCol = !Enabled ? Theme.Text3 : hv ? Theme.Mix(Theme.Text2, Theme.Text, hoverA.Value) : Theme.Text2;
                var col = Theme.Mix(baseCol, Theme.AccentText, near);
                it.icon(g, new RectangleF(r.X + S(14), r.Y + (r.Height - S(19)) / 2, S(19), S(19)), col);
                Theme.DrawText(g, it.name, Theme.Font(14, near > 0.5f), col, new RectangleF(r.X + S(44), r.Y, r.Width - S(50), r.Height));
                // Statuspunkte
                if (it.nav == Nav.LongTest && App.Recorder.Running || it.nav == Nav.Benchmark && App.Bench != null && App.Bench.Running)
                    using (var b = new SolidBrush(Theme.Critical)) g.FillEllipse(b, r.Right - S(20), r.Y + r.Height / 2 - S(4), S(8), S(8));
                if (it.nav == Nav.Updates && UpdateCheck.Available != null)
                    Badge.Draw(g, "Neu", Theme.Accent, r.Right - S(10), r.Y + r.Height / 2, true, 10.5f);
            }
            g.SetClip(topClip);
            if (maxScroll > 0 && scroll < maxScroll - 1)
                if (Theme.GradColors == null) using (var lb = new System.Drawing.Drawing2D.LinearGradientBrush(new RectangleF(0, listBottom - S(22), Width, S(23)), Color.FromArgb(0, Theme.Bg), Theme.Bg, 90f)) g.FillRectangle(lb, 0, listBottom - S(20), Width, S(20));
            g.ResetClip();
            // Ansichtswahl
            Theme.DrawText(g, "ANSICHT", Theme.Font(11, true), Theme.Text3, new RectangleF(x + S(12), vy - S(26), w, S(22)));
            var vr = new RectangleF(x, vy, w, vh);
            Theme.FillRound(g, vr, S(11), Theme.Surface3);
            float cw = (w - S(8)) / ViewNames.Length;
            if (shownView != App.View) { if (shownView < 0) viewT.Set(App.View); else viewT.To(App.View); shownView = App.View; }
            for (int i = 0; i < ViewNames.Length; i++)
            {
                var cr = new RectangleF(vr.X + S(4) + i * cw, vr.Y + S(4), cw, vh - S(8));
                viewRects.Add(cr);
                if (hotView == i && App.View != i) Theme.FillRound(g, cr, S(8), Theme.Alpha(Theme.Surface, 110));
            }
            var vind = new RectangleF(vr.X + S(4) + viewT.Value * cw, vr.Y + S(4), cw, vh - S(8));
            Theme.FillRound(g, new RectangleF(vind.X, vind.Y + S(1), vind.Width, vind.Height), S(8), Theme.Alpha(Theme.ShadowTint, Theme.Dark ? 40 : 14));
            Theme.FillRound(g, vind, S(8), Theme.Surface);
            for (int i = 0; i < ViewNames.Length; i++)
            {
                float near = Math.Max(0, 1 - Math.Abs(i - viewT.Value));
                Theme.DrawText(g, ViewNames[i], Theme.Font(12.5f, true), Theme.Mix(Theme.Text2, Theme.AccentText, near), viewRects[i], StringAlignment.Center);
            }
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int h = rects.FindIndex(r => r.r.Contains(e.Location) && Clickable(r.r, r.n)), hv = viewRects.FindIndex(r => r.Contains(e.Location));
            Cursor = (h >= 0 || hv >= 0) && Enabled ? Cursors.Hand : Cursors.Default;
            if (h != hot) { hot = h; hoverA.Set(0); if (h >= 0) hoverA.To(1); }
            if (hv != hotView) { hotView = hv; Invalidate(); }
        }
        protected override void OnMouseLeave(EventArgs e) { hot = hotView = -1; hoverA.Set(0); base.OnMouseLeave(e); }
        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (!Enabled) return;
            int h = rects.FindIndex(r => r.r.Contains(e.Location) && Clickable(r.r, r.n));
            if (h >= 0) { form.ShowPage(rects[h].n); return; }
            int v = viewRects.FindIndex(r => r.Contains(e.Location));
            if (v >= 0) App.SetView(v);
        }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
    }

    /// <summary>"Neu in Version …" nach einem Update.</summary>
    public class ChangelogDialog : BorderlessForm
    {
        readonly List<Online.Updater.ChangelogEntry> entries;
        readonly TButton ok = new TButton("Los geht's");
        public ChangelogDialog(List<Online.Updater.ChangelogEntry> e)
        {
            entries = e; Resizable = false; ShowInTaskbar = false; StartPosition = FormStartPosition.CenterParent; BackColor = Theme.Surface;
            float h = Theme.S(150) + entries.Sum(x => Theme.S(40) + x.Items.Sum(it => Theme.WrapHeight(it, Theme.Font(14), Theme.S(420)) + Theme.S(10)));
            ClientSize = new Size((int)Theme.S(520), (int)Math.Min(Theme.S(640), h + Theme.S(70)));
            Controls.Add(ok); ok.Click += (s, a) => Close();
            ok.SetBounds(ClientSize.Width - (int)Theme.S(24) - (int)Theme.S(150), ClientSize.Height - (int)Theme.S(64), (int)Theme.S(150), (int)Theme.S(42));
            MouseDown += (s, a) => BeginDrag();
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Theme.Prepare(g); g.Clear(Theme.Surface);
            float p = Theme.S(28);
            var ir = new RectangleF(p, p, Theme.S(48), Theme.S(48));
            g.DrawImage(Theme.Logo, ir);
            Theme.DrawText(g, "Corenook wurde aktualisiert", Theme.Font(20, true), Theme.Text, new RectangleF(ir.Right + Theme.S(14), p - Theme.S(2), Width, Theme.S(30)));
            Theme.DrawText(g, "Das ist neu in Version " + AppInfo.Version, Theme.Font(13.5f), Theme.Text2, new RectangleF(ir.Right + Theme.S(14), p + Theme.S(28), Width, Theme.S(22)));
            float y = ir.Bottom + Theme.S(24);
            foreach (var en in entries)
            {
                if (entries.Count > 1 || !string.IsNullOrEmpty(en.Date))
                { Theme.DrawText(g, "Version " + en.Version + (string.IsNullOrEmpty(en.Date) ? "" : " · " + en.Date), Theme.Font(13, true), Theme.Text3, new RectangleF(p, y, Width, Theme.S(22))); y += Theme.S(30); }
                foreach (var it in en.Items)
                {
                    if (y > ok.Top - Theme.S(40)) break;
                    using (var b = Theme.AccentBrush(new RectangleF(p, y + Theme.S(6), Theme.S(8), Theme.S(8)))) g.FillEllipse(b, p + Theme.S(2), y + Theme.S(6), Theme.S(8), Theme.S(8));
                    y += Theme.Wrap(g, it, Theme.Font(14), Theme.Text, new RectangleF(p + Theme.S(22), y, Width - 2 * p - Theme.S(22), Theme.S(200))) + Theme.S(10);
                }
                y += Theme.S(8);
            }
            using (var pen = new Pen(Theme.BorderStrong)) g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }
    }

    /// <summary>Symbol im Infobereich: zeigt auf Wunsch die CPU-Temperatur direkt im Symbol.</summary>
    public sealed class TrayManager : IDisposable
    {
        readonly NotifyIcon icon;
        readonly MainForm form;
        readonly ContextMenuStrip menu;
        readonly ToolStripMenuItem testItem, overlayItem;
        IntPtr lastHandle;
        string lastKey;

        public TrayManager(MainForm f)
        {
            form = f;
            menu = new ContextMenuStrip { Renderer = new MenuRenderer(), ShowImageMargin = false, Font = Theme.Font(13.5f), Padding = new Padding(4) };
            var show = new ToolStripMenuItem("Corenook anzeigen") { Font = Theme.Font(13.5f, true) };
            show.Click += (s, e) => form.ShowFromTray();
            testItem = new ToolStripMenuItem("Langzeittest starten");
            testItem.Click += (s, e) =>
            {
                if (App.Recorder.Running) form.StopTest();
                else form.StartTest(Settings.Current.TestDurationMin, Settings.Current.TestIntervalSec);
            };
            overlayItem = new ToolStripMenuItem("Overlay einblenden");
            overlayItem.Click += (s, e) => Overlay.Toggle();
            var report = new ToolStripMenuItem("Langzeittest-Bericht");
            report.Click += (s, e) => { form.ShowFromTray(); form.ShowPage(Nav.LongTest); };
            var quit = new ToolStripMenuItem("Beenden");
            quit.Click += (s, e) => form.ExitApp();
            menu.Items.AddRange(new ToolStripItem[] { show, new ToolStripSeparator(), testItem, report, overlayItem, new ToolStripSeparator(), quit });
            foreach (ToolStripItem it in menu.Items) it.Padding = new Padding(8, 6, 24, 6);
            menu.Opening += (s, e) => { foreach (ToolStripItem it in menu.Items) it.Text = Lang.Tr(it.Text); };

            icon = new NotifyIcon { Icon = Theme.AppIcon, Text = "Corenook", Visible = true, ContextMenuStrip = menu };
            icon.DoubleClick += (s, e) => form.ShowFromTray();
            icon.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left && !form.Visible) form.ShowFromTray(); };
            icon.BalloonTipClicked += (s, e) => { form.ShowFromTray(); if (PendingNav.HasValue) form.ShowPage(PendingNav.Value); PendingNav = null; };
        }

        public void UpdateMenu()
        {
            testItem.Text = App.Recorder.Running ? "Langzeittest beenden" : "Langzeittest starten";
            overlayItem.Text = Settings.Current.OverlayEnabled ? "Overlay ausblenden  (Strg+Umschalt+T)" : "Overlay einblenden  (Strg+Umschalt+T)";
        }

        public Nav? PendingNav;
        public void Balloon(string title, string text, ToolTipIcon kind)
        {
            try { icon.ShowBalloonTip(5000, title, text, kind); } catch { }
        }

        public void UpdateIcon()
        {
            var cur = App.Hub.Current;
            float cpu = cur[(int)Metric.CpuTemp], gpu = cur[(int)Metric.GpuTemp];
            var tip = "Corenook";
            if (!float.IsNaN(cpu)) tip += "\nCPU " + Fmt.Temp(cpu);
            if (!float.IsNaN(gpu)) tip += "\nGPU " + Fmt.Temp(gpu);
            if (App.Recorder.Running) tip += "\nLangzeittest läuft";
            icon.Text = tip.Length > 63 ? tip.Substring(0, 63) : tip;

            float v = !float.IsNaN(cpu) ? cpu : gpu;
            if (!Settings.Current.TrayTemperature || float.IsNaN(v))
            {
                if (lastKey != "app") { icon.Icon = Theme.AppIcon; FreeLast(); lastKey = "app"; }
                return;
            }
            var heat = HeatScale.Classify(!float.IsNaN(cpu) ? Metric.CpuTemp : Metric.GpuTemp, v);
            string num = Math.Round(Fmt.T(v)).ToString("0");
            string key = num + heat + App.Recorder.Running;
            if (key == lastKey) return;
            lastKey = key;
            int size = Math.Max(16, (int)Math.Round(16 * Theme.Scale));
            using (var bmp = new Bitmap(size, size))
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                    var bg = heat == Heat.Normal ? Theme.Accent : Palette.Heat(heat);
                    using (var b = new LinearGradientBrush(new Rectangle(0, 0, size, size), heat == Heat.Normal ? Theme.AccentLight : Theme.Mix(bg, Color.White, 0.2f), heat == Heat.Normal ? Theme.AccentDark : bg, 45f))
                    using (var p = Theme.Round(new RectangleF(0, 0, size - 0.5f, size - 0.5f), size * 0.25f)) g.FillPath(b, p);
                    float fs = num.Length >= 3 ? size * 0.5f : size * 0.66f;
                    using (var f = new Font("Segoe UI", fs, FontStyle.Bold, GraphicsUnit.Pixel))
                    using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    using (var tb = new SolidBrush(heat == Heat.Warm ? Color.FromArgb(20, 20, 20) : Color.White))
                        g.DrawString(num, f, tb, new RectangleF(-1, 0.5f, size + 2, size), sf);
                    if (App.Recorder.Running)
                        using (var rb = new SolidBrush(Theme.Critical)) using (var wp = new Pen(Color.White, Math.Max(1, size / 16f)))
                        { float d = size * 0.34f; g.FillEllipse(rb, size - d, 0, d - 0.5f, d - 0.5f); g.DrawEllipse(wp, size - d, 0, d - 0.5f, d - 0.5f); }
                }
                var h = bmp.GetHicon();
                icon.Icon = Icon.FromHandle(h);
                FreeLast(); lastHandle = h;
            }
        }
        void FreeLast() { if (lastHandle != IntPtr.Zero && AppInfo.IsWindows) Native.DestroyIcon(lastHandle); lastHandle = IntPtr.Zero; }
        public void Dispose() { icon.Visible = false; icon.Dispose(); menu.Dispose(); FreeLast(); }

        class MenuRenderer : ToolStripProfessionalRenderer
        {
            protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) { e.Graphics.Clear(Theme.Surface); }
            protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
            { using (var p = new Pen(Theme.BorderStrong)) e.Graphics.DrawRectangle(p, 0, 0, e.AffectedBounds.Width - 1, e.AffectedBounds.Height - 1); }
            protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
            {
                if (!e.Item.Selected) return;
                var g = e.Graphics; Theme.Prepare(g);
                Theme.FillRound(g, new RectangleF(2, 1, e.Item.Width - 4, e.Item.Height - 2), 6 * Theme.Scale, Theme.AccentSoft);
            }
            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
            { e.TextColor = e.Item.Selected ? Theme.AccentText : Theme.Text; base.OnRenderItemText(e); }
            protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
            { using (var p = new Pen(Theme.Border)) e.Graphics.DrawLine(p, 8, e.Item.Height / 2, e.Item.Width - 8, e.Item.Height / 2); }
        }
    }
}
