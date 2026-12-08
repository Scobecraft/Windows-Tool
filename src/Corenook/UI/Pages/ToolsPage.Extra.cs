using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Corenook.Core;
using Corenook.Tools;

namespace Corenook.UI.Pages
{
    /// <summary>Werkzeuge, Teil 2: Standby-Detektiv und PC-verkaufen-Assistent.</summary>
    public partial class ToolsPage
    {
        // ---- Standby ----
        ActionCard sHead; ListCard sWakes, sBlock, sDevices, sDrain; bool sLoaded, sBusy;
        // ---- PC verkaufen ----
        ActionCard vHead; ListCard vSteps, vData, vAccounts; bool vLoaded;
        readonly HashSet<string> vDone = new HashSet<string>();

        static bool HasBattery => AppInfo.Fake || SystemInformation.PowerStatus.BatteryChargeStatus != BatteryChargeStatus.NoSystemBattery;

        void ShowExtraTabs()
        {
            if (sHead == null) return;
            bool s = tab == 3, c = tab == 4, v = tab == 5;
            cHead.Visible = cList.Visible = c;
            if (c && !cLoaded) { cLoaded = true; LoadMenu(); }
            sHead.Visible = sWakes.Visible = sBlock.Visible = sDevices.Visible = s;
            sDrain.Visible = s && HasBattery;
            vHead.Visible = vSteps.Visible = vData.Visible = vAccounts.Visible = v;
            if (s && !sLoaded) { sLoaded = true; LoadStandby(); }
            if (v && !vLoaded) { vLoaded = true; LoadSell(); }
        }

        // ================= Standby-Detektiv =================
        void BuildStandby()
        {
            sHead = new ActionCard { Heading = "Standby-Detektiv", Icon = Icons.Info };
            sHead.Text2 = "Warum wacht der PC nachts auf? Warum geht er nicht in den Standby? Corenook liest den Weck-Verlauf von Windows, zeigt was den Standby blockiert und welche Geräte den PC wecken dürfen.";
            sHead.AddButton("Erneut prüfen", ButtonKind.Secondary, Icons.Refresh).Click += (s, e) => LoadStandby();
            sHead.AddButton("Energieoptionen", ButtonKind.Secondary, Icons.External).Click += (s, e) => { if (!AppInfo.Fake) Shell.Start("ms-settings:powersleep"); };
            sWakes = new ListCard("Letzte Weckvorgänge", "Wann und wodurch der PC aus dem Standby aufgewacht ist (14 Tage)") { RowH = 58, ValueWidth = 150, EmptyText = "Wird gelesen …" };
            sBlock = new ListCard("Was den Standby gerade verhindert") { RowH = 58, ValueWidth = 10, EmptyText = "Wird gelesen …", AlignRight = false };
            sDevices = new ListCard("Darf den PC wecken", "Geräte und Weck-Timer – ein Klick verbietet das Wecken, rückgängig jederzeit") { RowH = 58, ValueWidth = 10, EmptyText = "Wird gelesen …", AlignRight = false };
            sDrain = new ListCard("Akkuverlust im Standby", "Wie viel Akku pro Standby-Phase verloren ging (laut Windows-Akkubericht)") { RowH = 58, ValueWidth = 160, EmptyText = "Wird gelesen …" };
            Body.Add(sHead); Body.Add(sWakes); Body.Add(sBlock); Body.Add(sDevices); Body.Add(sDrain);
        }

        async void LoadStandby()
        {
            if (sBusy) return; sBusy = true;
            sHead.Progress.Visible = true; sHead.Progress.Value = -1; sHead.ProgressText = "Weck-Verlauf und Energieeinstellungen werden gelesen …"; sHead.Refresh2(); Relayout();
            List<WakeEvent> wakes = null; List<StandbyBlocker> blocks = null; List<string> devs = null, timers = null, disabled = null; int timersOn = -1; List<SleepDrain> drain = null;
            await Task.Run(() =>
            {
                try { wakes = Standby.History(); } catch (Exception ex) { Log.Write("Weck-Verlauf: " + ex.Message); }
                try { blocks = Standby.Requests(); } catch (Exception ex) { Log.Write("powercfg requests: " + ex.Message); }
                try { devs = Standby.WakeDevices(); disabled = Standby.DisabledByCorenook(); } catch (Exception ex) { Log.Write("Weckgeräte: " + ex.Message); }
                try { timers = Standby.WakeTimers(); timersOn = Standby.TimersAllowed(); } catch (Exception ex) { Log.Write("Weck-Timer: " + ex.Message); }
                if (HasBattery) try { drain = Standby.Drain(); } catch (Exception ex) { Log.Write("Akkubericht: " + ex.Message); }
            });
            sBusy = false; sHead.Progress.Visible = false; sHead.ProgressText = null;

            wakes = wakes ?? new List<WakeEvent>();
            sWakes.EmptyText = "Keine Weckvorgänge in den letzten 14 Tagen";
            sWakes.SetRows(wakes.Take(12).Select(w =>
            {
                bool night = w.Woke.Hour >= 0 && w.Woke.Hour < 6;
                return new ListRow
                {
                    Icon = night ? Icons.Warning : Icons.Info, IconColor = night ? Theme.Warn : Theme.Accent,
                    Title = w.Source, Sub = (w.Slept != DateTime.MinValue ? "Schlief " + Dauer(w.Woke - w.Slept) : "") + (night ? " · mitten in der Nacht" : ""),
                    Value = w.Woke.ToString("ddd, dd.MM.", AppInfo.De), ValueSub = w.Woke.ToString("HH:mm", AppInfo.De) + " Uhr",
                };
            }));

            blocks = blocks ?? new List<StandbyBlocker>();
            sBlock.EmptyText = "Nichts – der PC kann jederzeit in den Standby gehen.";
            sBlock.SetRows(blocks.Select(b => new ListRow { Icon = Icons.Warning, IconColor = Theme.Warn, Title = b.Who, Sub = b.Kind + (string.IsNullOrEmpty(b.Reason) ? "" : " · " + b.Reason) }));

            var rows = new List<ListRow>();
            if (timersOn >= 0)
            {
                var r = new ListRow
                {
                    Icon = Icons.Clock, IconColor = timersOn == 0 ? Theme.Good : Theme.Warn,
                    Title = timersOn == 0 ? "Weck-Timer sind verboten" : "Weck-Timer sind erlaubt",
                    Sub = timersOn == 0 ? "Geplante Aufgaben (z. B. Updates) wecken den PC nicht mehr." : (timers != null && timers.Count > 0 ? "Aktiv: " + string.Join(", ", timers.Take(2)) : "Geplante Aufgaben (z. B. Windows Update) dürfen den PC wecken."),
                };
                bool on = timersOn != 0;
                r.Right.Add(Ui2.Btn(on ? "Verbieten" : "Erlauben", async () =>
                {
                    var err = await Task.Run(() => Standby.SetTimersAllowed(!on));
                    if (err != null) TDialog.Ask(App.Main, "Weck-Timer", err, "OK", null);
                    LoadStandby();
                }, on ? ButtonKind.Primary : ButtonKind.Secondary));
                rows.Add(r);
            }
            foreach (var d in devs ?? new List<string>())
            {
                var dd = d; bool input = Has(d, "Tastatur") || Has(d, "Keyboard") || Has(d, "Maus") || Has(d, "Mouse");
                var r = new ListRow { Icon = Icons.Chip, IconColor = Theme.Accent, Title = d, Sub = input ? "Tastatur/Maus – praktisch zum Aufwecken, aber empfindliche Mäuse wecken beim kleinsten Wackeln." : Has(d, "Ethernet") || Has(d, "Network") || Has(d, "Netzwerk") || Has(d, "GbE") || Has(d, "Wi-Fi") || Has(d, "WLAN") ? "Netzwerk – weckt oft ohne erkennbaren Grund." : "Darf den PC wecken." };
                r.Right.Add(Ui2.Btn("Verbieten", () => SetWake(dd, false), input ? ButtonKind.Secondary : ButtonKind.Primary));
                rows.Add(r);
            }
            foreach (var d in (disabled ?? new List<string>()).Where(x => devs == null || !devs.Contains(x)))
            {
                var dd = d;
                var r = new ListRow { Icon = Icons.Chip, IconColor = Theme.Text3, Title = d, Sub = "Wecken von Corenook verboten", Dim = true };
                r.Right.Add(Ui2.Btn("Wieder erlauben", () => SetWake(dd, true), ButtonKind.Secondary));
                rows.Add(r);
            }
            sDevices.EmptyText = "Kein Gerät darf den PC wecken.";
            sDevices.SetRows(rows);

            if (HasBattery)
            {
                drain = drain ?? new List<SleepDrain>();
                sDrain.EmptyText = "Keine Standby-Phasen im Akkubetrieb gefunden.";
                sDrain.SetRows(drain.Select(d =>
                {
                    bool bad = d.Duration.TotalHours >= 1 && d.PerHour > 1.5;
                    return new ListRow
                    {
                        Icon = bad ? Icons.Warning : Icons.Battery, IconColor = bad ? Theme.Warn : Theme.Good,
                        Title = "−" + d.Percent.ToString("0", AppInfo.De) + " % in " + Dauer(d.Duration),
                        Sub = d.PerHour.ToString("0.0", AppInfo.De) + " % pro Stunde" + (bad ? " – zu viel, normal sind unter 1 % pro Stunde" : " – in Ordnung"),
                        Value = d.Start.ToString("ddd, dd.MM.", AppInfo.De), ValueSub = "ab " + d.Start.ToString("HH:mm", AppInfo.De) + " Uhr",
                    };
                }));
                if (drain.Any(d => d.Duration.TotalHours >= 1 && d.PerHour > 1.5))
                    sDrain.Footer = "Tipp: Viele Laptops nutzen „Modern Standby“ und bleiben dabei halb wach. Lass den Laptop nach 2 Stunden Standby automatisch in den Ruhezustand wechseln – der verbraucht keinen Akku.";
                else sDrain.Footer = null;
                if (sDrainFix == null)
                {
                    sDrainFix = sHead.AddButton("Nach 2 Std. Ruhezustand (Akku)", ButtonKind.Secondary, Icons.Battery);
                    sDrainFix.Click += async (s, e) =>
                    {
                        var err = await Task.Run(() => Standby.SetHibernateAfter(120));
                        TDialog.Ask(App.Main, "Ruhezustand", err ?? "Eingestellt: Im Akkubetrieb wechselt der Laptop nach 2 Stunden Standby in den Ruhezustand. Rückgängig: Energieoptionen → „Ruhezustand nach“ auf „Nie“.", "OK", null);
                    };
                }
                sDrainFix.Visible = drain.Any(d => d.Duration.TotalHours >= 1 && d.PerHour > 1.5);
            }

            int night2 = wakes.Count(w => w.Woke.Hour < 6);
            sHead.IconColor = night2 > 0 || blocks.Count > 0 ? Theme.Warn : Color.Empty;
            sHead.Text2 = (night2 > 0 ? "Der PC ist " + (night2 == 1 ? "einmal" : night2 + "-mal") + " nachts aufgewacht – die Ursache steht unten. " : wakes.Count > 0 ? "Keine nächtlichen Weckvorgänge gefunden. " : "") +
                          (blocks.Count > 0 ? (blocks.Count == 1 ? "1 Programm verhindert" : blocks.Count + " Programme verhindern") + " gerade den Standby." : "Nichts blockiert gerade den Standby.");
            sHead.Refresh2(); Relayout();
        }
        TButton sDrainFix;

        async void SetWake(string name, bool on)
        {
            var err = await Task.Run(() => Standby.SetDeviceWake(name, on));
            if (err != null) TDialog.Ask(App.Main, name, err, "OK", null);
            LoadStandby();
        }

        static bool Has(string s, string t) => s != null && s.IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0;
        static string Dauer(TimeSpan t) => t.TotalMinutes < 60 ? (int)t.TotalMinutes + " Min." : t.TotalHours < 48 ? t.TotalHours.ToString("0.#", AppInfo.De) + " Std." : (int)t.TotalDays + " Tage";

        // ================= Rechtsklick-Menü =================
        ActionCard cHead; ListCard cList; TButton cClassic; bool cLoaded, cChanged;

        void BuildMenu()
        {
            cHead = new ActionCard { Heading = "Rechtsklick-Menü aufräumen", Icon = Icons.Gear };
            cHead.Text2 = "Viele Programme tragen sich ins Rechtsklick-Menü ein, bis es unübersichtlich und langsam wird. Blende aus, was du nicht brauchst – nichts wird gelöscht, „Einblenden“ holt jeden Eintrag zurück.";
            cHead.AddButton("Explorer neu starten", ButtonKind.Secondary, Icons.Refresh).Click += async (s, e) => { await Task.Run(() => ShellMenu.RestartExplorer()); cChanged = false; cHead.Refresh2(); };
            if (ShellMenu.IsWin11 || App.Hub.IsDemo)
            {
                cClassic = cHead.AddButton("", ButtonKind.Secondary, Icons.Gear);
                cClassic.Click += async (s, e) =>
                {
                    bool on = !ShellMenu.ClassicMenu;
                    var err = ShellMenu.SetClassicMenu(on);
                    if (err != null) { TDialog.Ask(App.Main, "Rechtsklick-Menü", err, "OK", null); return; }
                    UpdateClassic();
                    if (TDialog.Ask(App.Main, on ? "Vollständiges Menü eingeschaltet" : "Windows-11-Menü wiederhergestellt", "Damit die Änderung wirkt, muss der Explorer neu starten (Taskleiste und offene Ordnerfenster verschwinden kurz).", "Jetzt neu starten", "Später") == DialogResult.OK)
                        await Task.Run(() => ShellMenu.RestartExplorer());
                };
                UpdateClassic();
            }
            cList = new ListCard("Einträge anderer Programme", "Einträge von Windows selbst werden nicht angezeigt") { RowH = 58, ValueWidth = 10, AlignRight = false, EmptyText = "Wird gelesen …" };
            Body.Add(cHead); Body.Add(cList);
        }

        void UpdateClassic()
        {
            if (cClassic == null) return;
            cClassic.Text = ShellMenu.ClassicMenu ? "Windows-11-Menü zurückholen" : "Vollständiges Menü (ohne „Weitere Optionen“)";
            cHead.Refresh2(); Relayout();
        }

        async void LoadMenu()
        {
            var list = await Task.Run(() => { try { return ShellMenu.List(); } catch (Exception ex) { Log.Write("Kontextmenü: " + ex.Message); return new List<MenuEntry>(); } });
            cList.EmptyText = "Keine Einträge anderer Programme gefunden – dein Menü ist schon aufgeräumt.";
            cList.SetRows(list.Select(e =>
            {
                var r = new ListRow
                {
                    Icon = e.Hidden ? (Action<Graphics, RectangleF, Color>)Icons.Lock : Icons.Gear, IconColor = e.Hidden ? Theme.Text3 : Theme.Accent, Dim = e.Hidden,
                    Title = e.Name, Sub = (e.Program != null && e.Program != e.Name ? e.Program + " · " : "") + "bei " + e.Where + (e.Hidden ? " · ausgeblendet" : ""),
                };
                var ee = e;
                r.Right.Add(Ui2.Btn(e.Hidden ? "Einblenden" : "Ausblenden", () => ToggleMenu(ee), ButtonKind.Secondary));
                return r;
            }));
            int hidden = list.Count(e => e.Hidden);
            cList.Footer = list.Count == 0 ? null : list.Count + " Einträge, davon " + hidden + " ausgeblendet." + (cChanged ? " Änderungen an Erweiterungen wirken nach „Explorer neu starten“." : "");
            Relayout();
        }

        async void ToggleMenu(MenuEntry e)
        {
            var err = await Task.Run(() => ShellMenu.SetHidden(e, !e.Hidden));
            if (err != null) TDialog.Ask(App.Main, e.Name, err, "OK", null);
            if (e.Handler) cChanged = true;
            LoadMenuKeep();
        }
        void LoadMenuKeep() => LoadMenu();

        // ================= PC verkaufen =================
        void BuildSell()
        {
            vHead = new ActionCard { Heading = "PC verkaufen oder verschenken", Icon = Icons.Shield };
            vHead.Text2 = "Schritt für Schritt: Daten sichern, Konten abmelden, Schlüssel notieren und Windows mit sicherem Löschen zurücksetzen. Hake ab, was erledigt ist – nichts wird automatisch gelöscht.";
            vSteps = new ListCard("Checkliste") { RowH = 64, ValueWidth = 10, AlignRight = false };
            vData = new ListCard("1 · Deine Daten", "Diese Ordner solltest du auf eine externe Festplatte oder in die Cloud kopieren") { RowH = 50, ValueWidth = 110, EmptyText = "Wird berechnet …" };
            vAccounts = new ListCard("2 · Konten und Lizenzen abmelden", "Gefunden auf diesem PC") { RowH = 58, ValueWidth = 10, AlignRight = false };
            Body.Add(vHead); Body.Add(vSteps); Body.Add(vData); Body.Add(vAccounts);
        }

        async void LoadSell()
        {
            FillSteps(null, false);
            var folders = await Task.Run(() => { try { return SellPc.Folders(); } catch { return new List<SellFolder>(); } });
            vData.EmptyText = "Keine persönlichen Dateien gefunden";
            vData.SetRows(folders.Select(f => new ListRow { Icon = Icons.Folder, IconColor = Theme.Accent, Title = f.Name, Value = Shell.Size(f.Bytes), Click = f.Path == null ? null : (Action)(() => Shell.Start(f.Path)) }));
            long total = folders.Sum(f => f.Bytes);
            vData.Footer = total > 0 ? "Zusammen etwa " + Shell.Size(total) + ". Vergiss nicht: Spielstände (oft unter Dokumente\\My Games oder %APPDATA%), E-Mails in Outlook/Thunderbird und Lizenzschlüssel." : null;
            var acc = Account();
            vAccounts.SetRows(acc.Select(a =>
            {
                var r = new ListRow { Icon = Icons.Lock, IconColor = Theme.Accent, Title = a.Name, Sub = a.Hint };
                if (a.Url != null) { var u = a.Url; r.Right.Add(Ui2.Btn("Öffnen", () => Ui.Open(u), ButtonKind.Secondary)); }
                return r;
            }));
            bool enc = false; string key = null;
            await Task.Run(() => { try { key = SellPc.BitLockerKey(out enc); } catch { } });
            FillSteps(key, enc);
            Relayout();
        }

        static List<SellAccount> Account() { try { return SellPc.Accounts(); } catch { return new List<SellAccount>(); } }

        void FillSteps(string key, bool enc)
        {
            var steps = new List<(string id, string title, string sub, string btn, Action act)>
            {
                ("data", "Daten sichern", "Fotos, Dokumente, Spielstände und Passwörter auf ein externes Laufwerk oder in die Cloud kopieren (siehe unten).", "Benutzerordner", () => { if (!AppInfo.Fake) Shell.Start(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)); }),
                ("acc", "Konten abmelden", "Microsoft-Konto, Spiele-Launcher, Office/Adobe-Lizenzen und Browser (siehe unten).", "Konten-Einstellungen", () => { if (!AppInfo.Fake) Shell.Start("ms-settings:emailandaccounts"); }),
                ("find", "„Mein Gerät suchen“ ausschalten", "Sonst bleibt der PC mit deinem Microsoft-Konto verknüpft.", "Öffnen", () => { if (!AppInfo.Fake) Shell.Start("ms-settings:findmydevice"); }),
                ("bl", enc ? "BitLocker-Wiederherstellungsschlüssel notieren" : "BitLocker: nicht aktiv", enc ? (key != null ? "Schlüssel: " + key : "Das Laufwerk ist verschlüsselt – Schlüssel unter aka.ms/myrecoverykey.") : "Kein Schlüssel nötig.", enc ? (key != null ? "Kopieren" : "Online ansehen") : null,
                    () => { if (key != null) Ui2.Copy(key); else Ui.Open("https://aka.ms/myrecoverykey"); }),
                ("key", "Windows-Lizenz prüfen", "Meist ist die Lizenz digital an die Hardware gebunden und bleibt beim PC. Den Produktschlüssel siehst du unter PC-Info.", "PC-Info", () => App.Main.ShowPage(Nav.Info)),
                ("reset", "Windows zurücksetzen und sicher löschen", "„PC zurücksetzen“ → „Alles entfernen“ → „Daten bereinigen: Ja“. Dauert einige Stunden.", "Zurücksetzen öffnen", ResetPc),
                ("disk", "Weitere Laufwerke löschen", "Zweite Laufwerke löscht das Zurücksetzen nicht: vollständig formatieren oder ausbauen.", null, null),
            };
            vSteps.SetRows(steps.Select(s =>
            {
                var chk = new TCheck("", vDone.Contains(s.id)); var id = s.id;
                chk.CheckedChanged += v => { if (v) vDone.Add(id); else vDone.Remove(id); vSteps.Invalidate(); UpdateSellHead(steps.Count); };
                var r = new ListRow { Icon = vDone.Contains(s.id) ? (Action<Graphics, RectangleF, Color>)Icons.Ok : Icons.Info, IconColor = vDone.Contains(s.id) ? Theme.Good : Theme.Accent, Title = s.title, Sub = s.sub };
                if (s.btn != null) r.Right.Add(Ui2.Btn(s.btn, s.act, s.id == "reset" ? ButtonKind.Primary : ButtonKind.Secondary));
                r.Right.Add(chk);
                return r;
            }));
            UpdateSellHead(steps.Count);
        }

        void UpdateSellHead(int n)
        {
            vHead.Heading = vDone.Count == 0 ? "PC verkaufen oder verschenken" : vDone.Count >= n ? "Alles erledigt – der PC ist bereit" : vDone.Count + " von " + n + " Schritten erledigt";
            vHead.IconColor = vDone.Count >= n ? Theme.Good : Color.Empty;
            vHead.Refresh2();
        }

        void ResetPc()
        {
            if (TDialog.Ask(App.Main, "Windows zurücksetzen", "Corenook öffnet die Wiederherstellung von Windows. Dort wählst du:\n\n1. „PC zurücksetzen“\n2. „Alles entfernen“\n3. „Einstellungen ändern“ → „Daten bereinigen“ auf „Ja“\n\nDanach sind alle Daten auf dem Systemlaufwerk endgültig gelöscht. Hast du alles gesichert?", "Öffnen", "Abbrechen", true) != DialogResult.OK) return;
            if (!AppInfo.Fake) Shell.Start("ms-settings:recovery");
        }
    }
}
