using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using Tempy.Core;
using Tempy.Recording;
using Tempy.Sensors;
using Tempy.UI.Pages;

namespace Tempy.UI
{
    public enum Nav { Overview, Sensors, LongTest, Benchmark, History, Info, Drivers, Autostart, Privacy, Feedback, Settings, Network, Logs, Disks, Cleanup }

    public static class App
    {
        public static SensorHub Hub;
        public static Recorder Recorder;
        public static MainForm Main;
        public static ProcessMonitor Procs;
        public static AnomalyDetector Detector = new AnomalyDetector();
        public static Tempy.Bench.BenchmarkRunner Bench;
        public static event Action ViewModeChanged;
        /// <summary>0 = Einfach, 1 = Voll, 2 = Profi</summary>
        public static int View => Settings.Current.ViewMode;
        public static void SetView(int v)
        {
            v = Math.Max(0, Math.Min(2, v));
            if (Settings.Current.ViewMode == v) return;
            Settings.Current.ViewMode = v; Settings.Current.Save();
            ViewModeChanged?.Invoke();
        }
        public static void SetDark(bool dark)
        {
            Settings.Current.Dark = dark; Settings.Current.Save();
            Theme.SetDark(dark);
        }
        public static void SetPalette(int palette, int accent)
        {
            Settings.Current.Palette = palette; Settings.Current.AccentColor = accent; Settings.Current.Save();
            Theme.SetPalette(palette, accent);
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
            Text = "Tempy";
            BackColor = Theme.Bg;
            MinimumSize = new Size((int)Theme.S(1100), (int)Theme.S(740));
            var wa = Screen.PrimaryScreen.WorkingArea;
            Size = new Size(Math.Min(wa.Width - 40, (int)Theme.S(1320)), Math.Min(wa.Height - 40, (int)Theme.S(860)));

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
            factories[Nav.Settings] = () => new SettingsPage();
            Get(Nav.Overview); Get(Nav.LongTest); Get(Nav.History);
            ShowPage(Nav.Overview);

            App.Hub.Updated += OnData;
            App.Recorder.Changed += () => { title.Invalidate(); side.Invalidate(); tray.UpdateMenu(); LongTest.OnRecorderChanged(); Overview.OnData(); };
            App.Detector.Detected += OnAnomaly;
            App.Bench.Changed += () => { side.Invalidate(); title.Invalidate(); };
            Theme.Changed += OnThemeChanged;
            App.ViewModeChanged += () =>
            {
                if (App.View == 0 && CurrentNav == Nav.Sensors) ShowPage(Nav.Overview);
                side.Invalidate();
                foreach (var pg in pages.Values) { pg.PerformLayout(); pg.OnShown(); pg.Invalidate(true); }
            };
            tray = new TrayManager(this);
            Overlay.StateChanged += () => tray.UpdateMenu();

            if (!Settings.Current.IntroSeen) ShowIntro();
        }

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
            var p = Get(n);
            CurrentNav = n;
            if (current == p) { side.Invalidate(); return; }
            host.SuspendLayout();
            if (current != null) current.Visible = false;
            current = p; p.Visible = true; p.BringToFront();
            if (intro != null) intro.BringToFront();
            host.ResumeLayout();
            p.OnShown(); p.OnData();
            title.Invalidate(); side.Invalidate();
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

        void OnData()
        {
            var now = DateTime.Now;
            App.Recorder.OnSample(now, App.Hub.Current, App.Hub);
            App.Bench.OnSample(App.Hub.Current);
            App.Detector.Feed(now, App.Hub.Current, App.Hub.Readings, App.Procs.Latest);
            if (Visible && WindowState != FormWindowState.Minimized) current?.OnData();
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
            Hide();
            if (!Settings.Current.TrayHintShown || fromTest)
            {
                if (fromTest) tray.Balloon("Langzeittest läuft", "Nutze deinen PC ganz normal weiter. Tempy zeichnet im Hintergrund auf – Doppelklick auf das Symbol öffnet den Bericht.", ToolTipIcon.Info);
                else tray.Balloon("Tempy läuft weiter", "Tempy behält die Temperaturen im Blick. Doppelklick auf das Symbol öffnet Tempy wieder.", ToolTipIcon.Info);
                Settings.Current.TrayHintShown = true; Settings.Current.Save();
            }
        }

        public void CloseRequested()
        {
            if (Settings.Current.CloseToTray) { HideToTray(); return; }
            ExitApp();
        }

        public void ExitApp(bool force = false)
        {
            if (exiting) return;
            if (App.Bench.Running) App.Bench.Cancel("Abgebrochen, weil Tempy beendet wurde");
            if (!force && App.Recorder.Running && Visible)
            {
                if (TDialog.Ask(this, "Langzeittest läuft", "Wenn du Tempy beendest, wird der laufende Langzeittest gestoppt. Die bisherigen Messwerte bleiben gespeichert.", "Beenden", "Weiterlaufen lassen", true) != DialogResult.OK)
                    return;
            }
            exiting = true;
            if (App.Recorder.Running) App.Recorder.Stop("Beendet, weil Tempy geschlossen wurde");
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
    public class TitleBar : TControl
    {
        readonly MainForm form;
        RectangleF rMin, rMax, rClose, rTheme, rRec;
        string hot;
        float pulse;
        readonly Timer timer = new Timer { Interval = 50 };
        public TitleBar(MainForm f)
        {
            form = f;
            timer.Tick += (s, e) => { if (App.Recorder.Running) { pulse = (pulse + 0.05f) % 1; Invalidate(new Rectangle((int)rRec.X - 2, (int)rRec.Y - 2, (int)rRec.Width + 4, (int)rRec.Height + 4)); } };
            timer.Start();
        }
        public override Color SurfaceColor => Theme.Bg;

        protected override void Draw(Graphics g)
        {
            float h = Height;
            float ls = S(28);
            g.DrawImage(Theme.Logo, new RectangleF(S(22), (h - ls) / 2, ls, ls));
            Theme.DrawText(g, "Tempy", Theme.Font(18, true), Theme.Text, new RectangleF(S(58), 0, S(90), h));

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
            Icons.Maximize(g, IB(rMax, iconBox), Theme.Text2, form.WindowState == FormWindowState.Maximized);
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
        static readonly (Nav nav, string name, Action<Graphics, RectangleF, Color> icon, string group)[] Items =
        {
            (Nav.Overview, "Übersicht", Icons.Thermo, "Überwachen"),
            (Nav.Sensors, "Sensoren", Icons.Sensors, "Überwachen"),
            (Nav.LongTest, "Langzeittest", Icons.Clock, "Überwachen"),
            (Nav.Benchmark, "Benchmark", Icons.Speed, "Überwachen"),
            (Nav.History, "Verlauf", Icons.Chart, "Überwachen"),
            (Nav.Info, "PC-Info", Icons.Chip, "System"),
            (Nav.Disks, "Laufwerke", Icons.Disk, "System"),
            (Nav.Cleanup, "Aufräumen", Icons.Broom, "System"),
            (Nav.Drivers, "Treiber", Icons.Download, "System"),
            (Nav.Autostart, "Autostart", Icons.Power, "System"),
            (Nav.Network, "Netzwerk", Icons.Network, "System"),
            (Nav.Logs, "Fehlerprotokoll", Icons.Warning, "System"),
            (Nav.Privacy, "Datenschutz", Icons.Shield, "System"),
            (Nav.Feedback, "Feedback", Icons.Chat, ""),
            (Nav.Settings, "Einstellungen", Icons.Gear, ""),
        };
        readonly List<(RectangleF r, Nav n)> rects = new List<(RectangleF, Nav)>();
        readonly List<RectangleF> viewRects = new List<RectangleF>();
        int hot = -1, hotView = -1;
        public SideBar(MainForm f) { form = f; }
        public override Color SurfaceColor => Theme.Bg;
        static readonly string[] ViewNames = { "Einfach", "Voll", "Profi" };

        protected override void Draw(Graphics g)
        {
            rects.Clear(); viewRects.Clear();
            var visible = Items.Where(i => !(i.nav == Nav.Sensors && App.View == 0)).ToList();
            int groups = visible.Select(i => i.group).Where(gr => gr != "").Distinct().Count();
            float fixedH = S(10) + groups * S(30) + S(30) + S(36) + S(18) + S(14) + S(10);
            float x = S(14), w = Width - S(26), y = S(10), ih = Math.Max(S(30), Math.Min(S(40), (Height - fixedH) / visible.Count - S(2)));
            string group = null;
            // Ansicht unten
            float vh = S(36), vy = Height - S(18) - vh;
            float bottomStart = vy - S(30) - 2 * (ih + S(2)) - S(14);
            foreach (var it in visible)
            {
                if (it.group == "" && y < bottomStart) y = bottomStart;
                if (it.group != group && it.group != "")
                {
                    Theme.DrawText(g, it.group.ToUpperInvariant(), Theme.Font(11, true), Theme.Text3, new RectangleF(x + S(12), y + S(6), w, S(22)));
                    y += S(30);
                }
                group = it.group;
                var r = new RectangleF(x, y, w, ih);
                rects.Add((r, it.nav));
                bool sel = form.CurrentNav == it.nav && Enabled;
                bool hv = hot == rects.Count - 1 && Enabled;
                if (sel) { Theme.FillRound(g, r, S(11), Theme.Surface); Theme.StrokeRound(g, r, S(11), Theme.Border); using (var b = Theme.AccentBrush(new RectangleF(r.X, r.Y + S(10), S(3.5f), r.Height - S(20)))) using (var pth = Theme.Round(new RectangleF(r.X, r.Y + S(10), S(3.5f), r.Height - S(20)), S(1.7f))) g.FillPath(b, pth); }
                else if (hv) Theme.FillRound(g, r, S(11), Theme.Alpha(Theme.Surface3, 150));
                var col = !Enabled ? Theme.Text3 : sel ? Theme.AccentText : hv ? Theme.Text : Theme.Text2;
                it.icon(g, new RectangleF(r.X + S(14), r.Y + (ih - S(19)) / 2, S(19), S(19)), col);
                Theme.DrawText(g, it.name, Theme.Font(14, sel), col, new RectangleF(r.X + S(44), r.Y, r.Width - S(50), ih));
                // Statuspunkte
                if (it.nav == Nav.LongTest && App.Recorder.Running || it.nav == Nav.Benchmark && App.Bench != null && App.Bench.Running)
                    using (var b = new SolidBrush(Theme.Critical)) g.FillEllipse(b, r.Right - S(20), r.Y + ih / 2 - S(4), S(8), S(8));
                y += ih + S(2);
            }
            // Ansichtswahl
            Theme.DrawText(g, "ANSICHT", Theme.Font(11, true), Theme.Text3, new RectangleF(x + S(12), vy - S(26), w, S(22)));
            var vr = new RectangleF(x, vy, w, vh);
            Theme.FillRound(g, vr, S(11), Theme.Surface3);
            float cw = (w - S(8)) / 3;
            for (int i = 0; i < 3; i++)
            {
                var cr = new RectangleF(vr.X + S(4) + i * cw, vr.Y + S(4), cw, vh - S(8));
                viewRects.Add(cr);
                if (App.View == i) { Theme.FillRound(g, cr, S(8), Theme.Surface); }
                else if (hotView == i) Theme.FillRound(g, cr, S(8), Theme.Alpha(Theme.Surface, 110));
                Theme.DrawText(g, ViewNames[i], Theme.Font(12.5f, true), App.View == i ? Theme.AccentText : Theme.Text2, cr, StringAlignment.Center);
            }
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int h = rects.FindIndex(r => r.r.Contains(e.Location)), hv = viewRects.FindIndex(r => r.Contains(e.Location));
            Cursor = (h >= 0 || hv >= 0) && Enabled ? Cursors.Hand : Cursors.Default;
            if (h != hot || hv != hotView) { hot = h; hotView = hv; Invalidate(); }
        }
        protected override void OnMouseLeave(EventArgs e) { hot = hotView = -1; base.OnMouseLeave(e); }
        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (!Enabled) return;
            int h = rects.FindIndex(r => r.r.Contains(e.Location));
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
            Theme.DrawText(g, "Tempy wurde aktualisiert", Theme.Font(20, true), Theme.Text, new RectangleF(ir.Right + Theme.S(14), p - Theme.S(2), Width, Theme.S(30)));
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
            var show = new ToolStripMenuItem("Tempy anzeigen") { Font = Theme.Font(13.5f, true) };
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

            icon = new NotifyIcon { Icon = Theme.AppIcon, Text = "Tempy", Visible = true, ContextMenuStrip = menu };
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
            var tip = "Tempy";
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
