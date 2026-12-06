using System;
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

        public override void OnShown() { base.OnShown(); if (!loaded) { loaded = true; Load(); } }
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
