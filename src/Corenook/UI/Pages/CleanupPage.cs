using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Corenook.Core;
using Corenook.SystemTools;

namespace Corenook.UI.Pages
{
    /// <summary>Aufräumen: überflüssige Dateien finden und löschen.</summary>
    public class CleanupPage : StackPage
    {
        readonly ActionCard head = new ActionCard { Heading = "Speicherplatz freigeben", Icon = Icons.Broom };
        readonly TButton scanBtn, cleanBtn;
        readonly Dictionary<string, ListCard> groups = new Dictionary<string, ListCard>();
        readonly ActionCard winOld = new ActionCard { Heading = "Alte Windows-Version gefunden", Icon = Icons.Folder, IconFilled = false, Visible = false };
        List<CleanCategory> cats = new List<CleanCategory>();
        readonly Dictionary<string, TCheck> checks = new Dictionary<string, TCheck>();
        CancellationTokenSource cts; bool busy, cleaned;

        public CleanupPage() : base("Aufräumen", "Temporäre Dateien, Browser-Zwischenspeicher und Update-Reste entfernen")
        {
            scanBtn = head.AddButton("Erneut prüfen", ButtonKind.Secondary, Icons.Refresh);
            cleanBtn = head.AddButton("Jetzt aufräumen", ButtonKind.Primary, Icons.Trash);
            head.Text2 = "Corenook sucht nach Dateien, die gefahrlos gelöscht werden können …";
            Body.Add(head);
            foreach (var (key, title, sub) in new[] { ("Windows", "Windows", "Reste von Updates, Installationen und Abstürzen"), ("Browser", "Browser", "Nur der Zwischenspeicher – Verlauf, Passwörter und Anmeldungen bleiben erhalten"), ("Programme", "Programme", "Zwischenspeicher anderer Programme") })
            {
                var lc = new ListCard(title, sub) { RowH = 58, ValueWidth = 130, Visible = false };
                groups[key] = lc; Body.Add(lc);
            }
            winOld.Text2 = "Nach einem großen Windows-Update bleibt die alte Version im Ordner „Windows.old“ zurück – oft 10 GB und mehr. Sie wird nur für ein Zurücksetzen auf die alte Version gebraucht und lässt sich sicher über die Windows-Datenträgerbereinigung entfernen (dort „Systemdateien bereinigen“ → „Vorherige Windows-Installation(en)“).";
            var wb = winOld.AddButton("Datenträgerbereinigung öffnen", ButtonKind.Secondary, Icons.External);
            wb.Click += (s, e) => { try { System.Diagnostics.Process.Start("cleanmgr.exe", "/d " + Path.GetPathRoot(Environment.SystemDirectory).TrimEnd('\\')); } catch (Exception ex) { Log.Write("cleanmgr: " + ex.Message); } };
            Body.Add(winOld);
            scanBtn.Click += (s, e) => ScanAll();
            cleanBtn.Click += (s, e) => CleanSelected();
            cleanBtn.Enabled = false;
            ScanAll();
        }

        static string SizeText(long b) => b <= 0 ? "0 MB" : b >= 1_000_000_000 ? (b / 1e9).ToString("0.0", AppInfo.De) + " GB" : b >= 1_000_000 ? (b / 1e6).ToString("0", AppInfo.De) + " MB" : Math.Max(1, b / 1000).ToString("0", AppInfo.De) + " KB";
        static long FreeSystem() { try { return new DriveInfo(Path.GetPathRoot(AppInfo.IsWindows ? Environment.SystemDirectory : Path.GetTempPath())).AvailableFreeSpace; } catch { return -1; } }

        async void ScanAll()
        {
            if (busy) return;
            busy = true; cleaned = false; cts = new CancellationTokenSource();
            scanBtn.Enabled = cleanBtn.Enabled = false;
            head.Heading = "Suche überflüssige Dateien …"; head.Progress.Visible = true; head.Progress.Value = 0; head.ProgressText = ""; head.Refresh2();
            try
            {
                cats = await Task.Run(() => Cleaner.Categories());
                Fill();
                for (int i = 0; i < cats.Count; i++)
                {
                    var c = cats[i];
                    head.ProgressText = c.Name;  head.Progress.Value = (float)i / cats.Count; head.Invalidate();
                    await Task.Run(() => { try { Cleaner.Scan(c, cts.Token); } catch (OperationCanceledException) { throw; } catch (Exception ex) { Log.Write("Aufräumen scannen " + c.Key + ": " + ex.Message); c.Scanned = true; } });
                    Fill();
                }
            }
            catch (Exception ex) { Log.Write("Aufräumen: " + ex); }
            head.Progress.Visible = false; head.ProgressText = null;
            winOld.Visible = Cleaner.HasWindowsOld;
            busy = false; scanBtn.Enabled = true;
            Fill();   // Häkchen wieder freigeben (während der Suche gesperrt)
            UpdateHead();
        }

        void Fill()
        {
            var vis = cats.Where(c => App.Advanced || !c.Advanced).ToList();
            foreach (var kv in groups)
            {
                var rows = vis.Where(c => c.Group == kv.Key).OrderByDescending(c => c.Size).Select(c =>
                {
                    if (!checks.TryGetValue(c.Key, out var chk))
                    {
                        chk = new TCheck("", c.DefaultOn); var cc = c; var ck = chk;
                        chk.CheckedChanged += v =>
                        {
                            // Bei riskanten Bereichen vor dem Ankreuzen erklären, was passieren kann
                            if (v && cc.Risk >= 2 && !busy && TDialog.Ask(App.Main, "Vorsicht: " + cc.Name, cc.Info, "Trotzdem auswählen", "Abbrechen", true) != DialogResult.OK) { ck.Checked = false; ck.Invalidate(); return; }
                            UpdateHead();
                        };
                        checks[c.Key] = chk;
                    }
                    chk.Enabled = !busy;
                    var r = new ListRow
                    {
                        Icon = kv.Key == "Browser" ? (Action<Graphics, RectangleF, Color>)Icons.Network : c.Key == "bin" ? Icons.Trash : kv.Key == "Programme" ? Icons.Chip : Icons.Folder,
                        Title = c.Name, Sub = c.Desc,
                        Value = !c.Scanned ? "…" : cleaned && c.Freed > 0 ? "− " + SizeText(c.Freed) : SizeText(c.Size),
                        ValueSub = !c.Scanned ? "wird geprüft" : cleaned && checks[c.Key].Checked ? (c.Failed > 0 ? c.Failed + " in Benutzung" : "entfernt") : c.Files > 0 ? c.Files.ToString("N0", AppInfo.De) + " Dateien" : "",
                        Dim = c.Scanned && c.Size == 0,
                        Badge = c.Risk >= 2 ? "Vorsicht" : c.Risk == 1 ? "Hinweis" : null,
                        BadgeColor = c.Risk >= 2 ? Theme.Warn : Theme.Text3,
                    };
                    if (!string.IsNullOrEmpty(c.Info)) { var ci = c; r.Info = () => TDialog.Ask(App.Main, ci.Name, ci.Info, "Verstanden", null); }
                    r.Right.Add(chk);
                    return r;
                }).ToList();
                kv.Value.Visible = rows.Count > 0;
                kv.Value.SetRows(rows);
            }
            Relayout();
        }

        void UpdateHead()
        {
            if (busy) return;
            var sel = cats.Where(c => checks.TryGetValue(c.Key, out var k) && k.Checked && (App.Advanced || !c.Advanced)).ToList();
            long total = sel.Sum(c => c.Size);
            long free = FreeSystem();
            if (!cleaned)
            {
                head.Heading = total > 0 ? SizeText(total) + " können freigegeben werden" : "Alles sauber";
                head.Text2 = (total > 0 ? "Ausgewählt: " + sel.Count(c => c.Size > 0) + (sel.Count(c => c.Size > 0) == 1 ? " Bereich. " : " Bereiche. ") : "In den ausgewählten Bereichen gibt es nichts zu löschen. ") +
                             (free >= 0 ? "Frei auf dem Systemlaufwerk: " + SizeText(free) + ". " : "") +
                             "Dateien, die gerade benutzt werden, überspringt Corenook automatisch. Schließe am besten vorher deine Browser.";
            }
            cleanBtn.Enabled = total > 0;
            head.Refresh2();
        }

        async void CleanSelected()
        {
            if (busy) return;
            var sel = cats.Where(c => checks.TryGetValue(c.Key, out var k) && k.Checked && c.Size > 0 && (App.Advanced || !c.Advanced)).ToList();
            if (sel.Count == 0) return;
            var risky = sel.Where(c => c.Risk >= 2).ToList();
            if (risky.Count > 0 && TDialog.Ask(App.Main, "Wirklich aufräumen?", "Ausgewählt sind Bereiche, bei denen es Folgen haben kann:\n" + string.Join("\n", risky.Select(c => "• " + c.Name + (c.Key == "bin" ? " – Dateien sind endgültig weg" : c.Key == "shader" ? " – Spiele bauen den Cache neu auf und ruckeln anfangs" : c.Key == "spotify" ? " – Offline-Downloads müssen evtl. neu geladen werden" : ""))) + "\n\nFortfahren?", "Aufräumen", "Abbrechen", true) != DialogResult.OK) return;
            busy = true; cts = new CancellationTokenSource(); scanBtn.Enabled = cleanBtn.Enabled = false;
            foreach (var k in checks.Values) k.Enabled = false;
            long before = FreeSystem();
            head.Heading = "Räume auf …"; head.Progress.Visible = true; head.Refresh2();
            for (int i = 0; i < sel.Count; i++)
            {
                var c = sel[i];
                head.ProgressText = c.Name; head.Progress.Value = (float)i / sel.Count; head.Invalidate();
                await Task.Run(() => { try { Cleaner.Clean(c, cts.Token); } catch (Exception ex) { Log.Write("Aufräumen " + c.Key + ": " + ex.Message); } });
            }
            long freed = sel.Sum(c => c.Freed); int failed = sel.Sum(c => c.Failed);
            foreach (var c in sel) { c.Size = Math.Max(0, c.Size - c.Freed); }
            cleaned = true; busy = false;
            head.Progress.Visible = false; head.ProgressText = null;
            head.Heading = SizeText(freed) + " freigegeben";
            long after = FreeSystem();
            head.Text2 = (failed > 0 ? failed.ToString("N0", AppInfo.De) + " Dateien wurden gerade benutzt und übersprungen – nach einem Neustart lassen sie sich meist löschen. " : "Alle ausgewählten Dateien wurden entfernt. ") +
                         (after >= 0 ? "Jetzt frei auf dem Systemlaufwerk: " + SizeText(after) + "." : "");
            foreach (var k in checks.Values) k.Enabled = true;
            scanBtn.Enabled = true; cleanBtn.Enabled = false;
            Fill(); head.Refresh2();
        }

        public override void OnShown() { base.OnShown(); if (!busy && cats.Count > 0) Fill(); }
    }
}
