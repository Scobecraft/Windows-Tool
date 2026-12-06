using System;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Corenook.Core;
using Corenook.Online;
using Corenook.Recording;

namespace Corenook.UI.Pages
{
    /// <summary>Unter dem Benchmark-Ergebnis: freiwillig hochladen und mit anderen vergleichen (Name optional).</summary>
    public class BenchShareCard : ActionCard
    {
        TestSession s; bool busy; string error = "";
        readonly TTextBox name = new TTextBox { Placeholder = "Name (optional, z. B. dein Spitzname)" };
        readonly TControl extra = new TControl();   // selbst gezeichnet: übernimmt die Kartenfarbe (ein durchsichtiges Panel flackerte beim Darüberfahren)
        readonly Label hint = new Label { AutoSize = false };
        readonly TButton upload, board, remove;

        public BenchShareCard()
        {
            Heading = "Mit anderen vergleichen"; Icon = Icons.Globe;
            name.Box.MaxLength = 30;
            extra.Controls.Add(name);
            extra.Resize += (o, e) => name.SetBounds(0, 0, Math.Min(extra.Width, (int)S(380)), extra.Height);
            SetExtra(extra, 44);
            upload = AddButton("Ergebnis hochladen", ButtonKind.Primary, Icons.Download);
            board = AddButton("Rangliste ansehen", ButtonKind.Ghost, Icons.External);
            remove = AddButton("Wieder entfernen", ButtonKind.Ghost, Icons.Trash);
            upload.Click += async (o, e) => await Upload();
            board.Click += (o, e) => Ui.Open(BenchUpload.Saved(s)?.Url ?? BenchUpload.BoardUrl);
            remove.Click += async (o, e) => await Remove();
            name.Box.KeyDown += async (o, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; await Upload(); } };
            name.Box.TextChanged += (o, e) => { if (BenchUpload.Uploaded(s)) UpdateState(); };
        }

        /// <summary>Zeigt die Karte nur, wenn es etwas zum Hochladen gibt.</summary>
        public bool Available => s != null && BenchUpload.CanUpload(s, out _);

        public void Set(TestSession session)
        {
            s = session; error = "";
            name.Text = s?.BenchIni?.Get("upload_name", "") ?? "";
            UpdateState();
        }

        void UpdateState()
        {
            if (s == null) return;
            var saved = BenchUpload.Saved(s);
            upload.Enabled = !busy; remove.Enabled = !busy; name.Enabled = !busy;
            if (saved == null)
            {
                Heading = "Mit anderen vergleichen";
                Text2 = "Lade dein Ergebnis auf die Corenook-Webseite hoch und sieh, wo dein PC im Vergleich zu anderen steht. "
                      + "Übertragen werden nur die Punkte, die Modelle von Prozessor und Grafikkarte, die Größe des Arbeitsspeichers, die Windows-Version sowie Höchsttemperatur, Takt und Leistung während des Tests. "
                      + "Ein Name ist freiwillig – ohne Namen erscheinst du als „Anonym“.";
                upload.Text = busy ? "Wird hochgeladen …" : "Ergebnis hochladen"; upload.Icon = Icons.Download;
                upload.Visible = true; remove.Visible = false;
            }
            else
            {
                var best = BenchUpload.Kinds.Where(k => saved.Ranks.ContainsKey(k.key)).Select(k => (k.label, r: saved.Ranks[k.key])).ToList();
                Heading = best.Count > 0 ? "Platz " + best[0].r.place.ToString("#,0", AppInfo.De) + " von " + best[0].r.of.ToString("#,0", AppInfo.De) + " · " + best[0].label : "Ergebnis hochgeladen";
                var up = s.BenchIni.Get("upload_name", "");
                var when = s.BenchIni.GetDate("upload_time");
                Text2 = string.Join("  ·  ", best.Skip(1).Select(b => b.label + ": Platz " + b.r.place.ToString("#,0", AppInfo.De) + " von " + b.r.of.ToString("#,0", AppInfo.De)))
                      + (best.Count > 1 ? "\n\n" : "")
                      + "Hochgeladen " + (up != "" ? "als „" + up + "“" : "anonym") + (when > DateTime.MinValue ? " am " + when.ToString("dd.MM.yyyy", AppInfo.De) : "")
                      + ". Die Plätze sind der Stand beim Hochladen – die aktuelle Rangliste siehst du auf der Webseite.";
                bool changed = name.Text.Trim() != up;
                upload.Text = busy ? "Wird gespeichert …" : "Namen ändern"; upload.Icon = Icons.Ok;
                upload.Visible = changed || busy; remove.Visible = true;
                remove.Text = busy ? "Bitte warten …" : "Wieder entfernen";
            }
            if (error != "") Text2 += "\n\n⚠ " + error;
            Refresh2();
        }

        async System.Threading.Tasks.Task Upload()
        {
            if (busy || s == null) return;
            busy = true; error = ""; UpdateState();
            try { using (var cts = new CancellationTokenSource(TimeSpan.FromSeconds(40))) await BenchUpload.UploadAsync(s, name.Text, cts.Token); }
            catch (Exception ex) { error = "Hochladen fehlgeschlagen: " + Msg(ex); Log.Write("Benchmark hochladen: " + ex.Message); }
            busy = false; UpdateState();
        }

        async System.Threading.Tasks.Task Remove()
        {
            if (busy || s == null) return;
            if (TDialog.Ask(App.Main, "Ergebnis entfernen?", "Dein Ergebnis wird aus der öffentlichen Rangliste gelöscht. Du kannst es danach jederzeit erneut hochladen.", "Entfernen", "Abbrechen", danger: true) != DialogResult.OK) return;
            busy = true; error = ""; UpdateState();
            try { using (var cts = new CancellationTokenSource(TimeSpan.FromSeconds(40))) await BenchUpload.RemoveAsync(s, cts.Token); }
            catch (Exception ex) { error = "Entfernen fehlgeschlagen: " + Msg(ex); Log.Write("Benchmark entfernen: " + ex.Message); }
            busy = false; UpdateState();
        }

        static string Msg(Exception ex)
        {
            while (ex is AggregateException && ex.InnerException != null) ex = ex.InnerException;
            if (ex is OperationCanceledException) return "Der Server antwortet nicht. Bitte prüfe deine Internetverbindung.";
            if (ex is System.Net.Http.HttpRequestException && ex.InnerException != null) return "Keine Verbindung zum Server. Bitte prüfe deine Internetverbindung.";
            return ex.Message;
        }
    }
}
