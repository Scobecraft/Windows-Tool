using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Corenook.Core;
using Corenook.Tools;

namespace Corenook.UI.Pages
{
    /// <summary>Speicherplatz-Analyse: größte Ordner als Kacheln, große Dateien, doppelte Dateien.</summary>
    public class SpacePage : StackPage
    {
        readonly List<DriveInfo> drives;
        readonly ChipGroup driveChips;
        readonly ActionCard head = new ActionCard { Heading = "Was belegt deinen Speicher?", Icon = Icons.Pie };
        readonly TButton go, stop, up, open;
        readonly TreemapCard map = new TreemapCard { Visible = false };
        readonly ListCard folders = new ListCard("Ordner") { RowH = 54, ValueWidth = 200, Visible = false };
        readonly ListCard big = new ListCard("Größte Dateien") { RowH = 56, ValueWidth = 130, Visible = false };
        readonly ListCard dups = new ListCard("Doppelte Dateien", "Gleicher Inhalt an mehreren Orten – ab 5 MB") { RowH = 60, ValueWidth = 150, Visible = false };
        SpaceResult result; SpaceNode current; CancellationTokenSource cts; bool busy;

        public SpacePage() : base("Speicherplatz", "Finde heraus, welche Ordner und Dateien den meisten Platz belegen")
        {
            drives = Space.Drives();
            if (AppInfo.Demo) drives.Clear();
            var names = AppInfo.Demo ? new[] { "C: System", "D: Daten" } : drives.Select(d => d.Name.TrimEnd('\\') + " " + Label(d)).ToArray();
            driveChips = new ChipGroup(names.Length == 0 ? new[] { "Kein Laufwerk" } : names);
            if (names.Length > 1) Body.SetTopBar(driveChips);
            driveChips.SelectedChanged += i => { if (!busy) { result = null; current = null; Fill(); } };
            go = head.AddButton("Analyse starten", ButtonKind.Primary, Icons.Play);
            stop = head.AddButton("Abbrechen", ButtonKind.Secondary); stop.Visible = false;
            up = head.AddButton("Eine Ebene höher", ButtonKind.Secondary, Icons.Back); up.Visible = false;
            open = head.AddButton("Im Explorer öffnen", ButtonKind.Ghost, Icons.Folder); open.Visible = false;
            go.Click += (s, e) => Scan(); stop.Click += (s, e) => cts?.Cancel();
            up.Click += (s, e) => { if (current?.Parent != null) { current = current.Parent; Fill(); } };
            open.Click += (s, e) => { if (current != null) Ui2.Explorer(current.Path, false); };
            head.Text2 = "Corenook durchsucht das Laufwerk und zeigt die größten Ordner als Kacheln – klicke dich hinein, um zu sehen, was wirklich Platz frisst. Gelöscht wird hier nichts automatisch.";
            map.Open += n => { if (n.Children.Count > 0) { current = n; Fill(); } };
            Body.Add(head); Body.Add(map); Body.Add(folders); Body.Add(big); Body.Add(dups);
        }

        static string Label(DriveInfo d) { try { return string.IsNullOrEmpty(d.VolumeLabel) ? (d.DriveType == DriveType.Removable ? "USB" : "") : d.VolumeLabel; } catch { return ""; } }
        string RootPath => AppInfo.Demo ? (driveChips.Selected == 0 ? @"C:\" : @"D:\") : drives.Count > 0 ? drives[Math.Min(driveChips.Selected, drives.Count - 1)].Name : null;

        async void Scan()
        {
            var root = RootPath; if (root == null || busy) return;
            busy = true; cts = new CancellationTokenSource(); go.Visible = false; stop.Visible = true; up.Visible = open.Visible = false;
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
            Fill();
        }

        void Fill()
        {
            bool has = result?.Root != null && current != null;
            map.Visible = folders.Visible = has; big.Visible = has && result.Big.Count > 0; dups.Visible = has && result.Dups.Count > 0 && App.View > 0;
            up.Visible = has && current.Parent != null; open.Visible = has && !AppInfo.Demo;
            if (!has)
            {
                head.Heading = "Was belegt deinen Speicher?"; go.Visible = true; go.Text = "Analyse starten"; go.Kind = ButtonKind.Primary;
                head.Refresh2(); Relayout(); return;
            }
            head.Heading = (result.Cancelled ? "Abgebrochen – Teilergebnis: " : "") + Shell.Size(result.Root.Size) + " belegt" + (result.Total > 0 ? " von " + Shell.Size(result.Total) : "");
            head.Text2 = "Gerade: " + current.Path + " (" + Shell.Size(current.Size) + "). Klicke auf eine Kachel, um hineinzuschauen." + (result.Denied > 0 && App.View == 2 ? " " + result.Denied + " Ordner waren gesperrt und wurden übersprungen." : "") + (result.Free > 0 ? " Frei: " + Shell.Size(result.Free) + "." : "");
            map.Node = current; map.Invalidate();
            var kids = current.Children.Where(c => c.Size > 0).Take(App.View == 2 ? 25 : 12).ToList();
            folders.Title = "Ordner in " + (current.Parent == null ? current.Path : current.Name);
            folders.SetRows(kids.Select(c =>
            {
                double pct = current.Size > 0 ? 100.0 * c.Size / current.Size : 0;
                var r = new ListRow { Icon = Icons.Folder, Title = c.Name, Sub = (c.Files > 0 ? c.Files.ToString("N0", AppInfo.De) + " Dateien · " : "") + pct.ToString("0", AppInfo.De) + " %", Value = Shell.Size(c.Size) };
                var cc = c; if (c.Children.Count > 0) r.Click = () => { current = cc; Fill(); };
                if (App.View > 0 && !AppInfo.Demo) r.Right.Add(Ui2.Btn("Öffnen", () => Ui2.Explorer(cc.Path, false), ButtonKind.Ghost));
                return r;
            }));
            if (current.OwnFiles > 0) folders.Footer = "Dateien direkt in diesem Ordner: " + Shell.Size(current.OwnFiles); else folders.Footer = null;
            big.SetRows(result.Big.Take(App.View == 2 ? 25 : 10).Select(b =>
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
                if (App.View == 2) r.Right.Add(Ui2.Btn("Kopien löschen", () => DeleteCopies(dd)));
                return r;
            }));
            dups.Footer = result.Dups.Count > 0 ? "Insgesamt " + Shell.Size(result.Dups.Sum(d => d.Waste)) + " doppelt belegt." + (App.View == 2 ? " „Kopien löschen“ behält die erste Datei und schiebt die anderen in den Papierkorb." : " In der Profi-Ansicht lassen sich Kopien direkt löschen.") : null;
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

        public override void OnShown() { base.OnShown(); if (!busy) Fill(); }
    }

    /// <summary>Kachelansicht (Treemap) der Unterordner – Fläche entspricht der Größe.</summary>
    public class TreemapCard : Card, IFlow
    {
        public SpaceNode Node; public event Action<SpaceNode> Open;
        readonly List<(RectangleF r, SpaceNode n)> tiles = new List<(RectangleF, SpaceNode)>();
        int hot = -1;
        public TreemapCard() : base() { Pad = 16; }
        public int MeasureHeight(int width) => (int)S(330);
        static readonly Color[] Hues = { Color.FromArgb(51, 140, 237), Color.FromArgb(0, 168, 136), Color.FromArgb(152, 135, 239), Color.FromArgb(240, 106, 12), Color.FromArgb(214, 76, 140), Color.FromArgb(46, 170, 200), Color.FromArgb(160, 170, 40), Color.FromArgb(120, 130, 150) };
        protected override void Draw(Graphics g)
        {
            tiles.Clear(); if (Node == null) return;
            var area = Content;
            var items = Node.Children.Where(c => c.Size > 0).Take(30).ToList();
            long rest = Node.Size - items.Sum(c => c.Size);
            var vals = items.Select(c => (double)c.Size).ToList();
            if (rest > Node.Size * 0.01) vals.Add(rest);
            if (vals.Count == 0) { Theme.DrawText(g, "Dieser Ordner ist leer.", Theme.Font(13.5f), Theme.Text3, area, StringAlignment.Center); return; }
            var rects = Squarify(vals, area);
            for (int i = 0; i < rects.Count; i++)
            {
                var r = RectangleF.Inflate(rects[i], -S(1.5f), -S(1.5f)); if (r.Width < 1 || r.Height < 1) continue;
                bool isRest = i >= items.Count;
                var col = isRest ? Theme.Surface3 : Hues[i % Hues.Length];
                var fill = isRest ? col : Theme.Mix(col, Theme.Surface, Theme.Dark ? (i == hot ? 0.35f : 0.5f) : (i == hot ? 0.45f : 0.6f));
                Theme.FillRound(g, r, S(8), fill);
                if (!isRest) tiles.Add((r, items[i]));
                if (r.Width > S(70) && r.Height > S(36))
                {
                    var tc = Theme.Text;
                    Theme.DrawText(g, isRest ? "Dateien & Kleines" : items[i].Name, Theme.Font(13, true), tc, new RectangleF(r.X + S(8), r.Y + S(6), r.Width - S(14), S(20)));
                    Theme.DrawText(g, Shell.Size(isRest ? rest : items[i].Size), Theme.Font(12), Theme.Text2, new RectangleF(r.X + S(8), r.Y + S(25), r.Width - S(14), S(18)));
                }
            }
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
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int h = -1; for (int i = 0; i < tiles.Count; i++) if (tiles[i].r.Contains(e.Location)) h = i;
            Cursor = h >= 0 && tiles[h].n.Children.Count > 0 ? Cursors.Hand : Cursors.Default;
            if (h != hot) { hot = h; Invalidate(); }
        }
        protected override void OnMouseLeave(EventArgs e) { hot = -1; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseClick(MouseEventArgs e) { base.OnMouseClick(e); foreach (var t in tiles) if (t.r.Contains(e.Location)) { Open?.Invoke(t.n); return; } }
    }
}
