using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Corenook.Core;
using Corenook.Privacy;
using Corenook.Recording;
using Corenook.SystemTools;
using DeviceProblem = Corenook.Tools.DeviceProblem;
using DeviceProblems = Corenook.Tools.DeviceProblems;

namespace Corenook.UI.Pages
{
    static class Ui
    {
        public static void Open(string url) { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); } catch (Exception ex) { Log.Write("Link: " + ex.Message); } }
        public static string Size(long b) => b <= 0 ? "" : b >= 1_000_000_000 ? (b / 1e9).ToString("0.0", AppInfo.De) + " GB" : b >= 1_000_000 ? (b / 1e6).ToString("0", AppInfo.De) + " MB" : (b / 1e3).ToString("0", AppInfo.De) + " KB";
        public static string Age(DateTime d)
        {
            if (d == DateTime.MinValue) return "";
            var m = (int)((DateTime.Now - d).TotalDays / 30.4);
            if (Core.Lang.En) return m < 1 ? "this month" : m < 12 ? m + (m == 1 ? " month ago" : " months ago") : (m / 12) + (m / 12 == 1 ? " year ago" : " years ago");
            return m < 1 ? "diesen Monat" : m < 12 ? "vor " + m + (m == 1 ? " Monat" : " Monaten") : "vor " + (m / 12) + (m / 12 == 1 ? " Jahr" : " Jahren");
        }
    }

    // ======================= Treiber =======================
    public class DriversPage : StackPage
    {
        readonly ActionCard search = new ActionCard { Heading = "Treiber-Updates suchen", Icon = Icons.Download };
        readonly ListCard found = new ListCard("Verfügbare Updates", "Aus dem Microsoft-Update-Katalog, passend zu deiner Hardware") { Visible = false, ValueWidth = 110 };
        readonly ActionCard gpu = new ActionCard { Heading = "Grafiktreiber", Icon = Icons.Chip, IconFilled = false };
        readonly ListCard problems = new ListCard("Geräte mit Problemen", "Aus dem Geräte-Manager – klicke auf „i“ für eine Erklärung") { RowH = 64, ValueWidth = 10, AlignRight = false, Visible = false };
        readonly ListCard installed = new ListCard("Installierte Treiber", "Wichtige Geräte mit Treiberversion und Datum") { EmptyText = "Treiber werden gelesen …", ValueWidth = 170 };
        readonly TButton searchBtn, installBtn, gpuBtn;
        readonly TCheck restore = new TCheck("Vorher Wiederherstellungspunkt erstellen", true);
        List<DriverUpdate> updates;
        CancellationTokenSource cts;
        bool busy, loadedInstalled;

        public DriversPage() : base("Treiber", "Treiber aktuell halten – sicher über Windows Update")
        {
            search.Text2 = "Corenook fragt bei Windows Update nach neueren Treibern für deine Geräte. Du siehst vorher genau, was installiert wird, und wählst selbst aus.";
            searchBtn = search.AddButton("Jetzt suchen", ButtonKind.Primary, Icons.Refresh);
            installBtn = search.AddButton("Ausgewählte installieren", ButtonKind.Primary, Icons.Download); installBtn.Visible = false;
            search.SetExtra(restore, 28); restore.Visible = false;
            searchBtn.Click += (s, e) => Search();
            installBtn.Click += (s, e) => Install();
            gpuBtn = gpu.AddButton("Herstellerseite öffnen", ButtonKind.Secondary, Icons.External);
            Body.Add(search); Body.Add(problems); Body.Add(found); Body.Add(gpu); Body.Add(installed);
            App.ViewModeChanged += () => { installed.Visible = App.Advanced; Relayout(); };
            installed.Visible = App.Advanced;
        }

        public override void OnShown()
        {
            base.OnShown();
            if (!loadedInstalled) { loadedInstalled = true; LoadInstalled(); LoadProblems(); }
        }

        async void LoadProblems()
        {
            if (!(AppInfo.IsWindows || App.Hub.IsDemo)) return;
            List<DeviceProblem> list;
            try { list = await Task.Run(() => DeviceProblems.Find()); }
            catch (Exception ex) { Log.Write("Geräteprobleme: " + ex.Message); return; }
            problems.SetRows(list.Select(p =>
            {
                var row = new ListRow
                {
                    Icon = Ui2.LevelIcon(p.Level), IconColor = Ui2.LevelColor(p.Level), Title = p.Name, Sub = p.Title, Badge = "Code " + p.Code, BadgeColor = Theme.Text3,
                    Info = () => TDialog.Ask(App.Main, p.Name, p.Explain + "\n\nGeräte-ID: " + p.Id + (p.HardwareId != null ? "\nHardware-ID: " + p.HardwareId : ""), "OK", null),
                };
                if (p.Fix == "driver" && p.HardwareId != null) row.Right.Add(Ui2.Btn("ID kopieren", () => Ui2.Copy(p.HardwareId), ButtonKind.Secondary));
                if (p.FixText != null) row.Right.Add(Ui2.Btn(p.FixText, () => FixDevice(p), p.Level == Corenook.Tools.Level.Bad ? ButtonKind.Primary : ButtonKind.Secondary));
                return row;
            }));
            problems.Visible = list.Count > 0;
            Relayout();
        }

        async void FixDevice(DeviceProblem p)
        {
            if (p.Fix == "driver") { Search(); return; }
            if (p.Fix == "reinstall" && TDialog.Ask(App.Main, "Gerät neu einrichten?", "Corenook entfernt „" + p.Name + "“ kurz aus dem Geräte-Manager und lässt Windows es sofort neu erkennen und den Treiber neu laden. Das Gerät ist dabei für einige Sekunden weg.", "Neu einrichten", "Abbrechen") != DialogResult.OK) return;
            if (p.Fix == "reboot" && TDialog.Ask(App.Main, "PC neu starten?", "Der PC startet in 30 Sekunden neu. Speichere vorher deine offenen Dateien.", "Neu starten", "Abbrechen") != DialogResult.OK) return;
            var err = await Task.Run(() => DeviceProblems.Apply(p));
            if (err != null) TDialog.Ask(App.Main, p.Name, err, "OK", null);
            LoadProblems();
        }

        async void LoadInstalled()
        {
            var list = await Task.Run(() => Drivers.Installed());
            installed.EmptyText = "Keine Treiber gefunden";
            installed.SetRows(list.Select(d => new ListRow
            {
                Icon = Icons.Chip, IconColor = d.Class == "Grafik" ? Theme.SeriesGpu : Theme.Accent,
                Title = d.Device, Sub = d.Class + " · " + (string.IsNullOrEmpty(d.Provider) ? "Unbekannter Hersteller" : d.Provider),
                Value = d.Version, ValueSub = d.Date == DateTime.MinValue ? "" : d.Date.ToString("d. MMM yyyy", AppInfo.De),
                Badge = d.AgeYears > 3 && !d.Provider.StartsWith("Microsoft") ? "älter als 3 Jahre" : null, BadgeColor = Theme.Warn,
            }));
            // Grafiktreiber
            var g = list.FirstOrDefault(d => d.Class == "Grafik");
            var gname = g?.Device ?? App.Hub.GpuName;
            var vendor = Drivers.GpuVendorPage(gname);
            if (g != null)
            {
                gpu.Heading = "Grafiktreiber · " + g.Device;
                gpu.Text2 = "Installiert ist Version " + g.Version + (g.Date != DateTime.MinValue ? " vom " + g.Date.ToString("d. MMMM yyyy", AppInfo.De) + " (" + Ui.Age(g.Date) + ")" : "") + ".\n" +
                    "Windows Update liefert für Grafikkarten oft nur ältere Versionen. Die neuesten Treiber mit Optimierungen für aktuelle Spiele gibt es direkt beim Hersteller" + (vendor.name != null ? ": " + vendor.name + "." : ".");
            }
            else gpu.Text2 = "Keine eigenständige Grafikkarte erkannt.";
            gpuBtn.Visible = vendor.url != null;
            gpuBtn.Click += (s, e) => Ui.Open(vendor.url);
            Relayout();
        }

        async void Search()
        {
            if (busy) return;
            busy = true; cts = new CancellationTokenSource();
            searchBtn.Enabled = false; installBtn.Visible = false; restore.Visible = false;
            search.Progress.Visible = true; search.Progress.Value = -1;
            search.ProgressText = "Windows Update wird gefragt … das kann bis zu zwei Minuten dauern.";
            search.Heading = "Suche läuft …";
            Relayout();
            try
            {
                updates = await Drivers.SearchAsync(cts.Token);
                search.Heading = updates.Count == 0 ? "Alle Treiber sind aktuell" : updates.Count + (updates.Count == 1 ? " Treiber-Update gefunden" : " Treiber-Updates gefunden");
                search.Text2 = updates.Count == 0 ? "Windows Update hat keine neueren Treiber für deine Geräte. Für die Grafikkarte lohnt sich trotzdem ein Blick auf die Herstellerseite unten."
                    : "Wähle aus, was installiert werden soll. Während der Installation kann der Bildschirm kurz flackern oder das Netzwerk kurz weg sein.";
                search.Icon = updates.Count == 0 ? (Action<Graphics, RectangleF, Color>)Icons.Ok : Icons.Download;
                found.Visible = updates.Count > 0;
                ShowFound();
                installBtn.Visible = restore.Visible = updates.Count > 0;
            }
            catch (Exception ex)
            {
                Log.Write("Treibersuche fehlgeschlagen: " + ex);
                search.Heading = "Suche fehlgeschlagen";
                search.Text2 = "Windows Update hat nicht geantwortet: " + ex.Message + "\nPrüfe die Internetverbindung und ob der Dienst „Windows Update“ läuft.";
                search.Icon = Icons.Warning;
            }
            finally
            {
                busy = false; searchBtn.Enabled = true; searchBtn.Text = "Erneut suchen";
                search.Progress.Visible = false; search.ProgressText = null;
                Relayout();
            }
        }

        void ShowFound()
        {
            found.SetRows(updates.Select(u =>
            {
                var chk = new TCheck("", u.Selected); chk.CheckedChanged += v => { u.Selected = v; installBtn.Enabled = updates.Any(x => x.Selected); };
                chk.Enabled = !busy && u.State != "Installiert";
                var r = new ListRow
                {
                    Icon = Icons.Chip, Title = string.IsNullOrEmpty(u.Model) ? u.Title : u.Model,
                    Sub = string.Join(" · ", new[] { u.Manufacturer, u.Class, u.Date == DateTime.MinValue ? null : u.Date.ToString("d. MMM yyyy", AppInfo.De), Ui.Size(u.SizeBytes) }.Where(x => !string.IsNullOrEmpty(x))),
                    Badge = string.IsNullOrEmpty(u.State) ? null : u.State, BadgeColor = u.State.StartsWith("Installiert") ? Theme.Good : u.State.StartsWith("Wird") ? Theme.Accent : Theme.Critical,
                };
                if (!busy && u.State != "Installiert") r.Right.Add(chk);
                return r;
            }));
        }

        async void Install()
        {
            var sel = updates.Where(u => u.Selected && u.State != "Installiert").ToList();
            if (sel.Count == 0 || busy) return;
            if (TDialog.Ask(App.Main, "Treiber installieren?", sel.Count + (sel.Count == 1 ? " Treiber wird" : " Treiber werden") + " heruntergeladen und installiert. Speichere vorher offene Arbeit – eventuell ist danach ein Neustart nötig.", "Installieren", "Abbrechen") != DialogResult.OK) return;
            busy = true; searchBtn.Enabled = false; installBtn.Enabled = false; restore.Enabled = false;
            search.Progress.Visible = true; search.Progress.Value = 0; Relayout();
            try
            {
                if (restore.Checked)
                {
                    search.ProgressText = "Wiederherstellungspunkt wird erstellt …"; search.Progress.Value = -1; search.Invalidate();
                    var ok = await Task.Run(() => Tweaks.CreateRestorePoint(out var msg, "Corenook – vor Treiber-Updates"));
                    if (!ok) Log.Write("Treiber: Wiederherstellungspunkt nicht erstellt");
                }
                int done = 0;
                var reboot = await Drivers.InstallAsync(sel, (u, state) => BeginInvoke(new Action(() =>
                {
                    u.State = state; if (state.StartsWith("Installiert") || state.StartsWith("Fehler") || state.Contains("fehlgeschlagen")) done++;
                    search.Progress.Value = done / (float)sel.Count;
                    search.ProgressText = (state.StartsWith("Wird") ? state.Replace(" …", "") + ": " + (u.Model ?? u.Title) : done + " von " + sel.Count + " fertig");
                    ShowFound(); search.Invalidate();
                })), CancellationToken.None);
                int okCount = sel.Count(u => u.State.StartsWith("Installiert"));
                search.Heading = okCount == sel.Count ? "Fertig – alle Treiber installiert" : okCount + " von " + sel.Count + " Treibern installiert";
                search.Text2 = reboot ? "Starte den PC neu, damit die neuen Treiber aktiv werden." : "Die neuen Treiber sind sofort aktiv.";
                search.Icon = okCount == sel.Count ? (Action<Graphics, RectangleF, Color>)Icons.Ok : Icons.Warning;
                if (reboot && TDialog.Ask(App.Main, "Neustart nötig", "Damit die neuen Treiber aktiv werden, muss Windows neu gestartet werden.", "Jetzt neu starten", "Später") == DialogResult.OK && AppInfo.IsWindows && !Drivers.Demo)
                    try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("shutdown", "/r /t 5 /c \"Neustart für Treiber-Updates (Corenook)\"") { UseShellExecute = false, CreateNoWindow = true }); } catch { }
                loadedInstalled = false;
            }
            finally
            {
                busy = false; searchBtn.Enabled = true; installBtn.Enabled = true; restore.Enabled = true;
                installBtn.Visible = updates.Any(u => u.State != "Installiert" && !u.State.StartsWith("Installiert"));
                search.Progress.Visible = false; search.ProgressText = null;
                ShowFound(); Relayout();
            }
        }
    }

    // ======================= Autostart =======================
    public class AutostartPage : StackPage
    {
        readonly KpiCard kpi = new KpiCard();
        readonly TextCard hint = new TextCard("Was gehört in den Autostart?", "Jedes Programm im Autostart verlängert den Windows-Start und belegt im Hintergrund Arbeitsspeicher. Behalte Sicherheitssoftware, Audio- und Treiber-Hilfsprogramme. Chat-Programme, Spiele-Launcher und Update-Helfer kannst du meist bedenkenlos ausschalten – sie starten trotzdem, wenn du sie öffnest.");
        readonly ListCard list = new ListCard("Programme beim Start", "Ausgeschaltete Einträge bleiben erhalten und lassen sich jederzeit wieder einschalten") { EmptyText = "Wird gelesen …", RowH = 64 };
        readonly ListCard removed = new ListCard("Entfernte Einträge", "Corenook hat sie gesichert – du kannst sie wiederherstellen") { Visible = false };
        readonly TButton add = new TButton("Programm hinzufügen", ButtonKind.Secondary) { FontSize = 13.5f, Icon = Icons.Plus };
        readonly TButton refresh = new TButton("Aktualisieren", ButtonKind.Secondary) { FontSize = 13.5f, Icon = Icons.Refresh };
        List<StartupEntry> entries = new List<StartupEntry>();

        readonly BootSection boot;
        public AutostartPage() : base("Autostart", "Wie schnell startet dein PC – und welche Programme starten mit?")
        {
            Body.AddHeader(add); Body.AddHeader(refresh);
            boot = new BootSection(Relayout);
            Body.Add(boot.Kpi); Body.Add(boot.Chart); Body.Add(boot.Slow);
            Body.Add(kpi); Body.Add(new SafetyNote("Deaktiviere nur Einträge, die du kennst – Treiber- und Sicherheitsprogramme sollten mitstarten.")); Body.Add(hint); Body.Add(list); Body.Add(removed);
            refresh.Click += (s, e) => Load();
            add.Click += (s, e) => AddProgram();
            App.ViewModeChanged += () => Fill();
        }
        public override void OnShown() { boot.Load(); Load(); }

        async void Load()
        {
            entries = await Task.Run(() => Startup.Read());
            Fill();
        }

        void Fill()
        {
            int on = entries.Count(e => e.Enabled);
            kpi.Items.Clear();
            kpi.Items.Add(("AKTIV", on.ToString(), "starten mit Windows", Theme.Good));
            kpi.Items.Add(("AUSGESCHALTET", (entries.Count - on).ToString(), "bleiben gespeichert", Theme.Text3));
            kpi.Items.Add(("GESAMT", entries.Count.ToString(), "Einträge gefunden", null));
            hint.Visible = !App.Advanced;
            list.SetRows(entries.Select(e =>
            {
                var tg = new Toggle("", null, e.Enabled);
                tg.CheckedChanged += v =>
                {
                    if (!Startup.SetEnabled(e, v, out var err)) { tg.SetChecked(!v); TDialog.Ask(App.Main, "Nicht möglich", err ?? "Unbekannter Fehler", "OK", null); }
                    Fill();
                };
                var row = new ListRow
                {
                    Icon = Icons.Power, IconColor = e.Enabled ? Theme.Accent : Theme.Text3, Dim = !e.Enabled,
                    Title = e.Name,
                    Sub = App.Advanced ? e.Command : (string.IsNullOrEmpty(e.Publisher) ? "Unbekannter Herausgeber" : e.Publisher) + " · " + e.Location,
                    Badge = e.Missing ? "Datei fehlt" : e.Name.Equals("Corenook", StringComparison.OrdinalIgnoreCase) ? "Corenook" : null,
                    BadgeColor = e.Missing ? Theme.Critical : Theme.Accent,
                };
                if (e.CanDelete && App.Advanced)
                {
                    var del = new TButton("", ButtonKind.Ghost) { Icon = Icons.Trash, FontSize = 12 };
                    del.Click += (s, a) =>
                    {
                        if (TDialog.Ask(App.Main, "„" + e.Name + "“ entfernen?", "Der Eintrag wird aus dem Autostart gelöscht. Corenook sichert ihn, damit du ihn wiederherstellen kannst. Meist reicht es, ihn nur auszuschalten.", "Entfernen", "Abbrechen", true) != DialogResult.OK) return;
                        if (!Startup.Remove(e, out var err)) TDialog.Ask(App.Main, "Nicht möglich", err ?? "Unbekannter Fehler", "OK", null);
                        Load();
                    };
                    row.Right.Add(del);
                }
                row.Right.Add(tg);
                return row;
            }));
            var rem = Startup.Removed();
            removed.Visible = rem.Count > 0;
            removed.SetRows(rem.Select(r =>
            {
                var b = new TButton("Wiederherstellen", ButtonKind.Secondary) { FontSize = 12.5f };
                b.Click += (s, a) => { if (!Startup.Restore(r.kind, r.name, r.value, out var err)) TDialog.Ask(App.Main, "Nicht möglich", err, "OK", null); Load(); };
                var row = new ListRow { Icon = Icons.Trash, IconColor = Theme.Text3, Title = r.name, Sub = Startup.LocationName(r.kind) };
                row.Right.Add(b); return row;
            }));
            Relayout();
        }

        void AddProgram()
        {
            using (var d = new OpenFileDialog { Filter = "Programme (*.exe)|*.exe", Title = "Programm für den Autostart wählen" })
            {
                if (d.ShowDialog(App.Main) != DialogResult.OK) return;
                if (!Startup.Add(d.FileName, "", out var err)) TDialog.Ask(App.Main, "Nicht möglich", err, "OK", null);
                Load();
            }
        }
    }

    // ======================= Datenschutz =======================
    public class PrivacyPage : StackPage
    {
        readonly KpiCard kpi = new KpiCard();
        readonly TextCard intro = new TextCard("So funktioniert es", "Jeder Schalter setzt eine offizielle Windows-Richtlinie. „An“ heißt: die Funktion wird abgeschaltet bzw. eingeschränkt. Corenook merkt sich den vorherigen Zustand – Ausschalten stellt ihn genau wieder her.\nGrün = empfohlen, ohne Nachteile. Gelb = mit kleinen Einschränkungen. Rot = schaltet Funktionen ab, die du vielleicht brauchst.\nManche Änderungen wirken erst nach einem Neustart oder nach dem Abmelden. Große Windows-Updates setzen einzelne Werte gern zurück – Corenook prüft das bei jedem Start und setzt sie wieder.\nEhrlich gesagt: Corenook macht Windows leiser, nicht unsichtbar. Aktivierung, Windows Update, Defender und die Verbindungsprüfung sprechen weiter mit Microsoft – das kann kein Programm dieser Art verhindern, ohne Windows zu beschädigen.");
        readonly ActionCard reverted = new ActionCard { Heading = "Windows hat Einstellungen zurückgesetzt", Icon = Icons.Warning, IconColor = Theme.Warn, IconFilled = false, Visible = false };
        readonly List<ListCard> cards = new List<ListCard>();
        readonly TButton apply = new TButton("Empfohlene anwenden") { FontSize = 13.5f, Icon = Icons.Shield };
        readonly TButton undo = new TButton("Alles zurücksetzen", ButtonKind.Secondary) { FontSize = 13.5f };
        readonly TButton restore = new TButton("Wiederherstellungspunkt", ButtonKind.Secondary) { FontSize = 13.5f };

        public PrivacyPage() : base("Datenschutz", "KI, Telemetrie und Werbung abschalten")
        {
            Body.AddHeader(restore); Body.AddHeader(undo); Body.AddHeader(apply);
            Body.Add(kpi); Body.Add(reverted); Body.Add(new SafetyNote("Die Schalter unten setzen Windows-Richtlinien und können Funktionen abschalten.")); Body.Add(intro);
            var safety = new ListCard("Sicherheit") { RowH = 64 };
            var rp = new Toggle("", null, Settings.Current.PrivacyRestorePoint);
            rp.CheckedChanged += v => { Settings.Current.PrivacyRestorePoint = v; Settings.Current.Save(); };
            var rpRow = new ListRow { Title = "Vor Änderungen einen Wiederherstellungspunkt anlegen", Sub = "Einmal pro Sitzung vor der ersten Änderung. Damit lässt sich Windows im Notfall komplett zurücksetzen.", Icon = Icons.Shield };
            rpRow.Right.Add(rp);
            var ra = new Toggle("", null, Settings.Current.PrivacyReapply);
            ra.CheckedChanged += v => { Settings.Current.PrivacyReapply = v; Settings.Current.Save(); };
            var raRow = new ListRow { Title = "Von Windows zurückgesetzte Einstellungen wieder anwenden", Sub = "Windows-Updates setzen manche Werte zurück. Corenook prüft das beim Start und setzt sie automatisch wieder.", Icon = Icons.Restore };
            raRow.Right.Add(ra);
            safety.SetRows(new[] { rpRow, raRow });
            var reBtn = reverted.AddButton("Wieder anwenden", ButtonKind.Primary, Icons.Shield);
            reBtn.Click += async (s, e) =>
            {
                reBtn.Enabled = false;
                var list = Tweaks.Reverted();
                int n = await Task.Run(() => Tweaks.Reapply(list));
                reBtn.Enabled = true; Fill();
                if (n < list.Count) TDialog.Ask(App.Main, "Nicht vollständig möglich", (list.Count - n) + " Einstellungen ließen sich nicht setzen. Corenook braucht dafür Administratorrechte.", "OK", null);
            };
            PrivacyWatch.Changed += () => { if (IsHandleCreated) BeginInvoke(new Action(Fill)); };
            Body.Add(safety);
            foreach (var cat in Tweaks.Categories)
            {
                var c = new ListCard(cat) { RowH = 64 }; cards.Add(c); Body.Add(c);
            }
            apply.Click += async (s, e) =>
            {
                var list = Tweaks.Visible.Where(t => t.Level == Level.Recommended && !Tweaks.IsOn(t)).ToList();
                if (list.Count == 0) { TDialog.Ask(App.Main, "Schon erledigt", "Alle empfohlenen Einstellungen sind bereits aktiv.", "OK", null); return; }
                if (TDialog.Ask(App.Main, "Empfohlene Einstellungen anwenden?", list.Count + " Einstellungen werden aktiviert. Sie haben keine spürbaren Nachteile und lassen sich jederzeit zurücksetzen. Vorher legt Corenook einen Wiederherstellungspunkt an.", "Anwenden", "Abbrechen") != DialogResult.OK) return;
                if (!await SafetyFirst()) return;
                foreach (var t in list) Tweaks.Set(t, true);
                Fill();
            };
            undo.Click += (s, e) =>
            {
                var list = Tweaks.All.Where(Tweaks.Touched).ToList();
                if (list.Count == 0) { TDialog.Ask(App.Main, "Nichts zurückzusetzen", "Corenook hat an den Datenschutz-Einstellungen nichts verändert. Alles ist im Windows-Originalzustand.", "OK", null); return; }
                if (TDialog.Ask(App.Main, "Alles zurücksetzen?", list.Count + (list.Count == 1 ? " Einstellung wird" : " Einstellungen werden") + " ausgeschaltet und genau auf den Zustand zurückgesetzt, den Windows vor Corenook hatte.", "Zurücksetzen", "Abbrechen", true) != DialogResult.OK) return;
                int failed = list.Count(t => !Tweaks.Set(t, false));
                Fill();
                TDialog.Ask(App.Main, failed == 0 ? "Zurückgesetzt" : "Teilweise zurückgesetzt", failed == 0 ? "Alle Einstellungen sind wieder im Originalzustand. Manche Änderungen wirken erst nach einem Neustart." : failed + " Einstellungen ließen sich nicht zurücksetzen – starte Corenook als Administrator und versuche es erneut.", "OK", null);
            };
            restore.Click += async (s, e) =>
            {
                restore.Enabled = false; restore.Text = "Wird erstellt …"; Relayout();
                string msg = null; bool ok = await Task.Run(() => Tweaks.CreateRestorePoint(out msg));
                restore.Text = "Wiederherstellungspunkt"; restore.Enabled = true; Relayout();
                TDialog.Ask(App.Main, ok ? "Erledigt" : "Nicht möglich", msg, "OK", null);
            };
            App.ViewModeChanged += Fill;
        }
        public override void OnShown() { Fill(); }

        /// <summary>Vor der ersten Änderung einer Sitzung einen Wiederherstellungspunkt anlegen. false = Nutzer bricht ab.</summary>
        async Task<bool> SafetyFirst()
        {
            if (!Settings.Current.PrivacyRestorePoint) return true;
            apply.Enabled = undo.Enabled = restore.Enabled = false; restore.Text = "Sicherung wird erstellt …"; Relayout();
            string msg = null; bool ok = await Task.Run(() => Tweaks.EnsureRestorePoint(out msg));
            restore.Text = "Wiederherstellungspunkt"; apply.Enabled = undo.Enabled = restore.Enabled = true; Relayout();
            if (ok) return true;
            return TDialog.Ask(App.Main, "Kein Wiederherstellungspunkt", msg + " Ohne Wiederherstellungspunkt fortfahren? Corenook kann die Änderungen trotzdem jederzeit über „Alles zurücksetzen“ rückgängig machen.", "Fortfahren", "Abbrechen") == DialogResult.OK;
        }

        static string LevelName(Level l) => l == Level.Recommended ? "Empfohlen" : l == Level.Limited ? "Eingeschränkt" : "Nicht empfohlen";
        static Color LevelColor(Level l) => l == Level.Recommended ? Theme.Good : l == Level.Limited ? Theme.Warn : Theme.Critical;

        void Fill()
        {
            var vis = Tweaks.Visible.ToList();
            int on = vis.Count(Tweaks.IsOn); var rec = vis.Where(t => t.Level == Level.Recommended).ToList(); int recOn = rec.Count(Tweaks.IsOn);
            kpi.Items.Clear();
            kpi.Items.Add(("AKTIV", on + " / " + vis.Count, "Einstellungen gesetzt", null));
            kpi.Items.Add(("EMPFOHLENE", recOn + " / " + rec.Count, recOn == rec.Count ? "alle aktiv" : "noch " + (rec.Count - recOn) + " offen", recOn == rec.Count ? Theme.Good : (Color?)Theme.Warn));
            kpi.Items.Add(("SYSTEM", "Windows " + (Tweaks.IsWin11 ? "11" : "10") + (Tweaks.EditionName != "" ? " " + Tweaks.EditionName : ""), Native.IsAdmin() || Tweaks.Demo ? "mit Administratorrechten" : "ohne Adminrechte: nur Benutzer-Einstellungen", null));
            intro.Visible = !App.Advanced;
            var rev = Tweaks.Reverted();
            reverted.Visible = rev.Count > 0;
            if (rev.Count > 0)
                reverted.Text2 = (rev.Count == 1 ? "Eine Einstellung, die du eingeschaltet hattest, ist" : rev.Count + " Einstellungen, die du eingeschaltet hattest, sind") + " wieder im Windows-Standard – meist nach einem großen Windows-Update: " + string.Join(", ", rev.Take(4).Select(t => (Lang.En ? "“" : "„") + Lang.Tr(t.Title) + (Lang.En ? "”" : "“"))) + (rev.Count > 4 ? " und " + (rev.Count - 4) + " weitere" : "") + ".";
            for (int i = 0; i < cards.Count; i++)
            {
                var cat = Tweaks.Categories[i];
                var items = vis.Where(t => t.Category == cat && (App.Advanced || t.Level == Level.Recommended)).ToList();
                cards[i].Visible = items.Count > 0;
                cards[i].Subtitle = items.Count(Tweaks.IsOn) + " von " + items.Count + " aktiv";
                cards[i].SetRows(items.Select(t =>
                {
                    var tg = new Toggle("", null, Tweaks.IsOn(t));
                    tg.CheckedChanged += async v =>
                    {
                        if (v && t.Level == Level.NotRecommended && TDialog.Ask(App.Main, t.Title, t.Desc + " Trotzdem aktivieren?", "Aktivieren", "Abbrechen") != DialogResult.OK) { tg.SetChecked(false); return; }
                        if (v && !await SafetyFirst()) { tg.SetChecked(false); return; }
                        if (!Tweaks.Set(t, v)) TDialog.Ask(App.Main, "Nicht vollständig möglich", "Einige Werte konnten nicht geschrieben werden. Corenook braucht dafür Administratorrechte.", "OK", null);
                        tg.SetChecked(Tweaks.IsOn(t)); Fill();
                    };
                    var hint = Tweaks.Hint(t);
                    var row = new ListRow { Title = t.Title, Sub = hint == null ? t.Text : "Auf Windows " + (Tweaks.IsHome ? "Home" : "Pro") + " nur teilweise wirksam – mehr über das „i“", Badge = LevelName(t.Level), BadgeColor = LevelColor(t.Level) };
                    if (hint != null) row.Info = () => TDialog.Ask(App.Main, t.Title, Lang.Tr(t.Text) + "\n\n" + Lang.Tr(hint), "OK", null);
                    else if (!t.Applies) row.Sub = "Wirkt auf diesem Windows nicht mehr – ausschalten stellt den alten Zustand wieder her.";
                    row.Right.Add(tg);
                    return row;
                }));
            }
            Relayout();
        }
    }

    /// <summary>Prüft kurz nach dem Start (danach alle 6 Stunden), ob Windows Datenschutz-Einstellungen zurückgesetzt hat, und setzt sie auf Wunsch wieder.</summary>
    public static class PrivacyWatch
    {
        static bool scheduled, busy;
        static System.Windows.Forms.Timer timer;
        public static event Action Changed;

        public static void Schedule()
        {
            if (scheduled || !AppInfo.IsWindows && !Tweaks.Demo) return;
            scheduled = true;
            int.TryParse(Environment.GetEnvironmentVariable("CORENOOK_PRIVACY_DELAY"), out int ms);
            timer = new System.Windows.Forms.Timer { Interval = ms > 0 ? ms : 30000 };
            timer.Tick += (s, e) => { timer.Interval = 6 * 3600 * 1000; Run(); };
            timer.Start();
        }

        static async void Run()
        {
            if (busy) return; busy = true;
            try
            {
                var rev = await Task.Run(() => Tweaks.Reverted());
                if (rev.Count == 0) return;
                Log.Write("Datenschutz: " + rev.Count + " Einstellungen von Windows zurückgesetzt: " + string.Join(", ", rev.Select(t => t.Id)));
                if (Settings.Current.PrivacyReapply && (Tweaks.Demo || Native.IsAdmin()))
                {
                    int n = await Task.Run(() => Tweaks.Reapply(rev));
                    if (n > 0) App.Main?.Notify("Datenschutz wiederhergestellt", n == 1 ? "Windows hatte eine deiner Datenschutz-Einstellungen zurückgesetzt. Corenook hat sie wieder angewendet." : "Windows hatte mehrere deiner Datenschutz-Einstellungen zurückgesetzt. Corenook hat sie wieder angewendet.", Nav.Privacy);
                }
                else App.Main?.Notify("Datenschutz-Einstellungen zurückgesetzt", "Windows hat Einstellungen zurückgesetzt, die du eingeschaltet hattest. Tippe hier, um sie wieder anzuwenden.", Nav.Privacy);
            }
            catch (Exception ex) { Log.Write("Datenschutz-Prüfung: " + ex.Message); }
            finally { busy = false; Changed?.Invoke(); }
        }
    }

    // ======================= Feedback =======================
    public class FeedbackPage : StackPage
    {
        readonly FormCard form = new FormCard();
        public FeedbackPage() : base("Feedback", "Idee, Fehler oder Lob? Schreib uns – gern auch mit Bildern")
        {
            Body.MaxW = 860;
            Body.Add(form);
            if (!Online.Server.Configured && !Online.Server.DemoServer)
                Body.Add(new TextCard("Hinweis für den Entwickler", "Es ist noch kein Feedback-Server eingetragen. Trage die Adresse in server.txt neben Corenook.exe ein oder baue Corenook mit CORENOOK_SERVER=https://… neu."));
        }

        class FormCard : Card, IFlow
        {
            readonly ChipGroup cat = new ChipGroup("Idee", "Fehler", "Lob", "Frage");
            readonly TTextBox subject = new TTextBox { Placeholder = "Kurz in einem Satz" }, message = new TTextBox { Multiline = true }, email = new TTextBox { Placeholder = "name@beispiel.de (optional)" }, name = new TTextBox { Placeholder = "Wie dürfen wir dich nennen? (optional)" };
            readonly TCheck sys = new TCheck("Systeminfos mitsenden", true, "Corenook-Version, Windows-Version, CPU, Grafikkarte und Mainboard – hilft bei Fehlern.");
            readonly TButton addImg = new TButton("Bild hinzufügen", ButtonKind.Secondary) { FontSize = 13, Icon = Icons.Image };
            readonly TButton shot = new TButton("Screenshot von Corenook", ButtonKind.Secondary) { FontSize = 13, Icon = Icons.Plus };
            readonly TButton send = new TButton("Feedback senden") { FontSize = 14.5f, Icon = Icons.Chat };
            readonly List<(string name, byte[] data, Image thumb)> images = new List<(string, byte[], Image)>();
            readonly List<RectangleF> removeRects = new List<RectangleF>();
            string status; bool statusError; bool sending;
            public FormCard() : base("Deine Nachricht")
            {
                Pad = 26;
                email.Text = Settings.Current.FeedbackEmail; name.Text = Settings.Current.FeedbackName;
                Controls.AddRange(new Control[] { cat, subject, message, name, email, sys, addImg, shot, send });
                addImg.Click += (s, e) => AddImage();
                shot.Click += (s, e) => Screenshot();
                send.Click += (s, e) => Send();
            }
            const float FieldH = 44;
            public int MeasureHeight(int width) => (int)S(26 * 2 + 30 + 34 + 46 + 76 + 76 + 200 + 26 + 76 + 70 + 120 + 60 + 40);
            float[] Ys()
            {
                float y = CardRect.Y + S(Pad) + HeaderHeight + S(8);
                var l = new List<float>();
                l.Add(y); y += S(46) + S(26);            // Kategorie
                l.Add(y); y += S(FieldH) + S(32);        // Betreff
                l.Add(y); y += S(200) + S(32);           // Nachricht
                l.Add(y); y += S(FieldH) + S(24);        // E-Mail
                l.Add(y); y += S(54) + S(14);            // Systeminfo
                l.Add(y); y += S(110) + S(18);           // Bilder
                l.Add(y);                                // Senden
                return l.ToArray();
            }
            protected override void OnLayout(LayoutEventArgs e)
            {
                base.OnLayout(e);
                var r = CardRect; float p = S(Pad); int x = (int)(r.X + p), w = (int)(r.Width - 2 * p);
                var y = Ys();
                cat.SetBounds(x, (int)y[0] + (int)S(4), Math.Min(w, cat.PreferredWidth() + (int)S(20)), (int)S(40));
                subject.SetBounds(x, (int)(y[1] + S(24)), w, (int)S(FieldH));
                message.SetBounds(x, (int)(y[2] + S(24)), w, (int)S(200));
                int half = (w - (int)S(16)) / 2;
                name.SetBounds(x, (int)(y[3] + S(24)), half, (int)S(FieldH));
                email.SetBounds(x + w - half, (int)(y[3] + S(24)), half, (int)S(FieldH));
                sys.SetBounds(x, (int)y[4] + (int)S(8), w, (int)S(50));
                int bw = addImg.PreferredWidth(); addImg.SetBounds(x + w - bw - shot.PreferredWidth() - (int)S(8), (int)y[5] - (int)S(6), bw, (int)S(36));
                shot.SetBounds(x + w - shot.PreferredWidth(), (int)y[5] - (int)S(6), shot.PreferredWidth(), (int)S(36));
                int sw = send.PreferredWidth() + (int)S(20);
                send.SetBounds(x + w - sw, (int)y[6], sw, (int)S(46));
            }
            protected override void Draw(Graphics g)
            {
                var r = CardRect; float p = S(Pad), x = r.X + p, w = r.Width - 2 * p;
                var y = Ys();
                var lf = Theme.Font(13.5f, true);
                Theme.DrawText(g, "Betreff", lf, Theme.Text, new RectangleF(x, y[1], w, S(20)));
                Theme.DrawText(g, "Nachricht", lf, Theme.Text, new RectangleF(x, y[2], w, S(20)));
                float hw = (w - S(16)) / 2;
                Theme.DrawText(g, "Name (freiwillig)", lf, Theme.Text, new RectangleF(x, y[3], hw, S(20)));
                Theme.DrawText(g, "E-Mail für Rückfragen (freiwillig)", lf, Theme.Text, new RectangleF(x + w - hw, y[3], hw, S(20)));
                Theme.DrawText(g, "Bilder (" + images.Count + " von " + Online.FeedbackForm.MaxImages + ")", lf, Theme.Text, new RectangleF(x, y[5], w, S(24)));
                removeRects.Clear();
                float tx = x, ty = y[5] + S(36), th = S(80);
                if (images.Count == 0)
                {
                    var er = new RectangleF(x, ty, w, th);
                    using (var pen = new Pen(Theme.BorderStrong, S(1.2f)) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dash }) using (var path = Theme.Round(er, S(12))) g.DrawPath(pen, path);
                    Theme.DrawText(g, "Füge Screenshots hinzu, damit wir das Problem besser verstehen (PNG oder JPG, max. 8 MB pro Bild)", Theme.Font(13), Theme.Text3, er, StringAlignment.Center);
                }
                foreach (var im in images)
                {
                    float tw = th * Math.Min(2f, Math.Max(0.6f, im.thumb.Width / (float)Math.Max(1, im.thumb.Height)));
                    var ir = new RectangleF(tx, ty, tw, th);
                    var clip = g.Clip; using (var path = Theme.Round(ir, S(10))) { g.SetClip(path); g.DrawImage(im.thumb, ir); g.Clip = clip; }
                    Theme.StrokeRound(g, ir, S(10), Theme.Border);
                    var xr = new RectangleF(ir.Right - S(26), ir.Y + S(4), S(22), S(22));
                    using (var b = new SolidBrush(Color.FromArgb(190, 10, 16, 28))) g.FillEllipse(b, xr);
                    Icons.Close(g, RectangleF.Inflate(xr, -S(3), -S(3)), Color.White, 1.6f);
                    removeRects.Add(xr);
                    tx += tw + S(10);
                }
                if (!string.IsNullOrEmpty(status))
                    Theme.Wrap(g, status, Theme.Font(13.5f, statusError), statusError ? Theme.CriticalText : Theme.Text2, new RectangleF(x, y[6] + S(12), w - send.Width - S(20), S(44)));
            }
            protected override void OnMouseClick(MouseEventArgs e)
            {
                base.OnMouseClick(e);
                int i = removeRects.FindIndex(rr => rr.Contains(e.Location));
                if (i >= 0) { images[i].thumb.Dispose(); images.RemoveAt(i); Invalidate(); }
            }
            protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); Cursor = removeRects.Any(rr => rr.Contains(e.Location)) ? Cursors.Hand : Cursors.Default; }

            bool AddBytes(string name, byte[] data)
            {
                if (images.Count >= Online.FeedbackForm.MaxImages) { SetStatus("Maximal " + Online.FeedbackForm.MaxImages + " Bilder.", true); return false; }
                if (data.Length > Online.FeedbackForm.MaxImageBytes) { SetStatus(Path.GetFileName(name) + " ist größer als 8 MB.", true); return false; }
                try
                {
                    using (var ms = new MemoryStream(data)) using (var img = Image.FromStream(ms))
                    {
                        float k = S(80) * 2 / img.Height; var t = new Bitmap(img, Math.Max(1, (int)(img.Width * k)), Math.Max(1, (int)(img.Height * k)));
                        images.Add((name, data, t));
                    }
                    SetStatus(null, false); return true;
                }
                catch { SetStatus(Path.GetFileName(name) + " ist kein gültiges Bild.", true); return false; }
            }
            void AddImage()
            {
                using (var d = new OpenFileDialog { Filter = "Bilder|*.png;*.jpg;*.jpeg;*.gif;*.webp", Multiselect = true, Title = "Bilder für dein Feedback" })
                {
                    if (d.ShowDialog(App.Main) != DialogResult.OK) return;
                    foreach (var f in d.FileNames) { try { if (!AddBytes(f, File.ReadAllBytes(f))) break; } catch (Exception ex) { SetStatus(ex.Message, true); } }
                    Invalidate();
                }
            }
            void Screenshot()
            {
                var f = App.Main;
                using (var bmp = new Bitmap(f.Width, f.Height))
                {
                    f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height));
                    using (var ms = new MemoryStream()) { bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png); AddBytes("corenook-screenshot.png", ms.ToArray()); }
                }
                Invalidate();
            }
            void SetStatus(string s, bool err) { status = s; statusError = err; Invalidate(); }

            async void Send()
            {
                if (sending) return;
                subject.Error = string.IsNullOrWhiteSpace(subject.Text); message.Error = string.IsNullOrWhiteSpace(message.Text) || message.Text.Trim().Length < 5;
                var mail = email.Text.Trim(); email.Error = mail.Length > 0 && !System.Text.RegularExpressions.Regex.IsMatch(mail, @"^[^@\s]+@[^@\s]+\.[^@\s]+$");
                subject.Invalidate(); message.Invalidate(); email.Invalidate();
                if (subject.Error || message.Error) { SetStatus("Bitte Betreff und Nachricht ausfüllen.", true); return; }
                if (email.Error) { SetStatus("Die E-Mail-Adresse sieht nicht richtig aus.", true); return; }
                if (!Online.Server.Configured && !Online.Server.DemoServer) { SetStatus("Es ist noch kein Feedback-Server eingerichtet.", true); return; }
                var form = new Online.FeedbackForm { Category = cat.Items[cat.Selected], Subject = subject.Text.Trim(), Message = message.Text.Trim(), Email = mail, Name = name.Text.Trim(), IncludeSystem = sys.Checked };
                foreach (var im in images) form.Images.Add((im.name, im.data));
                sending = true; send.Enabled = false; send.Text = "Wird gesendet …"; SetStatus("Wird gesendet …", false); PerformLayout();
                try
                {
                    await Online.Feedback.SendAsync(form, CancellationToken.None);
                    Settings.Current.FeedbackEmail = mail; Settings.Current.FeedbackName = name.Text.Trim(); Settings.Current.Save();
                    subject.Text = ""; message.Text = "";
                    foreach (var im in images) im.thumb.Dispose(); images.Clear();
                    SetStatus("Danke! Dein Feedback ist angekommen." + (Online.Server.DemoServer ? " (Demo – es wurde nichts gesendet)" : ""), false);
                }
                catch (Exception ex) { Log.Write("Feedback: " + ex); SetStatus("Senden fehlgeschlagen: " + ex.Message, true); }
                finally { sending = false; send.Enabled = true; send.Text = "Feedback senden"; PerformLayout(); }
            }
        }
    }
}

namespace Corenook.UI.Pages
{
    // ======================= Netzwerk =======================
    public class NetworkPage : StackPage
    {
        readonly ActionCard scan = new ActionCard { Heading = "Netzwerk scannen", Icon = Icons.Sensors };
        readonly ListCard list = new ListCard("Gefundene Geräte") { RowH = 64, ValueWidth = 150, Visible = false };
        readonly TButton start, stop;
        ChipGroup iface;
        readonly TCheck ports = new TCheck("Dienste prüfen (Web, Freigaben, Remotedesktop, Drucker …)", true);
        readonly TCheck hideVirtual = new TCheck("Virtuelle Adapter ausblenden (VMware, VirtualBox, Hyper-V, VPN …)", Settings.Current.NetHideVirtual);
        List<SystemTools.NetInterface> nets, allNets;
        readonly List<SystemTools.NetDevice> devices = new List<SystemTools.NetDevice>();
        System.Threading.CancellationTokenSource cts;

        readonly SpeedCard speed = new SpeedCard();
        readonly ListCard speedHist = new ListCard("Frühere Speedtests") { RowH = 50, ValueWidth = 420 };

        readonly DnsSection dns; readonly WifiSection wifi; readonly UsageSection usage; readonly UpnpSection upnp;
        public NetworkPage() : base("Netzwerk", "Speedtest, Geräte im Heimnetz, DNS-Server und WLAN-Passwörter")
        {
            Body.Add(speed); Body.Add(speedHist);
            speed.Done += FillHist; FillHist();
            allNets = SystemTools.NetScan.Interfaces();
            start = scan.AddButton("Scan starten", ButtonKind.Primary, Icons.Refresh);
            stop = scan.AddButton("Abbrechen", ButtonKind.Secondary); stop.Visible = false;
            bool anyVirtual = allNets.Any(n => n.Virtual);
            if (anyVirtual) scan.SetExtra(new CheckStack(ports, hideVirtual), 60); else scan.SetExtra(ports, 26);
            hideVirtual.CheckedChanged += on => { Settings.Current.NetHideVirtual = on; Settings.Current.Save(); BuildIfaces(); Relayout(); };
            BuildIfaces();
            Body.Add(scan); Body.Add(list);
            dns = new DnsSection(Relayout); wifi = new WifiSection(Relayout); usage = new UsageSection(Relayout); upnp = new UpnpSection(Relayout);
            if (AppInfo.IsWindows || App.Hub.IsDemo) { Body.Add(dns.Head); Body.Add(dns.List); Body.Add(usage.Head); Body.Add(usage.List); Body.Add(upnp.Head); Body.Add(upnp.List); Body.Add(wifi.Head); Body.Add(wifi.List); } // DNS-Wechsel und WLAN-Passwörter nur unter Windows
            start.Click += (s, e) => Scan();
            stop.Click += (s, e) => cts?.Cancel();
        }

        /// <summary>Adapter-Auswahl neu aufbauen (virtuelle Adapter je nach Einstellung ausblenden).</summary>
        void BuildIfaces()
        {
            nets = allNets.Where(n => !n.Virtual || !hideVirtual.Checked).ToList();
            if (nets.Count == 0 && allNets.Count > 0) nets = allNets.ToList();   // nur virtuelle vorhanden: trotzdem anzeigen
            if (iface != null) { Body.Controls.Remove(iface); iface.Dispose(); iface = null; Body.TopBar = null; }
            iface = new ChipGroup(nets.Count == 0 ? new[] { "Kein Netzwerk" } : nets.Select(n => n.Name.Length > 34 ? n.Name.Substring(0, 33) + "…" : n.Name).Take(5).ToArray());
            if (nets.Count > 1) { Body.SetTopBar(iface); iface.SelectedChanged += i => { if (i < nets.Count) { scan.Text2 = Describe(nets[i]); scan.Refresh2(); } }; }
            scan.Text2 = nets.Count == 0 ? "Kein aktives Netzwerk gefunden." : Describe(nets[0]);
            scan.Refresh2();
            start.Enabled = nets.Count > 0;
        }

        /// <summary>Zwei Häkchen untereinander.</summary>
        class CheckStack : TControl
        {
            readonly TCheck a, b;
            public CheckStack(TCheck a, TCheck b) { this.a = a; this.b = b; Controls.Add(a); Controls.Add(b); }
            protected override void OnLayout(LayoutEventArgs e) { base.OnLayout(e); int h = (int)S(26); a.SetBounds(0, 0, Width, h); b.SetBounds(0, h + (int)S(6), Width, h); }
        }

        void FillHist()
        {
            var h = SystemTools.SpeedTest.History().Take(App.Advanced ? 10 : 4).ToList();
            speedHist.Visible = h.Count > 0 && App.Advanced;
            speedHist.SetRows(h.Select(r => new ListRow { Title = Fmt.Date(r.Time) + " Uhr", Value = "↓ " + r.DownMbps.ToString("0", AppInfo.De) + " Mbit/s   ↑ " + r.UpMbps.ToString("0", AppInfo.De) + " Mbit/s   Ping " + r.PingMs.ToString("0", AppInfo.De) + " ms" }));
            Relayout();
        }

        /// <summary>Speedtest mit großer Live-Anzeige.</summary>
        class SpeedCard : Card, IFlow
        {
            public event Action Done;
            readonly TButton go = new TButton("Speedtest starten") { FontSize = 14.5f, Icon = Icons.Play, Radius = 12 };
            string phase = ""; double live = double.NaN, prog;
            SystemTools.SpeedResult last; string error; bool running;
            System.Threading.CancellationTokenSource cts;
            public SpeedCard() : base("Internet-Speedtest", "Misst Ping, Download und Upload über die Server von Cloudflare") { Pad = 22; Controls.Add(go); go.Click += (s, e) => Run(); }
            public int MeasureHeight(int width) => (int)S(290);
            protected override void OnLayout(LayoutEventArgs e) { base.OnLayout(e); var c = Content; int w = go.PreferredWidth() + (int)S(24); go.SetBounds((int)(c.Right - w), (int)(c.Bottom - S(46)), w, (int)S(46)); }
            async void Run()
            {
                if (running) { cts?.Cancel(); return; }
                running = true; error = null; last = new SystemTools.SpeedResult(); cts = new System.Threading.CancellationTokenSource();
                go.Text = "Abbrechen"; go.Kind = ButtonKind.Secondary; go.Icon = Icons.Stop; PerformLayout();
                try
                {
                    last = await SystemTools.SpeedTest.RunAsync((ph, v, p) => BeginInvoke(new Action(() =>
                    {
                        phase = ph; live = v; prog = p;
                        if (ph == "ping") last.PingMs = v; else if (ph == "down") last.DownMbps = v; else last.UpMbps = v;
                        Invalidate();
                    })), cts.Token);
                    Done?.Invoke();
                }
                catch (OperationCanceledException) { error = "Abgebrochen."; }
                catch (Exception ex) { Log.Write("Speedtest: " + ex); error = "Fehlgeschlagen: " + (ex.InnerException?.Message ?? ex.Message); }
                running = false; phase = ""; go.Text = "Erneut testen"; go.Kind = ButtonKind.Primary; go.Icon = Icons.Refresh; PerformLayout(); Invalidate();
            }
            static string Verdict(SystemTools.SpeedResult r)
            {
                if (r == null || double.IsNaN(r.DownMbps)) return "";
                var d = r.DownMbps;
                string a = d >= 250 ? "Sehr schnell – 4K-Streams auf mehreren Geräten und große Spiele-Downloads sind kein Problem." :
                           d >= 100 ? "Schnell – reicht für 4K-Streaming, Online-Spiele und Homeoffice gleichzeitig." :
                           d >= 50 ? "Gut – für Streaming und Videocalls ausreichend, große Downloads dauern etwas." :
                           d >= 16 ? "Eher langsam – HD-Streaming geht, mehrere Nutzer gleichzeitig wird knapp." : "Langsam – Streaming und große Downloads werden schwierig.";
                if (!double.IsNaN(r.PingMs)) a += r.PingMs <= 25 ? " Der Ping ist top für Online-Spiele." : r.PingMs <= 50 ? " Der Ping ist ok für Online-Spiele." : " Der hohe Ping kann in Online-Spielen stören (WLAN? Kabel probieren).";
                return a;
            }
            protected override void Draw(Graphics g)
            {
                var c = Content; float y = c.Y + S(8);
                float w = (c.Width - S(24)) / 3;
                (string label, string unit, double v, string key)[] cells =
                {
                    ("PING", "ms", last?.PingMs ?? double.NaN, "ping"), ("DOWNLOAD", "Mbit/s", last?.DownMbps ?? double.NaN, "down"), ("UPLOAD", "Mbit/s", last?.UpMbps ?? double.NaN, "up"),
                };
                for (int i = 0; i < 3; i++)
                {
                    var r = new RectangleF(c.X + i * (w + S(12)), y, w, S(108));
                    bool act = running && phase == cells[i].key;
                    Theme.FillRound(g, r, S(14), act ? Theme.AccentSoft : Theme.Surface2);
                    Theme.DrawText(g, cells[i].label, Theme.Font(12, true), act ? Theme.AccentText : Theme.Text3, new RectangleF(r.X + S(16), r.Y + S(12), r.Width, S(18)));
                    string val = double.IsNaN(cells[i].v) ? "–" : cells[i].v >= 100 || cells[i].key == "ping" ? cells[i].v.ToString("0", AppInfo.De) : cells[i].v.ToString("0.0", AppInfo.De);
                    var vf = Theme.Font(34, true); var vs = Theme.Measure(g, val, vf);
                    Theme.DrawText(g, val, vf, Theme.Text, r.X + S(16), r.Y + S(34));
                    Theme.DrawText(g, cells[i].unit, Theme.Font(13), Theme.Text2, r.X + S(22) + vs.Width, r.Y + S(52));
                    if (cells[i].key == "ping" && last != null && !double.IsNaN(last.JitterMs)) Theme.DrawText(g, "Schwankung " + last.JitterMs.ToString("0.0", AppInfo.De) + " ms", Theme.Font(11.5f), Theme.Text3, r.X + S(16), r.Y + S(82));
                    if (act)
                    {
                        var pr = new RectangleF(r.X + S(16), r.Bottom - S(14), r.Width - S(32), S(5));
                        Theme.FillRound(g, pr, S(2.5f), Theme.Surface3);
                        using (var b = Theme.AccentBrush(pr)) using (var p = Theme.Round(new RectangleF(pr.X, pr.Y, Math.Max(S(5), pr.Width * (float)prog), pr.Height), S(2.5f))) g.FillPath(b, p);
                    }
                }
                string txt = error ?? (running ? (phase == "ping" ? "Ping wird gemessen …" : phase == "down" ? "Download wird gemessen …" : phase == "up" ? "Upload wird gemessen …" : "Verbinde …") : Verdict(last));
                if (string.IsNullOrEmpty(txt)) txt = "Dauert etwa 20 Sekunden und verbraucht je nach Leitung einige hundert MB. Für genaue Werte: andere Downloads pausieren, am besten per Kabel.";
                Theme.Wrap(g, txt, Theme.Font(13.5f), error != null ? Theme.CriticalText : Theme.Text2, new RectangleF(c.X, y + S(122), c.Width - go.Width - S(24), S(60)));
            }
        }

        static string Describe(SystemTools.NetInterface n) =>
            "Netzwerk „" + n.Name + "“ · deine Adresse " + n.Address + " · Router " + (n.Gateway?.ToString() ?? "–") + "\nCorenook prüft " + n.HostCount + " Adressen (" + n.Range + ") und zeigt jedes Gerät mit Name, Hersteller und Diensten.";

        static string Svc(int p) => SystemTools.NetScan.KnownPorts.FirstOrDefault(k => k.port == p).name ?? p.ToString();

        int scanGen;
        async void Scan()
        {
            var ni = nets[Math.Min(iface.Selected, nets.Count - 1)];
            devices.Clear(); list.Visible = true; Fill();
            cts = new System.Threading.CancellationTokenSource();
            start.Visible = false; stop.Visible = true; ports.Enabled = false;
            scan.Progress.Visible = true; scan.Progress.Value = 0; scan.ProgressText = "Suche läuft …"; scan.Refresh2();
            var last = DateTime.MinValue;
            int gen = ++scanGen;
            try
            {
                var res = await SystemTools.NetScan.ScanAsync(ni, ports.Checked, (p, d) => BeginInvoke(new Action(() =>
                {
                    if (gen != scanGen || cts == null || cts.IsCancellationRequested && d == null) return;
                    scan.Progress.Value = (float)p;
                    if (d != null) { devices.Add(d); }
                    scan.ProgressText = (int)(p * 100) + " % · " + devices.Count + " Geräte gefunden";
                    if (d != null || (DateTime.Now - last).TotalMilliseconds > 300) { last = DateTime.Now; if (d != null) Fill(); else scan.Invalidate(); }
                })), cts.Token);
                devices.Clear(); devices.AddRange(res);
                scan.Heading = res.Count + " Geräte im Netzwerk";
            }
            catch (OperationCanceledException) { scan.Heading = "Scan abgebrochen"; }
            catch (Exception ex) { Log.Write("Netzwerkscan: " + ex); scan.Heading = "Scan fehlgeschlagen: " + ex.Message; }
            finally
            {
                scanGen++; // späte Rückmeldungen ignorieren
                start.Visible = true; start.Text = "Erneut scannen"; stop.Visible = false; ports.Enabled = true;
                scan.Progress.Visible = false; scan.ProgressText = null; Fill();
            }
        }

        void Fill()
        {
            try { FillCore(); } catch (Exception ex) { Log.Write("Geräteliste: " + ex); }
        }
        void FillCore()
        {
            list.Subtitle = devices.Count + " Geräte · Doppelte Hersteller-Namen sind normal (z. B. Router und Repeater)";
            list.EmptyText = "Noch keine Geräte gefunden …";
            list.SetRows(devices.OrderBy(d => d.SortKey).Select(d =>
            {
                var r = new ListRow
                {
                    Icon = d.IsGateway ? (Action<Graphics, RectangleF, Color>)Icons.Sensors : d.IsSelf ? Icons.Chip : Icons.Network,
                    IconColor = d.IsGateway ? Theme.SeriesBoard : d.IsSelf ? Theme.Accent : Theme.SeriesDisk,
                    Title = (string.IsNullOrEmpty(d.Name) ? (string.IsNullOrEmpty(d.Vendor) ? "Unbekanntes Gerät" : d.Vendor) : d.Name) + (d.IsGateway ? "  · Router" : ""),
                    Sub = string.Join("  ·  ", new[] { d.Ip.ToString(), App.Advanced ? d.Mac : null, d.Vendor, d.Ports.Count > 0 ? string.Join(", ", d.Ports.Select(Svc)) : null }.Where(x => !string.IsNullOrEmpty(x))),
                    Value = d.IsSelf ? "" : d.PingMs >= 0 ? d.PingMs + " ms" : "antwortet nicht auf Ping", ValueSub = d.IsSelf ? "" : "Antwortzeit",
                };
                var ip = d.Ip.ToString();
                if (d.Ports.Contains(80) || d.Ports.Contains(443) || d.Ports.Contains(8080) || d.Ports.Contains(5000))
                {
                    var b = new TButton("Öffnen", ButtonKind.Ghost) { FontSize = 12.5f, Icon = Icons.External };
                    string url = d.Ports.Contains(443) ? "https://" + ip : d.Ports.Contains(80) ? "http://" + ip : d.Ports.Contains(5000) ? "http://" + ip + ":5000" : "http://" + ip + ":8080";
                    b.Click += (s, e) => Ui.Open(url); r.Right.Add(b);
                }
                if (d.Ports.Contains(445) && !d.IsSelf) { var b = new TButton("Freigaben", ButtonKind.Ghost) { FontSize = 12.5f, Icon = Icons.Folder }; b.Click += (s, e) => Ui.Open("\\\\" + ip); r.Right.Add(b); }
                if (d.Ports.Contains(3389) && !d.IsSelf) { var b = new TButton("RDP", ButtonKind.Ghost) { FontSize = 12.5f }; b.Click += (s, e) => { try { System.Diagnostics.Process.Start("mstsc", "/v:" + ip); } catch { } }; r.Right.Add(b); }
                return r;
            }));
            Relayout();
        }
    }
}

namespace Corenook.UI.Pages
{
    // ======================= Fehlerprotokoll =======================
    public class LogsPage : StackPage
    {
        readonly ChipGroup range = new ChipGroup("24 Stunden", "7 Tage", "30 Tage");
        readonly ChipGroup level = new ChipGroup("Nur Fehler", "Fehler + Warnungen");
        readonly ActionCard summary = new ActionCard { Heading = "Windows-Protokolle durchsuchen", Icon = Icons.Warning };
        readonly ListCard list = new ListCard("Gefundene Probleme", "Gleiche Meldungen sind zusammengefasst · Klick zeigt Erklärung und Lösung") { RowH = 66, ValueWidth = 130, Visible = false };
        readonly ActionCard detail = new ActionCard { Visible = false, Icon = Icons.Bulb };
        readonly TButton web, closeDetail;
        readonly TTextBox search = new TTextBox { Placeholder = "Suchen (z. B. Treiber, 41, Kernel-Power) …" };
        List<SystemTools.LogGroup> groups = new List<SystemTools.LogGroup>();
        SystemTools.LogGroup selected;
        bool busy, loaded, again;

        public LogsPage() : base("Fehlerprotokoll", "Findet Fehler in den Windows-Ereignisprotokollen und erklärt, was zu tun ist")
        {
            range.Selected = Settings.Current.LogsRange; level.Selected = 0;
            summary.Text2 = "Corenook liest die Protokolle „System“ und „Anwendung“, fasst gleiche Meldungen zusammen und sortiert nach Wichtigkeit. Bekannte Fehler werden in einfachen Worten erklärt – mit Tipps zur Lösung.";
            var row = new HRow(); row.MinCellWidth = 10;
            var controls = new FilterRow(range, level, search);
            summary.SetExtra(controls, 42);
            var scan = summary.AddButton("Protokolle durchsuchen", ButtonKind.Primary, Icons.Refresh);
            scan.Click += (s, e) => Load();
            range.SelectedChanged += i => { Settings.Current.LogsRange = i; Settings.Current.Save(); if (loaded) Load(); };
            level.SelectedChanged += i => { if (loaded) Load(); };
            search.Box.TextChanged += (s, e) => Fill();
            web = detail.AddButton("Im Internet suchen", ButtonKind.Secondary, Icons.External);
            closeDetail = detail.AddButton("Schließen", ButtonKind.Ghost);
            web.Click += (s, e) => { if (selected != null) Ui.Open(SystemTools.EventLogs.SearchUrl(selected)); };
            closeDetail.Click += (s, e) => { detail.Visible = false; selected = null; Relayout(); };
            Body.Add(summary); Body.Add(detail); Body.Add(list);
        }

        class FilterRow : TControl
        {
            readonly ChipGroup a, b; readonly TTextBox t;
            public FilterRow(ChipGroup a, ChipGroup b, TTextBox t) { this.a = a; this.b = b; this.t = t; Controls.AddRange(new Control[] { a, b, t }); }
            protected override void OnLayout(LayoutEventArgs e)
            {
                base.OnLayout(e);
                int x = 0, h = (int)S(40);
                int wa = a.PreferredWidth(); a.SetBounds(x, 0, wa, h); x += wa + (int)S(10);
                int wb = b.PreferredWidth(); b.SetBounds(x, 0, wb, h); x += wb + (int)S(10);
                t.SetBounds(x, 0, Math.Max((int)S(120), Width - x), h);
            }
        }

        public override void OnShown() { base.OnShown(); if (!loaded && !busy) Load(); }

        async void Load()
        {
            if (busy) { again = true; return; }   // Auswahl während des Lesens geändert: danach erneut lesen
            busy = true; again = false; loaded = true; selected = null; detail.Visible = false;
            summary.Progress.Visible = true; summary.Progress.Value = -1; summary.ProgressText = "Protokolle werden gelesen …"; summary.Refresh2();
            int days = range.Selected == 0 ? 1 : range.Selected == 1 ? 7 : 30; bool warn = level.Selected == 1;
            try
            {
                groups = await Task.Run(() => SystemTools.EventLogs.Read(days, warn, p => { }));
                int crit = groups.Where(g => g.Level == SystemTools.LogLevel.Critical || (g.Kb?.Severity ?? 0) >= 3).Sum(g => g.Count);
                int known = groups.Count(g => g.Kb != null);
                summary.Heading = groups.Count == 0 ? "Keine Fehler gefunden" : crit > 0 ? crit + (crit == 1 ? " ernster Vorfall" : " ernste Vorfälle") + " · " + groups.Count + " verschiedene Meldungen" : groups.Count + " verschiedene Meldungen, nichts Ernstes";
                summary.Icon = crit > 0 ? (Action<Graphics, RectangleF, Color>)Icons.Warning : Icons.Ok;
                summary.IconColor = crit > 0 ? Theme.Critical : Color.Empty;
                string period = days == 1 ? "in den letzten 24 Stunden" : "in den letzten " + days + " Tagen";
                summary.Text2 = groups.Count == 0 ? (Core.Lang.En ? "Windows has logged no errors " + Core.Lang.Tr(period) + "." : "Windows hat " + period + " keine Fehler protokolliert.") : "Zeitraum: " + period + ". " +
                    known + " davon kennt Corenook und erklärt sie. Viele Meldungen (z. B. DCOM 10016) sind normal und kein Grund zur Sorge – wichtig sind die oben einsortierten." + (!Native.IsAdmin() && !SystemTools.EventLogs.Demo ? "\nOhne Administratorrechte fehlen eventuell einige Einträge." : "");
            }
            catch (Exception ex) { summary.Heading = "Protokolle nicht lesbar"; summary.Text2 = ex.Message; }
            busy = false; summary.Progress.Visible = false; summary.ProgressText = null;
            if (again && !IsDisposed) { Load(); return; }
            Fill();
        }

        static string LevelText(SystemTools.LogGroup g) => g.Kb != null ? (g.Kb.Severity >= 3 ? "Ernst" : g.Kb.Severity == 2 ? "Mittel" : g.Kb.Severity == 1 ? "Gering" : "Harmlos") : g.Level == SystemTools.LogLevel.Critical ? "Kritisch" : g.Level == SystemTools.LogLevel.Error ? "Fehler" : "Warnung";
        static Color LevelColor(SystemTools.LogGroup g)
        {
            int sev = g.Kb?.Severity ?? (g.Level == SystemTools.LogLevel.Critical ? 3 : g.Level == SystemTools.LogLevel.Error ? 2 : 1);
            return sev >= 3 ? Theme.Critical : sev == 2 ? Theme.Serious : sev == 1 ? Theme.Warn : Theme.Good;
        }

        void Fill()
        {
            var q = search.Text.Trim();
            var vis = groups.Where(g => q.Length == 0 || (g.Source + " " + g.EventId + " " + g.Sample + " " + g.Kb?.Title).IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            if (!App.Advanced) vis = vis.Where(g => (g.Kb?.Severity ?? 2) >= 1).ToList();
            list.Visible = groups.Count > 0;
            list.EmptyText = "Keine Treffer für „" + q + "“";
            list.SetRows(vis.Take(150).Select(g => new ListRow
            {
                Icon = (g.Kb?.Severity ?? 2) == 0 ? (Action<Graphics, RectangleF, Color>)Icons.Info : Icons.Warning, IconColor = LevelColor(g),
                Title = g.Kb?.Title ?? (g.Source + " · Ereignis " + g.EventId),
                Sub = (g.Kb != null ? g.Source + " " + g.EventId + " · " : "") + FirstLine(g.Sample),
                Badge = LevelText(g), BadgeColor = LevelColor(g),
                Value = g.Count + "×", ValueSub = "zuletzt " + (g.Last.Date == DateTime.Today ? g.Last.ToString("HH:mm") : g.Last.ToString("dd.MM. HH:mm")),
                Click = () => Show(g),
            }));
            Relayout();
        }
        static string FirstLine(string s) { var i = s.IndexOf('\n'); s = i > 0 ? s.Substring(0, i) : s; return s.Length > 160 ? s.Substring(0, 160) + "…" : s; }

        void Show(SystemTools.LogGroup g)
        {
            selected = g;
            detail.Heading = g.Kb?.Title ?? (g.Source + " · Ereignis " + g.EventId);
            detail.IconColor = LevelColor(g);
            var sb = new System.Text.StringBuilder();
            sb.Append(g.Count + "× im Zeitraum · zuerst " + Fmt.Date(g.First) + " · zuletzt " + Fmt.Date(g.Last) + " · " + g.Source + ", Ereignis " + g.EventId + "\n\n");
            if (g.Kb != null)
            {
                sb.Append("Was bedeutet das?\n" + g.Kb.Explain + "\n\nSo kannst du es beheben:\n");
                foreach (var l in g.Kb.Fix.Split('\n')) sb.Append("• " + l + "\n");
            }
            else sb.Append("Diese Meldung kennt Corenook nicht. Sie stammt von „" + g.Source + "“. Einzelne Fehler von Programmen sind meist harmlos – häufen sie sich, das Programm aktualisieren oder neu installieren. Eine Websuche nach Quelle und Ereignis-ID hilft meist schnell weiter.\n");
            if (App.Advanced && !string.IsNullOrEmpty(g.Sample)) sb.Append("\nOriginalmeldung:\n" + (g.Sample.Length > 600 ? g.Sample.Substring(0, 600) + " …" : g.Sample));
            detail.Text2 = sb.ToString().TrimEnd();
            detail.Visible = true;
            Relayout();
            Host.ScrollTo(Math.Max(0, detail.Top - (int)S(10)));
        }
    }
}
