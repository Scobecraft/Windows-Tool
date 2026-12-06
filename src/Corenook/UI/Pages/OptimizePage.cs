using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Corenook.Core;
using Corenook.Privacy;
using Corenook.Tools;
using Level = Corenook.Privacy.Level;

namespace Corenook.UI.Pages
{
    /// <summary>Leistung verbessern: Sofort-Aktionen und umkehrbare Windows-Einstellungen für mehr Tempo.</summary>
    public class OptimizePage : StackPage
    {
        readonly KpiCard kpi = new KpiCard();
        readonly TextCard intro = new TextCard("So funktioniert es", "Jeder Schalter ändert eine Windows-Einstellung, die dein System schneller oder reaktionsfreudiger macht. Corenook merkt sich den vorherigen Zustand – Ausschalten stellt ihn genau wieder her.\nGrün = empfohlen, ohne spürbare Nachteile. Gelb = mit kleinen Einschränkungen, lies kurz die Beschreibung.\nWunder darf man nicht erwarten: Die größten Bremsen sind meist volle Festplatten, zu viele Autostart-Programme und veraltete Treiber – dafür sind die Sofort-Aktionen oben da.");
        readonly ListCard actions = new ListCard("Sofort-Aktionen", "Einmal ausführen – nichts bleibt dauerhaft verändert") { RowH = 64, ValueWidth = 200 };
        readonly List<ListCard> cards = new List<ListCard>();
        readonly TButton apply = new TButton("Empfohlene einschalten") { FontSize = 13.5f, Icon = Icons.Rocket };
        readonly TButton undo = new TButton("Alles zurücksetzen", ButtonKind.Secondary) { FontSize = 13.5f };
        string ramResult, dnsResult; bool ramBusy;
        static bool HasBattery
        {
            get
            {
                try { var s = SystemInformation.PowerStatus.BatteryChargeStatus; return (s & BatteryChargeStatus.NoSystemBattery) == 0 && s != BatteryChargeStatus.Unknown; }
                catch { return false; }
            }
        }

        public OptimizePage() : base("Optimieren", "Mehr Tempo für Windows und Spiele – alles mit einem Klick umkehrbar")
        {
            Body.AddHeader(undo); Body.AddHeader(apply);
            Body.Add(kpi); Body.Add(new SafetyNote("Die Schalter unten ändern Windows-Einstellungen für mehr Leistung.")); Body.Add(actions); Body.Add(intro);
            foreach (var g in Optimizer.Groups) { var c = new ListCard(g) { RowH = 64 }; cards.Add(c); Body.Add(c); }
            apply.Click += async (s, e) =>
            {
                var list = Optimizer.Visible.Where(o => o.Level == Level.Recommended && !Optimizer.IsOn(o) && !(o.LaptopWarn && HasBattery)).ToList();
                if (list.Count == 0) { TDialog.Ask(App.Main, "Schon erledigt", "Alle empfohlenen Einstellungen sind bereits aktiv.", "OK", null); return; }
                if (TDialog.Ask(App.Main, "Empfohlene Einstellungen einschalten?", list.Count + " Einstellungen werden aktiviert:\n\n• " + string.Join("\n• ", list.Select(o => o.Title)) + "\n\nAlle lassen sich jederzeit einzeln oder mit „Alles zurücksetzen“ rückgängig machen." + (list.Any(o => o.Restart) ? " Manche wirken erst nach einem Neustart." : ""), "Einschalten", "Abbrechen") != DialogResult.OK) return;
                if (!await SafetyFirst()) return;
                apply.Enabled = false;
                int failed = await Task.Run(() => list.Count(o => !Optimizer.Set(o, true)));
                apply.Enabled = true; Fill();
                if (failed > 0) TDialog.Ask(App.Main, "Nicht alles möglich", failed + " Einstellungen ließen sich nicht setzen. Corenook braucht dafür Administratorrechte.", "OK", null);
            };
            undo.Click += async (s, e) =>
            {
                var list = Optimizer.All.Where(Optimizer.Touched).ToList();
                if (list.Count == 0) { TDialog.Ask(App.Main, "Nichts zurückzusetzen", "Corenook hat an diesen Einstellungen nichts verändert. Alles ist im Windows-Originalzustand.", "OK", null); return; }
                if (TDialog.Ask(App.Main, "Alles zurücksetzen?", list.Count + (list.Count == 1 ? " Einstellung wird" : " Einstellungen werden") + " ausgeschaltet und auf den Zustand zurückgesetzt, den Windows vor Corenook hatte.", "Zurücksetzen", "Abbrechen", true) != DialogResult.OK) return;
                undo.Enabled = false;
                int failed = await Task.Run(() => list.Count(o => !Optimizer.Set(o, false)));
                undo.Enabled = true; Fill();
                TDialog.Ask(App.Main, failed == 0 ? "Zurückgesetzt" : "Teilweise zurückgesetzt", failed == 0 ? "Alles ist wieder im Originalzustand. Manche Änderungen wirken erst nach einem Neustart." : failed + " Einstellungen ließen sich nicht zurücksetzen.", "OK", null);
            };
            App.ViewModeChanged += Fill;
        }
        public override void OnShown() { Fill(); }

        async Task<bool> SafetyFirst()
        {
            if (!Settings.Current.PrivacyRestorePoint) return true;
            apply.Enabled = undo.Enabled = false; apply.Text = "Sicherung wird erstellt …"; Relayout();
            string msg = null; bool ok = await Task.Run(() => Tweaks.EnsureRestorePoint(out msg));
            apply.Text = "Empfohlene einschalten"; apply.Enabled = undo.Enabled = true; Relayout();
            if (ok) return true;
            return TDialog.Ask(App.Main, "Kein Wiederherstellungspunkt", msg + " Ohne Wiederherstellungspunkt fortfahren? Corenook kann die Änderungen trotzdem jederzeit über „Alles zurücksetzen“ rückgängig machen.", "Fortfahren", "Abbrechen") == DialogResult.OK;
        }

        static string LevelName(Level l) => l == Level.Recommended ? "Empfohlen" : "Mit Bedacht";
        static Color LevelColor(Level l) => l == Level.Recommended ? Theme.Good : Theme.Warn;

        void FillActions()
        {
            var (total, avail) = Optimizer.Memory();
            var rows = new List<ListRow>();
            var ram = new ListRow { Icon = Icons.Memory, Title = "Arbeitsspeicher freigeben", Sub = ramResult ?? "Räumt ungenutzten Speicher und den Standby-Cache auf – gut vor großen Spielen.", Value = total > 0 ? Shell.Size(avail) + " frei" : "", ValueSub = total > 0 ? "von " + Shell.Size(total) : null };
            var rb = Ui2.Btn(ramBusy ? "Läuft …" : "Freigeben", FreeRam, ButtonKind.Primary); rb.Enabled = !ramBusy; ram.Right.Add(rb); rows.Add(ram);
            var dns = new ListRow { Icon = Icons.Globe, Title = "DNS-Cache leeren", Sub = dnsResult ?? "Hilft, wenn Webseiten nicht oder falsch laden oder ein Spielserver nicht erreichbar ist." };
            dns.Right.Add(Ui2.Btn("Leeren", FlushDns)); rows.Add(dns);
            var st = new ListRow { Icon = Icons.Power, Title = "Autostart ausmisten", Sub = "Jedes Programm, das beim Start mitläuft, bremst das Hochfahren und kostet Arbeitsspeicher." };
            st.Right.Add(Ui2.Btn("Öffnen", () => App.Main.ShowPage(Nav.Autostart), ButtonKind.Ghost)); rows.Add(st);
            var cl = new ListRow { Icon = Icons.Broom, Title = "Speicher aufräumen", Sub = "Eine fast volle Systemplatte macht Windows spürbar langsam – mindestens 15 % sollten frei sein." };
            cl.Right.Add(Ui2.Btn("Öffnen", () => App.Main.ShowPage(Nav.Space), ButtonKind.Ghost)); rows.Add(cl);
            var dr = new ListRow { Icon = Icons.Download, Title = "Treiber aktualisieren", Sub = "Neue Grafiktreiber bringen oft mehr Bilder pro Sekunde in aktuellen Spielen." };
            dr.Right.Add(Ui2.Btn("Öffnen", () => App.Main.ShowPage(Nav.Drivers), ButtonKind.Ghost)); rows.Add(dr);
            if (App.Advanced)
            {
                var df = new ListRow { Icon = Icons.Disk, Title = "Laufwerke optimieren", Sub = "SSDs bekommen ein TRIM, Festplatten werden defragmentiert. Windows macht das sonst wöchentlich selbst." };
                df.Right.Add(Ui2.Btn("Öffnen", () => { if (!AppInfo.Fake) Ui.Open("dfrgui.exe"); }, ButtonKind.Ghost)); rows.Add(df);
            }
            actions.SetRows(rows);
        }

        async void FreeRam()
        {
            if (ramBusy) return; ramBusy = true; ramResult = "Gibt Speicher frei …"; FillActions();
            var (freed, procs) = await Task.Run(() => Optimizer.FreeMemory());
            ramBusy = false;
            ramResult = freed > 50_000_000 ? Shell.Size(freed) + " freigegeben, " + procs + " Programme verkleinert – Windows füllt den Cache später wieder." : "Kaum etwas zu holen – der Arbeitsspeicher war schon aufgeräumt.";
            FillActions(); Fill();
        }

        async void FlushDns()
        {
            dnsResult = "Wird geleert …"; FillActions();
            bool ok = AppInfo.Fake || await Task.Run(() => Shell.Run("ipconfig.exe", "/flushdns", 20000).Ok);
            dnsResult = ok ? "Erledigt – der DNS-Cache ist leer." : "Hat nicht geklappt. Corenook braucht dafür Administratorrechte.";
            FillActions();
        }

        void Fill()
        {
            var vis = Optimizer.Visible.ToList();
            var state = vis.ToDictionary(o => o, Optimizer.IsOn);
            int on = state.Count(x => x.Value); var rec = vis.Where(o => o.Level == Level.Recommended).ToList(); int recOn = rec.Count(o => state[o]);
            var (total, avail) = Optimizer.Memory();
            kpi.Items.Clear();
            kpi.Items.Add(("ENERGIEPLAN", Optimizer.PowerPlanName(), HasBattery ? "Laptop – im Akkubetrieb lieber sparsam" : "Desktop-PC", null));
            kpi.Items.Add(("EMPFOHLENE", recOn + " / " + rec.Count, recOn == rec.Count ? "alle aktiv" : "noch " + (rec.Count - recOn) + " offen", recOn == rec.Count ? Theme.Good : (Color?)Theme.Warn));
            kpi.Items.Add(("ARBEITSSPEICHER", total > 0 ? (int)Math.Round(100 - avail * 100.0 / total) + " % belegt" : "–", total > 0 ? Shell.Size(avail) + " frei" : "", null));
            intro.Visible = !App.Advanced;
            FillActions();
            for (int i = 0; i < cards.Count; i++)
            {
                var g = Optimizer.Groups[i];
                var items = vis.Where(o => o.Group == g && (App.Advanced || o.Level == Level.Recommended)).ToList();
                cards[i].Visible = items.Count > 0;
                cards[i].Subtitle = items.Count(o => state[o]) + " von " + items.Count + " aktiv";
                cards[i].SetRows(items.Select(o =>
                {
                    var tg = new Toggle("", null, state[o]);
                    tg.CheckedChanged += async v =>
                    {
                        if (v && o.LaptopWarn && HasBattery && TDialog.Ask(App.Main, o.Title, "Das kostet auf einem Laptop Akkulaufzeit. Am besten nur einschalten, wenn er am Netzteil hängt. Trotzdem einschalten?", "Einschalten", "Abbrechen") != DialogResult.OK) { tg.SetChecked(false); return; }
                        if (v && !await SafetyFirst()) { tg.SetChecked(false); return; }
                        bool ok = await Task.Run(() => Optimizer.Set(o, v));
                        if (!ok) TDialog.Ask(App.Main, "Nicht möglich", "Die Einstellung konnte nicht geändert werden. Corenook braucht dafür Administratorrechte.", "OK", null);
                        Fill();
                    };
                    var row = new ListRow { Title = o.Title, Sub = o.Desc + (o.Restart && App.Advanced ? " (nach Neustart)" : ""), Badge = LevelName(o.Level), BadgeColor = LevelColor(o.Level) };
                    if (o.Info != null) row.Info = () => TDialog.Ask(App.Main, o.Title, o.Info, "Verstanden", null);
                    row.Right.Add(tg);
                    return row;
                }));
            }
            Relayout();
        }
    }
}
