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
    /// <summary>
    /// Echtheitstest für USB-Sticks und Speicherkarten: findet heraus, wie viel Speicher wirklich vorhanden ist,
    /// und richtet gefälschte Sticks auf ihre echte Größe ein.
    /// </summary>
    public class FakeCard : Card, IFlow
    {
        readonly TButton go = new TButton("Test starten") { FontSize = 14, Icon = Icons.Play, Radius = 12 };
        readonly TButton reload = new TButton("Neu einlesen", ButtonKind.Secondary) { FontSize = 13, Icon = Icons.Refresh };
        readonly TButton fix = new TButton("Auf echte Größe einrichten", ButtonKind.Primary) { FontSize = 13.5f, Icon = Icons.Wrench, Visible = false };
        ChipGroup chips;
        List<RemovableDrive> drives = new List<RemovableDrive>();
        FakeTestResult res; string resDrive;
        bool running, fixing; int phase; double prog, mbs; long bytes; string error, fixStatus, fixDone;
        DateTime started; CancellationTokenSource cts;

        public FakeCard() : base("Echtheitstest für USB-Sticks und Speicherkarten", "Prüft, ob wirklich so viel Speicher drin ist, wie angegeben – gefälschte Sticks gaukeln oft ein Vielfaches vor")
        {
            Pad = 22; Controls.Add(go); Controls.Add(reload); Controls.Add(fix);
            go.Click += (s, e) => Run();
            reload.Click += (s, e) => Reload();
            fix.Click += (s, e) => Fix();
            anim.Tick += (s, e) => { if (fixing) Invalidate(); else anim.Stop(); };
        }
        readonly System.Windows.Forms.Timer anim = new System.Windows.Forms.Timer { Interval = 40 };

        public void Reload()
        {
            if (running || fixing) return;
            try { drives = FakeTest.Drives(); } catch (Exception ex) { Log.Write("Echtheitstest Laufwerke: " + ex.Message); drives = new List<RemovableDrive>(); }
            int sel = chips?.Selected ?? 0;
            if (chips != null) { Controls.Remove(chips); chips.Dispose(); }
            chips = new ChipGroup(drives.Count == 0 ? new[] { "Kein Wechseldatenträger" } : drives.Select(d => d.Display).ToArray()) { FontSize = 12.5f, Selected = Math.Min(sel, Math.Max(0, drives.Count - 1)) };
            chips.SelectedChanged += i => { error = null; fix.Visible = ResultFor(Current) != null && ResultFor(Current).Bad > 0; Relayout(); };
            Controls.Add(chips);
            go.Enabled = drives.Count > 0;
            Relayout();
        }

        RemovableDrive Current => drives.Count == 0 || chips == null ? null : drives[Math.Min(chips.Selected, drives.Count - 1)];
        FakeTestResult ResultFor(RemovableDrive d) => d != null && res != null && resDrive == d.Letter ? res : null;

        void Relayout() { var sh = Parent; while (sh != null && !(sh is ScrollHost)) sh = sh.Parent; (sh as ScrollHost)?.Relayout(); PerformLayout(); Invalidate(); }

        // ---------------- Ablauf ----------------
        async void Run()
        {
            if (running) { cts?.Cancel(); return; }
            var d = Current; if (d == null) return;
            if (d.Free < (64L << 20)) { error = "Auf " + d.Letter + " sind nur " + FakeTest.Gb(d.Free) + " frei. Für einen aussagekräftigen Test bitte Dateien vom Stick sichern und löschen – je mehr frei ist, desto genauer der Test."; Invalidate(); return; }
            running = true; error = null; fixDone = null; res = null; phase = 0; prog = 0; mbs = 0; bytes = 0; started = DateTime.Now; cts = new CancellationTokenSource();
            go.Text = "Abbrechen"; go.Kind = ButtonKind.Secondary; go.Icon = Icons.Stop; reload.Enabled = false; chips.Enabled = false; fix.Visible = false;
            Relayout();
            try
            {
                var r = await FakeTest.RunAsync(d, (ph, p, speed, b) => { if (IsHandleCreated) BeginInvoke(new Action(() => { if (ph != phase) started = DateTime.Now; phase = ph; prog = p; mbs = speed; bytes = b; Invalidate(); })); }, cts.Token);
                res = r; resDrive = d.Letter;
                if (r.Cancelled) { error = "Abgebrochen – die Testdateien wurden wieder gelöscht."; res = null; }
            }
            catch (UnauthorizedAccessException) { error = "Corenook darf auf " + d.Letter + " nicht schreiben. Ist der Stick schreibgeschützt (Schalter an der SD-Karte)?"; }
            catch (Exception ex) { Log.Write("Echtheitstest: " + ex); error = "Test fehlgeschlagen: " + ex.Message; }
            running = false;
            go.Text = "Erneut testen"; go.Kind = ButtonKind.Primary; go.Icon = Icons.Refresh; reload.Enabled = true; chips.Enabled = true;
            fix.Visible = res != null && res.Bad > 0 && res.Tested > 0;
            Relayout();
        }

        async void Fix()
        {
            var d = Current; var r = ResultFor(d); if (d == null || r == null || fixing) return;
            long size = FakeTest.SafeSize(r);
            var text = "Corenook teilt " + d.Letter + " so ein, dass Windows nur noch den Speicher anzeigt, der wirklich vorhanden ist: etwa " + FakeTest.Gb(size) + " statt " + FakeTest.Gb(r.Declared) + ".\n\n" +
                       "ALLE Dateien auf diesem " + d.Kind + " werden gelöscht. Sichere vorher, was du noch brauchst.\n\n" +
                       "Datenträger: " + (string.IsNullOrEmpty(d.Model) ? d.Kind : d.Model) + " (" + d.Letter + ")";
            if (TDialog.Ask(App.Main, "Stick auf echte Größe einrichten?", text, "Alles löschen und einrichten", "Abbrechen", true) != DialogResult.OK) return;
            fixing = true; anim.Start(); error = null; fixStatus = "Wird vorbereitet …"; go.Enabled = reload.Enabled = false; fix.Visible = false; chips.Enabled = false; Relayout();
            string err = null;
            try { err = await Task.Run(() => FakeTest.Fix(d, size, st => BeginInvoke(new Action(() => { fixStatus = st; Invalidate(); })))); }
            catch (Exception ex) { Log.Write("Echtheitstest reparieren: " + ex); err = ex.Message; }
            fixing = false; fixStatus = null; go.Enabled = reload.Enabled = true; chips.Enabled = true;
            if (err != null) { error = err; fix.Visible = true; }
            else
            {
                fixDone = d.Letter + " zeigt jetzt " + FakeTest.Gb(size) + " an – das ist der echte Speicher. Zur Sicherheit am besten noch einmal testen: Jetzt sollte der Test ohne Fehler durchlaufen.";
                res = null; fix.Visible = false; go.Text = "Test starten"; go.Icon = Icons.Play;
                Reload();
                int i = drives.FindIndex(x => x.Letter == d.Letter); if (i >= 0) chips.Selected = i;
            }
            Relayout();
        }

        // ---------------- Layout ----------------
        float TopRow => S(Pad) + HeaderHeight;
        bool ShowResult => ResultFor(Current) != null && !running;
        public int MeasureHeight(int width)
        {
            float w = width - S(8) - 2 * S(Pad);
            float h = TopRow + S(52);
            if (running || fixing) h += S(120);
            else if (ShowResult) h += S(150) + Theme.WrapHeight(Verdict(res).Item2, Theme.Font(13.5f), w - S(40)) + (fix.Visible ? S(66) : 0);
            else h += Theme.WrapHeight(IdleText(), Theme.Font(13.5f), w) + S(12);
            if (error != null || fixDone != null) h += Theme.WrapHeight(error ?? fixDone, Theme.Font(13.5f), w) + S(16);
            return (int)(h + S(Pad));
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            var c = Content; int y = (int)c.Y, h = (int)S(40);
            int gw = go.PreferredWidth() + (int)S(24), rw = reload.PreferredWidth() + (int)S(10);
            go.SetBounds((int)(c.Right - gw), y, gw, h);
            reload.SetBounds(go.Left - (int)S(10) - rw, y, rw, h);
            if (chips != null)
            {
                int cw = Math.Min(chips.PreferredWidth(), reload.Left - (int)S(12) - (int)c.X);
                chips.SetBounds((int)c.X, y + 1, Math.Max((int)S(80), cw), h - 2);
            }
            if (fix.Visible)
            {
                int fw = fix.PreferredWidth() + (int)S(24);
                fix.SetBounds((int)c.X, (int)(CardRect.Bottom - S(Pad) - S(44) - (error != null || fixDone != null ? Theme.WrapHeight(error ?? fixDone, Theme.Font(13.5f), c.Width) + S(16) : 0)), fw, (int)S(42));
            }
        }

        string IdleText()
        {
            var d = Current;
            if (d == null) return "Kein USB-Stick und keine Speicherkarte gefunden. Stecke den Datenträger an und klicke auf „Neu einlesen“.";
            double estMin = d.Free / 1e6 / 12 / 60 + d.Free / 1e6 / 30 / 60; // grob: 12 MB/s schreiben, 30 MB/s lesen
            string dur = estMin < 2 ? "ein paar Minuten" : estMin < 90 ? "etwa " + Math.Ceiling(estMin / 5) * 5 + " Minuten" : "etwa " + (estMin / 60).ToString("0", AppInfo.De) + " Stunden";
            return d.Letter + " meldet " + FakeTest.Gb(d.Total) + (string.IsNullOrEmpty(d.FileSystem) ? "" : " (" + d.FileSystem + ")") + ", davon " + FakeTest.Gb(d.Free) + " frei. " +
                   "Corenook füllt den freien Platz mit Prüfdaten, liest alles zurück und vergleicht. Gefälschte Sticks verlieren dabei Daten – so zeigt sich, wie viel wirklich drin ist.\n" +
                   "Deine Dateien auf dem Stick bleiben unberührt, die Prüfdaten werden danach gelöscht. Dauer bei einem langsamen Stick: " + dur + ". Den Stick währenddessen nicht abziehen.";
        }

        static (string, string, Color) Verdict(FakeTestResult r)
        {
            if (r.Passed) return ("Echt – der Speicher ist vollständig vorhanden",
                "Alle " + FakeTest.Gb(r.Tested) + " Prüfdaten kamen fehlerfrei zurück. Der Datenträger hat so viel Speicher, wie er angibt.", Theme.Good);
            if (r.Fake) return ("Gefälscht – nur etwa " + FakeTest.Gb(r.RealCapacity) + " echter Speicher",
                "Angegeben sind " + FakeTest.Gb(r.Declared) + ", aber nur rund " + FakeTest.Gb(r.RealCapacity) + " sind wirklich vorhanden. Alles, was darüber hinaus gespeichert wird, geht verloren oder überschreibt ältere Dateien. " +
                "Corenook kann den Stick so einrichten, dass Windows nur noch den echten Speicher anzeigt – dann ist er sicher nutzbar. Den Kauf am besten reklamieren.", Theme.Critical);
            return ("Fehlerhafte Speicherbereiche gefunden",
                FakeTest.Gb(r.Bad) + " von " + FakeTest.Gb(r.Tested) + " Prüfdaten waren fehlerhaft" + (r.WriteError != null ? " (Schreibfehler: " + r.WriteError + ")" : "") + ". Der Datenträger ist vermutlich defekt oder schlecht gesteckt. Wichtige Dateien nicht mehr darauf speichern.", Theme.Warn);
        }

        protected override void Draw(Graphics g)
        {
            var c = Content; float y = c.Y + S(56), w = c.Width;
            if (running || fixing)
            {
                if (fixing)
                {
                    Theme.DrawText(g, fixStatus ?? "", Theme.Font(15, true), Theme.Text, new RectangleF(c.X, y, w, S(24)));
                    Theme.DrawText(g, "Bitte den Datenträger nicht abziehen.", Theme.Font(13), Theme.Text2, new RectangleF(c.X, y + S(28), w, S(20)));
                    DrawBar(g, new RectangleF(c.X, y + S(62), w, S(8)), -1);
                }
                else
                {
                    // Schritte
                    string[] steps = { "1  Prüfdaten schreiben", "2  Zurücklesen und vergleichen" };
                    float sx = c.X;
                    for (int i = 0; i < 2; i++)
                    {
                        var f = Theme.Font(13, true); float tw = Theme.Measure(g, steps[i], f).Width + S(28);
                        var r = new RectangleF(sx, y, tw, S(32));
                        Theme.FillRound(g, r, S(16), i == phase ? Theme.AccentSoft : Theme.Surface2);
                        Theme.DrawText(g, (i < phase ? "✓ " : "") + steps[i], f, i == phase ? Theme.AccentText : i < phase ? Theme.Good : Theme.Text3, r, StringAlignment.Center);
                        sx += tw + S(10);
                    }
                    DrawBar(g, new RectangleF(c.X, y + S(48), w, S(8)), prog);
                    double total = res?.Tested ?? 0;
                    var d = Current;
                    string eta = "";
                    var el = (DateTime.Now - started).TotalSeconds;
                    if (prog > 0.02 && el > 5) { double rest = el / prog * (1 - prog); eta = " · noch ca. " + (rest < 90 ? Math.Ceiling(rest) + " Sek." : rest < 5400 ? Math.Ceiling(rest / 60) + " Min." : (rest / 3600).ToString("0.0", AppInfo.De) + " Std."); }
                    string line = FakeTest.Gb(bytes) + " " + (phase == 0 ? "geschrieben" : "geprüft") + " · " + (int)(prog * 100) + " % · " + mbs.ToString("0.0", AppInfo.De) + " MB/s" + eta;
                    Theme.DrawText(g, line, Theme.Font(13.5f), Theme.Text2, new RectangleF(c.X, y + S(64), w, S(22)));
                    if (phase == 1) Theme.DrawText(g, "Danach ist das Schreiben fertig – nur noch Lesen, das geht meist deutlich schneller.", Theme.Font(12.5f), Theme.Text3, new RectangleF(c.X, y + S(88), w, S(20)));
                }
                y += S(120);
            }
            else if (ShowResult)
            {
                var (title, text, col) = Verdict(res);
                float th = S(150) + Theme.WrapHeight(text, Theme.Font(13.5f), w - S(40)) - S(16);
                var box = new RectangleF(c.X, y, w, th);
                Theme.FillRound(g, box, S(14), Theme.Alpha(col, Theme.Dark ? 34 : 24));
                using (var p = new Pen(Theme.Alpha(col, 140), S(1.2f))) using (var path = Theme.Round(box, S(14))) g.DrawPath(p, path);
                var tc = Theme.Dark ? Theme.Mix(col, Color.White, 0.35f) : Theme.Mix(col, Color.Black, 0.35f);
                Theme.DrawText(g, title, Theme.Font(17, true), tc, new RectangleF(box.X + S(20), box.Y + S(14), box.Width - S(40), S(28)));
                // Kennzahlen
                var kpi = new List<(string, string)> { ("ANGEGEBEN", FakeTest.Gb(res.Declared)), ("WIRKLICH NUTZBAR", FakeTest.Gb(res.Passed ? res.Declared : res.RealCapacity)), ("FEHLERHAFT", FakeTest.Gb(res.Bad)),
                    ("SCHREIBEN / LESEN", res.WriteMBs.ToString("0.0", AppInfo.De) + " / " + res.ReadMBs.ToString("0.0", AppInfo.De) + " MB/s") };
                float kw = (box.Width - S(40)) / kpi.Count;
                for (int i = 0; i < kpi.Count; i++)
                {
                    var kr = new RectangleF(box.X + S(20) + i * kw, box.Y + S(50), kw - S(10), S(46));
                    Theme.DrawText(g, kpi[i].Item1, Theme.Font(11, true), Theme.Text3, new RectangleF(kr.X, kr.Y, kr.Width, S(16)));
                    Theme.DrawText(g, kpi[i].Item2, Theme.Font(17, true), i == 1 && !res.Passed ? tc : Theme.Text, new RectangleF(kr.X, kr.Y + S(16), kr.Width, S(28)));
                }
                Theme.Wrap(g, text, Theme.Font(13.5f), Theme.Text, new RectangleF(box.X + S(20), box.Y + S(106), box.Width - S(40), S(300)));
                y = box.Bottom + S(16) + (fix.Visible ? S(58) : 0);
            }
            else
            {
                Theme.Paragraphs(g, IdleText(), Theme.Font(13.5f), Theme.Text2, new RectangleF(c.X, y, w, S(300)));
                y += Theme.WrapHeight(IdleText(), Theme.Font(13.5f), w) + S(12);
            }
            if (error != null || fixDone != null)
                Theme.Wrap(g, error ?? fixDone, Theme.Font(13.5f), error != null ? Theme.CriticalText : Theme.Good, new RectangleF(c.X, CardRect.Bottom - S(Pad) - Theme.WrapHeight(error ?? fixDone, Theme.Font(13.5f), w) - S(4), w, S(200)));
        }

        void DrawBar(Graphics g, RectangleF r, double p)
        {
            Theme.FillRound(g, r, r.Height / 2, Theme.Surface3);
            if (p < 0) { float t = (float)(DateTime.Now.Millisecond / 1000.0); var seg = new RectangleF(r.X + (r.Width * 1.3f) * t - r.Width * 0.3f, r.Y, r.Width * 0.3f, r.Height); seg.Intersect(r); if (seg.Width > 1) using (var b = Theme.AccentBrush(seg)) using (var path = Theme.Round(seg, r.Height / 2)) g.FillPath(b, path); return; }
            var f = new RectangleF(r.X, r.Y, Math.Max(r.Height, r.Width * (float)Math.Min(1, p)), r.Height);
            using (var b = Theme.AccentBrush(f)) using (var path = Theme.Round(f, r.Height / 2)) g.FillPath(b, path);
        }
    }
}
