using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using Corenook.Core;

namespace Corenook.UI
{
    /// <summary>Minimaler PDF-Schreiber: A4-Seiten mit JPEG-Bildern und einfachem Text (Helvetica, WinAnsi).</summary>
    public sealed class PdfWriter
    {
        public const float PageW = 595.28f, PageH = 841.89f;
        readonly List<byte[]> objects = new List<byte[]>();   // Index = Objektnummer - 1
        readonly List<int> pageIds = new List<int>();
        readonly List<(int id, string name)> images = new List<(int, string)>();
        StringBuilder content;
        List<string> pageImages;
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        static string N(float v) => v.ToString("0.###", Inv);

        int Reserve() { objects.Add(null); return objects.Count; }
        void Set(int id, string s) => objects[id - 1] = Encoding.ASCII.GetBytes(s);
        void Set(int id, byte[] b) => objects[id - 1] = b;

        readonly int pagesId, fontId, fontBoldId;
        public string Title = "Corenook-Bericht";

        public PdfWriter()
        {
            Reserve(); // 1: Katalog
            pagesId = Reserve();
            fontId = Reserve(); Set(fontId, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>");
            fontBoldId = Reserve(); Set(fontBoldId, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding >>");
        }

        public void NewPage(Color background)
        {
            FinishPage();
            content = new StringBuilder(); pageImages = new List<string>();
            content.Append(N(background.R / 255f)).Append(' ').Append(N(background.G / 255f)).Append(' ').Append(N(background.B / 255f)).Append(" rg 0 0 ").Append(N(PageW)).Append(' ').Append(N(PageH)).Append(" re f\n");
        }

        /// <summary>Bild in Punkten, Ursprung oben links.</summary>
        public void Image(Bitmap bmp, float x, float yTop, float w, float h, long quality = 90)
        {
            byte[] jpg;
            using (var ms = new MemoryStream())
            {
                var enc = ImageCodecInfo.GetImageEncoders().First(e => e.FormatID == ImageFormat.Jpeg.Guid);
                using (var p = new EncoderParameters(1)) { p.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, quality); bmp.Save(ms, enc, p); }
                jpg = ms.ToArray();
            }
            int id = Reserve();
            var head = Encoding.ASCII.GetBytes("<< /Type /XObject /Subtype /Image /Width " + bmp.Width + " /Height " + bmp.Height + " /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /Length " + jpg.Length + " >>\nstream\n");
            var tail = Encoding.ASCII.GetBytes("\nendstream");
            Set(id, head.Concat(jpg).Concat(tail).ToArray());
            string name = "Im" + id; images.Add((id, name)); pageImages.Add(name);
            content.Append("q ").Append(N(w)).Append(" 0 0 ").Append(N(h)).Append(' ').Append(N(x)).Append(' ').Append(N(PageH - yTop - h)).Append(" cm /").Append(name).Append(" Do Q\n");
        }

        public void Text(string text, float x, float yBaselineFromTop, float size, Color c, bool bold = false, bool alignRight = false)
        {
            text = Lang.Tr(text);
            if (alignRight) x -= Width(text, size, bold);
            content.Append("BT ").Append(N(c.R / 255f)).Append(' ').Append(N(c.G / 255f)).Append(' ').Append(N(c.B / 255f)).Append(" rg /").Append(bold ? "F2 " : "F1 ").Append(N(size))
                   .Append(" Tf ").Append(N(x)).Append(' ').Append(N(PageH - yBaselineFromTop)).Append(" Td (").Append(Escape(text)).Append(") Tj ET\n");
        }
        static float Width(string s, float size, bool bold) => s.Length * size * (bold ? 0.56f : 0.52f); // Näherung, reicht für rechtsbündige Fußzeile

        static readonly Encoding WinAnsi = GetWinAnsi();
        static Encoding GetWinAnsi() { try { return Encoding.GetEncoding(1252); } catch { return Encoding.GetEncoding("ISO-8859-1"); } }
        static string Escape(string s)
        {
            var sb = new StringBuilder();
            foreach (var b in WinAnsi.GetBytes(s.Replace("–", "-").Replace("·", "-")))
            {
                if (b == '(' || b == ')' || b == '\\') sb.Append('\\').Append((char)b);
                else if (b < 32 || b > 126) sb.Append('\\').Append(Convert.ToString(b, 8).PadLeft(3, '0'));
                else sb.Append((char)b);
            }
            return sb.ToString();
        }

        void FinishPage()
        {
            if (content == null) return;
            var data = Encoding.ASCII.GetBytes(content.ToString());
            int cid = Reserve();
            Set(cid, Encoding.ASCII.GetBytes("<< /Length " + data.Length + " >>\nstream\n").Concat(data).Concat(Encoding.ASCII.GetBytes("\nendstream")).ToArray());
            int pid = Reserve();
            var xo = string.Join(" ", pageImages.Select(n => "/" + n + " " + n.Substring(2) + " 0 R"));
            Set(pid, "<< /Type /Page /Parent " + pagesId + " 0 R /MediaBox [0 0 " + N(PageW) + " " + N(PageH) + "] /Contents " + cid + " 0 R /Resources << /Font << /F1 " + fontId + " 0 R /F2 " + fontBoldId + " 0 R >> /XObject << " + xo + " >> >> >>");
            pageIds.Add(pid);
            content = null;
        }

        public int PageCount => pageIds.Count + (content != null ? 1 : 0);

        public void Save(string path)
        {
            FinishPage();
            Set(1, "<< /Type /Catalog /Pages " + pagesId + " 0 R >>");
            Set(pagesId, "<< /Type /Pages /Kids [" + string.Join(" ", pageIds.Select(p => p + " 0 R")) + "] /Count " + pageIds.Count + " >>");
            int info = Reserve();
            Set(info, "<< /Title (" + Escape(Title) + ") /Producer (Corenook " + AppInfo.Version + ") /CreationDate (D:" + DateTime.Now.ToString("yyyyMMddHHmmss", Inv) + ") >>");
            using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write))
            {
                void W(string s) { var b = Encoding.ASCII.GetBytes(s); fs.Write(b, 0, b.Length); }
                W("%PDF-1.4\n"); fs.Write(new byte[] { 0x25, 0xE2, 0xE3, 0xCF, 0xD3, 0x0A }, 0, 6);
                var offsets = new long[objects.Count];
                for (int i = 0; i < objects.Count; i++)
                {
                    offsets[i] = fs.Position;
                    W((i + 1) + " 0 obj\n"); fs.Write(objects[i], 0, objects[i].Length); W("\nendobj\n");
                }
                long xref = fs.Position;
                W("xref\n0 " + (objects.Count + 1) + "\n0000000000 65535 f \n");
                foreach (var o in offsets) W(o.ToString("0000000000", Inv) + " 00000 n \n");
                W("trailer\n<< /Size " + (objects.Count + 1) + " /Root 1 0 R /Info " + info + " 0 R >>\nstartxref\n" + xref + "\n%%EOF\n");
            }
        }
    }

    /// <summary>Druckt eine Seite aus Corenook-Karten (z. B. den Bericht) als mehrseitiges PDF im hellen Design.</summary>
    public static class PdfExport
    {
        /// <summary>
        /// Zeichnet <paramref name="root"/> (muss IArrange sein) bei fester Breite, bricht an Kartengrenzen um und speichert als PDF.
        /// </summary>
        public static int Export(Control root, string path, string title, string subtitle, ICollection<Control> skip, ICollection<Control> noChildren)
        {
            const int LogicalW = 1000; const float Px = 2f; // 2-fache Auflösung für scharfen Druck
            var arr = (IArrange)root;
            int oldW = root.Width, oldH = root.Height;
            Bitmap full = null; var breaks = new List<int>();
            Color bg = Color.White, text2 = Color.Gray, accent = Color.SteelBlue;
            float oldScale = Theme.Scale;
            int pages = 0;
            try
            {
                Theme.Scale = 1f; // Layout in logischen Pixeln, danach per Transformation vergrößern
                Theme.WithLight(() =>
                {
                    bg = Theme.Bg; text2 = Theme.Text2; accent = Theme.Accent;
                    root.SuspendLayout();
                    int h = arr.Arrange(LogicalW);
                    root.Width = LogicalW; root.Height = h;
                    var kids = root.Controls.Cast<Control>().Where(c => c.Visible && !skip.Contains(c) && c.Height > 0).OrderBy(c => c.Top).ToList();
                    int top = kids.Count > 0 ? kids.Min(c => c.Top) : 0;
                    int bottom = kids.Count > 0 ? kids.Max(c => c.Bottom) : 0;
                    full = new Bitmap((int)(LogicalW * Px), Math.Max(1, (int)((bottom - top) * Px)), PixelFormat.Format24bppRgb);
                    using (var g = Graphics.FromImage(full))
                    {
                        g.Clear(bg);
                        foreach (var c in kids) Render(c, g, c.Left, c.Top - top, Px, noChildren);
                    }
                    // Mögliche Seitenumbrüche: zwischen Karten (in der Lücke)
                    foreach (var c in kids) breaks.Add((int)((c.Bottom - top) * Px + 6 * Px));
                    breaks.Add(full.Height);
                });
            }
            finally
            {
                Theme.Scale = oldScale;
                root.Width = oldW; root.Height = oldH;
                root.ResumeLayout(false);
                arr.Arrange(oldW);
                foreach (Control c in root.Controls) c.Invalidate(true);
            }

            using (full)
            {
                var pdf = new PdfWriter { Title = title };
                const float M = 30f;                 // Rand in Punkt
                float contentW = PdfWriter.PageW - 2 * M;
                float k = contentW / full.Width;     // Punkt pro Bildpixel
                float headH = 58, footH = 30;
                int y0 = 0;
                bool first = true;
                while (y0 < full.Height - 2)
                {
                    float avail = (PdfWriter.PageH - M - footH - (first ? M + headH : M)) / k;
                    int limit = y0 + (int)avail;
                    int cut = breaks.Where(b => b > y0 + 20 && b <= limit).DefaultIfEmpty(-1).Max();
                    if (cut < 0) cut = Math.Min(full.Height, limit);   // Karte länger als eine Seite: hart teilen
                    cut = Math.Min(cut, full.Height);
                    pdf.NewPage(bg);
                    float top = first ? M + headH : M;
                    if (first)
                    {
                        pdf.Text("Corenook", M + 6, M + 18, 20, accent, true);
                        pdf.Text(title, M + 78, M + 18, 14, Color.FromArgb(15, 27, 45), true);
                        pdf.Text(subtitle, M + 6, M + 38, 9.5f, text2);
                    }
                    using (var slice = full.Clone(new Rectangle(0, y0, full.Width, cut - y0), PixelFormat.Format24bppRgb))
                        pdf.Image(slice, M, top, contentW, slice.Height * k);
                    pages++;
                    pdf.Text("Erstellt mit Corenook " + AppInfo.Version + " am " + DateTime.Now.ToString("dd.MM.yyyy HH:mm", AppInfo.De), M + 6, PdfWriter.PageH - M + 4, 8, text2);
                    pdf.Text("Seite " + pages, PdfWriter.PageW - M - 6, PdfWriter.PageH - M + 4, 8, text2, false, true);
                    y0 = cut; first = false;
                }
                pdf.Save(path);
            }
            return pages;
        }

        static void Render(Control c, Graphics g, int x, int y, float px, ICollection<Control> noChildren)
        {
            if (!c.Visible || c.Width <= 0 || c.Height <= 0) return;
            using (var bmp = new Bitmap((int)Math.Ceiling(c.Width * px), (int)Math.Ceiling(c.Height * px), PixelFormat.Format32bppArgb))
            {
                using (var bg = Graphics.FromImage(bmp))
                {
                    bg.ScaleTransform(px, px);
                    if (c is TControl t) t.PaintInto(bg);
                }
                g.DrawImage(bmp, x * px, y * px, bmp.Width, bmp.Height);
            }
            if (noChildren.Contains(c)) return;
            foreach (var ch in c.Controls.Cast<Control>().Where(k => k.Visible).OrderBy(k => k.TabIndex))
                Render(ch, g, x + ch.Left, y + ch.Top, px, noChildren);
        }
    }
}
