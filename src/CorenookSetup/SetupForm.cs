using System;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using Corenook.UI;

namespace CorenookSetup
{
    public enum Mode { Install, Update, Uninstall }

    /// <summary>Setup-Fenster im Corenook-Stil: große Marke, wenig Text, ein klarer Knopf.</summary>
    public class SetupForm : BorderlessForm
    {
        enum Screen { Welcome, Options, Look, Working, Done, Error, UninstallAsk, UninstallDone, Disclaimer }
        /// <summary>Haftungsausschluss wurde in dieser Sitzung bestätigt (Pflicht vor jeder Installation mit Oberfläche).</summary>
        bool accepted; Screen afterAccept;
        Screen screen;
        readonly Mode mode;
        readonly bool silent;
        readonly InstallOptions opt = new InstallOptions();
        readonly string existingVersion;

        // Steuerelemente
        readonly TButton primary = new TButton("Installieren") { FontSize = 15, Radius = 12 };
        readonly TButton secondary = new TButton("Optionen", ButtonKind.Ghost) { FontSize = 13.5f };
        readonly TButton browse = new TButton("Ändern …", ButtonKind.Secondary) { FontSize = 13 };
        readonly TTextBox dirBox = new TTextBox();
        readonly TCheck desktop = new TCheck("Verknüpfung auf dem Desktop", true);
        readonly TCheck driver = new TCheck("Sensortreiber PawnIO installieren (empfohlen)", true, "Nötig für Prozessor- und Mainboard-Temperaturen. Windows fragt dafür einmal nach Administratorrechten.");
        readonly TCheck startAfter = new TCheck("Corenook danach starten", true);
        readonly TCheck removeData = new TCheck("Auch meine Daten löschen", false, "Langzeittests, Benchmarks und Einstellungen");
        readonly TProgress bar = new TProgress();
        readonly ChipGroup modeChips = new ChipGroup("Dunkel", "Hell") { FontSize = 13.5f };
        readonly bool askLook;
        readonly System.Collections.Generic.List<RectangleF> swatches = new System.Collections.Generic.List<RectangleF>();
        int hoverSwatch = -1;
        string status = "", error = "";
        float progress;
        Rectangle closeBtn, minBtn; bool hoverClose, hoverMin;

        float S(float v) => Theme.S(v);

        public SetupForm(Mode mode, bool silent)
        {
            this.mode = mode; this.silent = silent;
            Text = mode == Mode.Uninstall ? "Corenook entfernen" : "Corenook Setup";
            Resizable = false;
            ClientSize = new Size((int)S(640), (int)S(480));
            existingVersion = Installer.InstalledVersion();
            opt.Dir = Installer.InstalledDir() ?? Installer.DefaultDir;
            opt.DesktopShortcut = mode == Mode.Update ? Installer.HadDesktopShortcut : true;
            opt.InstallDriver = Installer.PayloadHasDriver && !Installer.DriverInstalled();
            if (Program.DirArg != null) opt.Dir = Program.DirArg;
            if (Program.NoDesktop) opt.DesktopShortcut = false;
            if (Program.DriverArg) opt.InstallDriver = true;
            dirBox.Text = opt.Dir;
            desktop.Checked = opt.DesktopShortcut;
            driver.Checked = opt.InstallDriver;
            startAfter.Checked = !Program.NoStart;

            // Erstinstallation ohne vorhandene Einstellungen: Design zuerst wählen lassen
            askLook = mode == Mode.Install && existingVersion == null && !silent
                && !File.Exists(Path.Combine(Installer.DataDir, "settings.ini")) && !File.Exists(Path.Combine(Legacy.DataDir, "settings.ini"));
            modeChips.Selected = Theme.Dark ? 0 : 1;
            modeChips.SelectedChanged += i => Theme.SetDark(i == 0);

            foreach (Control c in new Control[] { primary, secondary, browse, dirBox, desktop, driver, startAfter, removeData, bar, modeChips }) Controls.Add(c);
            foreach (var c in new TControl[] { browse, dirBox, desktop, driver, startAfter }) c.BgOverride = Theme.Surface;
            primary.Click += (s, e) => OnPrimary();
            secondary.Click += (s, e) => OnSecondary();
            browse.Click += (s, e) => Browse();
            MouseDown += (s, e) => { if (e.Button == MouseButtons.Left && !closeBtn.Contains(e.Location) && !minBtn.Contains(e.Location) && e.Y < S(56)) BeginDrag(); };
            MouseMove += (s, e) =>
            {
                int hs = screen == Screen.Look ? swatches.FindIndex(r => r.Contains(e.Location)) : -1;
                if (hs != hoverSwatch) { hoverSwatch = hs; Cursor = hs >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
            };
            MouseMove += (s, e) => { bool hc = closeBtn.Contains(e.Location), hm = minBtn.Contains(e.Location); if (hc != hoverClose || hm != hoverMin) { hoverClose = hc; hoverMin = hm; Invalidate(); } };
            MouseClick += (s, e) =>
            {
                int si = screen == Screen.Look ? swatches.FindIndex(r => r.Contains(e.Location)) : -1;
                if (si >= 0) { Theme.SetPalette(si, -1); return; }
                if (closeBtn.Contains(e.Location)) TryClose();
                else if (minBtn.Contains(e.Location)) WindowState = FormWindowState.Minimized;
            };
            Theme.Changed += () => { BackColor = Theme.Bg; Invalidate(true); };

            if (mode == Mode.Uninstall) Show(Screen.UninstallAsk);
            else if (mode == Mode.Update) { Show(Screen.Working); }
            else Show(Screen.Welcome);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (mode == Mode.Update || (silent || Program.Auto) && mode == Mode.Install) RunInstall();
            else if (silent && mode == Mode.Uninstall) RunUninstall();
        }

        bool finished;
        void TryClose()
        {
            if (screen == Screen.Working && !finished) return; // während der Installation nicht abbrechen
            Close();
        }
        void Finish() { finished = true; Close(); }
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (screen == Screen.Working && !finished && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; return; }
            base.OnFormClosing(e);
        }

        // ---------------- Bildschirme ----------------
        void Show(Screen s)
        {
            screen = s;
            // Die Design-Auswahl braucht für alle Farbschemata mehr Höhe – Fenster dabei mittig vergrößern
            int rows = (Theme.Palettes.Length + 3) / 4;
            int target = s == Screen.Look ? (int)S(180 + rows * 98 + 96) : (int)S(480);
            if (ClientSize.Height != target) { int dy = target - ClientSize.Height; ClientSize = new Size(ClientSize.Width, target); Top = Math.Max(0, Top - dy / 2); }
            foreach (Control c in Controls) c.Visible = false;
            primary.Kind = ButtonKind.Primary; primary.Icon = null;
            secondary.Kind = ButtonKind.Ghost;
            switch (s)
            {
                case Screen.Welcome:
                    primary.Text = existingVersion != null ? (Installer.Compare(existingVersion, Installer.Version) < 0 ? "Aktualisieren" : "Neu installieren") : "Installieren";
                    secondary.Text = "Optionen";
                    primary.Visible = secondary.Visible = true;
                    break;
                case Screen.Options:
                    primary.Text = existingVersion != null ? "Aktualisieren" : "Installieren";
                    secondary.Text = "Zurück";
                    primary.Visible = secondary.Visible = dirBox.Visible = browse.Visible = desktop.Visible = startAfter.Visible = true;
                    driver.Visible = Installer.PayloadHasDriver && Installer.DriverSupported && !Installer.DriverInstalled();
                    break;
                case Screen.Look:
                    primary.Text = "Installieren"; secondary.Text = "Zurück";
                    primary.Visible = secondary.Visible = modeChips.Visible = true;
                    break;
                case Screen.Working:
                    bar.Visible = true; bar.Value = -1;
                    break;
                case Screen.Done:
                    primary.Text = "Corenook starten"; primary.Icon = Icons.Play;
                    secondary.Text = "Schließen"; secondary.Kind = ButtonKind.Secondary;
                    primary.Visible = secondary.Visible = true;
                    break;
                case Screen.Error:
                    primary.Text = needsAdmin ? "Als Administrator versuchen" : "Erneut versuchen"; secondary.Text = "Schließen"; secondary.Kind = ButtonKind.Secondary;
                    primary.Visible = secondary.Visible = true;
                    break;
                case Screen.UninstallAsk:
                    primary.Text = "Entfernen"; primary.Kind = ButtonKind.Danger;
                    secondary.Text = "Abbrechen"; secondary.Kind = ButtonKind.Secondary;
                    primary.Visible = secondary.Visible = removeData.Visible = true;
                    break;
                case Screen.UninstallDone:
                    primary.Text = "Schließen";
                    primary.Visible = true;
                    break;
                case Screen.Disclaimer:
                    primary.Text = "Akzeptieren und installieren"; primary.Icon = Icons.Ok;
                    secondary.Text = "Zurück";
                    primary.Visible = secondary.Visible = true;
                    break;
            }
            Arrange(); Invalidate();
        }

        void Arrange()
        {
            int w = ClientSize.Width, h = ClientSize.Height;
            int pad = (int)S(40);
            int bh = (int)S(48);
            int pw = Math.Max((int)S(220), primary.PreferredWidth() + (int)S(40));
            switch (screen)
            {
                case Screen.Welcome:
                    primary.SetBounds((w - pw) / 2, (int)S(352), pw, bh);
                    secondary.SetBounds((int)S(20), h - (int)S(52), secondary.PreferredWidth() + (int)S(8), (int)S(36));
                    break;
                case Screen.Options:
                {
                    var cr = OptionsCard; int ip = (int)S(20), x = (int)cr.X + ip, iw = (int)cr.Width - 2 * ip;
                    int y = (int)(cr.Y + S(44));
                    dirBox.SetBounds(x, y, iw - (int)S(118), (int)S(42));
                    browse.SetBounds(x + iw - (int)S(108), y, (int)S(108), (int)S(42));
                    y += (int)S(78);
                    desktop.SetBounds(x, y, iw, (int)S(30)); y += (int)S(38);
                    startAfter.SetBounds(x, y, iw, (int)S(30)); y += (int)S(42);
                    if (driver.Visible) driver.SetBounds(x, y, iw, (int)S(64));
                    primary.SetBounds(w - pad - pw, h - (int)S(76), pw, bh);
                    secondary.SetBounds(pad - (int)S(8), h - (int)S(70), secondary.PreferredWidth() + (int)S(8), (int)S(36));
                    break;
                }
                case Screen.Look:
                {
                    int cw = modeChips.PreferredWidth();
                    modeChips.SetBounds((w - cw) / 2, (int)S(128), cw, (int)S(40));
                    primary.SetBounds(w - pad - pw, h - (int)S(76), pw, bh);
                    secondary.SetBounds(pad - (int)S(8), h - (int)S(70), secondary.PreferredWidth() + (int)S(8), (int)S(36));
                    break;
                }
                case Screen.Working:
                    bar.SetBounds(pad + (int)S(40), (int)S(352), w - 2 * pad - (int)S(80), (int)S(16));
                    break;
                case Screen.Done:
                case Screen.Error:
                {
                    int sw = secondary.PreferredWidth() + (int)S(24), gap = (int)S(12);
                    int total = pw + gap + sw, x = (w - total) / 2;
                    primary.SetBounds(x, (int)S(352), pw, bh);
                    secondary.SetBounds(x + pw + gap, (int)S(352), sw, bh);
                    break;
                }
                case Screen.UninstallAsk:
                {
                    removeData.SetBounds((w - (int)S(360)) / 2, (int)S(278), (int)S(360), (int)S(50));
                    int sw = secondary.PreferredWidth() + (int)S(24), gap = (int)S(12);
                    int total = pw + gap + sw, x = (w - total) / 2;
                    primary.SetBounds(x, (int)S(352), pw, bh);
                    secondary.SetBounds(x + pw + gap, (int)S(352), sw, bh);
                    break;
                }
                case Screen.UninstallDone:
                    primary.SetBounds((w - pw) / 2, (int)S(352), pw, bh);
                    break;
                case Screen.Disclaimer:
                    primary.SetBounds(w - pad - pw, h - (int)S(76), pw, bh);
                    secondary.SetBounds(pad - (int)S(8), h - (int)S(70), secondary.PreferredWidth() + (int)S(8), (int)S(36));
                    break;
            }
        }

        RectangleF OptionsCard => new RectangleF(S(40), S(102), ClientSize.Width - S(80), driver.Visible ? S(290) : S(226));

        void OnPrimary()
        {
            switch (screen)
            {
                case Screen.Welcome:
                case Screen.Options:
                    if (mode == Mode.Uninstall) { RunUninstall(); return; }
                    if (screen == Screen.Options) opt.Dir = dirBox.Text.Trim();
                    if (!accepted) { afterAccept = screen; Show(Screen.Disclaimer); return; }
                    if (askLook) { if (screen == Screen.Options) opt.Dir = dirBox.Text.Trim(); Show(Screen.Look); return; }
                    RunInstall(); break;
                case Screen.Look:
                    SaveLook(); RunInstall(); break;
                case Screen.Error:
                    if (needsAdmin && mode != Mode.Uninstall && RestartElevated()) return;
                    if (mode == Mode.Uninstall) { RunUninstall(); return; }
                    RunInstall(); break;
                case Screen.Done:
                    Installer.StartCorenook(opt.Dir, false); Close(); break;
                case Screen.UninstallAsk:
                    RunUninstall(); break;
                case Screen.UninstallDone:
                    Close(); break;
                case Screen.Disclaimer:
                    accepted = true; Installer.Log("Haftungsausschluss akzeptiert");
                    if (askLook) { Show(Screen.Look); return; }
                    RunInstall(); break;
            }
        }
        void OnSecondary()
        {
            switch (screen)
            {
                case Screen.Welcome: Show(Screen.Options); break;
                case Screen.Options: Show(Screen.Welcome); break;
                case Screen.Look: Show(Screen.Welcome); break;
                case Screen.Disclaimer: Show(afterAccept); break;
                default: Close(); break;
            }
        }

        void Browse()
        {
            using (var d = new FolderBrowserDialog { Description = "Wohin soll Corenook installiert werden?", SelectedPath = Directory.Exists(dirBox.Text) ? dirBox.Text : Installer.DefaultDir, ShowNewFolderButton = true })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                var p = d.SelectedPath;
                // Eigenen Unterordner anhängen, damit nicht direkt in z. B. „Dokumente“ installiert wird
                if (!Path.GetFileName(p.TrimEnd('\\', '/')).Equals("Corenook", StringComparison.OrdinalIgnoreCase)) p = Path.Combine(p, "Corenook");
                dirBox.Text = p;
            }
        }

        /// <summary>Gewähltes Design als Startwert für Corenook speichern.</summary>
        void SaveLook()
        {
            try
            {
                Directory.CreateDirectory(Installer.DataDir);
                var f = Path.Combine(Installer.DataDir, "settings.ini");
                if (!File.Exists(f)) File.WriteAllText(f, "dark=" + (Theme.Dark ? "1" : "0") + "\r\ntheme=" + Theme.PaletteIndex + "\r\n", new System.Text.UTF8Encoding(false));
                Installer.Log("Design gewählt: " + (Theme.Dark ? "dunkel" : "hell") + ", " + Theme.Current.Name);
            }
            catch (Exception ex) { Installer.Log("Design speichern: " + ex.Message); }
        }

        bool needsAdmin;

        /// <summary>Startet das Setup mit Administratorrechten neu und übernimmt die gewählten Optionen.</summary>
        bool RestartElevated()
        {
            try
            {
                string args = (mode == Mode.Update ? "--update" : "--auto") + " \"--dir=" + opt.Dir.TrimEnd('\\') + "\""
                    + (opt.DesktopShortcut ? "" : " --nodesktop") + (opt.StartAfter ? "" : " --nostart") + (opt.InstallDriver ? " --driver" : "");
                Installer.Log("Neustart mit Administratorrechten: " + args);
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(System.Reflection.Assembly.GetExecutingAssembly().Location, args) { UseShellExecute = true, Verb = "runas" });
                Finish();
                return true;
            }
            catch (Exception ex) { Installer.Log("Administrator-Neustart abgelehnt: " + ex.Message); return false; }
        }

        // ---------------- Ablauf ----------------
        void RunInstall()
        {
            if (screen == Screen.Options) opt.Dir = dirBox.Text.Trim();
            opt.DesktopShortcut = desktop.Checked;
            opt.InstallDriver = driver.Checked && Installer.PayloadHasDriver && Installer.DriverSupported && !Installer.DriverInstalled();
            opt.StartAfter = startAfter.Checked;
            if (mode == Mode.Update) opt.InstallDriver = false;
            Show(Screen.Working);
            status = "Vorbereiten …"; progress = 0;
            var t = new Thread(() =>
            {
                try
                {
                    Installer.Log((mode == Mode.Update ? "Update" : "Installation") + " nach " + opt.Dir);
                    Installer.Install(opt, (p, s) => Ui(() => { progress = p; bar.Value = p; status = s; Invalidate(); }), mode == Mode.Update);
                    Ui(() =>
                    {
                        if (mode == Mode.Update || silent) { Installer.StartCorenook(opt.Dir, mode == Mode.Update); Finish(); return; }
                        if (opt.StartAfter && !Installer.DriverSkipped) { Installer.StartCorenook(opt.Dir, false); Finish(); return; }
                        Show(Screen.Done);
                    });
                }
                catch (Exception ex)
                {
                    Installer.Log("Fehler: " + ex);
                    error = ex is InstallException ? ex.Message : "Unerwarteter Fehler: " + ex.Message;
                    needsAdmin = ex is InstallException ie && ie.NeedsAdmin && !Installer.IsAdmin();
                    Ui(() => { if (silent) { Environment.ExitCode = 1; Finish(); } else Show(Screen.Error); });
                }
            }) { IsBackground = true };
            t.SetApartmentState(ApartmentState.STA); // für die Verknüpfungen (COM)
            t.Start();
        }

        void RunUninstall()
        {
            string dir = Installer.InstalledDir() ?? Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location);
            bool data = removeData.Checked;
            Show(Screen.Working);
            status = "Vorbereiten …";
            var t = new Thread(() =>
            {
                try
                {
                    Installer.Uninstall(dir, data, (p, s) => Ui(() => { bar.Value = p; status = s; Invalidate(); }));
                    Ui(() => { if (silent) Finish(); else Show(Screen.UninstallDone); });
                }
                catch (Exception ex)
                {
                    Installer.Log("Fehler: " + ex);
                    error = ex is InstallException ? ex.Message : "Unerwarteter Fehler: " + ex.Message;
                    Ui(() => { if (silent) Finish(); else Show(Screen.Error); });
                }
            }) { IsBackground = true };
            t.Start();
        }

        void Ui(Action a) { try { if (!IsDisposed) BeginInvoke(a); } catch { } }

        // ---------------- Zeichnen ----------------
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Theme.Prepare(g);
            int w = ClientSize.Width, h = ClientSize.Height;
            g.Clear(Theme.Bg);
            // weicher Farbschein oben
            Theme.Glow(g, new RectangleF(w / 2f - S(260), -S(220), S(520), S(390)), Theme.Accent, Theme.Dark ? 38 : 30);

            // Titelleiste
            var lr = new RectangleF(S(18), S(16), S(22), S(22));
            try { g.DrawImage(Theme.Logo, lr); } catch { }
            Theme.DrawText(g, mode == Mode.Uninstall ? "Corenook entfernen" : "Corenook Setup", Theme.Font(13.5f, true), Theme.Text2, new RectangleF(lr.Right + S(8), S(14), S(240), S(26)));
            closeBtn = new Rectangle(w - (int)S(46), 0, (int)S(46), (int)S(40));
            minBtn = new Rectangle(w - (int)S(92), 0, (int)S(46), (int)S(40));
            if (hoverClose && screen != Screen.Working) g.FillRectangle(new SolidBrush(Theme.Critical), closeBtn);
            if (hoverMin) using (var b = new SolidBrush(Theme.Surface3)) g.FillRectangle(b, minBtn);
            Icons.Close(g, RectangleF.Inflate(closeBtn, -S(15), -S(12)), hoverClose && screen != Screen.Working ? Color.White : screen == Screen.Working ? Theme.Text3 : Theme.Text2);
            Icons.Minimize(g, RectangleF.Inflate(minBtn, -S(15), -S(12)), Theme.Text2);

            switch (screen)
            {
                case Screen.Welcome: PaintHero(g, w, existingVersion != null && Installer.Compare(existingVersion, Installer.Version) < 0 ? "Corenook aktualisieren" : "Corenook installieren",
                        existingVersion != null && Installer.Compare(existingVersion, Installer.Version) < 0
                            ? "Version " + existingVersion + " ist installiert. Das Update auf " + Installer.Version + " behält alle deine Einstellungen und Langzeittests."
                            : "Temperaturen, Leistung, Laufwerke, Aufräumen, Treiber und Datenschutz – alles für deinen PC an einem Ort.");
                    if (!accepted) Theme.DrawText(g, "Vor der Installation zeigt das Setup den Haftungsausschluss.", Theme.Font(12f), Theme.Text3, new RectangleF(S(40), S(408), w - S(80), S(20)), StringAlignment.Center);
                    var info = "Version " + Installer.Version + "  ·  " + SizeText() + "  ·  " + ShortDir(opt.Dir);
                    Theme.DrawText(g, info, Theme.Font(12.5f), Theme.Text3, new RectangleF(S(130), h - S(48), w - S(150), S(30)), StringAlignment.Far);
                    break;
                case Screen.Options:
                    Theme.DrawText(g, "Optionen", Theme.Font(24, true), Theme.Text, new RectangleF(S(40), S(56), w - S(80), S(36)));
                    var cr = OptionsCard;
                    Theme.Card(g, cr, S(16));
                    Theme.DrawText(g, "Installationsordner", Theme.Font(13.5f, true), Theme.Text2, new RectangleF(cr.X + S(20), cr.Y + S(14), cr.Width - S(40), S(22)));
                    Theme.DrawText(g, "Keine Adminrechte nötig – Corenook wird nur für dein Benutzerkonto installiert.", Theme.Font(12.5f), Theme.Text3, new RectangleF(cr.X + S(20), cr.Y + S(92), cr.Width - S(40), S(18)));
                    break;
                case Screen.Look:
                    PaintLook(g, w);
                    break;
                case Screen.Working:
                    PaintHero(g, w, mode == Mode.Uninstall ? "Corenook wird entfernt …" : mode == Mode.Update ? "Corenook wird aktualisiert …" : "Corenook wird installiert …",
                        mode == Mode.Uninstall ? "Einen Moment bitte." : "Das dauert nur ein paar Sekunden.");
                    Theme.DrawText(g, status, Theme.Font(12.5f), Theme.Text3, new RectangleF(S(80), S(378), w - S(160), S(22)), StringAlignment.Center);
                    break;
                case Screen.Done:
                    PaintHero(g, w, "Corenook ist bereit", Installer.DriverSkipped
                        ? "Installiert. Der Sensortreiber wurde übersprungen – Corenook bietet ihn beim Start erneut an."
                        : "Du findest Corenook im Startmenü" + (opt.DesktopShortcut ? " und auf dem Desktop" : "") + ".", ok: true);
                    break;
                case Screen.Error:
                    PaintHero(g, w, mode == Mode.Uninstall ? "Entfernen fehlgeschlagen" : "Das hat nicht geklappt", error, warn: true);
                    Theme.DrawText(g, "Protokoll: " + Installer.LogFile, Theme.Font(11.5f), Theme.Text3, new RectangleF(S(40), h - S(40), w - S(80), S(20)), StringAlignment.Center);
                    break;
                case Screen.UninstallAsk:
                    PaintHero(g, w, "Corenook entfernen?", "Corenook wird gelöscht – samt Verknüpfungen und Autostart.", small: true);
                    break;
                case Screen.Disclaimer:
                {
                    Theme.DrawText(g, "Haftungsausschluss", Theme.Font(24, true), Theme.Text, new RectangleF(S(40), S(56), w - S(80), S(36)));
                    var dr = new RectangleF(S(40), S(102), w - S(80), h - S(102) - S(96));
                    Theme.Card(g, dr, S(16));
                    Theme.Paragraphs(g, Installer.Disclaimer, Theme.Font(13f), Theme.Text2, RectangleF.Inflate(dr, -S(20), -S(16)));
                    break;
                }
                case Screen.UninstallDone:
                    PaintHero(g, w, "Corenook wurde entfernt", removeData.Checked ? "Alle Programmdateien und deine Daten wurden gelöscht." : "Deine Langzeittests und Einstellungen bleiben erhalten, falls du Corenook wieder installierst.", ok: true);
                    break;
            }
            using (var p = new Pen(Theme.BorderStrong)) g.DrawRectangle(p, 0, 0, w - 1, h - 1);
        }

        void PaintHero(Graphics g, int w, string title, string text, bool ok = false, bool warn = false, bool small = false)
        {
            float size = small ? S(84) : S(108);
            var lr = new RectangleF((w - size) / 2, small ? S(62) : S(66), size, size);
            if (ok || warn)
            {
                var col = warn ? Theme.Serious : Theme.Good;
                Theme.Glow(g, RectangleF.Inflate(lr, S(40), S(40)), col, 50);
                Theme.FillRound(g, lr, size * 0.3f, col);
                if (warn) Icons.Warning(g, RectangleF.Inflate(lr, -size * 0.26f, -size * 0.26f), Color.White);
                else Icons.Ok(g, RectangleF.Inflate(lr, -size * 0.27f, -size * 0.27f), Color.White);
            }
            else
            {
                Theme.Glow(g, RectangleF.Inflate(lr, S(46), S(46)), Theme.Accent, 60);
                try { g.DrawImage(Theme.Logo, lr); } catch { }
            }
            float ty = lr.Bottom + S(24);
            Theme.DrawText(g, title, Theme.Font(26, true), Theme.Text, new RectangleF(S(30), ty, w - S(60), S(40)), StringAlignment.Center);
            Theme.Wrap(g, text, Theme.Font(14.5f), Theme.Text2, new RectangleF(S(70), ty + S(46), w - S(140), S(70)), StringAlignment.Center);
        }

        void PaintLook(Graphics g, int w)
        {
            Theme.DrawText(g, "Wähle dein Design", Theme.Font(24, true), Theme.Text, new RectangleF(S(40), S(52), w - S(80), S(36)), StringAlignment.Center);
            Theme.DrawText(g, "Du kannst es später jederzeit in den Einstellungen ändern.", Theme.Font(13.5f), Theme.Text2, new RectangleF(S(40), S(90), w - S(80), S(24)), StringAlignment.Center);
            swatches.Clear();
            int cols = 4; float gap = S(12), x0 = S(40), y0 = S(180);
            float cw = (w - 2 * x0 - (cols - 1) * gap) / cols, ch = S(86);
            for (int i = 0; i < Theme.Palettes.Length; i++)
            {
                var r = new RectangleF(x0 + (i % cols) * (cw + gap), y0 + (i / cols) * (ch + gap), cw, ch);
                swatches.Add(r);
                var pv = Theme.Preview(i);
                bool sel = i == Theme.PaletteIndex, hov = i == hoverSwatch;
                // Mini-Vorschau: Fenster mit Seitenleiste, Karte und Akzent
                var pr = new RectangleF(r.X, r.Y, r.Width, S(58));
                Theme.FillRound(g, pr, S(10), pv.bg);
                Theme.FillRound(g, new RectangleF(pr.X + S(8), pr.Y + S(8), S(22), pr.Height - S(16)), S(5), pv.surface);
                Theme.FillRound(g, new RectangleF(pr.X + S(36), pr.Y + S(8), pr.Width - S(44), pr.Height - S(16)), S(6), pv.surface);
                Theme.FillRound(g, new RectangleF(pr.X + S(44), pr.Y + S(16), S(34), S(6)), S(3), pv.line);
                Theme.FillRound(g, new RectangleF(pr.X + S(44), pr.Y + S(30), pr.Width - S(92), S(12)), S(6), pv.accent);
                Theme.FillRound(g, new RectangleF(pr.X + S(12), pr.Y + S(14), S(14), S(5)), S(2.5f), pv.accent);
                using (var pen = new Pen(sel ? Theme.Accent : hov ? Theme.BorderStrong : Theme.Border, sel ? S(2.5f) : S(1)))
                using (var path = Theme.Round(RectangleF.Inflate(pr, sel ? S(1) : 0, sel ? S(1) : 0), S(10)))
                    g.DrawPath(pen, path);
                Theme.DrawText(g, Theme.Palettes[i].Name, Theme.Font(12.5f, sel), sel ? Theme.Text : Theme.Text2,
                    new RectangleF(r.X, pr.Bottom + S(6), r.Width, S(22)), StringAlignment.Center);
            }
        }

        static string SizeText()
        {
            long b = Installer.PayloadBytes;
            return b <= 0 ? "Paket fehlt" : "ca. " + Math.Max(1, (int)Math.Round(b / 1048576.0)) + " MB";
        }
        static string ShortDir(string d)
        {
            var la = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return !string.IsNullOrEmpty(la) && d.StartsWith(la, StringComparison.OrdinalIgnoreCase) ? "%LOCALAPPDATA%" + d.Substring(la.Length) : d;
        }
    }
}
