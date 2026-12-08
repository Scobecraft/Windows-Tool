using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Corenook.Core;
using Corenook.Sensors;
using Corenook.Recording;
using Corenook.SystemTools;
using Corenook.Tools;

namespace Corenook.UI.Pages
{
    /// <summary>PC-Check: in etwa einer Minute alles Wichtige prüfen, Note und „Das solltest du tun“.</summary>
    public class CheckPage : StackPage
    {
        sealed class Finding
        {
            public string Area, Title, Detail; public Level Level; public Nav? Target; public string ActionText; public Action Act;
            public Action<Graphics, RectangleF, Color> Icon;
        }

        readonly ScoreCard head = new ScoreCard();
        readonly ListCard todo = new ListCard("Das solltest du tun", "Wichtigstes zuerst – ein Klick bringt dich zur Lösung") { RowH = 66, ValueWidth = 10, Visible = false, AlignRight = false };
        readonly ListCard okList = new ListCard("In Ordnung") { RowH = 54, ValueWidth = 260, Visible = false };
        readonly List<Finding> found = new List<Finding>();
        CancellationTokenSource cts; bool running;
        DateTime lastRun;

        public CheckPage() : base("PC-Check", "Ein Klick – Corenook prüft alles Wichtige und sagt dir, was zu tun ist")
        {
            head.Heading = "Bereit für den PC-Check";
            head.Body = "Geprüft werden Temperaturen, Laufwerke, freier Speicher, Treiber, Geräte, Autostart, Sicherheit, Windows-Updates, Fehlerprotokoll, Bildschirme und veraltete Programme. Das dauert etwa eine Minute – du kannst nebenbei weiterarbeiten.";
            head.ScoreLabel = "noch nicht geprüft";
            head.Button.Text = "PC-Check starten";
            head.Button.Click += (s, e) => { if (running) cts?.Cancel(); else Run(); };
            Body.Add(head); Body.Add(todo); Body.Add(okList);
        }

        static string Plural(int n, string one, string many) => n + " " + (n == 1 ? one : many);

        async void Run()
        {
            running = true; cts = new CancellationTokenSource(); var ct = cts.Token;
            found.Clear(); todo.Visible = okList.Visible = false;
            head.Button.Text = "Abbrechen"; head.Button.Icon = Icons.Stop; head.Button.Kind = ButtonKind.Secondary;
            head.Heading = "PC wird geprüft …"; head.SetScore(float.NaN); head.ScoreLabel = "läuft";
            head.Progress.Visible = true; head.Progress.Value = 0; head.Refresh2();
            var temps = App.Hub?.Current?.ToArray();
            var steps = new List<(string name, Func<List<Finding>> f, int timeout)>
            {
                ("Temperaturen", () => Temps(temps), 5000),
                ("Laufwerke", DisksCheck, 30000),
                ("Freier Speicher", SpaceCheck, 10000),
                ("Sicherheit", SecurityCheck, 30000),
                ("Autostart", AutostartCheck, 20000),
                ("Fehlerprotokoll", LogsCheck, 45000),
                ("Programme", () => ProgramsCheck(ct), 60000),
                ("Treiber", () => DriversCheck(ct), 60000),
                ("Bildschirme", DisplayCheck, 15000),
                ("Geräte", DevicesCheck, 20000),
                ("Windows-Updates", () => UpdatesCheck(ct), 60000),
            };
            int done = 0; var pending = new HashSet<string>(steps.Select(s => s.name));
            void Report() { head.Progress.Value = (float)done / steps.Count; head.ProgressText = pending.Count > 0 ? "Prüfe: " + string.Join(", ", pending.Take(3)) + (pending.Count > 3 ? " …" : "") : ""; head.Invalidate(); }
            Report();
            var tasks = steps.Select(async st =>
            {
                var t = Task.Run(() => { try { return st.f(); } catch (Exception ex) { Log.Write("PC-Check " + st.name + ": " + ex.Message); return new List<Finding>(); } });
                var first = await Task.WhenAny(t, Task.Delay(st.timeout, ct).ContinueWith(_ => (List<Finding>)null));
                var res = first == t ? t.Result : null;
                if (res == null && !ct.IsCancellationRequested) res = new List<Finding> { new Finding { Area = st.name, Title = st.name + ": keine Antwort", Detail = "Diese Prüfung hat zu lange gedauert und wurde übersprungen.", Level = Level.Unknown } };
                done++; pending.Remove(st.name);
                if (res != null) lock (found) found.AddRange(res);
                Report();
            }).ToList();
            try { await Task.WhenAll(tasks); } catch { }
            running = false; lastRun = DateTime.Now;
            head.Progress.Visible = false; head.ProgressText = null;
            head.Button.Text = "Erneut prüfen"; head.Button.Icon = Icons.Refresh; head.Button.Kind = ButtonKind.Primary;
            if (ct.IsCancellationRequested) { head.Heading = "PC-Check abgebrochen"; head.ScoreLabel = "abgebrochen"; head.Refresh2(); Fill(); return; }
            int bad = found.Count(f => f.Level == Level.Bad), warn = found.Count(f => f.Level == Level.Warn), info = found.Count(f => f.Level == Level.Info);
            float score = Math.Max(5, 100 - bad * 15 - warn * 6 - info * 1);
            head.SetScore(score);
            head.ScoreLabel = score >= 90 ? "Sehr gut" : score >= 75 ? "Gut" : score >= 55 ? "Verbesserungswürdig" : "Handlungsbedarf";
            head.Heading = bad + warn == 0 ? "Alles bestens!" : bad > 0 ? Plural(bad + warn, "Punkt braucht", "Punkte brauchen") + " deine Aufmerksamkeit" : Plural(warn, "Kleinigkeit", "Kleinigkeiten") + " zu verbessern";
            head.Body = (bad + warn == 0 ? "Corenook hat keine Probleme gefunden. " : "Unten findest du, was zu tun ist – das Wichtigste steht oben. ") + "Geprüft am " + lastRun.ToString("dd.MM.yyyy 'um' HH:mm", AppInfo.De) + " Uhr.";
            Fill(); head.Refresh2();
        }

        void Fill()
        {
            List<Finding> list; lock (found) list = found.ToList();
            var issues = list.Where(f => f.Level == Level.Bad || f.Level == Level.Warn || f.Level == Level.Info && App.Advanced).OrderBy(f => f.Level == Level.Bad ? 0 : f.Level == Level.Warn ? 1 : 2).ToList();
            todo.SetRows(issues.Select(f =>
            {
                var row = new ListRow { Icon = f.Icon ?? Ui2.LevelIcon(f.Level), IconColor = Ui2.LevelColor(f.Level), Title = f.Title, Sub = f.Detail, Badge = f.Area, BadgeColor = Theme.Text3 };
                if (f.Act != null || f.Target.HasValue)
                {
                    var ff = f;
                    var b = Ui2.Btn(f.ActionText ?? "Ansehen", () => { if (ff.Act != null) ff.Act(); else App.Main.ShowPage(ff.Target.Value); }, f.Level == Level.Bad ? ButtonKind.Primary : ButtonKind.Secondary);
                    row.Right.Add(b); row.Click = () => b.PerformClick2();
                }
                return row;
            }));
            todo.Visible = issues.Count > 0;
            var ok = list.Where(f => f.Level == Level.Good || f.Level == Level.Unknown || f.Level == Level.Info && !App.Advanced).ToList();
            okList.SetRows(ok.Select(f => new ListRow { Icon = f.Level == Level.Good ? (Action<Graphics, RectangleF, Color>)Icons.Ok : Icons.Info, IconColor = Ui2.LevelColor(f.Level), Title = f.Title, Value = f.Area, Dim = f.Level == Level.Unknown, Sub = App.Advanced ? f.Detail : null }));
            okList.RowH = App.Advanced ? 62 : 50;
            okList.Visible = ok.Count > 0;
            Relayout();
        }

        public override void OnShown() { base.OnShown(); if (found.Count > 0 && !running) Fill(); }

        // ---------------- Einzelne Prüfungen (laufen im Hintergrund) ----------------
        static List<Finding> Temps(float[] cur)
        {
            var res = new List<Finding>();
            if (cur == null) return res;
            foreach (var (m, name) in new[] { (Metric.CpuTemp, "Prozessor"), (Metric.GpuTemp, "Grafikkarte"), (Metric.DiskTemp, "SSD/Festplatte") })
            {
                float t = cur[(int)m]; if (float.IsNaN(t)) continue;
                var h = HeatScale.Classify(m, t);
                if (h >= Heat.Hot) res.Add(new Finding { Area = "Temperaturen", Level = h == Heat.Critical ? Level.Bad : Level.Warn, Title = name + " ist sehr warm (" + Fmt.Temp(t) + ")", Detail = "Starte einen Langzeittest, um herauszufinden, wann und warum es so warm wird. Oft helfen Staub entfernen oder neue Wärmeleitpaste.", Target = Nav.LongTest, ActionText = "Langzeittest", Icon = Icons.Thermo });
            }
            if (res.Count == 0) res.Add(new Finding { Area = "Temperaturen", Level = Level.Good, Title = "Temperaturen im grünen Bereich", Detail = "CPU " + Fmt.Temp(cur[(int)Metric.CpuTemp]) + (float.IsNaN(cur[(int)Metric.GpuTemp]) ? "" : ", GPU " + Fmt.Temp(cur[(int)Metric.GpuTemp])) });
            return res;
        }

        static List<Finding> DisksCheck()
        {
            var res = new List<Finding>();
            foreach (var d in Disks.Read())
            {
                if (d.Health == DiskHealth.Bad) res.Add(new Finding { Area = "Laufwerke", Level = Level.Bad, Title = d.Model + " meldet Probleme", Detail = "Sichere deine Daten bald – das Laufwerk könnte ausfallen. " + string.Join(", ", d.Reasons.Take(2)), Target = Nav.Disks, ActionText = "Details", Icon = Icons.Disk });
                else if (d.Health == DiskHealth.Caution) res.Add(new Finding { Area = "Laufwerke", Level = Level.Warn, Title = d.Model + ": Vorsicht", Detail = string.Join(", ", d.Reasons.Take(2)), Target = Nav.Disks, ActionText = "Details", Icon = Icons.Disk });
                else if (d.Health == DiskHealth.Good) res.Add(new Finding { Area = "Laufwerke", Level = Level.Good, Title = d.Model + " ist gesund", Detail = d.LifePercent >= 0 ? "Restlebensdauer " + d.LifePercent + " %" : d.Kind });
            }
            return res;
        }

        static List<Finding> SpaceCheck()
        {
            var res = new List<Finding>();
            if (AppInfo.Fake)
                return new List<Finding>
                {
                    new Finding { Area = "Speicher", Level = Level.Warn, Title = "Wenig Platz auf C:", Detail = "38 GB frei (8 %). Schau nach, was Platz belegt.", Target = Nav.Space, ActionText = "Analysieren", Icon = Icons.Pie },
                    new Finding { Area = "Speicher", Level = Level.Good, Title = "Genug Platz auf D:", Detail = "1,2 TB frei" },
                };
            foreach (var d in Space.Drives().Where(x => x.DriveType == DriveType.Fixed && x.TotalSize > 2_000_000_000))
            {
                double pct = 100.0 * d.AvailableFreeSpace / d.TotalSize; long free = d.AvailableFreeSpace;
                string name = d.Name.TrimEnd('\\');
                bool sys = AppInfo.IsWindows && Environment.SystemDirectory.StartsWith(d.Name, StringComparison.OrdinalIgnoreCase);
                if (pct < 5 || free < 5_000_000_000) res.Add(new Finding { Area = "Speicher", Level = sys ? Level.Bad : Level.Warn, Title = "Laufwerk " + name + " ist fast voll", Detail = "Nur noch " + Shell.Size(free) + " frei (" + pct.ToString("0", AppInfo.De) + " %). " + (sys ? "Windows wird langsam und Updates schlagen fehl." : ""), Target = sys ? Nav.Cleanup : Nav.Space, ActionText = sys ? "Aufräumen" : "Analysieren", Icon = Icons.Pie });
                else if (pct < 12) res.Add(new Finding { Area = "Speicher", Level = Level.Warn, Title = "Wenig Platz auf " + name, Detail = Shell.Size(free) + " frei (" + pct.ToString("0", AppInfo.De) + " %). Schau nach, was Platz belegt.", Target = Nav.Space, ActionText = "Analysieren", Icon = Icons.Pie });
                else res.Add(new Finding { Area = "Speicher", Level = Level.Good, Title = "Genug Platz auf " + name, Detail = Shell.Size(free) + " frei" });
            }
            return res;
        }

        static List<Finding> SecurityCheck() => Security.Check().Select(s => new Finding
        {
            Area = "Sicherheit", Level = s.Level == Level.Info ? Level.Good : s.Level, Title = s.Title + ": " + s.Status, Detail = s.Detail, Target = Nav.Security, ActionText = s.Fix != null ? "Beheben" : "Ansehen", Icon = Icons.Shield,
        }).ToList();

        static List<Finding> AutostartCheck()
        {
            int n = Startup.Read().Count(e => e.Enabled);
            if (n >= 12) return new List<Finding> { new Finding { Area = "Autostart", Level = Level.Warn, Title = n + " Programme starten mit Windows", Detail = "Das bremst den Start. Schalte aus, was du nicht sofort brauchst.", Target = Nav.Autostart, ActionText = "Aufräumen", Icon = Icons.Power } };
            if (n >= 8) return new List<Finding> { new Finding { Area = "Autostart", Level = Level.Info, Title = n + " Programme starten mit Windows", Detail = "Noch in Ordnung – ein Blick lohnt sich trotzdem.", Target = Nav.Autostart, ActionText = "Ansehen", Icon = Icons.Power } };
            return new List<Finding> { new Finding { Area = "Autostart", Level = Level.Good, Title = "Schlanker Autostart", Detail = n + " Programme starten mit Windows" } };
        }

        static List<Finding> LogsCheck()
        {
            var groups = EventLogs.Read(7, false, null);
            var serious = groups.Where(g => (g.Kb?.Severity ?? (g.Level == LogLevel.Critical ? 3 : 1)) >= 3).ToList();
            if (serious.Count > 0) return new List<Finding> { new Finding { Area = "Fehler", Level = Level.Warn, Title = Plural(serious.Count, "ernster Fehler", "ernste Fehler") + " in den letzten 7 Tagen", Detail = string.Join(" · ", serious.Take(2).Select(g => g.Kb?.Title ?? g.Source)), Target = Nav.Logs, ActionText = "Erklären", Icon = Icons.Warning } };
            return new List<Finding> { new Finding { Area = "Fehler", Level = Level.Good, Title = "Keine ernsten Windows-Fehler", Detail = "in den letzten 7 Tagen" } };
        }

        static List<Finding> ProgramsCheck(CancellationToken ct)
        {
            var list = Winget.Outdated(ct);
            if (list == null) return new List<Finding> { new Finding { Area = "Programme", Level = Level.Unknown, Title = "Programm-Updates nicht prüfbar", Detail = Winget.LastError } };
            if (list.Count == 0) return new List<Finding> { new Finding { Area = "Programme", Level = Level.Good, Title = "Alle Programme sind aktuell", Detail = "geprüft über den Windows-Paketmanager" } };
            return new List<Finding> { new Finding { Area = "Programme", Level = list.Count >= 5 ? Level.Warn : Level.Info, Title = Plural(list.Count, "Programm ist", "Programme sind") + " veraltet", Detail = string.Join(", ", list.Take(4).Select(a => a.Name)) + (list.Count > 4 ? " …" : ""), ActionText = "Alle aktualisieren", Icon = Icons.Download, Act = () => { App.Main.ShowPage(Nav.Programs); Ui2.PageOf<ProgramsPage>(Nav.Programs)?.UpdateAll(); } } };
        }

        static List<Finding> DriversCheck(CancellationToken ct)
        {
            var t = Drivers.SearchAsync(ct); if (!t.Wait(55000)) return null;
            int n = t.Result.Count;
            if (n == 0) return new List<Finding> { new Finding { Area = "Treiber", Level = Level.Good, Title = "Treiber sind aktuell", Detail = "laut Windows Update" } };
            return new List<Finding> { new Finding { Area = "Treiber", Level = Level.Info, Title = Plural(n, "Treiber-Update", "Treiber-Updates") + " verfügbar", Detail = string.Join(", ", t.Result.Take(3).Select(d => d.Model ?? d.Title)), Target = Nav.Drivers, ActionText = "Installieren", Icon = Icons.Download } };
        }

        static List<Finding> DisplayCheck()
        {
            var res = new List<Finding>();
            if (!AppInfo.IsWindows && !App.Hub.IsDemo) return res;
            var mons = Display.Monitors();
            foreach (var m in mons)
                foreach (var p in DisplayAdvice.Problems(m).Where(p => p.Kind != "hdr" && p.Kind != "cable"))
                    res.Add(new Finding { Area = "Bildschirm", Level = p.Level, Title = p.Title + (mons.Count > 1 ? " – " + m.Name : ""), Detail = p.Text, Target = Nav.Tests, ActionText = p.Kind == "hz" ? "Umstellen" : "Ansehen", Icon = Icons.Monitor });
            if (res.Count == 0 && mons.Count > 0)
                res.Add(new Finding { Area = "Bildschirm", Level = Level.Good, Title = mons.Count == 1 ? "Bildschirm optimal eingestellt" : "Bildschirme optimal eingestellt", Detail = string.Join(", ", mons.Select(m => m.Name + ": " + m.Hz + " Hz")) });
            return res;
        }

        static List<Finding> DevicesCheck()
        {
            if (!AppInfo.IsWindows && !App.Hub.IsDemo) return new List<Finding>();
            var l = DeviceProblems.Find();
            var bad = l.Where(p => p.Level != Level.Info).ToList();
            if (bad.Count == 0) return new List<Finding> { new Finding { Area = "Geräte", Level = Level.Good, Title = "Alle Geräte funktionieren", Detail = l.Count > 0 ? Plural(l.Count, "Hinweis", "Hinweise") + " ohne Handlungsbedarf (z. B. deaktivierte Geräte)" : "keine Fehler im Geräte-Manager" } };
            return new List<Finding> { new Finding { Area = "Geräte", Level = bad.Any(p => p.Level == Level.Bad) ? Level.Bad : Level.Warn, Title = Plural(bad.Count, "Gerät hat", "Geräte haben") + " ein Problem",
                Detail = string.Join(", ", bad.Take(2).Select(p => p.Name + " (" + p.Title + ")")), Target = Nav.Drivers, ActionText = "Beheben", Icon = Icons.Chip } };
        }

        static List<Finding> UpdatesCheck(CancellationToken ct)
        {
            var s = Security.WindowsUpdates(ct);
            return new List<Finding> { new Finding { Area = "Updates", Level = s.Level, Title = "Windows-Updates: " + s.Status, Detail = s.Detail, Act = s.Fix == null ? null : (Action)(() => s.Fix()), ActionText = s.FixText, Icon = Icons.Refresh } };
        }
    }

    /// <summary>Sicherheits-Check mit Ampel und Ein-Klick-Lösungen.</summary>
    public class SecurityPage : StackPage
    {
        readonly ActionCard head = new ActionCard { Heading = "Sicherheit wird geprüft …", Icon = Icons.Shield };
        readonly ListCard list = new ListCard("Schutz deines PCs") { RowH = 70, ValueWidth = 10, AlignRight = false };
        List<SecItem> items = new List<SecItem>(); SecItem wu; bool busy;

        public SecurityPage() : base("Sicherheit", "Virenschutz, Firewall, Verschlüsselung und Updates auf einen Blick")
        {
            var again = head.AddButton("Erneut prüfen", ButtonKind.Secondary, Icons.Refresh);
            again.Click += (s, e) => Run();
            head.Text2 = "Corenook prüft die wichtigsten Schutzfunktionen von Windows.";
            Body.Add(head); Body.Add(list);
            list.Footer = "Fahre mit der Maus über einen Eintrag und klicke auf „i“ für eine Erklärung. Einstellungen im BIOS/UEFI (Secure Boot, TPM) kann Corenook nicht selbst ändern.";
            Run();
        }

        async void Run()
        {
            if (busy) return; busy = true; wu = null;
            head.Heading = "Sicherheit wird geprüft …"; head.Progress.Visible = true; head.Progress.Value = -1; head.Refresh2();
            items = await Task.Run(() => Security.Check());
            Fill();
            head.ProgressText = "Suche ausstehende Windows-Updates …"; head.Refresh2();
            wu = await Task.Run(() => Security.WindowsUpdates(CancellationToken.None));
            head.Progress.Visible = false; head.ProgressText = null; busy = false;
            Fill();
        }

        void Fill()
        {
            var all = items.ToList(); if (wu != null) all.Add(wu);
            if (!App.Advanced) all = all.Where(i => i.Key != "rdp" && i.Key != "tpm" || i.Level >= Level.Warn).ToList();
            list.SetRows(all.Select(it =>
            {
                var row = new ListRow { Icon = Ui2.LevelIcon(it.Level), IconColor = Ui2.LevelColor(it.Level), Title = it.Title, Sub = it.Detail, Badge = it.Status, BadgeColor = Ui2.LevelColor(it.Level) };
                if (!string.IsNullOrEmpty(it.Explain)) { var ii = it; row.Info = () => TDialog.Ask(App.Main, ii.Title, ii.Explain, "Verstanden", null); }
                if (it.Fix != null)
                {
                    var ii = it;
                    row.Right.Add(Ui2.Btn(it.FixText ?? "Beheben", async () =>
                    {
                        if (ii.Key == "hosts" && TDialog.Ask(App.Main, "Hosts-Datei zurücksetzen?", "Corenook sichert die aktuelle Datei im selben Ordner und stellt den Windows-Standard wieder her. Alle Umleitungen und Sperren darin sind danach weg – auch absichtlich eingetragene (z. B. von Werbeblockern).", "Zurücksetzen", "Abbrechen") != DialogResult.OK) return;
                        var err = await Task.Run(() => ii.Fix());
                        if (err != null) TDialog.Ask(App.Main, ii.Title, err, "OK", null);
                        else if (ii.Key == "fw" || ii.Key == "uac" || ii.Key == "rdp" || ii.Key == "hosts") { Run(); if (ii.Key == "uac") TDialog.Ask(App.Main, "Neustart nötig", "Die Benutzerkontensteuerung ist nach dem nächsten Neustart aktiv.", "OK", null); }
                    }, it.Level == Level.Bad ? ButtonKind.Primary : ButtonKind.Secondary));
                }
                return row;
            }));
            int bad = all.Count(i => i.Level == Level.Bad), warn = all.Count(i => i.Level == Level.Warn);
            if (!busy || items.Count > 0)
            {
                head.Heading = bad > 0 ? (bad == 1 ? "1 Sicherheitsproblem gefunden" : bad + " Sicherheitsprobleme gefunden") : warn > 0 ? (warn == 1 ? "Fast alles sicher – 1 Hinweis" : "Fast alles sicher – " + warn + " Hinweise") : "Dein PC ist gut geschützt";
                head.IconColor = bad > 0 ? Theme.Critical : warn > 0 ? Theme.Warn : Color.Empty;
                head.Text2 = bad + warn > 0 ? "Die markierten Punkte solltest du beheben – bei vielen reicht ein Klick." : "Virenschutz, Firewall und die wichtigsten Schutzfunktionen sind aktiv.";
            }
            head.Refresh2(); Relayout();
        }

        public override void OnShown() { base.OnShown(); if (items.Count > 0) Fill(); }
    }
}
