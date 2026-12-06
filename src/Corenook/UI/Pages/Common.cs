using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Corenook.Core;

namespace Corenook.UI.Pages
{
    /// <summary>Element, das seine Höhe aus der verfügbaren Breite berechnet.</summary>
    public interface IFlow { int MeasureHeight(int width); }

    /// <summary>Senkrechter Stapel aus Karten mit Seitentitel und optionalen Knöpfen oben rechts.</summary>
    public class StackBody : TControl, IArrange
    {
        public string Title, Sub;
        public int MaxW = 1120;
        public readonly List<Control> Items = new List<Control>();
        public readonly List<Control> HeaderControls = new List<Control>();
        public Control TopBar; // z. B. Chips unter dem Titel
        public override Color SurfaceColor => Theme.Bg;
        public StackBody(string title, string sub) { Title = title; Sub = sub; }
        public void Add(Control c) { Items.Add(c); Controls.Add(c); }
        public void Clear() { foreach (var c in Items) { Controls.Remove(c); c.Dispose(); } Items.Clear(); }
        public void AddHeader(Control c) { HeaderControls.Add(c); Controls.Add(c); }
        public void SetTopBar(Control c) { TopBar = c; Controls.Add(c); }
        int X(int width, out int w) { int pad = (int)S(20); w = Math.Min(width - 2 * pad - (int)S(6), (int)S(MaxW)); return (width - w) / 2; }
        public virtual int Arrange(int width)
        {
            int x = X(width, out int w), pad = (int)S(20), gap = (int)S(12);
            int y = pad + (string.IsNullOrEmpty(Title) ? 0 : (int)S(70));
            int hx = x + w;
            for (int i = HeaderControls.Count - 1; i >= 0; i--)
            {
                var c = HeaderControls[i]; if (!c.Visible) continue;
                int cw = c is TButton b ? b.PreferredWidth() + (int)S(4) : c is ChipGroup cg ? cg.PreferredWidth() : c.Width;
                hx -= cw; c.SetBounds(hx, pad + (int)S(10), cw, (int)S(40)); hx -= (int)S(8);
            }
            if (TopBar != null && TopBar.Visible)
            {
                int tw = TopBar is ChipGroup cg ? Math.Min(w, cg.PreferredWidth()) : w;
                TopBar.SetBounds(x, y, tw, (int)S(42)); y += (int)S(42) + gap + (int)S(4);
            }
            foreach (var c in Items)
            {
                if (!c.Visible) continue;
                int h = c is IFlow f ? f.MeasureHeight(w) : c.Height;
                c.SetBounds(x, y, w, h);
                if (c is IFlow) c.PerformLayout();
                y += h + gap;
            }
            return y + pad;
        }
        protected override void Draw(Graphics g)
        {
            if (string.IsNullOrEmpty(Title)) return;
            int x = X(Width, out int w), pad = (int)S(20);
            float tw = w; foreach (var c in HeaderControls) if (c.Visible) tw = Math.Min(tw, c.Left - x - S(16));
            Theme.DrawText(g, Title, Theme.Font(24, true), Theme.Text, new RectangleF(x + S(4), pad, tw, S(36)));
            Theme.DrawText(g, Sub, Theme.Font(13.5f), Theme.Text2, new RectangleF(x + S(4), pad + S(36), tw, S(22)));
        }
    }

    /// <summary>Seite mit scrollbarem Kartenstapel.</summary>
    public class StackPage : Page
    {
        protected readonly ScrollHost Host;
        protected readonly StackBody Body;
        public StackPage(string title, string sub)
        {
            Body = new StackBody(title, sub);
            Host = new ScrollHost(Body) { Dock = DockStyle.Fill };
            Controls.Add(Host);
        }
        public void Relayout() { Host.Relayout(); Body.Invalidate(true); }
        public override void OnShown() => Relayout();
    }

    /// <summary>Mehrere Elemente nebeneinander in einer Zeile des Stapels.</summary>
    public class HRow : TControl, IFlow
    {
        public readonly List<(Control c, float weight)> Cells = new List<(Control, float)>();
        public HRow(params Control[] cells) { foreach (var c in cells) Add(c); }
        public void Add(Control c, float weight = 1) { Cells.Add((c, weight)); Controls.Add(c); }
        public int MinCellWidth = 300;
        bool Stacked(int width) => Cells.Count > 1 && width / Cells.Count < S(MinCellWidth);
        public int MeasureHeight(int width)
        {
            var vis = Cells.Where(c => c.c.Visible).ToList(); if (vis.Count == 0) return 0;
            int gap = (int)S(12);
            if (Stacked(width)) return vis.Sum(c => (c.c is IFlow f ? f.MeasureHeight(width) : c.c.Height) + gap) - gap;
            float tw = vis.Sum(c => c.weight); int avail = width - gap * (vis.Count - 1);
            return vis.Max(c => c.c is IFlow f ? f.MeasureHeight((int)(avail * c.weight / tw)) : c.c.Height);
        }
        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            var vis = Cells.Where(c => c.c.Visible).ToList(); if (vis.Count == 0) return;
            int gap = (int)S(12);
            if (Stacked(Width)) { int y = 0; foreach (var c in vis) { int h = c.c is IFlow f ? f.MeasureHeight(Width) : c.c.Height; c.c.SetBounds(0, y, Width, h); y += h + gap; } return; }
            float tw = vis.Sum(c => c.weight); int avail = Width - gap * (vis.Count - 1); int x = 0;
            for (int i = 0; i < vis.Count; i++)
            {
                int w = i == vis.Count - 1 ? Width - x : (int)(avail * vis[i].weight / tw);
                vis[i].c.SetBounds(x, 0, w, Height); vis[i].c.PerformLayout(); x += w + gap;
            }
        }
    }

    /// <summary>Kleines farbiges Etikett.</summary>
    public static class Badge
    {
        public static float Draw(Graphics g, string text, Color c, float x, float cy, bool rightAlign = false, float size = 11.5f)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            var f = Theme.Font(size, true); var ts = Theme.Measure(g, text, f);
            float w = ts.Width + Theme.S(16), h = Theme.S(size + 10);
            if (rightAlign) x -= w;
            var r = new RectangleF(x, cy - h / 2, w, h);
            Theme.FillRound(g, r, h / 2, Theme.Alpha(c, Theme.Dark ? 48 : 32));
            Theme.DrawText(g, text, f, Theme.Dark ? Theme.Mix(c, Color.White, 0.35f) : Theme.Mix(c, Color.Black, 0.35f), r, StringAlignment.Center);
            return w;
        }
    }

    public class ListRow
    {
        public string Title, Sub, Badge, Value, ValueSub;
        public Color BadgeColor = Color.Empty; // leer = Akzentfarbe
        public Action<Graphics, RectangleF, Color> Icon; public Color? IconColor;
        public readonly List<Control> Right = new List<Control>();
        public object Tag;
        public bool Dim;
        public Action Click;
        /// <summary>Wenn gesetzt: beim Darüberfahren erscheint neben dem Titel ein „i“, das diese Aktion auslöst (z. B. Erklärung anzeigen).</summary>
        public Action Info;
    }

    /// <summary>Karte mit einer Liste aus Zeilen (Symbol, Titel, Untertitel, Etikett, Wert, Steuerelemente rechts).</summary>
    public class ListCard : Card, IFlow
    {
        public readonly List<ListRow> Rows = new List<ListRow>();
        public float RowH = 62;
        public string EmptyText = "Keine Einträge";
        public string Footer;
        public int ValueWidth = 150;
        int hoverRow = -1; bool hoverInfo;
        Tween hoverA;
        readonly Dictionary<int, RectangleF> infoRects = new Dictionary<int, RectangleF>();
        public ListCard(string title, string sub = null) : base(title, sub) { Pad = 18; hoverA = new Tween(this, 0, 20); }
        public void SetRows(IEnumerable<ListRow> rows)
        {
            var newRows = rows.ToList();
            var keep = new HashSet<Control>(newRows.SelectMany(r => r.Right));
            var old = Rows.SelectMany(r => r.Right).Where(c => !keep.Contains(c)).ToList();
            SuspendLayout();
            Rows.Clear();
            foreach (var c in old) { Controls.Remove(c); c.Dispose(); }
            Rows.AddRange(newRows);
            foreach (var r in Rows) foreach (var c in r.Right) if (!c.IsDisposed && c.Parent != this) Controls.Add(c);
            ResumeLayout(false);
            PerformLayout(); Invalidate();
        }
        float FooterH(int width) => string.IsNullOrEmpty(Footer) ? 0 : Theme.WrapHeight(Footer, Theme.Font(12.5f), width - S(8) - 2 * S(Pad)) + S(14);
        public int MeasureHeight(int width) => (int)(S(Pad) * 2 + HeaderHeight + S(10) + Math.Max(1, Rows.Count) * S(RowH) + FooterH(width));
        float RowY(int i) => CardRect.Y + S(Pad) + HeaderHeight + S(4) + i * S(RowH);
        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            var r = CardRect; float p = S(Pad);
            for (int i = 0; i < Rows.Count; i++)
            {
                float x = r.Right - p; float cy = RowY(i) + S(RowH) / 2;
                for (int k = Rows[i].Right.Count - 1; k >= 0; k--)
                {
                    var c = Rows[i].Right[k];
                    if (c.IsDisposed) continue;
                    int w = c is TButton b ? b.PreferredWidth() : c is Toggle ? (int)S(46) : c is TCheck ? (int)S(24) : c.Width;
                    int h = c is TButton ? (int)S(34) : (int)S(30);
                    x -= w; c.SetBounds((int)x, (int)(cy - h / 2f), w, h); x -= S(8);
                }
            }
        }
        float RightWidth(ListRow row)
        {
            // Gleiche Spaltenbreite für alle Zeilen, damit Werte bündig untereinander stehen
            float max = 0;
            foreach (var rr in Rows) { float w = 0; foreach (var c in rr.Right) w += c.Width + S(8); max = Math.Max(max, w); }
            return row.Right.Count == 0 && !AlignRight ? 0 : max;
        }
        /// <summary>Werte auch in Zeilen ohne Knöpfe an der Knopfspalte ausrichten.</summary>
        public bool AlignRight = true;
        protected override void Draw(Graphics g)
        {
            var r = CardRect; float p = S(Pad);
            if (Rows.Count == 0) { Theme.DrawText(g, EmptyText, Theme.Font(13.5f), Theme.Text3, new RectangleF(r.X + p, RowY(0), r.Width - 2 * p, S(RowH)), StringAlignment.Center); }
            for (int i = 0; i < Rows.Count; i++)
            {
                var row = Rows[i]; float y = RowY(i), h = S(RowH);
                if ((row.Click != null || row.Info != null) && i == hoverRow && hoverA.Value > 0.01f) Theme.FillRound(g, new RectangleF(r.X + S(6), y + S(2), r.Width - S(12), h - S(4)), S(10), Theme.Alpha(Theme.Surface2, (int)(255 * hoverA.Value)));
                float x = r.X + p;
                if (row.Icon != null)
                {
                    var ir = new RectangleF(x, y + (h - S(38)) / 2, S(38), S(38));
                    var ic = row.IconColor ?? Theme.Accent;
                    Theme.FillRound(g, ir, S(11), Theme.Alpha(ic, Theme.Dark ? 40 : 26));
                    row.Icon(g, RectangleF.Inflate(ir, -S(9), -S(9)), Theme.Dark ? Theme.Mix(ic, Color.White, 0.3f) : Theme.Mix(ic, Color.Black, 0.15f));
                    x = ir.Right + S(14);
                }
                float right = r.Right - p - RightWidth(row);
                if (!string.IsNullOrEmpty(row.Value))
                {
                    var vr = new RectangleF(right - S(ValueWidth), y, S(ValueWidth) - S(10), h);
                    if (string.IsNullOrEmpty(row.ValueSub)) Theme.DrawText(g, row.Value, Theme.Font(14, true), Theme.Text, vr, StringAlignment.Far);
                    else
                    {
                        Theme.DrawText(g, row.Value, Theme.Font(14, true), Theme.Text, new RectangleF(vr.X, y + h / 2 - S(20), vr.Width, S(20)), StringAlignment.Far, StringAlignment.Far);
                        Theme.DrawText(g, row.ValueSub, Theme.Font(12), Theme.Text3, new RectangleF(vr.X, y + h / 2 + S(1), vr.Width, S(18)), StringAlignment.Far, StringAlignment.Near);
                    }
                    right = vr.X - S(6);
                }
                float bw = 0;
                if (!string.IsNullOrEmpty(row.Badge)) bw = Badge.Draw(g, row.Badge, row.BadgeColor.IsEmpty ? Theme.Accent : row.BadgeColor, right, string.IsNullOrEmpty(row.Sub) ? y + h / 2 : y + h / 2 - S(10), true) + S(10);
                var tcol = row.Dim ? Theme.Text3 : Theme.Text;
                if (row.Info != null && i == hoverRow)
                {
                    // „i“ direkt hinter dem Titel
                    float tw = Math.Min(Theme.Measure(g, row.Title, Theme.Font(14, true)).Width, right - x - bw - S(30));
                    float cy2 = string.IsNullOrEmpty(row.Sub) ? y + h / 2 : y + h / 2 - S(11);
                    var ir = new RectangleF(x + tw + S(6), cy2 - S(10), S(20), S(20));
                    infoRects[i] = ir;
                    Theme.FillRound(g, ir, S(10), hoverInfo ? Theme.Accent : Theme.Surface3);
                    Theme.DrawText(g, "i", Theme.Font(11.5f, true), hoverInfo ? Color.White : Theme.Text, ir, StringAlignment.Center);
                }
                if (string.IsNullOrEmpty(row.Sub)) Theme.DrawText(g, row.Title, Theme.Font(14, true), tcol, new RectangleF(x, y, right - x - bw, h));
                else
                {
                    Theme.DrawText(g, row.Title, Theme.Font(14, true), tcol, new RectangleF(x, y + h / 2 - S(21), right - x - bw, S(20)), StringAlignment.Near, StringAlignment.Far);
                    Theme.DrawText(g, row.Sub, Theme.Font(12.5f), Theme.Text2, new RectangleF(x, y + h / 2 + S(1), right - x, S(19)), StringAlignment.Near, StringAlignment.Near);
                }
                if (i < Rows.Count - 1) using (var pen = new Pen(Theme.Grid)) g.DrawLine(pen, r.X + p, y + h - 0.5f, r.Right - p, y + h - 0.5f);
            }
            if (!string.IsNullOrEmpty(Footer))
                Theme.Paragraphs(g, Footer, Theme.Font(12.5f), Theme.Text3, new RectangleF(r.X + p, RowY(Math.Max(1, Rows.Count)) + S(10), r.Width - 2 * p, S(200)));
        }
        int HitRow(Point pt) { for (int i = 0; i < Rows.Count; i++) { float y = RowY(i); if (pt.Y >= y && pt.Y < y + S(RowH)) return i; } return -1; }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int h = HitRow(e.Location);
            bool onInfo = h >= 0 && Rows[h].Info != null && infoRects.TryGetValue(h, out var ir) && RectangleF.Inflate(ir, S(4), S(4)).Contains(e.Location);
            Cursor = h >= 0 && (Rows[h].Click != null || onInfo) ? Cursors.Hand : Cursors.Default;
            if (h != hoverRow) { hoverA.Set(0); if (h >= 0) hoverA.To(1); }
            if (h != hoverRow || onInfo != hoverInfo) { hoverRow = h; hoverInfo = onInfo; if (h < 0 || Rows[h].Info == null) infoRects.Clear(); Invalidate(); }
        }
        protected override void OnMouseLeave(EventArgs e) { hoverRow = -1; hoverInfo = false; infoRects.Clear(); Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e); int h = HitRow(e.Location);
            if (h < 0) return;
            if (Rows[h].Info != null && infoRects.TryGetValue(h, out var ir) && RectangleF.Inflate(ir, S(4), S(4)).Contains(e.Location)) { Rows[h].Info(); return; }
            Rows[h].Click?.Invoke();
        }
    }

    /// <summary>Karte mit Symbol, Überschrift, Fließtext, optionalem Fortschritt und Knöpfen.</summary>
    public class ActionCard : Card, IFlow
    {
        public string Heading, Text2; public Action<Graphics, RectangleF, Color> Icon = Icons.Info; public Color IconColor = Color.Empty; // leer = Akzentfarbe (mit Verlauf)
        Color IC => IconColor.IsEmpty ? Theme.Accent : IconColor;
        public bool IconFilled = true;
        public readonly List<TButton> Buttons = new List<TButton>();
        public readonly TProgress Progress = new TProgress { Visible = false };
        public string ProgressText;
        public Control Extra; public int ExtraHeight;
        public ActionCard() : base() { Pad = 22; Controls.Add(Progress); }
        public TButton AddButton(string text, ButtonKind k = ButtonKind.Primary, Action<Graphics, RectangleF, Color> icon = null)
        {
            var b = new TButton(text, k) { FontSize = 13.5f, Icon = icon }; Buttons.Add(b); Controls.Add(b); return b;
        }
        public void SetExtra(Control c, int h) { Extra = c; ExtraHeight = h; Controls.Add(c); }
        float TextX => S(Pad) + S(4) + S(52) + S(18);
        float TextW(int width) => width - S(8) - TextX - S(Pad);
        public int MeasureHeight(int width)
        {
            float h = S(Pad) * 2 + S(28) + Theme.WrapHeight(Text2, Theme.Font(13.5f), TextW(width)) + S(4);
            if (Progress.Visible) h += S(40);
            if (Buttons.Any(b => b.Visible)) h += S(56) + (ButtonLines(TextW(width)) - 1) * S(50);
            if (Extra != null && Extra.Visible) h += S(ExtraHeight) + S(12);
            return (int)Math.Max(S(104), h + S(6));
        }
        /// <summary>Knöpfe brechen in eine neue Zeile um, wenn die Karte zu schmal ist.</summary>
        int ButtonLines(float w)
        {
            int lines = 1; float bx = 0;
            foreach (var b in Buttons) { if (!b.Visible) continue; float bw = b.PreferredWidth() + S(6); if (bx > 0 && bx + bw > w) { lines++; bx = 0; } bx += bw + S(10); }
            return lines;
        }
        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            var r = CardRect; float x = r.X + TextX - S(4), w = TextW(Width);
            float y = r.Y + S(Pad) + S(30) + Theme.WrapHeight(Text2, Theme.Font(13.5f), w) + S(12);
            if (Progress.Visible) { Progress.SetBounds((int)x, (int)y + (int)S(4), (int)w, (int)S(14)); y += S(40); }
            if (Extra != null && Extra.Visible) { Extra.SetBounds((int)x, (int)y, (int)w, (int)S(ExtraHeight)); y += S(ExtraHeight) + S(12); }
            float bx = x;
            foreach (var b in Buttons)
            {
                if (!b.Visible) continue; int bw = b.PreferredWidth() + (int)S(6);
                if (bx > x && bx + bw > x + w) { bx = x; y += S(50); }
                b.SetBounds((int)bx, (int)y, bw, (int)S(40)); bx += bw + S(10);
            }
        }
        protected override void Draw(Graphics g)
        {
            var r = CardRect; float p = S(Pad);
            var ir = new RectangleF(r.X + p, r.Y + p, S(52), S(52));
            if (IconFilled)
            {
                if (IconColor.IsEmpty || IconColor == Theme.Accent) using (var b = Theme.AccentBrush(ir)) using (var path = Theme.Round(ir, S(15))) g.FillPath(b, path);
                else Theme.FillRound(g, ir, S(15), IC);
                Icon?.Invoke(g, RectangleF.Inflate(ir, -S(13), -S(13)), Color.White);
            }
            else { Theme.FillRound(g, ir, S(15), Theme.Alpha(IC, 40)); Icon?.Invoke(g, RectangleF.Inflate(ir, -S(13), -S(13)), Theme.Dark ? Theme.Mix(IC, Color.White, 0.3f) : Theme.Mix(IC, Color.Black, 0.2f)); }
            float x = r.X + TextX - S(4), w = TextW(Width);
            Theme.DrawText(g, Heading, Theme.Font(17, true), Theme.Text, new RectangleF(x, r.Y + p - S(2), w, S(28)));
            Theme.Paragraphs(g, Text2, Theme.Font(13.5f), Theme.Text2, new RectangleF(x, r.Y + p + S(30), w, S(400)));
            if (Progress.Visible && !string.IsNullOrEmpty(ProgressText))
                Theme.DrawText(g, ProgressText, Theme.Font(12.5f), Theme.Text3, new RectangleF(x, Progress.Bottom + S(2), w, S(18)));
        }
        public void Refresh2() { var sh = Parent; while (sh != null && !(sh is ScrollHost)) sh = sh.Parent; (sh as ScrollHost)?.Relayout(); PerformLayout(); Invalidate(); }
    }

    /// <summary>Einfache Karte mit Überschrift und Absätzen.</summary>
    public class TextCard : Card, IFlow
    {
        public string Body;
        public TextCard(string title, string body) : base(title) { Body = body; Pad = 20; }
        public int MeasureHeight(int width) => (int)(S(Pad) * 2 + HeaderHeight + S(14) + Theme.WrapHeight(Body, Theme.Font(13.5f), width - S(8) - 2 * S(Pad)));
        protected override void Draw(Graphics g) { var c = Content; Theme.Paragraphs(g, Body, Theme.Font(13.5f), Theme.Text2, new RectangleF(c.X, c.Y + S(4), c.Width, c.Height + S(40))); }
    }

    /// <summary>Kachelreihe mit großen Kennzahlen.</summary>
    public class KpiCard : Card, IFlow
    {
        public readonly List<(string label, string value, string sub, Color? col)> Items = new List<(string, string, string, Color?)>();
        public int Height1 = 112;
        public KpiCard(string title = null) : base(title) { Pad = 20; }
        public int MeasureHeight(int width) => (int)(S(Height1) + HeaderHeight);
        protected override void Draw(Graphics g)
        {
            var c = Content; if (Items.Count == 0) return;
            float w = c.Width / Items.Count;
            for (int i = 0; i < Items.Count; i++)
            {
                var it = Items[i]; float x = c.X + i * w;
                if (i > 0) using (var pen = new Pen(Theme.Grid)) g.DrawLine(pen, x - S(10), c.Y + S(4), x - S(10), c.Bottom - S(4));
                Theme.DrawText(g, it.label, Theme.Font(12.5f, true), Theme.Text3, new RectangleF(x, c.Y, w - S(16), S(18)));
                if (it.col.HasValue) using (var b = new SolidBrush(it.col.Value)) g.FillEllipse(b, x, c.Y + S(33), S(10), S(10));
                float vx = it.col.HasValue ? x + S(16) : x;
                Theme.DrawText(g, it.value, Theme.Font(24, true), Theme.Text, new RectangleF(vx, c.Y + S(20), w - S(16) - (vx - x), S(34)));
                Theme.DrawText(g, it.sub, Theme.Font(12.5f), Theme.Text2, new RectangleF(x, c.Y + S(56), w - S(16), S(18)));
            }
        }
    }

    /// <summary>Hinweis auf Seiten, die Windows verändern: erst lesen, Wiederherstellungspunkt anlegen, eigene Verantwortung.</summary>
    public class SafetyNote : ActionCard
    {
        public SafetyNote(string what = null)
        {
            Heading = "Erst lesen, dann ändern"; Icon = Icons.Warning; IconColor = Theme.Warn; IconFilled = false;
            Text2 = (what ?? "Diese Seite ändert Windows-Einstellungen.") + " Bist du dir bei etwas nicht sicher, lies zuerst die Erklärung (das „i“ bzw. die Beschreibung) und lege vorher einen Wiederherstellungspunkt an – damit lässt sich Windows jederzeit auf den vorherigen Stand zurücksetzen. Die Nutzung erfolgt auf eigene Verantwortung.";
            var rp = AddButton("Wiederherstellungspunkt erstellen", ButtonKind.Secondary, Icons.Restore);
            var more = AddButton("Haftungsausschluss", ButtonKind.Ghost);
            rp.Click += async (s, e) =>
            {
                rp.Enabled = false; rp.Text = "Wird erstellt …"; Parent?.PerformLayout();
                string msg = null; bool ok = AppInfo.Fake ? (msg = "Demo: Es wurde kein echter Wiederherstellungspunkt erstellt.") != null
                    : await System.Threading.Tasks.Task.Run(() => Corenook.Privacy.Tweaks.CreateRestorePoint(out msg, "Corenook – manuell (" + DateTime.Now.ToString("dd.MM.yyyy HH:mm", AppInfo.De) + ")"));
                rp.Text = "Wiederherstellungspunkt erstellen"; rp.Enabled = true; Parent?.PerformLayout();
                TDialog.Ask(App.Main, ok ? "Wiederherstellungspunkt erstellt" : "Nicht möglich", msg, "OK", null);
            };
            more.Click += (s, e) => ShowDisclaimer();
        }
        public static void ShowDisclaimer() => TDialog.Ask(App.Main, "Haftungsausschluss", AppInfo.Disclaimer, "Verstanden", null);
    }
}
