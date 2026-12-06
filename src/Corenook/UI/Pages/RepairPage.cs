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
    /// <summary>Reparatur-Assistent und Wiederherstellungspunkte.</summary>
    public class RepairPage : StackPage
    {
        readonly ActionCard head = new ActionCard { Heading = "Reparatur-Assistent", Icon = Icons.Wrench };
        readonly ListCard steps = new ListCard("Reparaturen", "Fahre über einen Eintrag und klicke auf „i“ für eine genaue Erklärung") { RowH = 66, ValueWidth = 110 };
        readonly LogCard log = new LogCard { Visible = false };
        readonly ActionCard rpHead = new ActionCard { Heading = "Wiederherstellungspunkte", Icon = Icons.Restore, IconFilled = false };
        readonly ListCard rpList = new ListCard("Vorhandene Punkte") { RowH = 58, ValueWidth = 190 };
        readonly Dictionary<string, string> results = new Dictionary<string, string>();
        readonly Dictionary<string, bool> resultOk = new Dictionary<string, bool>();
        string running; CancellationTokenSource cts;

        public RepairPage() : base("Reparatur", "Windows-Probleme mit Bordmitteln beheben – verständlich erklärt")
        {
            head.Text2 = "Wenn Windows spinnt, helfen oft diese Werkzeuge von Microsoft. Am besten der Reihe nach: erst Systemdateien prüfen, dann Windows-Abbild reparieren. " + (Native.IsAdmin() || AppInfo.Fake ? "" : "Achtung: Corenook läuft ohne Administratorrechte – die meisten Reparaturen brauchen sie.");
            Body.Add(head); Body.Add(new SafetyNote("Die Reparaturen greifen tief in Windows ein und können lange dauern.")); Body.Add(log); Body.Add(steps);
            rpHead.Text2 = "Ein Wiederherstellungspunkt sichert Systemdateien, Treiber und Registry. Geht nach einer Änderung etwas schief, setzt du Windows damit auf diesen Stand zurück – deine eigenen Dateien bleiben unberührt.";
            var create = rpHead.AddButton("Jetzt erstellen", ButtonKind.Primary, Icons.Plus);
            var open = rpHead.AddButton("Systemwiederherstellung öffnen", ButtonKind.Secondary, Icons.External);
            create.Click += async (s, e) =>
            {
                create.Enabled = false; rpHead.Progress.Visible = true; rpHead.Progress.Value = -1; rpHead.ProgressText = "Wird erstellt – das dauert bis zu einer Minute"; rpHead.Refresh2();
                string msg = null; bool ok = await Task.Run(() =>
                {
                    if (!RestorePoints.Enabled() && !RestorePoints.Enable(out var e2)) { msg = e2; return false; }
                    return RestorePoints.Create("Corenook – manuell (" + DateTime.Now.ToString("dd.MM.yyyy HH:mm", AppInfo.De) + ")", out msg);
                });
                rpHead.Progress.Visible = false; rpHead.ProgressText = null; create.Enabled = true;
                if (!ok) TDialog.Ask(App.Main, "Nicht erstellt", msg, "OK", null);
                FillPoints();
            };
            open.Click += (s, e) => { if (!AppInfo.Fake) Shell.Start("rstrui.exe"); };
            Body.Add(rpHead); Body.Add(rpList);
            log.Stop.Click += (s, e) => cts?.Cancel();
            FillSteps(); FillPoints();
        }

        void FillSteps()
        {
            var list = Repair.Steps.Where(s => !s.Pro || App.Advanced).ToList();
            steps.SetRows(list.Select(st =>
            {
                results.TryGetValue(st.Key, out var res); resultOk.TryGetValue(st.Key, out var ok);
                var row = new ListRow
                {
                    Icon = res == null ? (Action<Graphics, RectangleF, Color>)Icons.Wrench : ok ? Icons.Ok : Icons.Warning,
                    IconColor = res == null ? (Color?)null : ok ? Theme.Good : Theme.Warn,
                    Title = st.Title, Sub = res ?? st.Short, Value = running == st.Key ? "läuft …" : st.Duration, Badge = st.Restart ? "Neustart" : null, BadgeColor = Theme.Text3,
                };
                var s2 = st; row.Info = () => TDialog.Ask(App.Main, s2.Title, s2.Explain, "Verstanden", null);
                var b = Ui2.Btn(running == st.Key ? "Läuft" : "Starten", () => RunStep(s2), ButtonKind.Secondary); b.Enabled = running == null;
                row.Right.Add(b);
                return row;
            }));
            Relayout();
        }

        async void RunStep(RepairStep st)
        {
            if (running != null) return;
            if (TDialog.Ask(App.Main, st.Title, st.Explain + "\n\nDauer: " + (st.Duration == "Sekunden" ? "nur wenige Sekunden" : "etwa " + st.Duration) + "." + (st.Restart ? " Danach ist ein Neustart nötig." : ""), "Starten", "Abbrechen") != DialogResult.OK) return;
            running = st.Key; cts = new CancellationTokenSource(); results.Remove(st.Key);
            log.Title = st.Title; log.Clear(); log.Visible = true; log.Stop.Visible = true; FillSteps();
            var ct = cts.Token;
            var (ok, summary) = await Task.Run(() => { try { return st.Run(l => BeginInvoke(new Action(() => log.Append(l))), ct); } catch (Exception ex) { Log.Write("Reparatur " + st.Key + ": " + ex); return (false, "Fehler: " + ex.Message); } });
            running = null; results[st.Key] = summary; resultOk[st.Key] = ok;
            log.Append(""); log.Append((ok ? "✔ " : "✖ ") + summary); log.Stop.Visible = false;
            FillSteps();
            if (ok && st.Restart && TDialog.Ask(App.Main, "Jetzt neu starten?", summary, "Neu starten", "Später") == DialogResult.OK && !AppInfo.Fake)
                Shell.Start("shutdown.exe", "/r /t 5 /c \"Neustart nach Reparatur (Corenook)\"");
        }

        async void FillPoints()
        {
            string err = null;
            var pts = await Task.Run(() => RestorePoints.List(out err));
            bool on = await Task.Run(() => RestorePoints.Enabled());
            rpList.EmptyText = err != null ? "Konnte nicht gelesen werden: " + err : on ? "Noch keine Wiederherstellungspunkte" : "Der Computerschutz ist ausgeschaltet – „Jetzt erstellen“ schaltet ihn ein.";
            rpList.SetRows(pts.Select(p =>
            {
                var row = new ListRow { Icon = Icons.Restore, Title = p.Description, Sub = RestorePoints.TypeName(p.Type), Value = p.Created.ToString("dd.MM.yyyy", AppInfo.De), ValueSub = p.Created.ToString("HH:mm", AppInfo.De) + " Uhr · " + Ui2.Ago(p.Created) };
                if (App.Advanced)
                {
                    var pp = p;
                    row.Right.Add(Ui2.Btn("Löschen", () =>
                    {
                        if (TDialog.Ask(App.Main, "Punkt löschen?", "„" + pp.Description + "“ vom " + pp.Created.ToString("dd.MM.yyyy HH:mm", AppInfo.De) + " wird gelöscht. Auf diesen Stand kannst du dann nicht mehr zurück.", "Löschen", "Abbrechen", true) != DialogResult.OK) return;
                        if (!RestorePoints.Delete(pp, out var e2)) TDialog.Ask(App.Main, "Nicht gelöscht", e2, "OK", null);
                        FillPoints();
                    }, ButtonKind.Ghost));
                }
                return row;
            }));
            rpList.Footer = pts.Count > 0 ? "Zum Zurücksetzen: „Systemwiederherstellung öffnen“ und den gewünschten Punkt auswählen. Windows startet dabei neu." : null;
            Relayout();
        }

        public override void OnShown() { base.OnShown(); FillSteps(); }
    }

    /// <summary>Karte mit Live-Ausgabe eines Befehls.</summary>
    public class LogCard : Card, IFlow
    {
        readonly TextBox box = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.None, WordWrap = true };
        public readonly TButton Stop = new TButton("Abbrechen", ButtonKind.Secondary) { FontSize = 12.5f, Visible = false };
        readonly List<string> lines = new List<string>();
        public LogCard() : base("Ausgabe") { Pad = 18; Controls.Add(box); Controls.Add(Stop); box.Font = new Font(FontFamily.GenericMonospace, Theme.S(9.5f) / Theme.Scale * 1f); }
        public int MeasureHeight(int width) => (int)S(250);
        public void Clear() { lines.Clear(); box.Text = ""; }
        public void Append(string l)
        {
            // Fortschrittszeilen (gleicher Anfang) ersetzen statt anhängen
            if (lines.Count > 0 && l.Length > 6 && lines[lines.Count - 1].Length > 6 && (l.StartsWith("[") && lines[lines.Count - 1].StartsWith("[") || l.StartsWith("Arbeite") && lines[lines.Count - 1].StartsWith("Arbeite") || l.Contains("%") && lines[lines.Count - 1].Contains("%") && l.Substring(0, 6) == lines[lines.Count - 1].Substring(0, 6))) lines[lines.Count - 1] = l;
            else lines.Add(l);
            if (lines.Count > 400) lines.RemoveRange(0, lines.Count - 400);
            box.Text = string.Join("\r\n", lines); box.SelectionStart = box.Text.Length; box.ScrollToCaret();
        }
        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e); var c = Content;
            box.SetBounds((int)c.X, (int)c.Y + (int)S(4), (int)c.Width, (int)c.Height - (int)S(4));
            int bw = Stop.PreferredWidth() + (int)S(6); Stop.SetBounds((int)(CardRect.Right - S(Pad) - bw), (int)(CardRect.Y + S(Pad) - S(6)), bw, (int)S(32));
        }
        protected override void Draw(Graphics g) { box.BackColor = Theme.Surface; box.ForeColor = Theme.Text2; }
    }
}
