using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Corenook.Core;
using Corenook.Tools;

namespace Corenook.UI.Pages
{
    /// <summary>Programme: aktualisieren (winget), sauber deinstallieren, Programme-Paket für neue PCs.</summary>
    public class ProgramsPage : StackPage
    {
        readonly ChipGroup tabs = new ChipGroup("Aktualisieren", "Deinstallieren", "Neuer PC");
        int tab;

        // ---- Aktualisieren ----
        readonly ActionCard upHead = new ActionCard { Heading = "Programme aktualisieren", Icon = Icons.Download };
        readonly ListCard upList = new ListCard("Updates verfügbar") { RowH = 64, ValueWidth = 190, Visible = false };
        readonly TButton upSearch, upAll, upStop;
        List<AppUpdate> updates; bool upBusy, upSearched; CancellationTokenSource upCts; bool pendingAll;

        // ---- Deinstallieren ----
        readonly ActionCard unHead = new ActionCard { Heading = "Programme sauber deinstallieren", Icon = Icons.Trash, IconFilled = false };
        readonly TTextBox search = new TTextBox { Placeholder = "Programm suchen …" };
        readonly ChipGroup sort = new ChipGroup("Name", "Größe", "Installiert", "Zuletzt genutzt");
        readonly ListCard unList = new ListCard("Installierte Programme") { RowH = 60, ValueWidth = 150 };
        readonly ListCard leftList = new ListCard("Reste gefunden", "Diese Ordner und Registry-Einträge gehörten zum entfernten Programm") { RowH = 54, ValueWidth = 110, Visible = false };
        readonly TButton unGo, leftGo;
        List<InstalledApp> apps; readonly Dictionary<InstalledApp, TCheck> unChecks = new Dictionary<InstalledApp, TCheck>();
        readonly List<Leftover> leftovers = new List<Leftover>(); bool unBusy;

        // ---- Neuer PC ----
        readonly ActionCard bHead = new ActionCard { Heading = "Programme-Paket für neue PCs", Icon = Icons.Package };
        readonly List<ListCard> bCards = new List<ListCard>();
        readonly Dictionary<string, TCheck> bChecks = new Dictionary<string, TCheck>();
        readonly Dictionary<string, string> bState = new Dictionary<string, string>();
        readonly TButton bGo; bool bBusy; CancellationTokenSource bCts;

        public ProgramsPage() : base("Programme", "Aktualisieren, sauber entfernen und neue PCs schnell einrichten")
        {
            Body.SetTopBar(tabs);
            tabs.SelectedChanged += i => { tab = i; ShowTab(); };

            upHead.Text2 = "Corenook fragt den Windows-Paketmanager (winget), welche deiner Programme veraltet sind, und aktualisiert sie auf Wunsch – ohne dass du Webseiten absuchen musst.";
            upSearch = upHead.AddButton("Nach Updates suchen", ButtonKind.Primary, Icons.Refresh);
            upAll = upHead.AddButton("Alle aktualisieren", ButtonKind.Primary, Icons.Download); upAll.Visible = false;
            upStop = upHead.AddButton("Abbrechen", ButtonKind.Secondary); upStop.Visible = false;
            upSearch.Click += (s, e) => SearchUpdates();
            upAll.Click += (s, e) => UpdateAll();
            upStop.Click += (s, e) => upCts?.Cancel();
            Body.Add(upHead); Body.Add(upList);

            unHead.Text2 = "Wähle Programme aus und entferne sie mit dem Deinstallationsprogramm des Herstellers. Danach sucht Corenook nach zurückgebliebenen Ordnern und Registry-Einträgen.";
            var bar = new HRow { MinCellWidth = 10 }; bar.Add(search, 1.3f); bar.Add(sort, 1f);
            unHead.SetExtra(bar, 40);
            unGo = unHead.AddButton("Ausgewählte deinstallieren", ButtonKind.Danger, Icons.Trash); unGo.Enabled = false;
            unGo.Click += (s, e) => Uninstall();
            search.Box.TextChanged += (s, e) => FillApps();
            sort.SelectedChanged += i => FillApps();
            Body.Add(unHead); Body.Add(leftList); Body.Add(unList);
            leftGo = unHead.AddButton("Ausgewählte Reste löschen", ButtonKind.Danger, Icons.Trash); leftGo.Visible = false;
            leftGo.Click += (s, e) => RemoveLeftovers();

            bHead.Text2 = "Hake an, was du brauchst – Corenook installiert alles nacheinander in der aktuellen Version direkt vom Hersteller. Ideal nach dem Neuaufsetzen.";
            bGo = bHead.AddButton("Ausgewählte installieren", ButtonKind.Primary, Icons.Download); bGo.Enabled = false;
            var bStop = bHead.AddButton("Abbrechen", ButtonKind.Secondary); bStop.Visible = false;
            bGo.Click += (s, e) => InstallBundle(bStop);
            bStop.Click += (s, e) => bCts?.Cancel();
            Body.Add(bHead);
            foreach (var (cat, items) in Bundle.Catalog) { var lc = new ListCard(cat) { RowH = 56, ValueWidth = 170 }; lc.Tag = cat; bCards.Add(lc); Body.Add(lc); }
            ShowTab();
        }

        void ShowTab()
        {
            upHead.Visible = tab == 0; upList.Visible = tab == 0 && updates != null && updates.Count > 0;
            unHead.Visible = unList.Visible = tab == 1; leftList.Visible = tab == 1 && leftovers.Count > 0;
            bHead.Visible = tab == 2;
            if (tab == 1 && apps == null) LoadApps();
            if (tab == 0 && !upSearched && !upBusy) SearchUpdates();
            FillBundle();
            Relayout();
        }

        // ================= Aktualisieren =================
        async void SearchUpdates()
        {
            if (upBusy) return; upBusy = true; upSearched = true;
            upSearch.Enabled = false; upAll.Visible = false;
            upHead.Heading = "Suche nach Updates …"; upHead.Progress.Visible = true; upHead.Progress.Value = -1; upHead.ProgressText = "Das dauert beim ersten Mal bis zu einer Minute"; upHead.Refresh2();
            upCts = new CancellationTokenSource();
            var res = await Task.Run(() => Winget.Outdated(upCts.Token));
            upBusy = false; upSearch.Enabled = true; upHead.Progress.Visible = false; upHead.ProgressText = null;
            if (res == null) { updates = new List<AppUpdate>(); upHead.Heading = "Suche nicht möglich"; upHead.Text2 = Winget.LastError; upHead.IconColor = Theme.Warn; }
            else
            {
                updates = res; upHead.IconColor = Color.Empty;
                upHead.Heading = res.Count == 0 ? "Alle Programme sind aktuell" : res.Count == 1 ? "1 Programm kann aktualisiert werden" : res.Count + " Programme können aktualisiert werden";
                upHead.Text2 = res.Count == 0 ? "Für keines deiner über winget bekannten Programme gibt es eine neuere Version." : "Programme, die gerade laufen, solltest du vorher schließen. Manche Installer zeigen kurz ein eigenes Fenster.";
                upAll.Visible = res.Count > 0;
            }
            upSearch.Text = "Erneut suchen"; upSearch.Kind = ButtonKind.Secondary;
            FillUpdates(); ShowTab();
            if (pendingAll) { pendingAll = false; UpdateAll(); }
        }

        void FillUpdates()
        {
            if (updates == null) return;
            upList.SetRows(updates.Select(u =>
            {
                var row = new ListRow
                {
                    Icon = u.State == "ok" ? (Action<Graphics, RectangleF, Color>)Icons.Ok : u.State == "fehler" ? Icons.Warning : Icons.Package,
                    IconColor = u.State == "ok" ? Theme.Good : u.State == "fehler" ? Theme.Critical : (Color?)null,
                    Title = u.Name, Sub = u.State == "läuft" || u.State == "fehler" ? u.Message : App.View == 2 ? u.Id : null,
                    Value = u.State == "ok" ? u.Available : u.Version + " → " + u.Available, ValueSub = u.State == "ok" ? (u.Message ?? "aktualisiert") : u.State == "läuft" ? "wird aktualisiert" : u.State == "wartet" ? "wartet" : null,
                };
                if (u.State == "" || u.State == "fehler") { var uu = u; row.Right.Add(Ui2.Btn(u.State == "fehler" ? "Erneut" : "Aktualisieren", () => UpdateOne(new List<AppUpdate> { uu }))); }
                return row;
            }));
            Relayout();
        }

        /// <summary>Alle veralteten Programme aktualisieren (auch vom PC-Check aus).</summary>
        public void UpdateAll()
        {
            if (tab != 0) { tabs.Selected = 0; tab = 0; tabs.Invalidate(); ShowTab(); }
            if (updates == null || upBusy) { pendingAll = true; if (!upBusy) SearchUpdates(); return; }
            UpdateOne(updates.Where(u => u.State != "ok").ToList());
        }

        async void UpdateOne(List<AppUpdate> list)
        {
            if (upBusy || list.Count == 0) return;
            upBusy = true; upCts = new CancellationTokenSource(); var ct = upCts.Token;
            upSearch.Enabled = upAll.Enabled = false; upStop.Visible = true;
            foreach (var u in list) { u.State = "wartet"; u.Message = null; }
            upHead.Progress.Visible = true; upHead.Refresh2();
            int i = 0, ok = 0;
            foreach (var u in list)
            {
                if (ct.IsCancellationRequested) { u.State = ""; continue; }
                u.State = "läuft"; u.Message = "Wird vorbereitet …"; upHead.Progress.Value = (float)i / list.Count; upHead.ProgressText = u.Name; FillUpdates(); upHead.Refresh2();
                var uu = u;
                var err = await Task.Run(() => Winget.Run("upgrade", uu.Id, m => BeginInvoke(new Action(() => { if (uu.State == "läuft") { uu.Message = m; FillUpdates(); } })), ct));
                bool success = err == null || err.StartsWith("Erfolgreich") || err.StartsWith("Ist bereits");
                u.State = success ? "ok" : ct.IsCancellationRequested ? "" : "fehler"; u.Message = success ? (err != null && err.Contains("Neustart") ? "Neustart nötig" : null) : err;
                if (success) ok++;
                i++; FillUpdates();
            }
            upBusy = false; upStop.Visible = false; upSearch.Enabled = upAll.Enabled = true;
            upHead.Progress.Visible = false; upHead.ProgressText = null;
            int fail = list.Count(u => u.State == "fehler");
            upHead.Heading = ct.IsCancellationRequested ? "Abgebrochen – " + ok + " aktualisiert" : fail == 0 ? (ok == 1 ? "1 Programm aktualisiert" : ok + " Programme aktualisiert") : ok + " aktualisiert, " + fail + " fehlgeschlagen";
            upHead.Text2 = fail > 0 ? "Bei den markierten Programmen steht, was schiefging. Meist hilft es, das Programm zu schließen und es erneut zu versuchen." : "Fertig. Falls ein Programm einen Neustart verlangt, steht es in der Liste.";
            upAll.Visible = updates.Any(u => u.State != "ok");
            FillUpdates(); upHead.Refresh2();
        }

        // ================= Deinstallieren =================
        string preselect;
        /// <summary>Von außen (z. B. Speicherplatz-Empfehlungen): Deinstallieren-Tab öffnen und dieses Programm anhaken.</summary>
        public void PreselectUninstall(string name)
        {
            preselect = name; search.Text = name;
            if (tab != 1) { tabs.Selected = 1; tab = 1; tabs.Invalidate(); }
            ShowTab(); FillApps();
        }

        async void LoadApps()
        {
            unHead.Progress.Visible = true; unHead.Progress.Value = -1; unHead.Refresh2();
            apps = await Task.Run(() => Programs.List());
            unHead.Progress.Visible = false; unHead.Refresh2();
            FillApps();
        }

        void FillApps()
        {
            if (apps == null) return;
            var q = search.Text.Trim();
            IEnumerable<InstalledApp> list = apps.Where(a => q.Length == 0 || a.Name.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0 || a.Publisher.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0);
            if (App.View == 0) list = list.Where(a => !a.System);
            list = sort.Selected == 1 ? list.OrderByDescending(a => a.Size) : sort.Selected == 2 ? list.OrderByDescending(a => a.Installed) : sort.Selected == 3 ? list.OrderBy(a => a.LastUsed == DateTime.MinValue ? DateTime.MaxValue : a.LastUsed) : list;
            var shown = list.ToList();
            unList.Title = shown.Count == apps.Count ? apps.Count + " Programme installiert" : shown.Count + " von " + apps.Count + " Programmen";
            unList.Subtitle = App.View > 0 ? "Sortieren: " + sort.Items[sort.Selected] : null;
            unList.SetRows(shown.Select(a =>
            {
                if (!unChecks.TryGetValue(a, out var chk)) { chk = new TCheck("", false); chk.CheckedChanged += v => UpdateUnGo(); unChecks[a] = chk; }
                if (preselect != null && a.Name == preselect) { chk.Checked = true; preselect = null; BeginInvoke(new Action(UpdateUnGo)); }
                chk.Enabled = !unBusy;
                var r = new ListRow
                {
                    Icon = Icons.Package, IconColor = a.System ? Theme.Text3 : (Color?)null, Title = a.Name,
                    Sub = string.Join(" · ", new[] { a.Publisher, a.Version, a.Installed != DateTime.MinValue ? "installiert " + a.Installed.ToString("dd.MM.yyyy", AppInfo.De) : null }.Where(x => !string.IsNullOrEmpty(x))),
                    Value = a.Size > 0 ? Shell.Size(a.Size) : "", ValueSub = a.LastUsed != DateTime.MinValue ? "genutzt " + Ui2.Ago(a.LastUsed) : null,
                    Badge = a.System ? "System" : null, BadgeColor = Theme.Text3,
                };
                r.Right.Add(chk); r.Click = () => { chk.Checked = !chk.Checked; chk.Invalidate(); UpdateUnGo(); };
                return r;
            }));
            Relayout();
        }

        void UpdateUnGo()
        {
            int n = unChecks.Count(k => k.Value.Checked);
            unGo.Enabled = n > 0 && !unBusy;
            unGo.Text = n > 1 ? n + " Programme deinstallieren" : "Ausgewählte deinstallieren";
            unHead.Refresh2();
        }

        async void Uninstall()
        {
            var sel = unChecks.Where(k => k.Value.Checked).Select(k => k.Key).ToList();
            if (sel.Count == 0 || unBusy) return;
            var sys = sel.Where(a => a.System).ToList();
            var msg = (sel.Count == 1 ? "„" + sel[0].Name + "“ wird" : sel.Count + " Programme werden") + " mit dem Deinstallationsprogramm des Herstellers entfernt. Folge den Fenstern, die sich öffnen.\n\nDanach sucht Corenook nach Resten." +
                (sys.Count > 0 ? "\n\nAchtung: " + string.Join(", ", sys.Select(a => a.Name)) + " wird von anderen Programmen gebraucht. Entferne es nur, wenn du sicher bist." : "");
            if (TDialog.Ask(App.Main, "Deinstallieren?", msg, "Deinstallieren", "Abbrechen", true) != DialogResult.OK) return;
            unBusy = true; unGo.Enabled = false; leftovers.Clear();
            unHead.Progress.Visible = true; unHead.Refresh2();
            int i = 0, removed = 0; var errors = new List<string>();
            foreach (var a in sel)
            {
                unHead.Heading = "Deinstalliere " + a.Name + " …"; unHead.Progress.Value = (float)i++ / sel.Count; unHead.ProgressText = "Warte auf das Deinstallationsprogramm"; unHead.Refresh2();
                var aa = a;
                var (ok, err, rest) = await Task.Run(() => { bool o = Programs.RunUninstaller(aa, out var e); bool gone = o && !Programs.Exists(aa); return (gone, e ?? (o && !gone ? "wurde nicht entfernt" : null), gone ? Programs.FindLeftovers(aa) : new List<Leftover>()); });
                if (ok) { removed++; apps.Remove(a); unChecks.Remove(a); leftovers.AddRange(rest); }
                else errors.Add(a.Name + ": " + (err ?? "abgebrochen"));
            }
            unBusy = false; unHead.Progress.Visible = false; unHead.ProgressText = null;
            unHead.Heading = removed == sel.Count ? (removed == 1 ? "Programm entfernt" : removed + " Programme entfernt") : removed + " von " + sel.Count + " entfernt";
            unHead.Text2 = (errors.Count > 0 ? "Nicht entfernt: " + string.Join("; ", errors) + ". " : "") + (leftovers.Count > 0 ? "Corenook hat Reste gefunden – sieh sie dir unten an." : removed > 0 ? "Keine Reste gefunden." : "");
            FillLeftovers(); FillApps(); UpdateUnGo(); ShowTab();
        }

        void FillLeftovers()
        {
            leftList.SetRows(leftovers.Select(l =>
            {
                var chk = new TCheck("", l.Selected); var ll = l; chk.CheckedChanged += v => ll.Selected = v;
                var r = new ListRow { Icon = l.IsRegistry ? (Action<Graphics, RectangleF, Color>)Icons.Gear : Icons.Folder, Title = l.Path, Value = l.IsRegistry ? "Registry" : Shell.Size(l.Size) };
                r.Right.Add(chk); return r;
            }));
            leftList.Footer = leftovers.Count > 0 ? "Gelöscht wird endgültig (nicht in den Papierkorb). Entferne Häkchen bei allem, was du behalten willst – z. B. Spielstände oder Einstellungen, falls du das Programm später neu installierst." : null;
            leftGo.Visible = leftovers.Count > 0; unHead.Refresh2();
            Relayout();
        }

        void RemoveLeftovers()
        {
            var sel = leftovers.Where(l => l.Selected).ToList(); if (sel.Count == 0) return;
            if (TDialog.Ask(App.Main, "Reste löschen?", sel.Count + " Einträge werden endgültig gelöscht. Fortfahren?", "Löschen", "Abbrechen", true) != DialogResult.OK) return;
            int ok = Programs.RemoveLeftovers(sel, out int failed);
            leftovers.RemoveAll(l => sel.Contains(l));
            unHead.Text2 = ok + " Reste gelöscht" + (failed > 0 ? ", " + failed + " ließen sich nicht löschen (werden gerade benutzt)." : ".");
            FillLeftovers(); ShowTab();
        }

        // ================= Neuer PC =================
        void FillBundle()
        {
            foreach (var lc in bCards)
            {
                var cat = (string)lc.Tag; var items = Bundle.Catalog.First(c => c.cat == cat).items.Where(x => App.View == 2 || !x.Pro).ToList();
                lc.Visible = tab == 2 && items.Count > 0;
                if (!lc.Visible) continue;
                lc.SetRows(items.Select(it =>
                {
                    if (!bChecks.TryGetValue(it.Id, out var chk)) { chk = new TCheck("", false); chk.CheckedChanged += v => UpdateBGo(); bChecks[it.Id] = chk; }
                    chk.Enabled = !bBusy;
                    bState.TryGetValue(it.Id, out var st);
                    var r = new ListRow { Icon = st == "ok" ? (Action<Graphics, RectangleF, Color>)Icons.Ok : st != null && st.StartsWith("Fehler") ? Icons.Warning : Icons.Package, IconColor = st == "ok" ? Theme.Good : st != null && st.StartsWith("Fehler") ? Theme.Critical : (Color?)null, Title = it.Name, Sub = st != null && st != "ok" && st != "wartet" ? st : it.Desc, Value = st == "ok" ? "installiert" : st == "wartet" ? "wartet" : null };
                    r.Right.Add(chk); r.Click = () => { if (!bBusy) { chk.Checked = !chk.Checked; chk.Invalidate(); UpdateBGo(); } };
                    return r;
                }));
            }
        }

        void UpdateBGo()
        {
            int n = bChecks.Count(k => k.Value.Checked && (!bState.TryGetValue(k.Key, out var s) || s != "ok"));
            bGo.Enabled = n > 0 && !bBusy; bGo.Text = n > 0 ? n + (n == 1 ? " Programm installieren" : " Programme installieren") : "Ausgewählte installieren";
            bHead.Refresh2();
        }

        async void InstallBundle(TButton stop)
        {
            var ids = bChecks.Where(k => k.Value.Checked && (!bState.TryGetValue(k.Key, out var s) || s != "ok")).Select(k => k.Key).ToList();
            if (ids.Count == 0 || bBusy) return;
            bBusy = true; bCts = new CancellationTokenSource(); var ct = bCts.Token; stop.Visible = true; bGo.Enabled = false;
            foreach (var id in ids) bState[id] = "wartet";
            bHead.Progress.Visible = true; FillBundle(); bHead.Refresh2();
            int i = 0, ok = 0;
            foreach (var id in ids)
            {
                if (ct.IsCancellationRequested) { bState.Remove(id); continue; }
                var name = Bundle.Catalog.SelectMany(c => c.items).First(x => x.Id == id).Name;
                bHead.Heading = "Installiere " + name + " …"; bHead.Progress.Value = (float)i++ / ids.Count; bHead.ProgressText = i + " von " + ids.Count; bState[id] = "Wird vorbereitet …"; FillBundle(); bHead.Refresh2();
                var iid = id;
                var err = await Task.Run(() => Winget.Run("install", iid, m => BeginInvoke(new Action(() => { if (bState.TryGetValue(iid, out var cur) && cur != "ok") { bState[iid] = m; FillBundle(); } })), ct));
                bool success = err == null || err.StartsWith("Ist bereits") || err.StartsWith("Erfolgreich");
                bState[id] = success ? "ok" : ct.IsCancellationRequested ? null : "Fehler: " + err;
                if (bState[id] == null) bState.Remove(id);
                if (success) ok++;
                FillBundle();
            }
            bBusy = false; stop.Visible = false; bHead.Progress.Visible = false; bHead.ProgressText = null;
            bHead.Heading = ok == ids.Count ? (ok == 1 ? "1 Programm installiert" : ok + " Programme installiert") : ok + " von " + ids.Count + " installiert";
            bHead.Text2 = ok == ids.Count ? "Fertig! Die Programme findest du im Startmenü." : "Bei den markierten Programmen steht, was schiefging.";
            FillBundle(); UpdateBGo();
        }

        public override void OnShown() { base.OnShown(); FillApps(); FillUpdates(); FillBundle(); ShowTab(); }
    }
}
