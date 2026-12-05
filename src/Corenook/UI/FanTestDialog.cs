using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Corenook.Core;
using Corenook.Sensors;
using Corenook.Recording;

namespace Corenook.UI
{
    /// <summary>Lüftertest: alle steuerbaren Lüfter 10 Sekunden auf 100 %, danach zurück auf Automatik.</summary>
    public class FanTestDialog : BorderlessForm
    {
        public static void Run(IWin32Window owner) { using (var d = new FanTestDialog()) d.ShowDialog(owner); }

        const int Seconds = 10;
        class FanRow { public string Id, Name, Hw; public float Before = float.NaN, Now = float.NaN, Peak = float.NaN; }
        readonly List<FanRow> fans = new List<FanRow>();
        readonly TButton action, close;
        int phase; // 0 bereit, 1 läuft, 2 fertig
        int controllable = -1;
        DateTime started;
        bool cancelled;
        readonly Timer tick = new Timer { Interval = 200 };

        public FanTestDialog()
        {
            Resizable = false; ShowInTaskbar = false; StartPosition = FormStartPosition.CenterParent; BackColor = Theme.Surface;
            foreach (var r in App.Hub.Readings.Where(r => r.Kind == SKind.Fan))
                fans.Add(new FanRow { Id = r.Id, Name = r.Name, Hw = r.Hardware.Split('·')[0].Trim(), Before = r.Value });
            int h = (int)Theme.S(260 + Math.Max(1, fans.Count) * 40);
            ClientSize = new Size((int)Theme.S(560), h);
            action = new TButton("Test starten", ButtonKind.Primary) { Icon = Icons.Play };
            close = new TButton("Schließen", ButtonKind.Secondary);
            Controls.Add(action); Controls.Add(close);
            action.Click += (s, e) => { if (phase == 1) cancelled = true; else _ = Start(); };
            close.Click += (s, e) => { if (phase == 1) cancelled = true; else Close(); };
            MouseDown += (s, e) => BeginDrag();
            App.Hub.Updated += OnData;
            tick.Tick += (s, e) => Invalidate();
            Place();
        }

        void Place()
        {
            int y = ClientSize.Height - (int)Theme.S(64), bh = (int)Theme.S(40);
            int x = ClientSize.Width - (int)Theme.S(24);
            int aw = action.PreferredWidth() + 8;
            action.SetBounds(x - aw, y, aw, bh);
            int cw = close.PreferredWidth();
            close.SetBounds(action.Left - (int)Theme.S(10) - cw, y, cw, bh);
        }

        void OnData()
        {
            foreach (var f in fans)
            {
                var r = App.Hub.Readings.FirstOrDefault(x => x.Id == f.Id);
                if (r == null) continue;
                f.Now = r.Value;
                if (phase == 0) f.Before = r.Value;
                if (phase == 1 && (float.IsNaN(f.Peak) || r.Value > f.Peak)) f.Peak = r.Value;
            }
            Invalidate();
        }

        async Task Start()
        {
            if (fans.Count == 0) return;
            phase = 1; cancelled = false; started = DateTime.Now;
            foreach (var f in fans) f.Peak = float.NaN;
            action.Text = "Abbrechen"; action.Kind = ButtonKind.Danger; action.Icon = Icons.Stop; close.Enabled = false; Place(); tick.Start();
            try
            {
                controllable = await App.Hub.SetFansAsync(100);
                Log.Write("Lüftertest: " + controllable + " steuerbare Lüfter auf 100 %");
                if (controllable > 0)
                    while (!cancelled && (DateTime.Now - started).TotalSeconds < Seconds) await Task.Delay(100);
            }
            catch (Exception ex) { Log.Write("Lüftertest: " + ex.Message); controllable = 0; }
            finally
            {
                try { await App.Hub.SetFansAsync(null); } catch (Exception ex) { Log.Write("Lüftertest zurücksetzen: " + ex.Message); }
            }
            tick.Stop();
            phase = 2;
            action.Text = "Nochmal testen"; action.Kind = ButtonKind.Secondary; action.Icon = Icons.Refresh; close.Enabled = true; close.Kind = ButtonKind.Primary;
            Place(); Invalidate();
        }

        static bool Rose(FanRow f) => !float.IsNaN(f.Peak) && f.Peak > 200 && (float.IsNaN(f.Before) || f.Before < 1 || f.Peak > f.Before * 1.15f);

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Theme.Prepare(g);
            g.Clear(Theme.Surface);
            float pad = Theme.S(24), w = Width - pad * 2;
            Theme.DrawText(g, "Lüftertest", Theme.Font(18, true), Theme.Text, new RectangleF(pad, pad, w, Theme.S(28)));
            string text;
            if (fans.Count == 0) text = "Corenook findet keine Lüfter-Sensoren. Auf manchen Mainboards und Laptops lassen sich die Lüfter nicht auslesen.";
            else if (phase == 0) text = "Alle steuerbaren Lüfter laufen " + Seconds + " Sekunden lang mit voller Drehzahl. Danach übernimmt wieder die normale Steuerung. So hörst und siehst du, ob jeder Lüfter funktioniert. Es wird kurz laut.";
            else if (phase == 1) text = controllable < 0 ? "Lüfter werden hochgefahren …" : controllable == 0 ? "Keine steuerbaren Lüfter gefunden …" : "Volle Drehzahl – noch " + Math.Max(0, Seconds - (int)(DateTime.Now - started).TotalSeconds) + " Sekunden.";
            else if (controllable == 0) text = "Corenook konnte keinen Lüfter steuern. Das ist bei vielen Laptops und manchen Mainboards normal – dort regelt das BIOS die Lüfter allein. Bei Desktop-PCs hilft es oft, Corenook als Administrator zu starten.";
            else if (cancelled) text = "Abgebrochen. Die Lüfter laufen wieder automatisch.";
            else text = fans.Count(Rose) == fans.Count(f => f.Before > 0 || Rose(f)) && fans.Any(Rose) ? "Alle laufenden Lüfter haben hochgedreht. Die Lüfter laufen wieder automatisch." : "Fertig – die Lüfter laufen wieder automatisch. Lüfter ohne Anstieg sind nicht angeschlossen, nicht steuerbar oder hängen fest.";
            Theme.Wrap(g, text, Theme.Font(13.5f), Theme.Text2, new RectangleF(pad, pad + Theme.S(36), w, Theme.S(62)));

            float y = pad + Theme.S(104);
            var hf = Theme.Font(11.5f, true);
            float cBefore = pad + w * 0.52f, cNow = pad + w * 0.74f;
            Theme.DrawText(g, "LÜFTER", hf, Theme.Text3, new RectangleF(pad, y, w * 0.5f, Theme.S(22)));
            Theme.DrawText(g, "VORHER", hf, Theme.Text3, new RectangleF(cBefore - Theme.S(100), y, Theme.S(100), Theme.S(22)), StringAlignment.Far);
            Theme.DrawText(g, phase == 2 ? "HÖCHSTWERT" : "JETZT", hf, Theme.Text3, new RectangleF(cNow - Theme.S(110), y, Theme.S(110), Theme.S(22)), StringAlignment.Far);
            y += Theme.S(26);
            using (var p = new Pen(Theme.Grid)) g.DrawLine(p, pad, y, pad + w, y);
            foreach (var f in fans)
            {
                var rr = new RectangleF(pad, y, w, Theme.S(40));
                Theme.DrawText(g, f.Name, Theme.Font(13.5f, true), Theme.Text, new RectangleF(rr.X, rr.Y + Theme.S(2), w * 0.5f - Theme.S(110), Theme.S(20)));
                Theme.DrawText(g, f.Hw, Theme.Font(11.5f), Theme.Text3, new RectangleF(rr.X, rr.Y + Theme.S(20), cBefore - Theme.S(80) - rr.X, Theme.S(18)));
                Theme.DrawText(g, Fmt.Value(f.Before, SKind.Fan), Theme.Font(13), Theme.Text2, new RectangleF(cBefore - Theme.S(110), rr.Y, Theme.S(110), rr.Height), StringAlignment.Far);
                var shown = phase == 2 ? f.Peak : f.Now;
                Theme.DrawText(g, Fmt.Value(shown, SKind.Fan), Theme.Font(13.5f, true), Theme.Text, new RectangleF(cNow - Theme.S(120), rr.Y, Theme.S(120), rr.Height), StringAlignment.Far);
                var vr = new RectangleF(cNow + Theme.S(14), rr.Y, pad + w - cNow - Theme.S(14), rr.Height);
                if (phase == 1)
                {
                    float frac = float.IsNaN(f.Now) ? 0 : Math.Min(1, f.Now / 3000f);
                    var br = new RectangleF(vr.X, vr.Y + vr.Height / 2 - Theme.S(3), vr.Width, Theme.S(6));
                    Theme.FillRound(g, br, Theme.S(3), Theme.Surface3);
                    Theme.FillRound(g, new RectangleF(br.X, br.Y, Math.Max(Theme.S(6), br.Width * frac), br.Height), Theme.S(3), Theme.Accent);
                }
                else if (phase == 2)
                {
                    bool ok = Rose(f);
                    string t = controllable == 0 ? "nicht steuerbar" : ok ? "dreht hoch" : (float.IsNaN(f.Peak) || f.Peak < 1) ? "steht still" : "kein Anstieg";
                    var col = ok ? Theme.Good : Theme.Text3;
                    var ir = new RectangleF(vr.X, vr.Y + vr.Height / 2 - Theme.S(8), Theme.S(16), Theme.S(16));
                    if (ok) Icons.Check(g, ir, col); else Icons.Info(g, ir, col);
                    Theme.DrawText(g, t, Theme.Font(12.5f, ok), col, new RectangleF(ir.Right + Theme.S(6), vr.Y, vr.Width - Theme.S(22), vr.Height));
                }
                y += Theme.S(40);
            }
            using (var p = new Pen(Theme.BorderStrong)) g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (phase == 1) { cancelled = true; e.Cancel = true; return; }
            base.OnFormClosing(e);
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing) { App.Hub.Updated -= OnData; tick.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
