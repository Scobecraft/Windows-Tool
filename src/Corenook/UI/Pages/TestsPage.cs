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
    /// <summary>Hardware-Tests: Monitor, Tastatur/Maus, Lautsprecher/Mikrofon, Webcam, Arbeitsspeicher.</summary>
    public class TestsPage : StackPage
    {
        readonly ActionCard monitor = new ActionCard { Heading = "Monitor-Test", Icon = Icons.Monitor };
        readonly ActionCard screen = new ActionCard { Heading = "Bildschirm-Check", Icon = Icons.Monitor };
        readonly ListCard screens = new ListCard("Deine Bildschirme") { RowH = 62, ValueWidth = 150, EmptyText = "Wird geprüft …" };
        readonly ListCard screenTips = new ListCard("Das kannst du verbessern") { RowH = 66, ValueWidth = 10, AlignRight = false, Visible = false };
        readonly ActionCard input = new ActionCard { Heading = "Tastatur und Maus", Icon = Icons.Keyboard };
        readonly ActionCard audio = new ActionCard { Heading = "Lautsprecher und Mikrofon", Icon = Icons.Speaker };
        readonly ActionCard cam = new ActionCard { Heading = "Webcam", Icon = Icons.Camera };
        readonly ActionCard ram = new ActionCard { Heading = "Arbeitsspeicher-Test", Icon = Icons.Memory };
        readonly ListCard ramResults = new ListCard("Letzte Ergebnisse der Speicherdiagnose") { RowH = 58, ValueWidth = 160, EmptyText = "Noch kein Test durchgeführt" };
        readonly LevelMeter meter = new LevelMeter();
        readonly TButton micBtn;
        MicMeter mic; readonly Timer micTimer = new Timer { Interval = 50 }; DateTime micStarted;
        bool loaded;

        public TestsPage() : base("Hardware-Tests", "Prüfe Bildschirm, Tastatur, Maus, Ton, Kamera und Arbeitsspeicher")
        {
            monitor.Text2 = "Vollbild-Testbilder für tote Pixel, Farben, Verläufe, Schärfe und Schlieren bei Bewegung. Ideal nach dem Kauf eines neuen Monitors – noch innerhalb der Rückgabefrist.";
            monitor.AddButton("Test starten", ButtonKind.Primary, Icons.Play).Click += (s, e) => MonitorTestForm.Run(App.Main);
            input.Text2 = "Zeigt jede gedrückte Taste auf einer Tastatur an – so findest du klemmende oder tote Tasten. Dazu: alle Maustasten, Mausrad und die Abfragerate der Maus.";
            input.AddButton("Test starten", ButtonKind.Primary, Icons.Play).Click += (s, e) => InputTestForm.Run(App.Main);
            Body.Add(new HRow(monitor, input) { MinCellWidth = 420 });

            screen.Text2 = "Prüft, ob deine Bildschirme so laufen, wie sie können: volle Bildrate (Hz), richtige Auflösung, am richtigen Anschluss (Grafikkarte statt Mainboard), HDR und Skalierung.";
            screen.AddButton("Erneut prüfen", ButtonKind.Secondary, Icons.Refresh).Click += (s, e) => LoadScreens();
            screen.AddButton("Anzeigeeinstellungen", ButtonKind.Secondary, Icons.External).Click += (s, e) => { if (!AppInfo.Fake) Shell.Start("ms-settings:display"); };
            if (AppInfo.IsWindows || App.Hub.IsDemo) { Body.Add(screen); Body.Add(screens); Body.Add(screenTips); }

            audio.Text2 = "Spielt einen Testton links, rechts oder auf beiden Seiten. Beim Mikrofon zeigt der Balken, ob und wie laut es dich hört.";
            audio.AddButton("Links", ButtonKind.Secondary, Icons.Speaker).Click += (s, e) => Tone.Play(-1);
            audio.AddButton("Rechts", ButtonKind.Secondary, Icons.Speaker).Click += (s, e) => Tone.Play(1);
            audio.AddButton("Beide", ButtonKind.Secondary, Icons.Speaker).Click += (s, e) => Tone.Play(0);
            micBtn = audio.AddButton("Mikrofon testen", ButtonKind.Primary, Icons.Mic);
            micBtn.Click += (s, e) => ToggleMic();
            meter.Visible = false; audio.SetExtra(meter, 46);
            micTimer.Tick += (s, e) =>
            {
                mic?.Poll(); meter.Push(mic?.Level ?? 0);
                if ((DateTime.Now - micStarted).TotalSeconds > 30 || !Visible) StopMic();
            };

            cam.AddButton("Kamera-App öffnen", ButtonKind.Primary, Icons.Camera).Click += (s, e) => { if (!AppInfo.Fake) Shell.Start("microsoft.windows.camera:"); };
            cam.AddButton("Datenschutz-Einstellungen", ButtonKind.Secondary, Icons.External).Click += (s, e) => { if (!AppInfo.Fake) Shell.Start("ms-settings:privacy-webcam"); };
            bool win = AppInfo.IsWindows || App.Hub.IsDemo;
            if (win) Body.Add(new HRow(audio, cam) { MinCellWidth = 420 }); // Ton, Kamera und Speicherdiagnose nutzen Windows-Funktionen

            ram.Text2 = "Die Windows-Speicherdiagnose prüft den Arbeitsspeicher beim Neustart auf Fehler (dauert 10–30 Minuten). " +
                        "Defekter RAM führt zu Bluescreens, Abstürzen und beschädigten Dateien. Das Ergebnis erscheint nach dem Neustart unten in der Liste.";
            ram.AddButton("Speicher testen …", ButtonKind.Primary, Icons.Memory).Click += (s, e) =>
            {
                if (TDialog.Ask(App.Main, "Arbeitsspeicher testen", "Windows fragt gleich, ob sofort neu gestartet oder beim nächsten Start getestet werden soll.\n\nSpeichere vorher deine offenen Dateien. Während des Tests ist der PC nicht nutzbar.", "Weiter", "Abbrechen") != DialogResult.OK) return;
                var err = MemTest.Start(); if (err != null) TDialog.Ask(App.Main, "Nicht gestartet", err, "OK", null);
            };
            if (win) { Body.Add(ram); Body.Add(ramResults); }
        }

        void ToggleMic()
        {
            if (mic != null) { StopMic(); return; }
            mic = new MicMeter(); var err = mic.Start();
            if (err != null) { mic.Dispose(); mic = null; TDialog.Ask(App.Main, "Mikrofon", err, "OK", null); return; }
            micStarted = DateTime.Now; meter.Reset(); meter.Visible = true; micBtn.Text = "Stoppen"; micTimer.Start(); audio.Refresh2();
        }
        void StopMic()
        {
            micTimer.Stop(); mic?.Dispose(); mic = null; micBtn.Text = "Mikrofon testen";
            meter.Visible = false; audio.Refresh2(); Relayout();
        }

        async void Load()
        {
            var cams = await Task.Run(() => Devices.Cameras());
            bool camBlocked = Devices.Blocked("webcam"), micBlocked = Devices.Blocked("microphone");
            cam.Text2 = (cams.Count == 0 ? "Keine Kamera gefunden. Ist sie angeschlossen bzw. im BIOS oder per Tastenkombination (oft Fn + F-Taste) eingeschaltet?" :
                         "Gefunden: " + string.Join(", ", cams) + ". Öffne die Kamera-App für ein Live-Bild.") +
                        (camBlocked ? "\n\nAchtung: Windows sperrt den Kamerazugriff für Apps – das lässt sich in den Datenschutz-Einstellungen ändern." : "");
            cam.IconColor = cams.Count == 0 || camBlocked ? Theme.Warn : Color.Empty;
            if (micBlocked) audio.Text2 += "\n\nAchtung: Windows sperrt den Mikrofonzugriff für Desktop-Apps (Einstellungen → Datenschutz → Mikrofon).";
            else if (MicMeter.Devices() == 0) audio.Text2 += "\n\nEs wurde kein Mikrofon gefunden.";
            string err = null;
            var res = await Task.Run(() => MemTest.Results(out err));
            ramResults.SetRows(res.Select(r => new ListRow
            {
                Icon = r.Ok ? (Action<Graphics, RectangleF, Color>)Icons.Ok : Icons.Warning, IconColor = r.Ok ? Theme.Good : Theme.Critical,
                Title = r.Ok ? "Keine Fehler gefunden" : "Fehler gefunden", Sub = r.Ok ? r.Text : r.Text + " Teste die Riegel einzeln, um den defekten zu finden.",
                Value = r.Time.ToString("dd.MM.yyyy", AppInfo.De), ValueSub = r.Time.ToString("HH:mm", AppInfo.De) + " Uhr",
            }));
            if (err != null) ramResults.EmptyText = "Ergebnisse konnten nicht gelesen werden: " + err;
            cam.Refresh2(); audio.Refresh2(); Relayout();
        }

        public override void OnShown() { base.OnShown(); if (!loaded) { loaded = true; Load(); LoadScreens(); } }

        async void LoadScreens()
        {
            if (!(AppInfo.IsWindows || App.Hub.IsDemo)) return;
            List<MonitorInfo> mons;
            try { mons = await Task.Run(() => Display.Monitors()); }
            catch (Exception ex) { screens.EmptyText = "Konnte nicht gelesen werden: " + ex.Message; screens.SetRows(new ListRow[0]); return; }
            screens.SetRows(mons.Select(m =>
            {
                var probs = DisplayAdvice.Problems(m);
                return new ListRow
                {
                    Icon = Icons.Monitor, IconColor = probs.Any(p => p.Level == Level.Bad) ? Theme.Critical : probs.Any(p => p.Level == Level.Warn) ? Theme.Warn : Theme.Good,
                    Title = (m.Name ?? "Bildschirm") + (m.Primary && mons.Count > 1 ? " (Hauptbildschirm)" : ""),
                    Sub = DisplayAdvice.Summary(m),
                    Badge = probs.Count == 0 ? "optimal" : probs.Count == 1 ? "1 Hinweis" : probs.Count + " Hinweise",
                    BadgeColor = probs.Count == 0 ? Theme.Good : probs.Any(p => p.Level == Level.Bad) ? Theme.Critical : Theme.Warn,
                    Value = m.Hz + " Hz", ValueSub = m.MaxHz > m.Hz ? "möglich: " + m.MaxHz + " Hz" : "Maximum",
                };
            }));
            var all = mons.SelectMany(m => DisplayAdvice.Problems(m).Select(p => (m, p))).ToList();
            screenTips.SetRows(all.Select(x =>
            {
                var row = new ListRow { Icon = Ui2.LevelIcon(x.p.Level), IconColor = Ui2.LevelColor(x.p.Level), Title = x.p.Title, Sub = x.p.Text, Badge = mons.Count > 1 ? x.m.Name : null, BadgeColor = Theme.Text3 };
                var mm = x.m;
                if (x.p.Kind == "hz") row.Right.Add(Ui2.Btn("Auf " + mm.MaxHz + " Hz", () => SwitchHz(mm), ButtonKind.Primary));
                else if (x.p.Kind == "hdr" || x.p.Kind == "res") row.Right.Add(Ui2.Btn("Einstellungen", () => { if (!AppInfo.Fake) Shell.Start(x.p.Kind == "hdr" ? "ms-settings:display-advancedcolorsupport" : "ms-settings:display"); }, ButtonKind.Secondary));
                return row;
            }));
            screenTips.Visible = all.Count > 0;
            int n = mons.Sum(m => DisplayAdvice.Problems(m).Count(p => p.Level == Level.Warn || p.Level == Level.Bad));
            screen.IconColor = n > 0 ? Theme.Warn : Color.Empty;
            screen.Text2 = (n == 0 ? "Alles bestens – deine Bildschirme laufen mit voller Bildrate und passender Auflösung." : n == 1 ? "1 Punkt lässt sich verbessern – siehe unten." : n + " Punkte lassen sich verbessern – siehe unten.") +
                           " G-Sync/FreeSync schaltest du in der NVIDIA-Systemsteuerung bzw. AMD Software ein – dort und im Menü des Monitors.";
            screen.Refresh2(); Relayout();
        }

        void SwitchHz(MonitorInfo m)
        {
            int old = m.Hz;
            var err = Display.SetMaxHz(m);
            if (err != null) { TDialog.Ask(App.Main, "Bildrate", err, "OK", null); LoadScreens(); return; }
            using (var d = new TDialog("Bild in Ordnung?", "Der Bildschirm läuft jetzt mit " + m.Hz + " Hz statt " + old + " Hz.\n\nWenn du nichts klickst, stellt Corenook in 15 Sekunden automatisch zurück.", "Behalten", "Zurückstellen", false))
            using (var t = new Timer { Interval = 15000 })
            {
                t.Tick += (s, e) => { t.Stop(); d.DialogResult = DialogResult.Cancel; d.Close(); };
                t.Start();
                if (d.ShowDialog(App.Main) != DialogResult.OK) Display.SetHz(m, old);
            }
            LoadScreens();
        }
        protected override void Dispose(bool disposing) { if (disposing) { micTimer.Dispose(); mic?.Dispose(); } base.Dispose(disposing); }
    }

    /// <summary>Waagerechter Pegelbalken mit Spitzenwert-Markierung.</summary>
    public class LevelMeter : TControl
    {
        float level, peak; DateTime peakAt;
        public void Reset() { level = peak = 0; Invalidate(); }
        public void Push(float v)
        {
            // Anzeige in dB-ähnlicher Skala, damit leises Sprechen sichtbar ist
            float d = v <= 0.0005f ? 0 : (float)Math.Max(0, Math.Min(1, 1 + Math.Log10(v) / 3));
            level = d > level ? d : level * 0.85f + d * 0.15f;
            if (d >= peak || (DateTime.Now - peakAt).TotalSeconds > 1.5) { peak = d; peakAt = DateTime.Now; }
            Invalidate();
        }
        protected override void Draw(Graphics g)
        {
            var r = new RectangleF(0, S(4), Width - S(130), S(14));
            Theme.FillRound(g, r, S(7), Theme.Surface3);
            var col = level > 0.92f ? Theme.Critical : level > 0.25f ? Theme.Good : Theme.Text3;
            if (level > 0.01f) Theme.FillRound(g, new RectangleF(r.X, r.Y, Math.Max(S(14), r.Width * level), r.Height), S(7), col);
            if (peak > 0.02f) using (var b = new SolidBrush(Theme.Text)) g.FillRectangle(b, r.X + r.Width * peak - S(1.5f), r.Y - S(2), S(3), r.Height + S(4));
            string t = level > 0.92f ? "zu laut" : level > 0.25f ? "hört dich" : "sehr leise";
            Theme.DrawText(g, t, Theme.Font(12.5f, true), Theme.Text2, new RectangleF(r.Right + S(14), 0, S(116), S(22)));
            Theme.DrawText(g, "Sprich normal – der Balken sollte grün ausschlagen.", Theme.Font(11.5f), Theme.Text3, new RectangleF(0, S(24), Width, S(18)));
        }
    }
}
