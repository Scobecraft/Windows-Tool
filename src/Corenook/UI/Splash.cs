using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace Corenook.UI
{
    /// <summary>
    /// Start-Animation: Logo gleitet mit leuchtendem Kern herein, Schriftzug folgt,
    /// danach blendet alles weich zur Oberfläche über. Ein Klick überspringt sie.
    /// </summary>
    sealed class Splash : Control
    {
        const double Hold = 1.05, Fade = 0.42;
        readonly Stopwatch sw = Stopwatch.StartNew();
        readonly Timer timer = new Timer { Interval = 15 };
        double fadeStart = -1;
        bool started;
        Bitmap ui, frame;

        public static void Play(Form form)
        {
            if (!Anim.Enabled || form.ClientSize.Width < 100) return;
            var s = new Splash { Bounds = new Rectangle(Point.Empty, form.ClientSize), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom };
            form.Controls.Add(s); s.BringToFront();
        }

        Splash()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            timer.Tick += (s, e) =>
            {
                double t = sw.Elapsed.TotalSeconds;
                if (!started) return;
                if (fadeStart < 0 && t >= Hold) fadeStart = t;
                if (fadeStart >= 0 && t - fadeStart >= Fade) { Finish(); return; }
                Invalidate();
            };
            timer.Start();
        }

        protected override void OnMouseDown(MouseEventArgs e) { if (fadeStart < 0) fadeStart = sw.Elapsed.TotalSeconds; }
        protected override void OnKeyDown(KeyEventArgs e) { if (fadeStart < 0) fadeStart = sw.Elapsed.TotalSeconds; }

        void Finish()
        {
            timer.Stop(); timer.Dispose();
            var p = Parent; p?.Controls.Remove(this);
            ui?.Dispose(); frame?.Dispose();
            Dispose();
            p?.Invalidate(true);
        }

        static float Seg(double t, double a, double b) => Anim.Clamp((float)((t - a) / (b - a)));
        static float Back(float t) { const float c1 = 1.4f, c3 = c1 + 1; return 1 + c3 * (float)Math.Pow(t - 1, 3) + c1 * (float)Math.Pow(t - 1, 2); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            if (!started) { started = true; sw.Restart(); }   // Zeit erst ab dem ersten Bild zählen
            double t = sw.Elapsed.TotalSeconds;
            if (fadeStart < 0) { DrawContent(g, t, 1f); return; }

            // Überblenden: Oberfläche darunter, Start-Bild darüber ausblenden und leicht vergrößern
            if (ui == null) ui = PageTransition.ShotOf(FindForm(), this);
            if (ui != null) g.DrawImageUnscaled(ui, 0, 0); else g.Clear(Theme.Bg);
            float k = Anim.EaseOut(Seg(t - fadeStart, 0, Fade));
            if (frame == null || frame.Size != Size) { frame?.Dispose(); frame = new Bitmap(Math.Max(1, Width), Math.Max(1, Height)); }
            using (var fg = Graphics.FromImage(frame)) DrawContent(fg, Math.Min(t, Hold), 1 + k * 0.05f);
            using (var ia = new ImageAttributes())
            {
                ia.SetColorMatrix(new ColorMatrix { Matrix33 = 1 - k });
                g.DrawImage(frame, new Rectangle(0, 0, Width, Height), 0, 0, Width, Height, GraphicsUnit.Pixel, ia);
            }
        }

        void DrawContent(Graphics g, double t, float zoom)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            g.Clear(Theme.Bg);
            float cx = Width / 2f, cy = Height / 2f - Theme.S(30);

            // Hintergrund: ganz leichter Farbverlauf in der Markenfarbe
            using (var path = new GraphicsPath())
            {
                float rr = Math.Max(Width, Height) * 0.75f;
                path.AddEllipse(cx - rr, cy - rr, rr * 2, rr * 2);
                using (var pb = new PathGradientBrush(path) { CenterColor = Color.FromArgb(Theme.Dark ? 34 : 26, Theme.Accent), SurroundColors = new[] { Color.FromArgb(0, Theme.Accent) } })
                    g.FillEllipse(pb, cx - rr, cy - rr, rr * 2, rr * 2);
            }

            var st = g.Save();
            g.TranslateTransform(cx, cy); g.ScaleTransform(zoom, zoom); g.TranslateTransform(-cx, -cy);

            // Logo: wächst mit leichtem Überschwingen herein
            float a = Seg(t, 0.0, 0.42);
            float sc = 0.72f + 0.28f * Back(a);
            float size = Theme.S(112) * sc;
            float pulse = 0.5f + 0.5f * (float)Math.Sin(Math.Max(0, t - 0.3) * 5.0);
            float glowA = Seg(t, 0.15, 0.55) * (0.75f + 0.25f * pulse);
            if (glowA > 0)
            {
                float gr = Theme.S(150) * (0.85f + 0.15f * Seg(t, 0.15, 0.7));
                using (var path = new GraphicsPath())
                {
                    path.AddEllipse(cx - gr, cy - gr, gr * 2, gr * 2);
                    using (var pb = new PathGradientBrush(path) { CenterColor = Color.FromArgb((int)(110 * glowA), 92, 200, 255), SurroundColors = new[] { Color.FromArgb(0, 92, 200, 255) } })
                        g.FillEllipse(pb, cx - gr, cy - gr, gr * 2, gr * 2);
                }
            }
            if (a > 0)
                using (var ia = new ImageAttributes())
                {
                    ia.SetColorMatrix(new ColorMatrix { Matrix33 = Anim.Clamp(a * 1.6f) });
                    var r = new Rectangle((int)(cx - size / 2), (int)(cy - size / 2), (int)size, (int)size);
                    g.DrawImage(Theme.Logo, r, 0, 0, Theme.Logo.Width, Theme.Logo.Height, GraphicsUnit.Pixel, ia);
                }

            // Schriftzug und Untertitel gleiten nach oben ein
            float w1 = Anim.EaseOut(Seg(t, 0.22, 0.62));
            float y1 = cy + Theme.S(84) + (1 - w1) * Theme.S(12);
            if (w1 > 0)
                Theme.DrawText(g, "Corenook", Theme.Font(30, true), Color.FromArgb((int)(255 * w1), Theme.Text),
                    new RectangleF(0, y1, Width, Theme.S(44)), StringAlignment.Center);
            float w2 = Anim.EaseOut(Seg(t, 0.36, 0.78));
            if (w2 > 0)
                Theme.DrawText(g, "Dein PC. Alles im Blick.", Theme.Font(14), Color.FromArgb((int)(255 * w2), Theme.Text2),
                    new RectangleF(0, y1 + Theme.S(46) + (1 - w2) * Theme.S(8), Width, Theme.S(24)), StringAlignment.Center);

            // Ladelinie
            float w3 = Seg(t, 0.45, 1.0);
            if (w3 > 0)
            {
                float lw = Theme.S(140), lx = cx - lw / 2, ly = y1 + Theme.S(92);
                using (var b = new SolidBrush(Color.FromArgb((int)(60 * Math.Min(1, w3 * 3)), Theme.Text3))) g.FillRectangle(b, lx, ly, lw, Theme.S(2));
                using (var b = new SolidBrush(Color.FromArgb((int)(255 * Math.Min(1, w3 * 3)), Theme.Accent))) g.FillRectangle(b, lx, ly, lw * Anim.EaseInOut(w3), Theme.S(2));
            }
            g.Restore(st);
        }
    }
}
