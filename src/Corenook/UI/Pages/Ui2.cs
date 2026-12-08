using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Corenook.Core;
using Corenook.Tools;

namespace Corenook.UI.Pages
{
    /// <summary>Kleine Helfer für die Werkzeug-Seiten.</summary>
    public static class Ui2
    {
        public static Color LevelColor(Level l) => l == Level.Good ? Theme.Good : l == Level.Warn ? Theme.Warn : l == Level.Bad ? Theme.Critical : l == Level.Info ? Theme.Accent : Theme.Text3;
        public static Action<Graphics, RectangleF, Color> LevelIcon(Level l) => l == Level.Good ? (Action<Graphics, RectangleF, Color>)Icons.Ok : l == Level.Info ? Icons.Info : l == Level.Unknown ? Icons.Info : Icons.Warning;
        public static void Explorer(string path, bool select = true)
        {
            try { System.Diagnostics.Process.Start("explorer.exe", select ? "/select,\"" + path + "\"" : "\"" + path + "\""); } catch (Exception ex) { Log.Write("Explorer: " + ex.Message); }
        }
        public static TButton Btn(string text, Action click, ButtonKind k = ButtonKind.Secondary)
        {
            var b = new TButton(text, k) { FontSize = 12.5f }; b.Click += (s, e) => click(); return b;
        }
        public static string Ago(DateTime t)
        {
            if (t == DateTime.MinValue) return "unbekannt";
            var d = DateTime.Now - t;
            if (Core.Lang.En)
            {
                if (d.TotalDays < 1) return "today"; if (d.TotalDays < 2) return "yesterday";
                if (d.TotalDays < 60) return (int)d.TotalDays + " days ago";
                if (d.TotalDays < 730) return (int)(d.TotalDays / 30.4) + " months ago";
                return (int)(d.TotalDays / 365.25) + " years ago";
            }
            if (d.TotalDays < 1) return "heute"; if (d.TotalDays < 2) return "gestern";
            if (d.TotalDays < 60) return "vor " + (int)d.TotalDays + " Tagen";
            if (d.TotalDays < 730) return "vor " + (int)(d.TotalDays / 30.4) + " Monaten";
            return "vor " + (int)(d.TotalDays / 365.25) + " Jahren";
        }
        /// <summary>Text in die Zwischenablage (mit kurzer Rückmeldung).</summary>
        public static bool Copy(string text) { try { Clipboard.SetText(text); return true; } catch { return false; } }
        public static T PageOf<T>(Nav n) where T : Page => App.Main?.PageOf(n) as T;
    }

    /// <summary>Große Ringanzeige mit Note (PC-Check, Sicherheit).</summary>
    public class ScoreCard : Card, IFlow
    {
        public string Heading = "", Body = "", ProgressText;
        public readonly TButton Button = new TButton("Start") { FontSize = 14.5f, Icon = Icons.Play, Radius = 12 };
        public readonly TButton Button2 = new TButton("", ButtonKind.Secondary) { FontSize = 13.5f, Visible = false };
        public readonly TProgress Progress = new TProgress { Visible = false };
        readonly Tween score;
        public float Score = float.NaN; // 0..100
        public string ScoreLabel = "";
        public ScoreCard() { Pad = 24; Controls.Add(Button); Controls.Add(Button2); Controls.Add(Progress); score = new Tween(this, 0, 5); }
        public void SetScore(float v) { Score = v; if (!float.IsNaN(v)) score.To(v); else score.Set(0); Invalidate(); }
        float TextX => S(Pad) + S(4) + S(150) + S(30);
        public int MeasureHeight(int width) => (int)Math.Max(S(214), S(Pad) * 2 + S(40) + Theme.WrapHeight(Body, Theme.Font(13.5f), width - TextX - S(Pad) - S(8)) + S(58) + (Progress.Visible ? S(40) : 0));
        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            var r = CardRect; float x = r.X + TextX, w = r.Width - TextX - S(Pad);
            float y = r.Y + S(Pad) + S(40) + Theme.WrapHeight(Body, Theme.Font(13.5f), w) + S(10);
            if (Progress.Visible) { Progress.SetBounds((int)x, (int)y + (int)S(4), (int)w, (int)S(14)); y += S(40); }
            int bw = Button.PreferredWidth() + (int)S(24); Button.SetBounds((int)x, (int)y, bw, (int)S(44));
            if (Button2.Visible) { int b2 = Button2.PreferredWidth() + (int)S(8); Button2.SetBounds((int)x + bw + (int)S(10), (int)y + (int)S(2), b2, (int)S(40)); }
        }
        protected override void Draw(Graphics g)
        {
            var r = CardRect; float p = S(Pad);
            var ring = new RectangleF(r.X + p + S(6), r.Y + (r.Height - S(150)) / 2, S(150), S(150));
            float v = float.IsNaN(Score) ? 0 : score.Value;
            var col = float.IsNaN(Score) ? Theme.Text3 : v >= 85 ? Theme.Good : v >= 65 ? Theme.Warn : Theme.Critical;
            using (var pen = new Pen(Theme.Surface3, S(12)) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round }) g.DrawArc(pen, RectangleF.Inflate(ring, -S(6), -S(6)), 135, 270);
            if (v > 0.5f) using (var pen = new Pen(col, S(12)) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round }) g.DrawArc(pen, RectangleF.Inflate(ring, -S(6), -S(6)), 135, 270 * v / 100f);
            Theme.DrawText(g, float.IsNaN(Score) ? "–" : ((int)Math.Round(v)).ToString(), Theme.Font(38, true), Theme.Text, new RectangleF(ring.X, ring.Y + S(44), ring.Width, S(54)), StringAlignment.Center);
            var lf = Theme.Font(12.5f, true); if (Theme.Measure(g, ScoreLabel ?? "", lf).Width > ring.Width - S(64)) lf = Theme.Font(10.5f, true);
            Theme.DrawText(g, ScoreLabel, lf, float.IsNaN(Score) ? Theme.Text3 : col, new RectangleF(ring.X + S(10), ring.Y + S(108), ring.Width - S(20), S(20)), StringAlignment.Center);
            float x = r.X + TextX, w = r.Width - TextX - p;
            Theme.DrawText(g, Heading, Theme.Font(20, true), Theme.Text, new RectangleF(x, r.Y + p - S(2), w, S(34)));
            Theme.Paragraphs(g, Body, Theme.Font(13.5f), Theme.Text2, new RectangleF(x, r.Y + p + S(40), w, S(300)));
            if (Progress.Visible && !string.IsNullOrEmpty(ProgressText)) Theme.DrawText(g, ProgressText, Theme.Font(12.5f), Theme.Text3, new RectangleF(x, Progress.Bottom + S(2), w, S(18)));
        }
        public void Refresh2() { var sh = Parent; while (sh != null && !(sh is ScrollHost)) sh = sh.Parent; (sh as ScrollHost)?.Relayout(); PerformLayout(); Invalidate(); }
    }
}
