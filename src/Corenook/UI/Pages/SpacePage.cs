using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Corenook.Core;
using Corenook.Tools;
using Corenook.SystemTools;

namespace Corenook.UI.Pages
{
    /// <summary>Speicherplatz-Analyse: größte Ordner als Kacheln, große Dateien, doppelte Dateien.</summary>
    public class SpacePage : StackPage
    {
        readonly List<DriveInfo> drives;
        readonly ChipGroup driveChips;
        readonly ActionCard head = new ActionCard { Heading = "Was belegt deinen Speicher?", Icon = Icons.Pie };
        readonly TButton go, stop, open;
        readonly FolderCard folders = new FolderCard { Visible = false };
        readonly ListCard big = new ListCard("Größte Dateien") { RowH = 56, ValueWidth = 130, Visible = false };
        readonly ListCard dups = new ListCard("Doppelte Dateien", "Gleicher Inhalt an mehreren Orten – ab 5 MB") { RowH = 60, ValueWidth = 150, Visible = false };
        SpaceResult result; SpaceNode current; CancellationTokenSource cts; bool busy;
        readonly UsageBar usage = new UsageBar();
        readonly ListCard tips = new ListCard("So bekommst du Platz frei", "Empfehlungen für dieses Laufwerk – sortiert nach möglichem Gewinn") { RowH = 66, ValueWidth = 260, EmptyText = "Corenook sucht nach Sparpotenzial …" };
        readonly ListCard unused = new ListCard("Lange nicht benutzt", "Programme und Spiele, die seit über 3 Monaten nicht gestartet wurden") { RowH = 62, ValueWidth = 250, Visible = false };
        SpaceAdviceResult advice; bool adviceBusy;

        public SpacePage() : base("Speicherplatz", "Finde heraus, welche Ordner und Dateien den meisten Platz belegen")
        {
            drives = Space.Drives();
            if (AppInfo.Demo) drives.Clear();
            var names = AppInfo.Demo ? new[] { "C: System", "D: Daten" } : drives.Select(d => d.Name.TrimEnd('\\') + " " + Label(d)).ToArray();
            driveChips = new ChipGroup(names.Length == 0 ? new[] { "Kein Laufwerk" } : names);
            if (names.Length > 1) Body.SetTopBar(driveChips);
            driveChips.SelectedChanged += i => { if (!busy) { result = null; current = null; Fill(); } FillTips(); };
            go = head.AddButton("Analyse starten", ButtonKind.Primary, Icons.Play);
            stop = head.AddButton("Abbrechen", ButtonKind.Secondary); stop.Visible = false;
            open = head.AddButton("Im Explorer öffnen", ButtonKind.Ghost, Icons.Folder); open.Visible = false;
            go.Click += (s, e) => Scan(); stop.Click += (s, e) => cts?.Cancel();
            open.Click += (s, e) => { if (current != null) Ui2.Explorer(current.Path, false); };
            head.Text2 = "Corenook durchsucht das Laufwerk und zeigt die größten Ordner als Kacheln – klicke dich hinein, um zu sehen, was wirklich Platz frisst. Gelöscht wird hier nichts automatisch.";
            folders.Navigate += n => { if (n != null) { current = n; Fill(); } };
            Body.Add(head); Body.Add(tips); Body.Add(unused); Body.Add(folders); Body.Add(big); Body.Add(dups);
        }

        static string Label(DriveInfo d) { try { return string.IsNullOrEmpty(d.VolumeLabel) ? (d.DriveType == DriveType.Removable ? "USB" : "") : d.VolumeLabel; } catch { return ""; } }
        string RootPath => AppInfo.Demo ? (driveChips.Selected == 0 ? @"C:\" : @"D:\") : drives.Count > 0 ? drives[Math.Min(driveChips.Selected, drives.Count - 1)].Name : null;

        async void Scan()
        {
            var root = RootPath; if (root == null || busy) return;
            busy = true; cts = new CancellationTokenSource(); go.Visible = false; stop.Visible = true; open.Visible = false;
            head.Heading = "Durchsuche " + root.TrimEnd('\\') + " …"; head.Progress.Visible = true; head.Progress.Value = -1; head.Refresh2();
            long total = 0; try { if (!AppInfo.Demo) { var di = new DriveInfo(root); total = di.TotalSize - di.TotalFreeSpace; } } catch { }
            var ct = cts.Token;
            result = await Task.Run(() => Space.Scan(root, (path, bytes) => BeginInvoke(new Action(() =>
            {
                if (!busy) return;
                head.ProgressText = bytes >= 0 ? Shell.Size(bytes) + " gezählt · " + (path.Length > 70 ? "…" + path.Substring(path.Length - 70) : path) : path;
                head.Progress.Value = bytes >= 0 && total > 0 ? Math.Min(0.98f, (float)bytes / total) : -1; head.Invalidate();
            })), ct));
            busy = false; go.Visible = true; go.Text = "Erneut analysieren"; go.Kind = ButtonKind.Secondary; stop.Visible = false;
            head.Progress.Visible = false; head.ProgressText = null;
            current = result.Root;
            Fill(); FillTips();
        }

        void Fill()
        {
            bool has = result?.Root != null && current != null;
            folders.Visible = has; big.Visible = has && result.Big.Count > 0; dups.Visible = has && result.Dups.Count > 0 && App.Advanced;
            open.Visible = has && !AppInfo.Demo;
            if (!has)
            {
                head.Heading = "Was belegt deinen Speicher?"; go.Visible = true; go.Text = "Analyse starten"; go.Kind = ButtonKind.Primary;
                head.Text2 = "Corenook durchsucht das Laufwerk und zeigt, welche Ordner am meisten Platz belegen – klicke dich hinein, um zu sehen, was wirklich Platz frisst. Gelöscht wird hier nichts automatisch.";
                if (head.Extra != null) { head.Controls.Remove(head.Extra); head.Extra = null; }
                head.Refresh2(); Relayout(); return;
            }
            head.Heading = (result.Cancelled ? "Abgebrochen – Teilergebnis: " : "") + Shell.Size(result.Root.Size) + " belegt" + (result.Total > 0 ? " von " + Shell.Size(result.Total) : "") + (result.Free > 0 ? " · " + Shell.Size(result.Free) + " frei" : "");
            head.Text2 = (result.Denied > 0 && App.Advanced ? result.Denied + " Ordner waren gesperrt und wurden übersprungen. " : "") + "Unten siehst du die größten Ordner – klicke einen an, um hineinzuschauen.";
            if (result.Total > 0) { usage.Result = result; usage.Current = current; if (head.Extra == null) head.SetExtra(usage, 40); usage.Invalidate(); }
            folders.Root = result.Root; folders.Node = current; folders.Refresh2();
            big.SetRows(result.Big.Take(App.Advanced ? 25 : 10).Select(b =>
            {
                var r = new ListRow { Icon = Icons.Disk, Title = Path.GetFileName(b.Path), Sub = Path.GetDirectoryName(b.Path), Value = Shell.Size(b.Size), ValueSub = "geändert " + Ui2.Ago(b.Modified) };
                var bb = b; if (!AppInfo.Demo) r.Right.Add(Ui2.Btn("Zeigen", () => Ui2.Explorer(bb.Path), ButtonKind.Ghost));
                if (Path.GetFileName(b.Path).Equals("hiberfil.sys", StringComparison.OrdinalIgnoreCase)) r.Info = () => TDialog.Ask(App.Main, "hiberfil.sys", "Diese Datei speichert den Arbeitsspeicher für den Ruhezustand und den Schnellstart. Wer den Ruhezustand nicht nutzt, kann sie mit dem Befehl „powercfg /h off“ (als Administrator) entfernen – dann ist allerdings auch der Schnellstart aus.", "Verstanden", null);
                if (Path.GetFileName(b.Path).Equals("pagefile.sys", StringComparison.OrdinalIgnoreCase)) r.Info = () => TDialog.Ask(App.Main, "pagefile.sys", "Die Auslagerungsdatei braucht Windows als Erweiterung des Arbeitsspeichers. Nicht löschen.", "Verstanden", null);
                return r;
            }));
            dups.SetRows(result.Dups.Take(15).Select(d =>
            {
                var r = new ListRow { Icon = Icons.Folder, Title = Path.GetFileName(d.Paths[0]) + "  ×" + d.Paths.Count, Sub = string.Join("  ·  ", d.Paths.Select(p => Path.GetDirectoryName(p))), Value = Shell.Size(d.Waste), ValueSub = "verschwendet" };
                var dd = d;
                if (!AppInfo.Demo) r.Right.Add(Ui2.Btn("Zeigen", () => Ui2.Explorer(dd.Paths[0]), ButtonKind.Ghost));
                if (App.Advanced) r.Right.Add(Ui2.Btn("Kopien löschen", () => DeleteCopies(dd)));
                return r;
            }));
            dups.Footer = result.Dups.Count > 0 ? "Insgesamt " + Shell.Size(result.Dups.Sum(d => d.Waste)) + " doppelt belegt." + (App.Advanced ? " „Kopien löschen“ behält die erste Datei und schiebt die anderen in den Papierkorb." : " In der Ansicht „Erweitert“ lassen sich Kopien direkt löschen.") : null;
            head.Refresh2(); Relayout();
        }

        void DeleteCopies(DupGroup d)
        {
            var del = d.Paths.Skip(1).ToList();
            if (TDialog.Ask(App.Main, "Kopien löschen?", "Behalten wird:\n" + d.Paths[0] + "\n\nIn den Papierkorb verschoben:\n" + string.Join("\n", del), "In den Papierkorb", "Abbrechen", true) != DialogResult.OK) return;
            int ok = 0;
            foreach (var p in del)
            {
                try { if (!AppInfo.Demo) Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(p, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin); ok++; }
                catch (Exception ex) { Log.Write("Duplikat löschen: " + ex.Message); }
            }
            if (ok == del.Count) result.Dups.Remove(d); else d.Paths.RemoveAll(p => !File.Exists(p) && p != d.Paths[0]);
            Fill();
        }

        public override void OnShown() { base.OnShown(); if (!busy) Fill(); if (advice == null) LoadAdvice(); else FillTips(); }

        // ================= Empfehlungen =================
        async void LoadAdvice()
        {
            if (adviceBusy) return; adviceBusy = true;
            tips.SetRows(new ListRow[0]); tips.Footer = null; Relayout();
            try { advice = await Task.Run(() => SpaceAdvice.Analyze(CancellationToken.None)); }
            catch (Exception ex) { Log.Write("Platz-Empfehlungen: " + ex); advice = new SpaceAdviceResult(); }
            adviceBusy = false; FillTips();
        }

        bool OnDrive(string path, string root)
        {
            if (string.IsNullOrEmpty(path) || root == null) return false;
            return path.Length >= 2 && root.Length >= 2 && path[1] == ':' && char.ToUpperInvariant(path[0]) == char.ToUpperInvariant(root[0]);
        }

        void FillTips()
        {
            if (advice == null) return;
            var root = RootPath; var a = advice;
            bool sys = root != null && string.Equals(root, a.SystemRoot, StringComparison.OrdinalIgnoreCase);
            var rows = new List<(long size, ListRow row)>();
            void Add(long size, Action<Graphics, RectangleF, Color> icon, string title, string sub, string valueSub, params TButton[] btns)
            {
                var r = new ListRow { Icon = icon, Title = title, Sub = sub, Value = size > 0 ? Shell.Size(size) : "", ValueSub = valueSub };
                foreach (var b in btns) r.Right.Add(b);
                rows.Add((size, r));
            }
            var un = a.Unused.Where(u => OnDrive(u.Path, root) || (string.IsNullOrEmpty(u.Path) && sys)).OrderByDescending(u => u.Size).ToList();
            if (un.Count > 0)
            {
                int g = un.Count(u => u.IsGame), pr = un.Count - g;
                var what = string.Join(" und ", new[] { g > 0 ? g + (g == 1 ? " Spiel" : " Spiele") : null, pr > 0 ? pr + (pr == 1 ? " Programm" : " Programme") : null }.Where(x => x != null));
                Add(un.Sum(u => u.Size), Icons.Package, "Lange nicht benutzte Spiele und Programme", what + " seit über 3 Monaten nicht gestartet (Liste unten)", "durch Deinstallieren");
            }
            if (sys && a.Cleanable > 50_000_000)
                Add(a.Cleanable, Icons.Broom, "Temporäre Dateien und Caches", "Update-Reste, Temp-Ordner und Browser-Caches – gefahrlos löschbar", "mit „Aufräumen“",
                    Ui2.Btn("Aufräumen", () => App.Main.ShowPage(Nav.Cleanup), ButtonKind.Primary));
            if (a.OldDownloads > 20_000_000 && OnDrive(a.DownloadsDir, root))
                Add(a.OldDownloads, Icons.Download, "Alte Downloads", a.OldDownloadsCount + " Dateien älter als 3 Monate – meist alte Installer und ZIPs", "in den Papierkorb",
                    Ui2.Btn("Ansehen", () => Ui2.Explorer(a.DownloadsDir, false), ButtonKind.Ghost), Ui2.Btn("Wegräumen", RecycleDownloads));
            if (sys && a.RecycleBin > 20_000_000)
                Add(a.RecycleBin, Icons.Trash, "Papierkorb", "Gelöschte Dateien belegen weiter Platz, bis der Papierkorb geleert wird.", "sofort frei",
                    Ui2.Btn("Ansehen", () => Ui.Open("shell:RecycleBinFolder"), ButtonKind.Ghost), Ui2.Btn("Leeren", EmptyBin));
            if (sys && a.Hiberfil > 0 && !a.HasBattery)
                Add(a.Hiberfil, Icons.Power, "Ruhezustand-Datei (hiberfil.sys)", "Nur nötig, wenn du den Ruhezustand nutzt – am Desktop-PC selten der Fall.", "Ruhezustand aus",
                    Ui2.Btn("Ausschalten", HiberOff));
            if (sys && a.WindowsOld > 0)
                Add(a.WindowsOld, Icons.Restore, "Alte Windows-Version (Windows.old)", "Bleibt nach großen Updates 10 Tage für ein Zurücksetzen liegen. Läuft alles, kann sie weg – in den Windows-Einstellungen unter „Temporäre Dateien“.", "über Windows",
                    Ui2.Btn("Einstellungen", () => Ui.Open("ms-settings:storagesense")));
            if (result?.Root != null && !result.Cancelled && (OnDrive(result.Root.Path, root) || AppInfo.Fake))
            {
                var old = result.Big.Where(b => (DateTime.Now - b.Modified).TotalDays > 180 && !Regex.IsMatch(Path.GetFileName(b.Path), @"^(pagefile|hiberfil|swapfile)\.sys$", RegexOptions.IgnoreCase)).ToList();
                if (old.Count > 0) Add(old.Sum(b => b.Size), Icons.Disk, "Große Dateien, seit über einem halben Jahr unverändert", old.Count + (old.Count == 1 ? " Datei" : " Dateien") + " in der Liste „Größte Dateien“ – z. B. alte Videos, Backups oder Abbilder. Auf eine externe Platte verschieben?", "prüfen");
                long waste = result.Dups.Sum(d => d.Waste);
                if (waste > 50_000_000) Add(waste, Icons.Folder, "Doppelte Dateien", result.Dups.Count + " Dateien liegen mehrfach auf dem Laufwerk – Liste ganz unten.", "durch Löschen der Kopien");
            }
            else if (result == null && !busy)
                Add(0, Icons.Pie, "Große und doppelte Dateien finden", "Starte oben die Analyse – danach zeigt Corenook hier auch große, alte und doppelte Dateien.", null, Ui2.Btn("Analyse starten", Scan, ButtonKind.Ghost));
            if (sys && !a.StorageSenseOn && !AppInfo.Fake || sys && AppInfo.Fake)
                Add(0, Icons.Gear, "Speicheroptimierung einschalten", "Windows leert dann Papierkorb und Temp-Dateien regelmäßig von selbst.", null, Ui2.Btn("Einstellungen", () => Ui.Open("ms-settings:storagesense"), ButtonKind.Ghost));
            var sorted = rows.OrderByDescending(x => x.size).ToList();
            tips.SetRows(sorted.Select(x => x.row));
            long total = sorted.Sum(x => x.size);
            tips.EmptyText = "Hier gibt es gerade nichts zu holen – sauber!";
            tips.Footer = total > 0 ? "Zusammen bis zu " + Shell.Size(total) + " – Corenook löscht nichts ohne deine Bestätigung." : null;

            unused.Visible = un.Count > 0;
            unused.SetRows(un.Take(App.Advanced ? 30 : 12).Select(u =>
            {
                var r = new ListRow
                {
                    Icon = u.IsGame ? (Action<Graphics, RectangleF, Color>)Icons.Play : Icons.Package, Title = u.Name, Badge = u.IsGame ? u.Kind : null,
                    Sub = u.LastUsed > DateTime.MinValue ? (u.IsGame ? "Zuletzt gespielt " : "Zuletzt gestartet ") + Ui2.Ago(u.LastUsed) : "Kein Start erkannt – installiert " + Ui2.Ago(u.Installed),
                    Value = Shell.Size(u.Size), ValueSub = string.IsNullOrEmpty(u.Path) || u.Path.Length < 2 ? null : "Laufwerk " + u.Path.Substring(0, 2),
                };
                var uu = u;
                if (!AppInfo.Fake && !string.IsNullOrEmpty(u.Path) && Directory.Exists(u.Path)) r.Right.Add(Ui2.Btn("Ordner", () => Ui2.Explorer(uu.Path, false), ButtonKind.Ghost));
                if (u.SteamId != null) r.Right.Add(Ui2.Btn("Deinstallieren", () => { if (!AppInfo.Fake) Ui.Open("steam://uninstall/" + uu.SteamId); }));
                else if (u.Kind == "Epic-Spiel") r.Right.Add(Ui2.Btn("In Epic öffnen", () => { if (!AppInfo.Fake) Ui.Open("com.epicgames.launcher://library"); }));
                else if (u.App != null) r.Right.Add(Ui2.Btn("Deinstallieren", () => { App.Main.ShowPage(Nav.Programs); Ui2.PageOf<ProgramsPage>(Nav.Programs)?.PreselectUninstall(uu.Name); }));
                return r;
            }));
            unused.Footer = un.Count > 0 ? "Spielstände liegen meist in der Cloud oder unter „Dokumente“ – trotzdem vor dem Deinstallieren kurz prüfen. Steam-Spiele lassen sich jederzeit kostenlos neu herunterladen." + (un.Count > unused.Rows.Count ? " Weitere " + (un.Count - unused.Rows.Count) + " Einträge in der Ansicht „Erweitert“." : "") : null;
            Relayout();
        }

        void EmptyBin()
        {
            if (TDialog.Ask(App.Main, "Papierkorb leeren?", "Alle Dateien im Papierkorb (" + Shell.Size(advice.RecycleBin) + ") werden endgültig gelöscht.", "Leeren", "Abbrechen", true) != DialogResult.OK) return;
            if (AppInfo.Fake) SpaceAdvice.DemoBinEmpty = true; else Cleaner.EmptyRecycleBin();
            advice.RecycleBin = AppInfo.Fake ? 0 : Cleaner.RecycleBinSize(); FillTips();
        }

        void HiberOff()
        {
            if (TDialog.Ask(App.Main, "Ruhezustand ausschalten?", "hiberfil.sys (" + Shell.Size(advice.Hiberfil) + ") wird entfernt. Danach gibt es keinen Ruhezustand und keinen Schnellstart mehr – Energiesparen (Standby) funktioniert weiter.\n\nRückgängig: in der Eingabeaufforderung als Administrator „powercfg /h on“.", "Ausschalten", "Abbrechen") != DialogResult.OK) return;
            if (SpaceAdvice.HibernateOff(out var err)) { if (AppInfo.Fake) SpaceAdvice.DemoHiberOff = true; advice.Hiberfil = 0; FillTips(); }
            else TDialog.Ask(App.Main, "Hat nicht geklappt", err, "OK", null);
        }

        async void RecycleDownloads()
        {
            var a = advice;
            if (TDialog.Ask(App.Main, "Alte Downloads wegräumen?", a.OldDownloadsCount + " Dateien (" + Shell.Size(a.OldDownloads) + "), die seit über 3 Monaten unverändert im Download-Ordner liegen, kommen in den Papierkorb. Von dort kannst du sie noch zurückholen – Platz wird erst frei, wenn du den Papierkorb leerst.", "In den Papierkorb", "Abbrechen") != DialogResult.OK) return;
            long bytes = 0; int n = await Task.Run(() => SpaceAdvice.RecycleOldDownloads(a, out bytes));
            if (AppInfo.Fake) SpaceAdvice.DemoDownloadsDone = true;
            a.OldDownloads = 0; a.OldDownloadsCount = 0; a.OldDownloadFiles.Clear(); a.RecycleBin += bytes;
            FillTips();
        }
    }

    /// <summary>Balken: belegt (davon der gerade gezeigte Ordner) und frei.</summary>
    public class UsageBar : TControl
    {
        public SpaceResult Result; public SpaceNode Current;
        protected override void Draw(Graphics g)
        {
            var r = Result; if (r == null || r.Total <= 0) return;
            var bar = new RectangleF(0, S(4), Width, S(10));
            Theme.FillRound(g, bar, S(5), Theme.Surface3);
            float used = (float)Math.Min(1, r.Used / (double)r.Total), cur = Current == null ? 0 : (float)Math.Min(used, Current.Size / (double)r.Total);
            if (used > 0) Theme.FillRound(g, new RectangleF(bar.X, bar.Y, Math.Max(S(10), bar.Width * used), bar.Height), S(5), Theme.Alpha(Theme.Accent, 90));
            if (cur > 0 && Current?.Parent != null) using (var b = Theme.AccentBrush(bar)) using (var p = Theme.Round(new RectangleF(bar.X, bar.Y, Math.Max(S(10), bar.Width * cur), bar.Height), S(5))) g.FillPath(b, p);
            float x = 0, y = S(18);
            void Key(Color c, string t, bool grad = false)
            {
                var d = new RectangleF(x, y + S(4), S(9), S(9));
                if (grad) using (var b = Theme.AccentBrush(d)) g.FillEllipse(b, d); else using (var b = new SolidBrush(c)) g.FillEllipse(b, d);
                Theme.DrawText(g, t, Theme.Font(12), Theme.Text2, new RectangleF(x + S(14), y, S(400), S(16)));
                x += S(14) + Theme.Measure(g, t, Theme.Font(12)).Width + S(18);
            }
            if (Current?.Parent != null) Key(Theme.Accent, "Dieser Ordner " + Shell.Size(Current.Size), true);
            Key(Theme.Alpha(Theme.Accent, 90), "Belegt " + Shell.Size(r.Used));
            Key(Theme.Surface3, "Frei " + Shell.Size(r.Free));
        }
    }

    /// <summary>
    /// Ordneransicht: klickbarer Pfad, die größten Unterordner als Liste mit Größenbalken oder als Kacheln.
    /// </summary>
    public class FolderCard : Card, IFlow
    {
        public SpaceNode Root, Node;
        public event Action<SpaceNode> Navigate;
        readonly ChipGroup mode = new ChipGroup("Liste", "Kacheln") { FontSize = 12.5f };
        readonly TButton back = new TButton("Zurück", ButtonKind.Secondary) { FontSize = 12.5f, Icon = Icons.Back };
        readonly List<(RectangleF r, SpaceNode n)> crumbs = new List<(RectangleF, SpaceNode)>();
        readonly List<(RectangleF r, SpaceNode n)> hits = new List<(RectangleF, SpaceNode)>();
        int hot = -1, hotCrumb = -1; SpaceNode hotSub;
        float RowH => S(50);
        float BodyTop => S(Pad) + S(52);

        public FolderCard() : base()
        {
            Pad = 20; Controls.Add(mode); Controls.Add(back);
            mode.SelectedChanged += i => Refresh2();
            back.Click += (s, e) => { if (Node?.Parent != null) Navigate?.Invoke(Node.Parent); };
        }
        public void Refresh2() { back.Enabled = Node?.Parent != null; var sh = Parent; while (sh != null && !(sh is ScrollHost)) sh = sh.Parent; (sh as ScrollHost)?.Relayout(); PerformLayout(); Invalidate(); }

        int Limit => App.Advanced ? 30 : 15;
        List<SpaceNode> Items => Node == null ? new List<SpaceNode>() : Node.Children.Where(c => c.Size > 0).Take(Limit).ToList();
        public int MeasureHeight(int width)
        {
            if (Node == null) return (int)S(120);
            if (mode.Selected == 1) return (int)(BodyTop + S(380) + S(Pad));
            int n = Items.Count + (Node.OwnFiles > 0 ? 1 : 0) + (Node.Children.Count(c => c.Size > 0) > Limit ? 1 : 0);
            return (int)(BodyTop + Math.Max(1, n) * RowH + S(Pad));
        }
        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            var r = CardRect; int y = (int)(r.Y + S(Pad));
            int mw = mode.PreferredWidth(); mode.SetBounds((int)(r.Right - S(Pad) - mw), y, mw, (int)S(34));
            int bw = back.PreferredWidth() + (int)S(8); back.SetBounds((int)(r.X + S(Pad)), y, bw, (int)S(34));
        }

        // ---------- Zeichnen ----------
        protected override void Draw(Graphics g)
        {
            crumbs.Clear(); hits.Clear();
            if (Node == null) return;
            var r = CardRect; float p = S(Pad);
            DrawCrumbs(g, new RectangleF(back.Right + S(14), r.Y + p, mode.Left - back.Right - S(28), S(34)));
            var area = new RectangleF(r.X + p, r.Y + BodyTop, r.Width - 2 * p, r.Height - BodyTop - p);
            if (mode.Selected == 1) DrawMap(g, area); else DrawList(g, area);
        }

        void DrawCrumbs(Graphics g, RectangleF box)
        {
            var chain = new List<SpaceNode>(); for (var n = Node; n != null; n = n.Parent) chain.Insert(0, n);
            var f = Theme.Font(13.5f); var fb = Theme.Font(13.5f, true);
            string Name(SpaceNode n) => n.Parent == null ? n.Path.TrimEnd('\\') : n.Name;
            float sep = S(22);
            // Von hinten so viele Teile wie passen, davor „…“
            int first = chain.Count - 1; float wsum = Theme.Measure(g, Name(chain[first]), fb).Width;
            while (first > 0) { float w = Theme.Measure(g, Name(chain[first - 1]), f).Width + sep; if (wsum + w + S(40) > box.Width) break; wsum += w; first--; }
            if (first > 0) first = Math.Max(1, first);
            float x = box.X;
            if (first > 0)
            {
                // Laufwerk immer zeigen, dann „…“
                var rootW = Theme.Measure(g, Name(chain[0]), f).Width;
                var rr = new RectangleF(x, box.Y, rootW + S(8), box.Height); crumbs.Add((rr, chain[0]));
                Theme.DrawText(g, Name(chain[0]), f, hotCrumb == crumbs.Count - 1 ? Theme.AccentText : Theme.Text2, rr);
                x += rr.Width; Icons.Chevron(g, new RectangleF(x + S(4), box.Y + box.Height / 2 - S(5), S(10), S(10)), Theme.Text3); x += sep - S(4);
                if (first > 1) { Theme.DrawText(g, "…", f, Theme.Text3, new RectangleF(x, box.Y, S(16), box.Height)); x += S(16); Icons.Chevron(g, new RectangleF(x + S(4), box.Y + box.Height / 2 - S(5), S(10), S(10)), Theme.Text3); x += sep - S(4); }
            }
            for (int i = Math.Max(first, first > 0 ? 1 : 0); i < chain.Count; i++)
            {
                bool last = i == chain.Count - 1; var ff = last ? fb : f;
                var w = Math.Min(Theme.Measure(g, Name(chain[i]), ff).Width + S(8), box.Right - x);
                if (w <= S(10)) break;
                var rr = new RectangleF(x, box.Y, w, box.Height);
                if (!last) crumbs.Add((rr, chain[i]));
                Theme.DrawText(g, Name(chain[i]), ff, last ? Theme.Text : hotCrumb == crumbs.Count - 1 && !last ? Theme.AccentText : Theme.Text2, rr);
                x += w;
                if (!last) { Icons.Chevron(g, new RectangleF(x + S(4), box.Y + box.Height / 2 - S(5), S(10), S(10)), Theme.Text3); x += sep - S(4); }
            }
        }

        void DrawList(Graphics g, RectangleF area)
        {
            var items = Items; long max = items.Count > 0 ? items[0].Size : 1;
            float y = area.Y;
            if (items.Count == 0 && Node.OwnFiles <= 0) { Theme.DrawText(g, "Dieser Ordner ist leer.", Theme.Font(13.5f), Theme.Text3, new RectangleF(area.X, y, area.Width, RowH), StringAlignment.Center); return; }
            float valW = S(150), barX = area.X + S(44), barW = area.Width - S(44) - valW - S(16);
            for (int i = 0; i < items.Count; i++)
            {
                var n = items[i]; var row = new RectangleF(area.X, y, area.Width, RowH - S(4));
                bool canOpen = n.Children.Count > 0; bool h = i == hot;
                if (h) Theme.FillRound(g, row, S(10), Theme.Surface2);
                hits.Add((row, n));
                var ir = new RectangleF(row.X + S(8), row.Y + (row.Height - S(26)) / 2, S(26), S(26));
                Theme.FillRound(g, ir, S(8), Theme.AccentSoft); Icons.Folder(g, RectangleF.Inflate(ir, -S(6), -S(6)), Theme.AccentText);
                Theme.DrawText(g, n.Name, Theme.Font(14, true), Theme.Text, new RectangleF(barX, row.Y + S(4), barW, S(20)));
                double pct = Node.Size > 0 ? 100.0 * n.Size / Node.Size : 0;
                // Balken: Anteil am aktuellen Ordner
                var track = new RectangleF(barX, row.Y + S(28), barW, S(7));
                Theme.FillRound(g, track, S(3.5f), Theme.Surface3);
                float fw = Math.Max(S(4), track.Width * (float)Math.Min(1, n.Size / (double)Math.Max(1, Node.Size)));
                using (var b = Theme.AccentBrush(track)) using (var path = Theme.Round(new RectangleF(track.X, track.Y, fw, track.Height), S(3.5f))) g.FillPath(b, path);
                Theme.DrawText(g, Shell.Size(n.Size), Theme.Font(14, true), Theme.Text, new RectangleF(row.Right - valW - S(30), row.Y + S(4), valW, S(20)), StringAlignment.Far);
                Theme.DrawText(g, pct.ToString(pct < 10 ? "0.0" : "0", AppInfo.De) + " %" + (n.Files > 0 ? " · " + n.Files.ToString("N0", AppInfo.De) + " Dateien" : ""), Theme.Font(12), Theme.Text3, new RectangleF(row.Right - valW - S(80), row.Y + S(25), valW + S(50), S(16)), StringAlignment.Far);
                if (canOpen) Icons.Chevron(g, new RectangleF(row.Right - S(22), row.Y + row.Height / 2 - S(6), S(12), S(12)), h ? Theme.AccentText : Theme.Text3);
                y += RowH;
            }
            int more = Node.Children.Count(c => c.Size > 0) - items.Count;
            if (more > 0)
            {
                long ms = Node.Children.Where(c => c.Size > 0).Skip(items.Count).Sum(c => c.Size);
                Theme.DrawText(g, "+ " + more + " kleinere Ordner", Theme.Font(13), Theme.Text2, new RectangleF(barX, y, barW, RowH - S(4)));
                Theme.DrawText(g, Shell.Size(ms), Theme.Font(13), Theme.Text2, new RectangleF(area.Right - valW - S(30), y, valW, RowH - S(4)), StringAlignment.Far);
                y += RowH;
            }
            if (Node.OwnFiles > 0)
            {
                Theme.DrawText(g, "Dateien direkt in diesem Ordner", Theme.Font(13), Theme.Text2, new RectangleF(barX, y, barW, RowH - S(4)));
                Theme.DrawText(g, Shell.Size(Node.OwnFiles), Theme.Font(13), Theme.Text2, new RectangleF(area.Right - valW - S(30), y, valW, RowH - S(4)), StringAlignment.Far);
            }
        }

        static readonly Color[] Hues = { Color.FromArgb(51, 140, 237), Color.FromArgb(0, 168, 136), Color.FromArgb(152, 135, 239), Color.FromArgb(240, 106, 12), Color.FromArgb(214, 76, 140), Color.FromArgb(46, 170, 200), Color.FromArgb(160, 170, 40), Color.FromArgb(120, 130, 150) };
        void DrawMap(Graphics g, RectangleF area)
        {
            // Nur Ordner ab 1,5 % als eigene Kachel – der Rest wird zu „Weitere“ zusammengefasst (keine Mini-Kacheln)
            var all = Node.Children.Where(c => c.Size > 0).ToList();
            var items = all.Where(c => c.Size >= Node.Size * 0.015).Take(16).ToList();
            long rest = Node.Size - items.Sum(c => c.Size);
            var vals = items.Select(c => (double)c.Size).ToList();
            if (rest > Node.Size * 0.005) vals.Add(rest);
            if (vals.Count == 0) { Theme.DrawText(g, "Dieser Ordner ist leer.", Theme.Font(13.5f), Theme.Text3, area, StringAlignment.Center); return; }
            var rects = Squarify(vals, new RectangleF(area.X, area.Y, area.Width, area.Height - S(18)));
            for (int i = 0; i < rects.Count; i++)
            {
                var r = RectangleF.Inflate(rects[i], -S(2), -S(2)); if (r.Width < 1 || r.Height < 1) continue;
                bool isRest = i >= items.Count;
                var col = isRest ? Theme.Surface3 : Hues[i % Hues.Length];
                var fill = isRest ? col : Theme.Mix(col, Theme.Surface, Theme.Dark ? (i == hot ? 0.3f : 0.48f) : (i == hot ? 0.4f : 0.58f));
                Theme.FillRound(g, r, S(10), fill);
                if (!isRest) hits.Add((r, items[i]));
                long size = isRest ? rest : items[i].Size;
                string name = isRest ? (all.Count - items.Count > 0 ? "Kleinere Ordner und Dateien" : "Dateien") : items[i].Name;
                string pct = (100.0 * size / Math.Max(1, Node.Size)).ToString("0", AppInfo.De) + " %";
                if (r.Width > S(84) && r.Height > S(50))
                {
                    Theme.DrawText(g, name, Theme.Font(r.Width > S(260) && r.Height > S(120) ? 16 : 13, true), Theme.Text, new RectangleF(r.X + S(10), r.Y + S(8), r.Width - S(18), S(24)));
                    Theme.DrawText(g, Shell.Size(size) + " · " + pct, Theme.Font(12.5f), Theme.Text2, new RectangleF(r.X + S(10), r.Y + S(30), r.Width - S(18), S(18)));
                }
                else if (r.Width > S(40) && r.Height > S(22))
                    Theme.DrawText(g, pct, Theme.Font(11.5f, true), Theme.Text2, r, StringAlignment.Center);
                // Große Kacheln zeigen gleich ihre eigenen Unterordner (zweite Ebene) – so sieht man sofort, was drinsteckt
                if (!isRest && r.Width > S(180) && r.Height > S(130) && items[i].Children.Count > 0)
                {
                    var n = items[i];
                    var inner = new RectangleF(r.X + S(8), r.Y + S(54), r.Width - S(16), r.Height - S(62));
                    var sub = n.Children.Where(c => c.Size >= n.Size * 0.02).Take(12).ToList();
                    long srest = n.Size - sub.Sum(c => c.Size);
                    var sv = sub.Select(c => (double)c.Size).ToList(); if (srest > n.Size * 0.01) sv.Add(srest);
                    var srects = Squarify(sv, inner);
                    for (int k = 0; k < srects.Count; k++)
                    {
                        var q = RectangleF.Inflate(srects[k], -S(1.5f), -S(1.5f)); if (q.Width < 1 || q.Height < 1) continue;
                        bool sr = k >= sub.Count;
                        bool qh = hotSub != null && !sr && hotSub == sub[k];
                        Theme.FillRound(g, q, S(7), sr ? Theme.Alpha(Theme.Surface, 90) : Theme.Mix(col, Theme.Surface, Theme.Dark ? (qh ? 0.12f : 0.28f) : (qh ? 0.2f : 0.38f)));
                        if (!sr) hits.Add((q, sub[k]));
                        long ss = sr ? srest : sub[k].Size;
                        if (q.Width > S(76) && q.Height > S(40))
                        {
                            Theme.DrawText(g, sr ? "Weitere" : sub[k].Name, Theme.Font(12.5f, true), Theme.Text, new RectangleF(q.X + S(8), q.Y + S(5), q.Width - S(14), S(18)));
                            Theme.DrawText(g, Shell.Size(ss), Theme.Font(11.5f), Theme.Text2, new RectangleF(q.X + S(8), q.Y + S(22), q.Width - S(14), S(16)));
                        }
                    }
                }
            }
            Theme.DrawText(g, "Fläche = Größe · Klick auf eine Kachel zeigt ihren Inhalt", Theme.Font(11.5f), Theme.Text3, new RectangleF(area.X, area.Bottom - S(2), area.Width, S(16)), StringAlignment.Far);
        }

        static List<RectangleF> Squarify(List<double> values, RectangleF rect)
        {
            var res = new List<RectangleF>(); double total = values.Sum(); if (total <= 0) return res;
            var scaled = values.Select(v => v * rect.Width * rect.Height / total).ToList();
            var r = rect; int i = 0;
            while (i < scaled.Count)
            {
                bool horiz = r.Width >= r.Height; double side = horiz ? r.Height : r.Width;
                var row = new List<double> { scaled[i] }; int j = i + 1;
                double Worst(List<double> rw) { double s = rw.Sum(), mx = rw.Max(), mn = rw.Min(); return Math.Max(side * side * mx / (s * s), s * s / (side * side * mn)); }
                while (j < scaled.Count) { var next = new List<double>(row) { scaled[j] }; if (Worst(next) <= Worst(row)) { row = next; j++; } else break; }
                double sum = row.Sum(), thick = sum / side; double off = 0;
                foreach (var v in row)
                {
                    double len = v / thick;
                    res.Add(horiz ? new RectangleF(r.X, (float)(r.Y + off), (float)thick, (float)len) : new RectangleF((float)(r.X + off), r.Y, (float)len, (float)thick));
                    off += len;
                }
                r = horiz ? new RectangleF((float)(r.X + thick), r.Y, (float)(r.Width - thick), r.Height) : new RectangleF(r.X, (float)(r.Y + thick), r.Width, (float)(r.Height - thick));
                i = j;
            }
            return res;
        }

        // ---------- Maus ----------
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int h = -1; for (int i = hits.Count - 1; i >= 0; i--) if (hits[i].r.Contains(e.Location)) { h = i; break; }
            int c = -1; for (int i = 0; i < crumbs.Count; i++) if (crumbs[i].r.Contains(e.Location)) c = i;
            Cursor = (h >= 0 && hits[h].n.Children.Count > 0) || c >= 0 ? Cursors.Hand : Cursors.Default;
            var hs = h >= 0 && mode.Selected == 1 && hits[h].n.Parent != Node ? hits[h].n : null;
            int ho = h >= 0 && hs == null ? (mode.Selected == 1 ? IndexOfTop(hits[h].n) : h) : -1;
            if (ho != hot || c != hotCrumb || hs != hotSub) { hot = ho; hotCrumb = c; hotSub = hs; Invalidate(); }
        }
        protected override void OnMouseLeave(EventArgs e) { hot = -1; hotCrumb = -1; hotSub = null; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            foreach (var t in crumbs) if (t.r.Contains(e.Location)) { Navigate?.Invoke(t.n); return; }
            for (int i = hits.Count - 1; i >= 0; i--) if (hits[i].r.Contains(e.Location)) { if (hits[i].n.Children.Count > 0) { hot = -1; hotSub = null; Navigate?.Invoke(hits[i].n); } return; }
        }
        /// <summary>Index der Kachel (Reihenfolge der Kinder) für den Hover-Effekt der Kachelansicht.</summary>
        int IndexOfTop(SpaceNode n) => Node == null ? -1 : Node.Children.Where(c => c.Size >= Node.Size * 0.015).Take(16).ToList().IndexOf(n);
    }
}
