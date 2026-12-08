using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Reflection;

namespace Corenook.UI
{
    /// <summary>Corenook-Designsprache: hell, luftig, Blau als Markenfarbe, große Radien, weiche Schatten.</summary>
    public static class Theme
    {
        public static float Scale = 1f;

        static Color C(string hex) => ColorTranslator.FromHtml(hex);

        /// <summary>Dunkles Design ist Standard; hell lässt sich in den Einstellungen wählen.</summary>
        public static bool Dark = true;
        public static event System.Action Changed;
        public static void SetDark(bool dark) { if (Dark == dark) return; Dark = dark; cache.Clear(); Changed?.Invoke(); }
        /// <summary>Zeichnet vorübergehend im hellen Modus (z. B. für PDF/Druck), ohne die Oberfläche umzuschalten.</summary>
        public static void WithLight(Action a)
        {
            bool d = Dark; Dark = false; cache.Clear();
            try { a(); } finally { Dark = d; cache.Clear(); }
        }

        static Color D(string dark, string light) => Dark ? C(dark) : C(light);

        // ---------------- Themes ----------------
        /// <summary>Ein Theme: Farbton der Flächen, deren Sättigung und eine passende Akzentfarbe.</summary>
        public class Palette
        {
            public string Name, Desc;
            public float Hue, Sat = 1f, DarkShift; // DarkShift < 0: dunkler (OLED)
            public int AccentIndex;
            public bool Neutral;
            /// <summary>Farbverlauf (2–5 Farben) für Akzente und den Lichtschein in Seitenleiste und Titelleiste.</summary>
            public string[] Grad;
            /// <summary>Verlauf bewegt sich langsam (nur wenn Animationen an sind).</summary>
            public bool Animated;
        }
        /// <summary>Acht Themes. Eisblau ist das Corenook-Standarddesign.</summary>
        public static readonly Palette[] Palettes =
        {
            new Palette { Name = "Eisblau",       Desc = "Das Corenook-Standarddesign",           Hue = 220, Sat = 1.00f, AccentIndex = 0 },
            new Palette { Name = "Ozean",         Desc = "Tiefes Türkis",                      Hue = 195, Sat = 1.00f, AccentIndex = 1 },
            new Palette { Name = "Smaragd",       Desc = "Ruhiges Grün",                       Hue = 160, Sat = 0.80f, AccentIndex = 2 },
            new Palette { Name = "Nebula",        Desc = "Violett wie der Nachthimmel",        Hue = 255, Sat = 1.00f, AccentIndex = 3 },
            new Palette { Name = "Sonnenuntergang", Desc = "Warmes Orange",                    Hue = 18,  Sat = 0.55f, AccentIndex = 4 },
            new Palette { Name = "Kirschblüte",   Desc = "Sanftes Rosa",                       Hue = 335, Sat = 0.60f, AccentIndex = 5 },
            new Palette { Name = "Graphit",       Desc = "Neutrales Grau, ohne Farbstich",     Hue = 220, Sat = 0.08f, AccentIndex = 6, Neutral = true },
            new Palette { Name = "Mitternacht",   Desc = "Fast schwarz – ideal für OLED",      Hue = 225, Sat = 0.35f, DarkShift = -0.07f, AccentIndex = 0 },
            // Verläufe (animiert: der Lichtschein wandert langsam, Akzente schimmern)
            new Palette { Name = "Polarlicht",    Desc = "Grün-blaues Nordlicht, animiert",     Hue = 205, Sat = 0.85f, AccentIndex = 1, Grad = new[] { "#3BE8B0", "#22B8E0", "#5B7CFF", "#A66BFF" }, Animated = true },
            new Palette { Name = "Synthwave",     Desc = "Neon-Pink und Violett, animiert",     Hue = 268, Sat = 0.90f, AccentIndex = 5, Grad = new[] { "#FF5FB4", "#C04CFD", "#6B5CFF", "#38B6FF" }, Animated = true },
            new Palette { Name = "Lava",          Desc = "Glühendes Rot und Orange, animiert",  Hue = 8,   Sat = 0.55f, AccentIndex = 4, Grad = new[] { "#FFC845", "#FF7A2E", "#F0384F", "#B5246E" }, Animated = true },
            new Palette { Name = "Kosmos",        Desc = "Tiefes All, fast schwarz, animiert",  Hue = 245, Sat = 0.55f, DarkShift = -0.05f, AccentIndex = 3, Grad = new[] { "#6A7BFF", "#9B5CFF", "#E05CD6", "#FF7A9C" }, Animated = true },
            new Palette { Name = "Regenbogen",    Desc = "Alle Farben, fließend, animiert",     Hue = 230, Sat = 0.30f, AccentIndex = 0, Grad = new[] { "#FF6B6B", "#FFB347", "#5EE6A0", "#3BA6FF", "#B57BFF" }, Animated = true },
            new Palette { Name = "Lagune",        Desc = "Türkis bis Tiefblau im Verlauf",      Hue = 192, Sat = 0.95f, AccentIndex = 1, Grad = new[] { "#5CF2DC", "#1FC2D6", "#2A86E8", "#2E55D6" } },
            new Palette { Name = "Pfirsich",      Desc = "Warmer Verlauf von Apricot zu Rosé",  Hue = 15,  Sat = 0.45f, AccentIndex = 4, Grad = new[] { "#FFC28C", "#FF9A8B", "#F2709C", "#C86DD7" } },
            new Palette { Name = "Wald",          Desc = "Frisches Grün im Verlauf",            Hue = 150, Sat = 0.70f, AccentIndex = 2, Grad = new[] { "#C6EA6A", "#62D68A", "#22B597", "#178E8C" } },
        };
        /// <summary>Akzentfarben (hell, mittel, dunkel). Lassen sich unabhängig vom Theme wählen.</summary>
        public static readonly (string Name, string L, string M, string Dk)[] Accents =
        {
            ("Hellblau",  "#5CC4FF", "#2B8CF0", "#1B6FD8"),
            ("Türkis",    "#4FE0E6", "#13B3C8", "#0B8AA6"),
            ("Grün",      "#5EE6A0", "#1DB873", "#11935A"),
            ("Violett",   "#B39CFF", "#8466F2", "#6447D6"),
            ("Orange",    "#FFB066", "#F27A1F", "#D65E0B"),
            ("Pink",      "#FF8AC8", "#E8489A", "#C42F7C"),
            ("Silber",    "#C9D3E0", "#8D9AAD", "#6B788C"),
            ("Gold",      "#FFD866", "#E8AE17", "#C28C08"),
        };
        public static int PaletteIndex;
        /// <summary>-1 = passend zum Theme</summary>
        public static int AccentOverride = -1;
        public static Palette Current => Palettes[Math.Max(0, Math.Min(Palettes.Length - 1, PaletteIndex))];
        public static int AccentIndex => AccentOverride >= 0 && AccentOverride < Accents.Length ? AccentOverride : Current.AccentIndex;
        /// <summary>Verlaufsfarben des aktuellen Themes (null, wenn eine eigene Akzentfarbe gewählt ist oder das Theme keinen Verlauf hat).</summary>
        public static Color[] GradColors
        {
            get
            {
                int key = PaletteIndex * 100 + AccentOverride;
                if (key != gcKey) { gcKey = key; gcCache = AccentOverride < 0 && Current.Grad != null ? Current.Grad.Select(x => C(x)).ToArray() : null; }
                return gcCache;
            }
        }
        static Color[] gcCache; static int gcKey = int.MinValue;
        public static bool Animated => Current.Animated && AccentOverride < 0 && Anim.Enabled;
        /// <summary>Zeit für animierte Verläufe: 0..1, ein Umlauf in 14 Sekunden.</summary>
        public static float Phase => (float)((Environment.TickCount & int.MaxValue) % 14000 / 14000.0);
        public static void SetPalette(int palette, int accent)
        {
            if (palette == PaletteIndex && accent == AccentOverride) return;
            PaletteIndex = palette; AccentOverride = accent; cache.Clear(); Changed?.Invoke();
        }

        /// <summary>Vorschaufarben eines Themes im aktuellen Modus (für die Auswahl in den Einstellungen).</summary>
        public static (Color bg, Color surface, Color line, Color text, Color accentL, Color accent, Color accentD) Preview(int palette)
        {
            int p0 = PaletteIndex, a0 = AccentOverride;
            PaletteIndex = palette; AccentOverride = -1; cache.Clear();
            var r = (Bg, Surface, Surface3, Text3, AccentLight, Accent, AccentDark);
            PaletteIndex = p0; AccentOverride = a0; cache.Clear();
            return r;
        }

        static readonly Dictionary<string, Color> cache = new Dictionary<string, Color>();
        /// <summary>Fläche/Text aus Farbton + Sättigung + Helligkeit (Werte von Eisblau als Referenz).</summary>
        static Color T(string key, float ds, float dl, float ls, float ll, float lightHueShift = -7)
        {
            key += Dark ? "d" : "l";
            if (cache.TryGetValue(key, out var c)) return c;
            var p = Current;
            float h = Dark ? p.Hue : p.Hue + (p.Neutral ? 0 : lightHueShift);
            float sat = (Dark ? ds : ls) * p.Sat;
            float lum = Dark ? dl : ll;
            if (Dark && p.DarkShift != 0 && dl < 0.5f) lum = Math.Max(0, lum + p.DarkShift * (1 - dl * 1.2f));
            c = Hsl(h, Math.Min(1, sat), lum);
            cache[key] = c; return c;
        }
        public static Color Hsl(float h, float s, float l)
        {
            h = ((h % 360) + 360) % 360 / 360f;
            float q = l < 0.5f ? l * (1 + s) : l + s - l * s, p = 2 * l - q;
            float Hue(float t) { if (t < 0) t += 1; if (t > 1) t -= 1; return t < 1f / 6 ? p + (q - p) * 6 * t : t < 0.5f ? q : t < 2f / 3 ? p + (q - p) * (2f / 3 - t) * 6 : p; }
            int Ch(float v) => (int)Math.Round(Math.Max(0, Math.Min(1, v)) * 255);
            return Color.FromArgb(Ch(Hue(h + 1f / 3)), Ch(Hue(h)), Ch(Hue(h - 1f / 3)));
        }

        // Flächen
        public static Color Bg => T("bg", 0.45f, 0.078f, 0.62f, 0.959f);
        public static Color Surface => Dark ? T("s1", 0.397f, 0.124f, 0, 1) : Color.White;
        public static Color Surface2 => T("s2", 0.385f, 0.153f, 0.69f, 0.975f);
        public static Color Surface3 => T("s3", 0.367f, 0.192f, 0.625f, 0.937f);
        public static Color Border => T("b1", 0.353f, 0.20f, 0.458f, 0.906f);
        public static Color BorderStrong => T("b2", 0.329f, 0.28f, 0.383f, 0.841f);
        public static Color ShadowTint => Dark ? Color.FromArgb(0, 0, 0) : Hsl(Current.Hue, 0.6f * Current.Sat, 0.31f);
        // Text
        public static Color Text => T("t1", 0.68f, 0.951f, 0.5f, 0.118f);
        public static Color Text2 => T("t2", 0.248f, 0.692f, 0.202f, 0.398f);
        public static Color Text3 => T("t3", 0.162f, 0.504f, 0.17f, 0.584f);
        public static Color Grid => T("gr", 0.341f, 0.178f, 0.419f, 0.939f);
        // Akzent (Marke)
        public static Color Accent { get { var g = GradColors; return g != null ? Mix(g[g.Length / 2], g[(g.Length - 1) / 2], 0.5f) : C(Accents[AccentIndex].M); } }
        public static Color AccentLight { get { var g = GradColors; return g != null ? g[0] : C(Accents[AccentIndex].L); } }
        public static Color AccentDark { get { var g = GradColors; return g != null ? Mix(g[g.Length - 1], Color.Black, 0.12f) : C(Accents[AccentIndex].Dk); } }
        public static Color AccentSoft => Dark ? Mix(Surface, Accent, 0.22f) : Mix(Color.White, Accent, 0.12f);
        public static Color AccentText => Dark ? Mix(Accent, Color.White, 0.35f) : Mix(Accent, Color.Black, 0.22f);
        // Status (fest, immer mit Text/Symbol)
        public static readonly Color Good = C("#0AAC23");
        public static readonly Color Warn = C("#FBB315");
        public static readonly Color Serious = C("#F18A59");
        public static readonly Color Critical = C("#DC3C3D");
        public static Color CriticalSoft => D("#3A1C24", "#FDECEC");
        public static Color CriticalText => D("#FF8A8A", "#A82828");
        // Diagrammreihen (validiert, feste Reihenfolge: CPU, GPU, Mainboard, SSD)
        public static Color SeriesCpu => D("#338CED", "#257DE0");
        public static Color SeriesGpu => D("#F06A0C", "#E0600A");
        public static Color SeriesBoard => D("#00A888", "#00A383");
        public static Color SeriesDisk => D("#9887EF", "#6A4CE2");

        // Schrift
        static string family, familySemi;
        static readonly Dictionary<string, Font> fonts = new Dictionary<string, Font>();
        static void InitFamilies()
        {
            if (family != null) return;
            var installed = new InstalledFontCollection().Families.Select(f => f.Name).ToList();
            string First(params string[] names) => names.FirstOrDefault(n => installed.Contains(n)) ?? FontFamily.GenericSansSerif.Name;
            family = First("Segoe UI Variable Text", "Segoe UI", "Inter", "Noto Sans", "DejaVu Sans");
            familySemi = First("Segoe UI Variable Display Semib", "Segoe UI Semibold", "Inter SemiBold", "Noto Sans SemiBold", "Segoe UI", "Noto Sans", "DejaVu Sans");
        }
        /// <summary>Schrift in logischen Pixeln (wird mit Scale multipliziert).</summary>
        public static Font Font(float px, bool semibold = false, bool bold = false)
        {
            InitFamilies();
            var key = px + "|" + semibold + "|" + bold + "|" + Scale;
            if (fonts.TryGetValue(key, out var f)) return f;
            var fam = semibold ? familySemi : family;
            var style = bold ? FontStyle.Bold : FontStyle.Regular;
            if (semibold && fam == family) style = FontStyle.Bold;
            f = new Font(fam, px * Scale, style, GraphicsUnit.Pixel);
            fonts[key] = f;
            return f;
        }

        public static float S(float v) => v * Scale;

        public static void Prepare(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        }

        public static GraphicsPath Round(RectangleF r, float radius)
        {
            var p = new GraphicsPath();
            float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            if (d <= 0.5f) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void FillRound(Graphics g, RectangleF r, float radius, Color c)
        {
            using (var p = Round(r, radius)) using (var b = new SolidBrush(c)) g.FillPath(b, p);
        }
        public static void StrokeRound(Graphics g, RectangleF r, float radius, Color c, float w = 1)
        {
            using (var p = Round(r, radius)) using (var pen = new Pen(c, w)) g.DrawPath(pen, p);
        }

        /// <summary>Karte: weiße Fläche, feiner Rand, weicher Schatten.</summary>
        public static void Card(Graphics g, RectangleF r, float radius)
        {
            // Weicher, gestaffelter Schatten: wirkt ruhiger als ein harter Rand
            for (int i = 4; i >= 1; i--)
            {
                var sr = new RectangleF(r.X - i * 0.45f, r.Y + i * 0.9f, r.Width + i * 0.9f, r.Height + i * 0.7f);
                FillRound(g, sr, radius + i * 0.8f, Color.FromArgb(Dark ? 13 : 5, ShadowTint));
            }
            FillRound(g, r, radius, Surface);
            StrokeRound(g, r, radius, Border);
            // Feine Lichtkante oben (nur im dunklen Modus sichtbar) – gibt den Karten Tiefe
            if (Dark)
                using (var pen = new Pen(Color.FromArgb(14, 255, 255, 255), 1f))
                using (var p = Round(new RectangleF(r.X + 1, r.Y + 1, r.Width - 2, r.Height - 2), radius - 1))
                {
                    var st = g.Save(); g.SetClip(new RectangleF(r.X, r.Y, r.Width, radius)); g.DrawPath(pen, p); g.Restore(st);
                }
        }

        public static LinearGradientBrush AccentBrush(RectangleF r, float lighten = 0)
        {
            var gc = GradColors;
            if (gc != null)
            {
                // Verlaufs-Theme: alle Farben, bei animierten Themes dreht sich der Verlauf langsam
                float ang = Animated ? 35 + (float)Math.Sin(Phase * Math.PI * 2) * 40 : 35;
                var rr = new RectangleF(r.X - 1, r.Y - 1, Math.Max(2, r.Width + 2), Math.Max(2, r.Height + 2));
                var gb = new LinearGradientBrush(rr, gc[0], gc[gc.Length - 1], ang, true);
                var cols = gc.Select(c => Mix(c, Color.White, lighten)).ToArray();
                gb.InterpolationColors = new ColorBlend { Colors = cols, Positions = Enumerable.Range(0, cols.Length).Select(i => i / (float)(cols.Length - 1)).ToArray() };
                return gb;
            }
            var b = new LinearGradientBrush(new RectangleF(r.X - 1, r.Y - 1, r.Width + 2, r.Height + 2), Mix(AccentLight, Color.White, lighten), Mix(AccentDark, Color.White, lighten), LinearGradientMode.ForwardDiagonal);
            var blend = new ColorBlend { Positions = new[] { 0f, 0.55f, 1f }, Colors = new[] { Mix(AccentLight, Color.White, lighten), Mix(Accent, Color.White, lighten), Mix(AccentDark, Color.White, lighten) } };
            b.InterpolationColors = blend;
            return b;
        }

        /// <summary>
        /// Weicher Lichtschein der Verlaufs-Themes in Seitenleiste und Titelleiste. Positionen in Fensterkoordinaten,
        /// damit der Schein über beide Flächen durchgeht; <paramref name="offset"/> = Lage der Fläche im Fenster.
        /// </summary>
        public static void Ambient(Graphics g, PointF offset, SizeF window, float fadeX)
        {
            var gc = GradColors; if (gc == null) return;
            float t = Animated ? Phase : 0.18f;
            int a = Dark ? 62 : 34;
            var st = g.Save();
            g.TranslateTransform(-offset.X, -offset.Y);
            for (int i = 0; i < gc.Length; i++)
            {
                double ph = t * Math.PI * 2 + i * 2.1;
                float cx = S(120) + (float)Math.Sin(ph) * S(90) + i * S(150) * (i % 2 == 0 ? 1 : 0.2f);
                float cy = S(160) + (float)Math.Cos(ph * 0.8) * S(110) + i * window.Height / (gc.Length + 0.5f);
                float rad = S(230) + (float)Math.Sin(ph * 1.3) * S(40);
                using (var path = new GraphicsPath())
                {
                    path.AddEllipse(cx - rad, cy - rad, rad * 2, rad * 2);
                    using (var b = new PathGradientBrush(path) { CenterColor = Alpha(gc[i], a), SurroundColors = new[] { Alpha(gc[i], 0) } })
                        g.FillPath(b, path);
                }
            }
            // Zum Inhalt hin weich ausblenden (keine harte Kante neben der Seitenleiste)
            float fw = S(90);
            using (var lb = new LinearGradientBrush(new RectangleF(fadeX - fw - 1, 0, fw + 2, 10), Color.FromArgb(0, Bg), Bg, 0f)) g.FillRectangle(lb, fadeX - fw, 0, fw, window.Height);
            using (var b = new SolidBrush(Bg)) g.FillRectangle(b, fadeX, 0, window.Width - fadeX + 2, window.Height);
            g.Restore(st);
        }

        public static Color Mix(Color a, Color b, float t)
        {
            t = Math.Max(-1, Math.Min(1, t));
            if (t < 0) { b = Color.Black; t = -t; }
            return Color.FromArgb(a.A, (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }
        public static Color Alpha(Color c, int a) => Color.FromArgb(Math.Max(0, Math.Min(255, a)), c);

        static readonly StringFormat tf = CreateTf();
        static StringFormat CreateTf()
        {
            var f = (StringFormat)StringFormat.GenericTypographic.Clone();
            f.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoWrap;
            f.Trimming = StringTrimming.EllipsisCharacter;
            return f;
        }

        /// <summary>Kürzt Text mit „…“, falls er nicht in die Breite passt (zuverlässig auf allen GDI+-Varianten).</summary>
        public static string Fit(Graphics g, string s, Font f, float w)
        {
            if (w <= 0 || w > 100000 || s.IndexOf('\n') >= 0) return s;
            if (g.MeasureString(s, f, int.MaxValue, tf).Width <= w + 0.5f) return s;
            int lo = 0, hi = s.Length;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) / 2;
                if (g.MeasureString(s.Substring(0, mid).TrimEnd() + "…", f, int.MaxValue, tf).Width <= w) lo = mid; else hi = mid - 1;
            }
            return lo <= 0 ? "" : s.Substring(0, lo).TrimEnd() + "…";
        }

        public static SizeF Measure(Graphics g, string s, Font f) => string.IsNullOrEmpty(s) ? new SizeF(0, f.GetHeight(g)) : g.MeasureString(Core.Lang.Tr(s), f, int.MaxValue, tf);

        /// <summary>Text einzeilig, mit Ausrichtung im Rechteck und Auslassungspunkten.</summary>
        public static void DrawText(Graphics g, string s, Font f, Color c, RectangleF r, StringAlignment h = StringAlignment.Near, StringAlignment v = StringAlignment.Center)
        {
            if (string.IsNullOrEmpty(s)) return;
            s = Core.Lang.Tr(s);
            using (var fmt = (StringFormat)tf.Clone())
            using (var b = new SolidBrush(c))
            {
                fmt.Alignment = h; fmt.LineAlignment = v;
                s = Fit(g, s, f, r.Width);
                g.DrawString(s, f, b, r, fmt);
            }
        }
        public static void DrawText(Graphics g, string s, Font f, Color c, float x, float y)
        {
            if (string.IsNullOrEmpty(s)) return;
            using (var b = new SolidBrush(c)) g.DrawString(Core.Lang.Tr(s), f, b, x, y, tf);
        }

        /// <summary>Mehrzeiliger Text mit Umbruch. Gibt die benötigte Höhe zurück.</summary>
        public static float Wrap(Graphics g, string s, Font f, Color c, RectangleF r, StringAlignment h = StringAlignment.Near, bool draw = true)
        {
            s = Core.Lang.Tr(s ?? "");
            using (var fmt = new StringFormat(StringFormat.GenericTypographic) { Alignment = h, Trimming = StringTrimming.Word })
            {
                var size = g.MeasureString(s, f, new SizeF(r.Width, 10000), fmt);
                float lineGap = f.GetHeight(g) * 0.25f;
                // Zeilenweise für etwas mehr Zeilenabstand
                var words = s.Split(' ');
                var lines = new List<string>(); var cur = "";
                foreach (var w in words)
                {
                    var test = cur.Length == 0 ? w : cur + " " + w;
                    if (cur.Length > 0 && g.MeasureString(test, f, int.MaxValue, fmt).Width > r.Width) { lines.Add(cur); cur = w; }
                    else cur = test;
                }
                if (cur.Length > 0) lines.Add(cur);
                float lh = f.GetHeight(g) + lineGap;
                if (draw)
                    using (var b = new SolidBrush(c))
                        for (int i = 0; i < lines.Count; i++)
                        {
                            var lr = new RectangleF(r.X, r.Y + i * lh, r.Width, lh);
                            using (var lf = new StringFormat(StringFormat.GenericTypographic) { Alignment = h, LineAlignment = StringAlignment.Near })
                                g.DrawString(lines[i], f, b, lr, lf);
                        }
                return lines.Count * lh - lineGap;
            }
        }

        static Graphics mg;
        /// <summary>Grafikobjekt nur zum Messen von Text (ohne Fenster).</summary>
        public static Graphics MG { get { if (mg == null) { mg = Graphics.FromImage(new Bitmap(4, 4)); Prepare(mg); } return mg; } }
        /// <summary>Höhe eines umbrochenen Textes, Absätze durch \n getrennt.</summary>
        public static float WrapHeight(string s, Font f, float width)
        {
            if (string.IsNullOrEmpty(s) || width < 10) return 0;
            s = Core.Lang.Tr(s);
            float h = 0; var paras = s.Split('\n');
            foreach (var p in paras) h += (p.Trim().Length == 0 ? f.GetHeight(MG) * 0.6f : Wrap(MG, p, f, Color.Black, new RectangleF(0, 0, width, 1000), StringAlignment.Near, false)) + f.GetHeight(MG) * 0.35f;
            return h - f.GetHeight(MG) * 0.35f;
        }
        /// <summary>Wie Wrap, aber mit Absätzen. Gibt die Höhe zurück.</summary>
        public static float Paragraphs(Graphics g, string s, Font f, Color c, RectangleF r)
        {
            if (string.IsNullOrEmpty(s)) return 0;
            s = Core.Lang.Tr(s);
            float y = r.Y;
            foreach (var p in s.Split('\n'))
            {
                if (p.Trim().Length == 0) { y += f.GetHeight(g) * 0.6f; continue; }
                y += Wrap(g, p, f, c, new RectangleF(r.X, y, r.Width, r.Bottom - y)) + f.GetHeight(g) * 0.35f;
            }
            return y - r.Y - f.GetHeight(g) * 0.35f;
        }

        static Image logo;
        public static Image Logo
        {
            get
            {
                if (logo != null) return logo;
                using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("corenook.png"))
                    logo = s != null ? Image.FromStream(new MemoryStream(ReadAll(s))) : new Bitmap(1, 1);
                return logo;
            }
        }
        static Icon icon;
        public static Icon AppIcon
        {
            get
            {
                if (icon != null) return icon;
                try
                {
                    using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("corenook.ico"))
                        icon = s != null ? new Icon(new MemoryStream(ReadAll(s))) : null;
                }
                catch { icon = null; }
                if (icon == null)
                {
                    try { using (var bmp = new Bitmap(Logo, 32, 32)) icon = Icon.FromHandle(bmp.GetHicon()); }
                    catch { icon = SystemIcons.Application; }
                }
                return icon;
            }
        }
        static byte[] ReadAll(Stream s) { var ms = new MemoryStream(); s.CopyTo(ms); return ms.ToArray(); }

        /// <summary>Weicher, blauer Lichtschein hinter dem Logo.</summary>
        public static void Glow(Graphics g, RectangleF r, Color c, int alpha = 70)
        {
            using (var p = new GraphicsPath())
            {
                var gr = RectangleF.Inflate(r, r.Width * 0.55f, r.Height * 0.55f);
                p.AddEllipse(gr);
                using (var b = new PathGradientBrush(p) { CenterColor = Alpha(c, alpha), SurroundColors = new[] { Alpha(c, 0) } })
                    g.FillEllipse(b, gr);
            }
        }
    }

    /// <summary>Kleine Vektor-Symbole, damit nichts von Systemschriften abhängt.</summary>
    public static class Icons
    {
        static Pen P(Color c, float w) => new Pen(c, w) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };

        static float W(RectangleF r, float k = 0.085f) => Math.Max(Theme.S(1.4f), r.Width * k);
        public static void Network(Graphics g, RectangleF r, Color c)
        {
            using (var p = P(c, W(r)))
            {
                float cx = r.X + r.Width / 2, by = r.Bottom - r.Height * 0.16f;
                for (int i = 1; i <= 3; i++) { float rr = r.Width * 0.16f * i + r.Width * 0.02f; g.DrawArc(p, cx - rr, by - rr, rr * 2, rr * 2, 225, 90); }
                using (var b = new SolidBrush(c)) g.FillEllipse(b, cx - r.Width * 0.07f, by - r.Width * 0.07f, r.Width * 0.14f, r.Width * 0.14f);
            }
        }
        public static void Ok(Graphics g, RectangleF r, Color c) => Check(g, r, c, 2.2f);
        public static void Speed(Graphics g, RectangleF r, Color c)
        {
            using (var p = P(c, W(r)))
            {
                var a = RectangleF.Inflate(r, -r.Width * 0.1f, -r.Width * 0.1f);
                g.DrawArc(p, a.X, a.Y + a.Height * 0.12f, a.Width, a.Height, 150, 240);
                float cx = a.X + a.Width / 2, cy = a.Y + a.Height * 0.62f;
                g.DrawLine(p, cx, cy, cx + a.Width * 0.24f, cy - a.Height * 0.26f);
                using (var b = new SolidBrush(c)) g.FillEllipse(b, cx - a.Width * 0.07f, cy - a.Width * 0.07f, a.Width * 0.14f, a.Width * 0.14f);
            }
        }
        public static void Chip(Graphics g, RectangleF r, Color c)
        {
            using (var p = P(c, W(r)))
            {
                var a = RectangleF.Inflate(r, -r.Width * 0.24f, -r.Height * 0.24f);
                using (var path = Theme.Round(a, r.Width * 0.08f)) g.DrawPath(p, path);
                for (int i = 0; i < 3; i++)
                {
                    float t = a.X + a.Width * (0.25f + i * 0.25f), u = a.Y + a.Height * (0.25f + i * 0.25f);
                    g.DrawLine(p, t, r.Y + r.Height * 0.06f, t, a.Y); g.DrawLine(p, t, a.Bottom, t, r.Bottom - r.Height * 0.06f);
                    g.DrawLine(p, r.X + r.Width * 0.06f, u, a.X, u); g.DrawLine(p, a.Right, u, r.Right - r.Width * 0.06f, u);
                }
            }
        }
        public static void Power(Graphics g, RectangleF r, Color c)
        {
            using (var p = P(c, W(r)))
            {
                var a = RectangleF.Inflate(r, -r.Width * 0.14f, -r.Height * 0.14f);
                g.DrawArc(p, a.X, a.Y + a.Height * 0.06f, a.Width, a.Height, -55, 290);
                g.DrawLine(p, r.X + r.Width / 2, r.Y + r.Height * 0.08f, r.X + r.Width / 2, r.Y + r.Height * 0.5f);
            }
        }
        public static void Chat(Graphics g, RectangleF r, Color c)
        {
            using (var p = P(c, W(r)))
            using (var path = new GraphicsPath())
            {
                var a = new RectangleF(r.X + r.Width * 0.1f, r.Y + r.Height * 0.14f, r.Width * 0.8f, r.Height * 0.58f);
                path.AddPath(Theme.Round(a, r.Width * 0.14f), false);
                g.DrawPath(p, path);
                g.DrawLine(p, a.X + a.Width * 0.28f, a.Bottom, a.X + a.Width * 0.2f, r.Bottom - r.Height * 0.08f);
                g.DrawLine(p, a.X + a.Width * 0.2f, r.Bottom - r.Height * 0.08f, a.X + a.Width * 0.48f, a.Bottom);
            }
        }
        public static void Sun(Graphics g, RectangleF r, Color c)
        {
            using (var p = P(c, W(r)))
            {
                float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2, R = r.Width * 0.2f;
                g.DrawEllipse(p, cx - R, cy - R, R * 2, R * 2);
                for (int i = 0; i < 8; i++)
                {
                    double a = Math.PI * i / 4; float r1 = r.Width * 0.33f, r2 = r.Width * 0.45f;
                    g.DrawLine(p, cx + (float)Math.Cos(a) * r1, cy + (float)Math.Sin(a) * r1, cx + (float)Math.Cos(a) * r2, cy + (float)Math.Sin(a) * r2);
                }
            }
        }
        public static void Moon(Graphics g, RectangleF r, Color c)
        {
            // Sichel aus zwei Kreisbögen (ohne Clipping, damit die Linie nicht abgeschnitten wird)
            float R = r.Width * 0.36f, ri = R * 0.82f;
            var O = new PointF(r.X + r.Width / 2, r.Y + r.Height / 2);
            var I = new PointF(O.X + R * 0.55f, O.Y - R * 0.42f);
            float dx = I.X - O.X, dy = I.Y - O.Y, d = (float)Math.Sqrt(dx * dx + dy * dy);
            float aa = (R * R - ri * ri + d * d) / (2 * d), h = (float)Math.Sqrt(Math.Max(0, R * R - aa * aa));
            float ux = dx / d, uy = dy / d;
            var p1 = new PointF(O.X + aa * ux - h * uy, O.Y + aa * uy + h * ux);
            var p2 = new PointF(O.X + aa * ux + h * uy, O.Y + aa * uy - h * ux);
            float Ang(PointF ctr, PointF pt) => (float)(Math.Atan2(pt.Y - ctr.Y, pt.X - ctr.X) * 180 / Math.PI);
            float Sweep(PointF ctr, PointF from, PointF to, PointF awayFrom, bool toward)
            {
                float a0 = Ang(ctr, from), sw = ((Ang(ctr, to) - a0) % 360 + 360) % 360;
                double mid = (a0 + sw / 2) * Math.PI / 180;
                float dot = (float)(Math.Cos(mid) * (awayFrom.X - ctr.X) + Math.Sin(mid) * (awayFrom.Y - ctr.Y));
                bool pointsToOther = dot > 0;
                return pointsToOther == toward ? sw : sw - 360;
            }
            using (var path = new GraphicsPath())
            using (var p = P(c, W(r)))
            {
                path.AddArc(O.X - R, O.Y - R, 2 * R, 2 * R, Ang(O, p1), Sweep(O, p1, p2, I, false));
                path.AddArc(I.X - ri, I.Y - ri, 2 * ri, 2 * ri, Ang(I, p2), Sweep(I, p2, p1, O, true));
                path.CloseFigure();
                p.LineJoin = LineJoin.Round;
                g.DrawPath(p, path);
            }
        }
        public static void Image(Graphics g, RectangleF r, Color c)
        {
            using (var p = P(c, W(r)))
            {
                var a = RectangleF.Inflate(r, -r.Width * 0.1f, -r.Height * 0.16f);
                using (var path = Theme.Round(a, r.Width * 0.1f)) g.DrawPath(p, path);
                g.DrawLines(p, new[] { new PointF(a.X + a.Width * 0.08f, a.Bottom - a.Height * 0.12f), new PointF(a.X + a.Width * 0.38f, a.Y + a.Height * 0.45f), new PointF(a.X + a.Width * 0.6f, a.Bottom - a.Height * 0.28f), new PointF(a.X + a.Width * 0.72f, a.Y + a.Height * 0.6f), new PointF(a.Right - a.Width * 0.06f, a.Bottom - a.Height * 0.12f) });
                g.DrawEllipse(p, a.Right - a.Width * 0.32f, a.Y + a.Height * 0.16f, a.Width * 0.14f, a.Width * 0.14f);
            }
        }
        public static void Refresh(Graphics g, RectangleF r, Color c)
        {
            using (var p = P(c, W(r)))
            {
                var a = RectangleF.Inflate(r, -r.Width * 0.16f, -r.Height * 0.16f);
                g.DrawArc(p, a, -60, 290);
                float cx = a.X + a.Width / 2, cy = a.Y + a.Height / 2, R = a.Width / 2;
                float ex = cx + R * (float)Math.Cos(-60 * Math.PI / 180), ey = cy + R * (float)Math.Sin(-60 * Math.PI / 180);
                g.DrawLine(p, ex, ey, ex - r.Width * 0.22f, ey - r.Height * 0.02f);
                g.DrawLine(p, ex, ey, ex + r.Width * 0.02f, ey + r.Height * 0.22f);
            }
        }
        public static void External(Graphics g, RectangleF r, Color c)
        {
            using (var p = P(c, W(r)))
            {
                var a = RectangleF.Inflate(r, -r.Width * 0.16f, -r.Height * 0.16f);
                g.DrawLines(p, new[] { new PointF(a.X + a.Width * 0.45f, a.Y), new PointF(a.X, a.Y), new PointF(a.X, a.Bottom), new PointF(a.Right, a.Bottom), new PointF(a.Right, a.Y + a.Height * 0.55f) });
                g.DrawLine(p, a.X + a.Width * 0.45f, a.Y + a.Height * 0.55f, a.Right, a.Y);
                g.DrawLine(p, a.Right - a.Width * 0.35f, a.Y, a.Right, a.Y); g.DrawLine(p, a.Right, a.Y, a.Right, a.Y + a.Height * 0.35f);
            }
        }
        public static void Battery(Graphics g, RectangleF r, Color c)
        {
            using (var p = P(c, W(r)))
            {
                var a = new RectangleF(r.X + r.Width * 0.08f, r.Y + r.Height * 0.28f, r.Width * 0.74f, r.Height * 0.44f);
                using (var path = Theme.Round(a, r.Width * 0.08f)) g.DrawPath(p, path);
                g.DrawLine(p, a.Right + r.Width * 0.08f, a.Y + a.Height * 0.32f, a.Right + r.Width * 0.08f, a.Bottom - a.Height * 0.32f);
                using (var b = new SolidBrush(c)) g.FillRectangle(b, a.X + a.Width * 0.14f, a.Y + a.Height * 0.28f, a.Width * 0.45f, a.Height * 0.44f);
            }
        }
        public static void Euro(Graphics g, RectangleF r, Color c)
        {
            using (var p = P(c, W(r)))
            {
                var a = RectangleF.Inflate(r, -r.Width * 0.2f, -r.Height * 0.16f);
                g.DrawArc(p, a.X + a.Width * 0.1f, a.Y, a.Width, a.Height, 45, 270);
                g.DrawLine(p, a.X, a.Y + a.Height * 0.42f, a.X + a.Width * 0.62f, a.Y + a.Height * 0.42f);
                g.DrawLine(p, a.X, a.Y + a.Height * 0.6f, a.X + a.Width * 0.62f, a.Y + a.Height * 0.6f);
            }
        }
        public static void Bulb(Graphics g, RectangleF r, Color c)
        {
            using (var p = P(c, W(r)))
            {
                var a = new RectangleF(r.X + r.Width * 0.22f, r.Y + r.Height * 0.06f, r.Width * 0.56f, r.Height * 0.56f);
                g.DrawArc(p, a, 135, 270);
                float l = a.X + a.Width * 0.15f, rr = a.Right - a.Width * 0.15f, yb = a.Y + a.Height * 0.85f;
                g.DrawLine(p, l, yb, l + a.Width * 0.08f, r.Bottom - r.Height * 0.2f); g.DrawLine(p, rr, yb, rr - a.Width * 0.08f, r.Bottom - r.Height * 0.2f);
                g.DrawLine(p, l + a.Width * 0.08f, r.Bottom - r.Height * 0.2f, rr - a.Width * 0.08f, r.Bottom - r.Height * 0.2f);
                g.DrawLine(p, l + a.Width * 0.16f, r.Bottom - r.Height * 0.07f, rr - a.Width * 0.16f, r.Bottom - r.Height * 0.07f);
            }
        }
        public static void Plus(Graphics g, RectangleF r, Color c)
        {
            using (var p = P(c, W(r, 0.1f)))
            { float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2, s = r.Width * 0.32f; g.DrawLine(p, cx - s, cy, cx + s, cy); g.DrawLine(p, cx, cy - s, cx, cy + s); }
        }
        public static void Sensors(Graphics g, RectangleF r, Color c)
        {
            using (var p = P(c, W(r)))
                for (int i = 0; i < 3; i++)
                {
                    float y = r.Y + r.Height * (0.24f + i * 0.26f), kx = r.X + r.Width * (i == 1 ? 0.64f : 0.34f);
                    g.DrawLine(p, r.X + r.Width * 0.1f, y, r.Right - r.Width * 0.1f, y);
                    using (var b = new SolidBrush(c)) g.FillEllipse(b, kx - r.Width * 0.09f, y - r.Width * 0.09f, r.Width * 0.18f, r.Width * 0.18f);
                }
        }

        public static void Close(Graphics g, RectangleF r, Color c, float w = 1.2f)
        {
            float s = r.Width * 0.5f; var cx = r.X + r.Width / 2; var cy = r.Y + r.Height / 2;
            using (var p = P(c, Theme.S(w))) { g.DrawLine(p, cx - s / 2, cy - s / 2, cx + s / 2, cy + s / 2); g.DrawLine(p, cx + s / 2, cy - s / 2, cx - s / 2, cy + s / 2); }
        }
        public static void Minimize(Graphics g, RectangleF r, Color c)
        {
            float s = r.Width * 0.5f; var cx = r.X + r.Width / 2; var cy = r.Y + r.Height / 2;
            using (var p = P(c, Theme.S(1.2f))) g.DrawLine(p, cx - s / 2, cy, cx + s / 2, cy);
        }
        public static void Maximize(Graphics g, RectangleF r, Color c, bool restore)
        {
            float s = r.Width * 0.46f; var cx = r.X + r.Width / 2; var cy = r.Y + r.Height / 2;
            using (var p = P(c, Theme.S(1.1f)))
            {
                if (!restore) { using (var path = Theme.Round(new RectangleF(cx - s / 2, cy - s / 2, s, s), Theme.S(2))) g.DrawPath(p, path); }
                else
                {
                    float o = s * 0.22f;
                    using (var path = Theme.Round(new RectangleF(cx - s / 2, cy - s / 2 + o, s - o, s - o), Theme.S(2))) g.DrawPath(p, path);
                    g.DrawLine(p, cx - s / 2 + o, cy - s / 2, cx + s / 2, cy - s / 2); g.DrawLine(p, cx + s / 2, cy - s / 2, cx + s / 2, cy + s / 2 - o);
                }
            }
        }
        public static void Gear(Graphics g, RectangleF r, Color c)
        {
            var cx = r.X + r.Width / 2; var cy = r.Y + r.Height / 2; float R = r.Width * 0.36f, ri = r.Width * 0.13f;
            using (var path = new GraphicsPath())
            {
                int teeth = 8;
                for (int i = 0; i < teeth * 2; i++)
                {
                    double a0 = Math.PI * 2 * i / (teeth * 2), a1 = Math.PI * 2 * (i + 1) / (teeth * 2);
                    float rr = i % 2 == 0 ? R : R * 0.78f;
                    path.AddLine((float)(cx + Math.Cos(a0) * rr), (float)(cy + Math.Sin(a0) * rr), (float)(cx + Math.Cos(a1) * rr), (float)(cy + Math.Sin(a1) * rr));
                }
                path.CloseFigure();
                using (var p = P(c, Theme.S(1.5f))) { g.DrawPath(p, path); g.DrawEllipse(p, cx - ri, cy - ri, ri * 2, ri * 2); }
            }
        }
        public static void Play(Graphics g, RectangleF r, Color c)
        {
            var cx = r.X + r.Width / 2; var cy = r.Y + r.Height / 2; float s = r.Width * 0.42f;
            using (var path = new GraphicsPath())
            {
                path.AddPolygon(new[] { new PointF(cx - s * 0.4f, cy - s / 2), new PointF(cx + s * 0.55f, cy), new PointF(cx - s * 0.4f, cy + s / 2) });
                using (var b = new SolidBrush(c)) g.FillPath(b, path);
                using (var p = P(c, Theme.S(2))) g.DrawPath(p, path);
            }
        }
        public static void Stop(Graphics g, RectangleF r, Color c)
        {
            var cx = r.X + r.Width / 2; var cy = r.Y + r.Height / 2; float s = r.Width * 0.36f;
            Theme.FillRound(g, new RectangleF(cx - s / 2, cy - s / 2, s, s), Theme.S(2), c);
        }
        public static void Back(Graphics g, RectangleF r, Color c)
        {
            var cx = r.X + r.Width / 2; var cy = r.Y + r.Height / 2; float s = r.Width * 0.22f;
            using (var p = P(c, Theme.S(1.8f))) g.DrawLines(p, new[] { new PointF(cx + s * 0.5f, cy - s), new PointF(cx - s * 0.5f, cy), new PointF(cx + s * 0.5f, cy + s) });
        }
        public static void Chevron(Graphics g, RectangleF r, Color c)
        {
            var cx = r.X + r.Width / 2; var cy = r.Y + r.Height / 2; float s = r.Width * 0.2f;
            using (var p = P(c, Theme.S(1.8f))) g.DrawLines(p, new[] { new PointF(cx - s * 0.5f, cy - s), new PointF(cx + s * 0.5f, cy), new PointF(cx - s * 0.5f, cy + s) });
        }
        public static void Check(Graphics g, RectangleF r, Color c, float w = 2f)
        {
            var cx = r.X + r.Width / 2; var cy = r.Y + r.Height / 2; float s = r.Width * 0.5f;
            using (var p = P(c, Theme.S(w))) g.DrawLines(p, new[] { new PointF(cx - s * 0.5f, cy), new PointF(cx - s * 0.12f, cy + s * 0.38f), new PointF(cx + s * 0.55f, cy - s * 0.4f) });
        }
        public static void Disk(Graphics g, RectangleF r, Color c)
        {
            var a = new RectangleF(r.X + r.Width * 0.14f, r.Y + r.Height * 0.26f, r.Width * 0.72f, r.Height * 0.48f);
            using (var p = P(c, W(r)))
            {
                using (var path = Theme.Round(a, r.Width * 0.1f)) g.DrawPath(p, path);
                g.DrawLine(p, a.X, a.Y + a.Height * 0.55f, a.Right, a.Y + a.Height * 0.55f);
            }
            using (var b = new SolidBrush(c)) g.FillEllipse(b, a.Right - a.Width * 0.2f, a.Y + a.Height * 0.68f, r.Width * 0.08f, r.Width * 0.08f);
        }
        public static void Fan(Graphics g, RectangleF r, Color c)
        {
            float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2, rad = r.Width * 0.42f;
            using (var p = P(c, W(r)))
            {
                g.DrawEllipse(p, cx - rad, cy - rad, rad * 2, rad * 2);
                for (int i = 0; i < 3; i++)
                {
                    var st = g.Save();
                    g.TranslateTransform(cx, cy); g.RotateTransform(i * 120);
                    g.DrawBezier(p, 0, -r.Width * 0.06f, r.Width * 0.06f, -r.Width * 0.3f, r.Width * 0.26f, -r.Width * 0.26f, r.Width * 0.24f, -r.Width * 0.08f);
                    g.Restore(st);
                }
            }
        }
        public static void Broom(Graphics g, RectangleF r, Color c)
        {
            using (var p = P(c, W(r)))
            {
                g.DrawLine(p, r.X + r.Width * 0.78f, r.Y + r.Height * 0.12f, r.X + r.Width * 0.5f, r.Y + r.Height * 0.5f);
                using (var path = new GraphicsPath())
                {
                    path.AddLines(new[] { new PointF(r.X + r.Width * 0.38f, r.Y + r.Height * 0.42f), new PointF(r.X + r.Width * 0.6f, r.Y + r.Height * 0.6f),
                        new PointF(r.X + r.Width * 0.44f, r.Y + r.Height * 0.88f), new PointF(r.X + r.Width * 0.12f, r.Y + r.Height * 0.68f) });
                    path.CloseFigure(); g.DrawPath(p, path);
                }
                g.DrawLine(p, r.X + r.Width * 0.24f, r.Y + r.Height * 0.76f, r.X + r.Width * 0.34f, r.Y + r.Height * 0.62f);
            }
        }
        public static void Pdf(Graphics g, RectangleF r, Color c)
        {
            using (var p = P(c, W(r)))
            using (var path = new GraphicsPath())
            {
                float x = r.X + r.Width * 0.22f, y = r.Y + r.Height * 0.12f, w = r.Width * 0.56f, h = r.Height * 0.76f, f = w * 0.34f;
                path.AddLines(new[] { new PointF(x, y), new PointF(x + w - f, y), new PointF(x + w, y + f), new PointF(x + w, y + h), new PointF(x, y + h) });
                path.CloseFigure(); g.DrawPath(p, path);
                g.DrawLine(p, x + w * 0.24f, y + h * 0.55f, x + w * 0.76f, y + h * 0.55f);
                g.DrawLine(p, x + w * 0.24f, y + h * 0.75f, x + w * 0.6f, y + h * 0.75f);
            }
        }
        public static void Folder(Graphics g, RectangleF r, Color c)
        {
            var x = r.X + r.Width * 0.18f; var y = r.Y + r.Height * 0.26f; var w = r.Width * 0.64f; var h = r.Height * 0.5f;
            using (var p = P(c, Theme.S(1.5f)))
            using (var path = new GraphicsPath())
            {
                path.AddLines(new[] { new PointF(x, y + h), new PointF(x, y), new PointF(x + w * 0.36f, y), new PointF(x + w * 0.48f, y + h * 0.18f), new PointF(x + w, y + h * 0.18f), new PointF(x + w, y + h) });
                path.CloseFigure(); g.DrawPath(p, path);
            }
        }
        public static void Trash(Graphics g, RectangleF r, Color c)
        {
            var cx = r.X + r.Width / 2; var y = r.Y + r.Height * 0.24f; float w = r.Width * 0.46f, h = r.Height * 0.52f;
            using (var p = P(c, Theme.S(1.5f)))
            {
                g.DrawLine(p, cx - w * 0.65f, y, cx + w * 0.65f, y);
                g.DrawLine(p, cx - w * 0.2f, y - h * 0.12f, cx + w * 0.2f, y - h * 0.12f);
                g.DrawLines(p, new[] { new PointF(cx - w / 2, y + h * 0.15f), new PointF(cx - w * 0.4f, y + h), new PointF(cx + w * 0.4f, y + h), new PointF(cx + w / 2, y + h * 0.15f) });
            }
        }
        public static void Warning(Graphics g, RectangleF r, Color c)
        {
            var cx = r.X + r.Width / 2; float s = r.Width * 0.7f; var top = r.Y + r.Height * 0.16f;
            using (var p = P(c, Theme.S(1.6f)))
            {
                g.DrawPolygon(p, new[] { new PointF(cx, top), new PointF(cx + s / 2, top + s * 0.86f), new PointF(cx - s / 2, top + s * 0.86f) });
                g.DrawLine(p, cx, top + s * 0.32f, cx, top + s * 0.55f);
                g.DrawLine(p, cx, top + s * 0.7f, cx, top + s * 0.71f);
            }
        }
        public static void Info(Graphics g, RectangleF r, Color c)
        {
            var cx = r.X + r.Width / 2; var cy = r.Y + r.Height / 2; float s = r.Width * 0.36f;
            using (var p = P(c, Theme.S(1.6f)))
            {
                g.DrawEllipse(p, cx - s, cy - s, s * 2, s * 2);
                g.DrawLine(p, cx, cy - s * 0.1f, cx, cy + s * 0.5f);
                g.DrawLine(p, cx, cy - s * 0.48f, cx, cy - s * 0.47f);
            }
        }
        public static void Clock(Graphics g, RectangleF r, Color c)
        {
            var cx = r.X + r.Width / 2; var cy = r.Y + r.Height / 2; float s = r.Width * 0.36f;
            using (var p = P(c, Theme.S(1.6f)))
            {
                g.DrawEllipse(p, cx - s, cy - s, s * 2, s * 2);
                g.DrawLines(p, new[] { new PointF(cx, cy - s * 0.55f), new PointF(cx, cy), new PointF(cx + s * 0.45f, cy + s * 0.3f) });
            }
        }
        public static void Thermo(Graphics g, RectangleF r, Color c)
        {
            var cx = r.X + r.Width / 2; float w = r.Width * 0.2f, top = r.Y + r.Height * 0.14f, br = r.Width * 0.17f, by = r.Y + r.Height * 0.7f;
            using (var p = P(c, Theme.S(1.6f)))
            using (var path = new GraphicsPath())
            {
                path.AddArc(cx - w / 2, top, w, w, 180, 180);
                double a = Math.Asin((w / 2) / br) * 180 / Math.PI;
                path.AddArc(cx - br, by - br, br * 2, br * 2, (float)(-90 + a), (float)(360 - 2 * a));
                path.CloseFigure();
                g.DrawPath(p, path);
                g.DrawLine(p, cx, by, cx, top + r.Height * 0.25f);
            }
        }
        public static void Pulse(Graphics g, RectangleF r, Color c)
        {
            var x = r.X + r.Width * 0.12f; var w = r.Width * 0.76f; var cy = r.Y + r.Height / 2; var h = r.Height * 0.3f;
            using (var p = P(c, Theme.S(1.7f)))
                g.DrawLines(p, new[] { new PointF(x, cy), new PointF(x + w * 0.28f, cy), new PointF(x + w * 0.42f, cy - h), new PointF(x + w * 0.58f, cy + h), new PointF(x + w * 0.72f, cy), new PointF(x + w, cy) });
        }
        public static void Chart(Graphics g, RectangleF r, Color c)
        {
            var x = r.X + r.Width * 0.18f; var y = r.Y + r.Height * 0.2f; var w = r.Width * 0.64f; var h = r.Height * 0.6f;
            using (var p = P(c, Theme.S(1.6f)))
            {
                g.DrawLines(p, new[] { new PointF(x, y), new PointF(x, y + h), new PointF(x + w, y + h) });
                g.DrawLines(p, new[] { new PointF(x + w * 0.15f, y + h * 0.7f), new PointF(x + w * 0.42f, y + h * 0.4f), new PointF(x + w * 0.62f, y + h * 0.58f), new PointF(x + w, y + h * 0.1f) });
            }
        }
        public static void Shield(Graphics g, RectangleF r, Color c)
        {
            var cx = r.X + r.Width / 2; var top = r.Y + r.Height * 0.16f; float w = r.Width * 0.56f, h = r.Height * 0.68f;
            using (var p = P(c, Theme.S(1.6f)))
            using (var path = new GraphicsPath())
            {
                path.AddLine(cx, top, cx + w / 2, top + h * 0.16f);
                path.AddBezier(cx + w / 2, top + h * 0.16f, cx + w / 2, top + h * 0.7f, cx + w * 0.2f, top + h * 0.88f, cx, top + h);
                path.AddBezier(cx, top + h, cx - w * 0.2f, top + h * 0.88f, cx - w / 2, top + h * 0.7f, cx - w / 2, top + h * 0.16f);
                path.CloseFigure(); g.DrawPath(p, path);
            }
        }
        public static void Download(Graphics g, RectangleF r, Color c)
        {
            var cx = r.X + r.Width / 2; var y = r.Y + r.Height * 0.2f; float h = r.Height * 0.42f, w = r.Width * 0.2f;
            using (var p = P(c, Theme.S(1.6f)))
            {
                g.DrawLine(p, cx, y, cx, y + h);
                g.DrawLines(p, new[] { new PointF(cx - w, y + h - w), new PointF(cx, y + h), new PointF(cx + w, y + h - w) });
                g.DrawLine(p, r.X + r.Width * 0.24f, r.Y + r.Height * 0.78f, r.X + r.Width * 0.76f, r.Y + r.Height * 0.78f);
            }
        }

        // ---- Symbole für die neuen Werkzeuge (2.1) ----
        public static void Stethoscope(Graphics g, RectangleF r, Color c)
        {
            // PC-Check: Häkchen in einem Kreis mit Puls
            using (var p = P(c, W(r)))
            {
                var a = RectangleF.Inflate(r, -r.Width * 0.12f, -r.Height * 0.12f);
                g.DrawArc(p, a, -60, 300);
                g.DrawLines(p, new[] { new PointF(a.X + a.Width * 0.22f, a.Y + a.Height * 0.52f), new PointF(a.X + a.Width * 0.42f, a.Y + a.Height * 0.7f), new PointF(a.Right, a.Y + a.Height * 0.12f) });
            }
        }
        public static void Package(Graphics g, RectangleF r, Color c)
        {
            using (var p = P(c, W(r)))
            {
                float cx = r.X + r.Width / 2, t = r.Y + r.Height * 0.14f, b = r.Bottom - r.Height * 0.12f, l = r.X + r.Width * 0.14f, rr = r.Right - r.Width * 0.14f, m = r.Y + r.Height * 0.32f;
                g.DrawPolygon(p, new[] { new PointF(cx, t), new PointF(rr, m), new PointF(rr, b - r.Height * 0.18f), new PointF(cx, b), new PointF(l, b - r.Height * 0.18f), new PointF(l, m) });
                g.DrawLines(p, new[] { new PointF(l, m), new PointF(cx, m + r.Height * 0.18f), new PointF(rr, m) });
                g.DrawLine(p, cx, m + r.Height * 0.18f, cx, b);
            }
        }
        /// <summary>Werkzeugkasten: Kasten mit Griff, Deckelkante und Verschluss.</summary>
        public static void Toolbox(Graphics g, RectangleF r, Color c)
        {
            using (var p = P(c, W(r)))
            {
                float k = r.Width;
                var box = new RectangleF(r.X + k * 0.1f, r.Y + k * 0.32f, k * 0.8f, k * 0.54f);
                using (var path = Theme.Round(box, k * 0.1f)) g.DrawPath(p, path);
                // Griff
                g.DrawLines(p, new[] { new PointF(r.X + k * 0.36f, box.Y), new PointF(r.X + k * 0.36f, r.Y + k * 0.16f), new PointF(r.X + k * 0.64f, r.Y + k * 0.16f), new PointF(r.X + k * 0.64f, box.Y) });
                // Deckelkante mit Verschluss in der Mitte
                float ly = box.Y + box.Height * 0.42f;
                g.DrawLine(p, box.X, ly, r.X + k * 0.42f, ly);
                g.DrawLine(p, r.X + k * 0.58f, ly, box.Right, ly);
                g.DrawRectangle(p, r.X + k * 0.42f, ly - k * 0.05f, k * 0.16f, k * 0.12f);
            }
        }
        public static void Wrench(Graphics g, RectangleF r, Color c)
        {
            using (var p = P(c, W(r) * 1.1f))
            {
                float k = r.Width;
                var hc = new PointF(r.X + k * 0.66f, r.Y + k * 0.34f); float hr = k * 0.2f;
                g.DrawArc(p, hc.X - hr, hc.Y - hr, hr * 2, hr * 2, 100, 250);
                g.DrawLine(p, hc.X - hr * 0.7f, hc.Y + hr * 0.7f, r.X + k * 0.18f, r.Bottom - k * 0.18f);
            }
        }
        public static void Lock(Graphics g, RectangleF r, Color c)
        {
            using (var p = P(c, W(r)))
            {
                var body = new RectangleF(r.X + r.Width * 0.2f, r.Y + r.Height * 0.44f, r.Width * 0.6f, r.Height * 0.44f);
                using (var path = Theme.Round(body, r.Width * 0.08f)) g.DrawPath(p, path);
                g.DrawArc(p, r.X + r.Width * 0.32f, r.Y + r.Height * 0.12f, r.Width * 0.36f, r.Height * 0.62f, 180, 180);
                g.DrawLine(p, r.X + r.Width * 0.32f, r.Y + r.Height * 0.43f, r.X + r.Width * 0.32f, r.Y + r.Height * 0.44f);
            }
        }
        public static void Monitor(Graphics g, RectangleF r, Color c)
        {
            using (var p = P(c, W(r)))
            {
                var s = new RectangleF(r.X + r.Width * 0.1f, r.Y + r.Height * 0.16f, r.Width * 0.8f, r.Height * 0.52f);
                using (var path = Theme.Round(s, r.Width * 0.06f)) g.DrawPath(p, path);
                g.DrawLine(p, r.X + r.Width * 0.5f, s.Bottom, r.X + r.Width * 0.5f, r.Bottom - r.Height * 0.14f);
                g.DrawLine(p, r.X + r.Width * 0.32f, r.Bottom - r.Height * 0.14f, r.X + r.Width * 0.68f, r.Bottom - r.Height * 0.14f);
            }
        }
        public static void Camera(Graphics g, RectangleF r, Color c)
        {
            using (var p = P(c, W(r)))
            {
                var b = new RectangleF(r.X + r.Width * 0.1f, r.Y + r.Height * 0.28f, r.Width * 0.56f, r.Height * 0.44f);
                using (var path = Theme.Round(b, r.Width * 0.08f)) g.DrawPath(p, path);
                g.DrawLines(p, new[] { new PointF(b.Right + r.Width * 0.04f, r.Y + r.Height * 0.44f), new PointF(r.Right - r.Width * 0.1f, r.Y + r.Height * 0.32f), new PointF(r.Right - r.Width * 0.1f, r.Y + r.Height * 0.68f), new PointF(b.Right + r.Width * 0.04f, r.Y + r.Height * 0.56f) });
            }
        }
        public static void Speaker(Graphics g, RectangleF r, Color c)
        {
            using (var p = P(c, W(r)))
            {
                g.DrawPolygon(p, new[] { new PointF(r.X + r.Width * 0.14f, r.Y + r.Height * 0.38f), new PointF(r.X + r.Width * 0.3f, r.Y + r.Height * 0.38f), new PointF(r.X + r.Width * 0.5f, r.Y + r.Height * 0.2f), new PointF(r.X + r.Width * 0.5f, r.Y + r.Height * 0.8f), new PointF(r.X + r.Width * 0.3f, r.Y + r.Height * 0.62f), new PointF(r.X + r.Width * 0.14f, r.Y + r.Height * 0.62f) });
                g.DrawArc(p, r.X + r.Width * 0.42f, r.Y + r.Height * 0.34f, r.Width * 0.24f, r.Height * 0.32f, -50, 100);
                g.DrawArc(p, r.X + r.Width * 0.38f, r.Y + r.Height * 0.2f, r.Width * 0.44f, r.Height * 0.6f, -50, 100);
            }
        }
        public static void Keyboard(Graphics g, RectangleF r, Color c)
        {
            using (var p = P(c, W(r)))
            using (var b = new SolidBrush(c))
            {
                var s = new RectangleF(r.X + r.Width * 0.08f, r.Y + r.Height * 0.26f, r.Width * 0.84f, r.Height * 0.48f);
                using (var path = Theme.Round(s, r.Width * 0.07f)) g.DrawPath(p, path);
                float d = r.Width * 0.07f;
                for (int i = 0; i < 4; i++) g.FillEllipse(b, s.X + s.Width * (0.2f + i * 0.2f) - d / 2, s.Y + s.Height * 0.34f - d / 2, d, d);
                g.DrawLine(p, s.X + s.Width * 0.3f, s.Y + s.Height * 0.7f, s.X + s.Width * 0.7f, s.Y + s.Height * 0.7f);
            }
        }
        public static void Mic(Graphics g, RectangleF r, Color c)
        {
            using (var p = P(c, W(r)))
            {
                var cap = new RectangleF(r.X + r.Width * 0.36f, r.Y + r.Height * 0.1f, r.Width * 0.28f, r.Height * 0.46f);
                using (var path = Theme.Round(cap, cap.Width / 2)) g.DrawPath(p, path);
                g.DrawArc(p, r.X + r.Width * 0.24f, r.Y + r.Height * 0.22f, r.Width * 0.52f, r.Height * 0.48f, 0, 180);
                g.DrawLine(p, r.X + r.Width / 2, r.Y + r.Height * 0.7f, r.X + r.Width / 2, r.Bottom - r.Height * 0.1f);
            }
        }
        public static void Rocket(Graphics g, RectangleF r, Color c)
        {
            // Startzeit: Stoppuhr mit Pfeil
            using (var p = P(c, W(r)))
            {
                var a = new RectangleF(r.X + r.Width * 0.16f, r.Y + r.Height * 0.22f, r.Width * 0.68f, r.Height * 0.68f);
                g.DrawEllipse(p, a);
                float cx = a.X + a.Width / 2, cy = a.Y + a.Height / 2;
                g.DrawLine(p, cx, cy, cx + a.Width * 0.2f, cy - a.Height * 0.2f);
                g.DrawLine(p, cx - r.Width * 0.1f, r.Y + r.Height * 0.1f, cx + r.Width * 0.1f, r.Y + r.Height * 0.1f);
                g.DrawLine(p, cx, r.Y + r.Height * 0.1f, cx, a.Y);
            }
        }
        public static void Pie(Graphics g, RectangleF r, Color c)
        {
            using (var p = P(c, W(r)))
            {
                var a = RectangleF.Inflate(r, -r.Width * 0.14f, -r.Height * 0.14f);
                g.DrawArc(p, a, 0, 270);
                float cx = a.X + a.Width / 2, cy = a.Y + a.Height / 2;
                g.DrawLines(p, new[] { new PointF(a.Right + r.Width * 0.05f, cy - r.Height * 0.05f), new PointF(cx + r.Width * 0.05f, cy - r.Height * 0.05f), new PointF(cx + r.Width * 0.05f, a.Y - r.Height * 0.05f) });
            }
        }
        public static void Globe(Graphics g, RectangleF r, Color c)
        {
            using (var p = P(c, W(r)))
            {
                var a = RectangleF.Inflate(r, -r.Width * 0.12f, -r.Height * 0.12f);
                g.DrawEllipse(p, a);
                g.DrawEllipse(p, a.X + a.Width * 0.28f, a.Y, a.Width * 0.44f, a.Height);
                g.DrawLine(p, a.X, a.Y + a.Height / 2, a.Right, a.Y + a.Height / 2);
            }
        }
        public static void Phone(Graphics g, RectangleF r, Color c)
        {
            using (var p = P(c, W(r)))
            {
                var a = new RectangleF(r.X + r.Width * 0.28f, r.Y + r.Height * 0.08f, r.Width * 0.44f, r.Height * 0.84f);
                using (var path = Theme.Round(a, r.Width * 0.08f)) g.DrawPath(p, path);
                g.DrawLine(p, a.X + a.Width * 0.38f, a.Bottom - a.Height * 0.12f, a.Right - a.Width * 0.38f, a.Bottom - a.Height * 0.12f);
            }
        }
        public static void Key(Graphics g, RectangleF r, Color c)
        {
            using (var p = P(c, W(r)))
            {
                float d = r.Width * 0.34f;
                g.DrawEllipse(p, r.X + r.Width * 0.12f, r.Y + r.Height * 0.33f, d, d);
                float y = r.Y + r.Height * 0.33f + d / 2;
                g.DrawLine(p, r.X + r.Width * 0.12f + d, y, r.Right - r.Width * 0.1f, y);
                g.DrawLine(p, r.Right - r.Width * 0.14f, y, r.Right - r.Width * 0.14f, y + r.Height * 0.16f);
                g.DrawLine(p, r.Right - r.Width * 0.3f, y, r.Right - r.Width * 0.3f, y + r.Height * 0.12f);
            }
        }
        public static void Memory(Graphics g, RectangleF r, Color c)
        {
            using (var p = P(c, W(r)))
            {
                var a = new RectangleF(r.X + r.Width * 0.08f, r.Y + r.Height * 0.3f, r.Width * 0.84f, r.Height * 0.34f);
                using (var path = Theme.Round(a, r.Width * 0.05f)) g.DrawPath(p, path);
                for (int i = 0; i < 3; i++) g.DrawRectangle(p, a.X + a.Width * (0.12f + i * 0.28f), a.Y + a.Height * 0.25f, a.Width * 0.18f, a.Height * 0.5f);
                for (int i = 0; i < 6; i++) { float x = a.X + a.Width * (0.1f + i * 0.16f); g.DrawLine(p, x, a.Bottom, x, a.Bottom + r.Height * 0.12f); }
            }
        }
        public static void Restore(Graphics g, RectangleF r, Color c)
        {
            using (var p = P(c, W(r)))
            {
                var a = RectangleF.Inflate(r, -r.Width * 0.16f, -r.Height * 0.16f);
                g.DrawArc(p, a, 200, 300);
                float x0 = a.X + a.Width * 0.03f, y0 = a.Y + a.Height * 0.32f;
                g.DrawLines(p, new[] { new PointF(x0 - r.Width * 0.02f, y0 - r.Height * 0.2f), new PointF(x0, y0), new PointF(x0 + r.Width * 0.2f, y0 + r.Height * 0.01f) });
                float cx = a.X + a.Width / 2, cy = a.Y + a.Height / 2;
                g.DrawLines(p, new[] { new PointF(cx, cy - a.Height * 0.24f), new PointF(cx, cy), new PointF(cx + a.Width * 0.16f, cy + a.Height * 0.12f) });
            }
        }
    }
}
