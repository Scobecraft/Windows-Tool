using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Corenook.UI
{
    /// <summary>Basis für alle selbst gezeichneten Elemente.</summary>
    public class TControl : Control
    {
        public TControl()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            HoverT = new Tween(this, 0, 16); PressT = new Tween(this, 0, 30);
        }
        protected static float S(float v) => v * Theme.Scale;
        protected bool Hover, Pressed;
        /// <summary>Weich animierte Varianten von Hover/Pressed (0..1) für Farbübergänge.</summary>
        protected readonly Tween HoverT, PressT;
        /// <summary>Feste Hintergrundfarbe statt der des Elternelements.</summary>
        public Color? BgOverride;

        /// <summary>Hintergrundfarbe, die Kinder hinter sich annehmen.</summary>
        public virtual Color SurfaceColor => ParentSurface;
        /// <summary>Hintergrund hinter diesem Element (Farbe des Elternelements bzw. Fensters).</summary>
        protected Color ParentSurface => (Parent as TControl)?.SurfaceColor ?? ParentFormColor ?? Theme.Bg;
        /// <summary>Liegt das Element direkt auf einem Fenster (z. B. Dialog mit heller Fläche), dessen Farbe übernehmen – sonst entsteht ein dunkler Rand um runde Knöpfe.</summary>
        Color? ParentFormColor => Parent is Form f && f.BackColor.A == 255 ? f.BackColor : (Color?)null;

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Prepare(g);
            g.Clear(BgOverride ?? ParentSurface);
            Draw(g);
        }
        protected virtual void Draw(Graphics g) { }
        /// <summary>Zeichnet das Element in eine fremde Grafik (Export).</summary>
        public void PaintInto(Graphics g) => OnPaint(new PaintEventArgs(g, ClientRectangle));

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); Hover = true; HoverT.To(1); Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); Hover = false; Pressed = false; HoverT.To(0); PressT.To(0); Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) { Pressed = true; PressT.To(1); Invalidate(); } }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); Pressed = false; PressT.To(0); Invalidate(); }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (!HandlesWheel) FindHost()?.ScrollBy(-e.Delta);
        }
        protected virtual bool HandlesWheel => false;
        /// <summary>Scrollt die Seite, in der dieses Element liegt.</summary>
        protected void ScrollPage(int delta) => FindHost()?.ScrollBy(-delta);

        /// <summary>Leitet das Mausrad an das Element unter dem Mauszeiger weiter (statt an das fokussierte).</summary>
        public static bool RouteWheel(Form form, int delta)
        {
            if (form == null || form.IsDisposed) return false;
            var screen = Cursor.Position;
            Control c = form;
            if (!c.RectangleToScreen(c.ClientRectangle).Contains(screen)) return false;
            while (true)
            {
                var child = c.GetChildAtPoint(c.PointToClient(screen), GetChildAtPointSkip.Invisible | GetChildAtPointSkip.Disabled);
                if (child == null) break;
                c = child;
            }
            if (c is TextBoxBase tb && tb.Multiline) return false;
            while (c != null && !(c is TControl)) c = c.Parent;
            if (!(c is TControl t)) return false;
            var p = t.PointToClient(screen);
            t.OnMouseWheel(new MouseEventArgs(MouseButtons.None, 0, p.X, p.Y, delta));
            return true;
        }
        ScrollHost FindHost() { Control c = Parent; while (c != null && !(c is ScrollHost)) c = c.Parent; return c as ScrollHost; }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); }
    }

    public enum ButtonKind { Primary, Secondary, Ghost, Danger, Link }

    public class TButton : TControl
    {
        public ButtonKind Kind = ButtonKind.Primary;
        public Action<Graphics, RectangleF, Color> Icon;
        public float FontSize = 14;
        public float Radius = 10;
        public TButton(string text, ButtonKind kind = ButtonKind.Primary) { Text = text; Kind = kind; Cursor = Cursors.Hand; }
        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }
        public void PerformClick2() { if (Enabled) OnClick(EventArgs.Empty); }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }

        public int PreferredWidth(Graphics g = null)
        {
            if (g == null) g = Theme.MG;
            var w = Theme.Measure(g, Text, Theme.Font(FontSize, true)).Width + S(Kind == ButtonKind.Link ? 4 : 36) + (Icon != null ? S(24) : 0);
            return (int)Math.Ceiling(w);
        }

        protected override void Draw(Graphics g)
        {
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Color fg;
            float rad = S(Radius);
            float h = Enabled ? HoverT.Value : 0, pr = Enabled ? PressT.Value : 0;
            switch (Kind)
            {
                case ButtonKind.Primary:
                    if (Enabled)
                    {
                        // ruhiger Schatten, beim Drücken flacher
                        Theme.FillRound(g, new RectangleF(r.X + S(2), r.Y + S(3) - S(1.5f) * pr, r.Width - S(4), r.Height - S(2)), rad, Theme.Alpha(Theme.ShadowTint, (int)((Theme.Dark ? 70 : 28) * (1 - pr * 0.6f))));
                        var br = new RectangleF(r.X, r.Y + S(0.8f) * pr, r.Width, r.Height - S(1));
                        using (var b = Theme.AccentBrush(br, 0.07f * h - 0.09f * pr))
                        using (var p = Theme.Round(br, rad)) g.FillPath(b, p);
                        // feine Lichtkante oben
                        using (var pen = new Pen(Theme.Alpha(Color.White, (int)(38 + 20 * h)), S(1)))
                        using (var p = Theme.Round(new RectangleF(br.X + S(0.5f), br.Y + S(0.5f), br.Width - S(1), br.Height - S(1)), rad)) { var clip = g.Clip; g.SetClip(new RectangleF(br.X, br.Y, br.Width, br.Height * 0.5f)); g.DrawPath(pen, p); g.Clip = clip; }
                    }
                    else Theme.FillRound(g, r, rad, Theme.Surface3);
                    fg = Enabled ? Color.White : Theme.Text3; break;
                case ButtonKind.Secondary:
                    Theme.FillRound(g, r, rad, Theme.Mix(Theme.Mix(Theme.Surface, Theme.Surface2, h), Theme.Surface3, pr * 0.8f));
                    Theme.StrokeRound(g, r, rad, Theme.Mix(Theme.Border, Theme.BorderStrong, h));
                    fg = Enabled ? Theme.Text : Theme.Text3; break;
                case ButtonKind.Danger:
                    Theme.FillRound(g, r, rad, Theme.Mix(Theme.CriticalSoft, Theme.Critical, 0.08f * h + 0.1f * pr));
                    Theme.StrokeRound(g, r, rad, Theme.Alpha(Theme.Critical, (int)(40 + 50 * h)));
                    fg = Theme.CriticalText; break;
                case ButtonKind.Ghost:
                    if (h > 0.01f) Theme.FillRound(g, r, rad, Theme.Alpha(Theme.Surface3, (int)(170 * h + 60 * pr)));
                    fg = Theme.Mix(Theme.Text2, Theme.Text, h); break;
                default:
                    fg = Theme.Mix(Theme.AccentText, Theme.AccentDark, h); break;
            }
            var f = Theme.Font(FontSize, true);
            var ts = Theme.Measure(g, Text, f);
            float iconW = Icon != null ? S(18) + (string.IsNullOrEmpty(Text) ? 0 : S(8)) : 0;
            float total = iconW + ts.Width;
            float x = Kind == ButtonKind.Link ? S(2) : (Width - total) / 2;
            float dy = Kind == ButtonKind.Primary ? S(0.8f) * pr : 0;
            if (Icon != null) Icon(g, new RectangleF(x, (Height - S(18)) / 2 + dy, S(18), S(18)), fg);
            Theme.DrawText(g, Text, f, fg, new RectangleF(x + iconW, dy, ts.Width + S(4), Height - S(1)), StringAlignment.Near, StringAlignment.Center);
            if (Kind == ButtonKind.Link && h > 0.01f)
                using (var p = new Pen(Theme.Alpha(fg, (int)(120 * h)), S(1))) g.DrawLine(p, x + iconW, Height / 2 + ts.Height / 2, x + iconW + ts.Width * h, Height / 2 + ts.Height / 2);
        }
    }

    /// <summary>Segmentierte Auswahl ("Chips").</summary>
    public class ChipGroup : TControl
    {
        public readonly List<string> Items = new List<string>();
        public int Selected;
        public event Action<int> SelectedChanged;
        public float FontSize = 13;
        int hoverIdx = -1;
        readonly List<RectangleF> rects = new List<RectangleF>();
        readonly Tween selT;   // gleitet zwischen den Einträgen
        int shownSel = -1;
        public ChipGroup(params string[] items) { Items.AddRange(items); Cursor = Cursors.Hand; selT = new Tween(this, 0, 16); }

        public int PreferredWidth()
        {
            float w = S(8);
            foreach (var it in Items) w += Theme.Measure(Theme.MG, it, Theme.Font(FontSize, true)).Width + S(28);
            return (int)Math.Ceiling(w);
        }
        protected override void Draw(Graphics g)
        {
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Theme.FillRound(g, r, S(11), Theme.Surface3);
            rects.Clear();
            var f = Theme.Font(FontSize, true);
            float total = 0; var widths = new List<float>();
            foreach (var it in Items) { var w = Theme.Measure(g, it, f).Width + S(28); widths.Add(w); total += w; }
            float avail = r.Width - S(8); float k = total > 0 ? avail / total : 1;
            float x = r.X + S(4);
            for (int i = 0; i < Items.Count; i++) { rects.Add(new RectangleF(x, r.Y + S(4), widths[i] * k, r.Height - S(8))); x += widths[i] * k; }
            if (Items.Count == 0) return;
            // Auswahl wurde von außen geändert → Anzeiger dorthin gleiten lassen
            if (shownSel != Selected) { if (shownSel < 0) selT.Set(Selected); else selT.To(Selected); shownSel = Selected; }
            float sv = Math.Max(0, Math.Min(Items.Count - 1, selT.Value));
            int a = (int)Math.Floor(sv), b2 = Math.Min(Items.Count - 1, a + 1); float t = sv - a;
            var ra = rects[a]; var rb = rects[b2];
            var ind = new RectangleF(Anim.Lerp(ra.X, rb.X, t), ra.Y, Anim.Lerp(ra.Width, rb.Width, t), ra.Height);
            for (int i = 0; i < Items.Count; i++)
                if (i == hoverIdx && i != Selected) Theme.FillRound(g, rects[i], S(8), Theme.Alpha(Theme.Surface, 110));
            Theme.FillRound(g, new RectangleF(ind.X, ind.Y + S(1), ind.Width, ind.Height), S(8), Theme.Alpha(Theme.ShadowTint, Theme.Dark ? 40 : 16));
            Theme.FillRound(g, ind, S(8), Theme.Surface);
            for (int i = 0; i < Items.Count; i++)
            {
                float near = Math.Max(0, 1 - Math.Abs(i - sv));   // 1 = Anzeiger liegt genau hier
                var col = Theme.Mix(i == hoverIdx ? Theme.Text : Theme.Text2, Theme.AccentText, near);
                Theme.DrawText(g, Items[i], f, col, rects[i], StringAlignment.Center);
            }
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int h = rects.FindIndex(r => r.Contains(e.Location));
            if (h != hoverIdx) { hoverIdx = h; Invalidate(); }
        }
        protected override void OnMouseLeave(EventArgs e) { hoverIdx = -1; base.OnMouseLeave(e); }
        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            int h = rects.FindIndex(r => r.Contains(e.Location));
            if (h >= 0 && h != Selected) { Selected = h; Invalidate(); SelectedChanged?.Invoke(h); }
        }
    }

    /// <summary>Schalter mit Titel und optionaler Beschreibung.</summary>
    public class Toggle : TControl
    {
        public bool Checked;
        public string Title, Description;
        public event Action<bool> CheckedChanged;
        readonly Tween anim;
        public Toggle(string title, string description = null, bool on = false)
        {
            Title = title; Description = description; Checked = on; Cursor = Cursors.Hand;
            anim = new Tween(this, on ? 1 : 0, 16);
        }
        public void SetChecked(bool v) { Checked = v; anim.To(v ? 1 : 0); Invalidate(); }
        protected override void Draw(Graphics g)
        {
            float tw = S(42), th = S(24);
            var tr = new RectangleF(Width - tw - S(1), (Height - th) / 2, tw, th);
            float a = anim.Value, hv = HoverT.Value;
            var off = Theme.Mix(Theme.BorderStrong, Theme.Text3, 0.25f * hv); var on = Theme.Mix(Theme.Accent, Color.White, 0.06f * hv);
            var c = Color.FromArgb((int)(off.R + (on.R - off.R) * a), (int)(off.G + (on.G - off.G) * a), (int)(off.B + (on.B - off.B) * a));
            Theme.FillRound(g, tr, th / 2, c);
            // Knopf wird beim Umschalten kurz breiter (wie bei Windows 11)
            float stretch = S(5) * (float)Math.Sin(Math.PI * a) + S(2) * PressT.Value;
            float d = th - S(6); float kx = tr.X + S(3) + (tw - d - S(6) - stretch) * a;
            Theme.FillRound(g, new RectangleF(kx, tr.Y + S(4), d + stretch, d), d / 2, Color.FromArgb(30, 0, 30, 80));
            Theme.FillRound(g, new RectangleF(kx, tr.Y + S(3), d + stretch, d), d / 2, Color.White);
            float textW = Width - tw - S(16);
            if (string.IsNullOrEmpty(Description))
                Theme.DrawText(g, Title, Theme.Font(14, true), Theme.Text, new RectangleF(0, 0, textW, Height));
            else
            {
                Theme.DrawText(g, Title, Theme.Font(14, true), Theme.Text, new RectangleF(0, Height / 2 - S(20), textW, S(20)), StringAlignment.Near, StringAlignment.Far);
                Theme.DrawText(g, Description, Theme.Font(12.5f), Theme.Text2, new RectangleF(0, Height / 2 + S(1), textW, S(20)), StringAlignment.Near, StringAlignment.Near);
            }
        }
        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            Checked = !Checked; anim.To(Checked ? 1 : 0); CheckedChanged?.Invoke(Checked);
        }
    }

    public class TCheck : TControl
    {
        public bool Checked;
        public string Description;
        public event Action<bool> CheckedChanged;
        readonly Tween anim;
        bool shown;
        public TCheck(string text, bool on = true, string description = null) { Text = text; Checked = on; Description = description; Cursor = Cursors.Hand; anim = new Tween(this, on ? 1 : 0, 20); shown = on; }
        protected override void Draw(Graphics g)
        {
            if (shown != Checked) { shown = Checked; anim.To(Checked ? 1 : 0); }   // auch bei Änderung von außen animieren
            float b = S(20), a = anim.Value;
            float top = string.IsNullOrEmpty(Description) ? (Height - b) / 2 : S(2);
            var br = new RectangleF(S(1), top, b, b);
            Theme.FillRound(g, br, S(6), Theme.Surface);
            Theme.StrokeRound(g, br, S(6), Enabled ? Theme.Mix(Theme.BorderStrong, Theme.Accent, HoverT.Value) : Theme.Border, S(1.3f));
            if (a > 0.01f)
            {
                // Füllung wächst aus der Mitte, Haken erscheint
                float sz = b * (0.55f + 0.45f * a);
                var fr = new RectangleF(br.X + (b - sz) / 2, br.Y + (b - sz) / 2, sz, sz);
                using (var bb = Theme.AccentBrush(fr)) using (var p = Theme.Round(fr, S(6) * sz / b)) { var st = g.Save(); if (a < 1) g.SetClip(p); g.FillPath(bb, p); g.Restore(st); }
                if (a > 0.35f) Icons.Check(g, br, Theme.Alpha(Color.White, (int)(255 * Anim.Clamp((a - 0.35f) / 0.65f))), 2f);
            }
            float x = b + S(12);
            if (string.IsNullOrEmpty(Description))
                Theme.DrawText(g, Text, Theme.Font(14), Theme.Text, new RectangleF(x, 0, Width - x, Height));
            else
            {
                Theme.DrawText(g, Text, Theme.Font(14), Theme.Text, new RectangleF(x, 0, Width - x, S(24)));
                Theme.Wrap(g, Description, Theme.Font(12.5f), Theme.Text2, new RectangleF(x, S(24), Width - x, Height - S(24)));
            }
        }
        protected override void OnMouseClick(MouseEventArgs e) { base.OnMouseClick(e); Checked = !Checked; shown = Checked; anim.To(Checked ? 1 : 0); Invalidate(); CheckedChanged?.Invoke(Checked); }
    }

    public class TProgress : TControl
    {
        public float Value; // 0..1, < 0 = unbestimmt
        float shimmer;
        readonly Timer timer = new Timer { Interval = 30 };
        readonly Tween shown;   // Balken gleitet weich zum neuen Wert statt zu springen
        public TProgress()
        {
            shown = new Tween(this, 0, 7);
            // Glanz-Animation nur, solange der Balken sichtbar ist – spart Rechenzeit
            timer.Tick += (s, e) => { if (!Visible || !IsHandleCreated) return; shimmer = (shimmer + 0.012f) % 1.6f; Invalidate(); };
            timer.Start();
        }
        protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); timer.Enabled = Visible; if (Visible) shown.Set(Math.Max(0, Value)); }
        protected override void Draw(Graphics g)
        {
            if (Value >= 0 && Math.Abs(shown.Target - Value) > 0.0001f) { if (Value < shown.Value - 0.2f) shown.Set(Value); else shown.To(Value); }
            var r = new RectangleF(0, (Height - S(8)) / 2, Width, S(8));
            Theme.FillRound(g, r, r.Height / 2, Theme.Surface3);
            if (Value < 0)
            {
                float w = r.Width * 0.3f; float x = r.X + (shimmer - 0.3f) * r.Width;
                var fr = RectangleF.Intersect(new RectangleF(x, r.Y, w, r.Height), r);
                if (fr.Width > 1) using (var b = Theme.AccentBrush(fr)) using (var p = Theme.Round(fr, r.Height / 2)) g.FillPath(b, p);
                return;
            }
            float v = Math.Max(0, Math.Min(1, shown.Value));
            if (v <= 0.001f) return;
            var vr = new RectangleF(r.X, r.Y, Math.Max(r.Height, r.Width * v), r.Height);
            using (var b = Theme.AccentBrush(vr)) using (var p = Theme.Round(vr, r.Height / 2)) g.FillPath(b, p);
            // leichter Glanz, der über den Balken läuft
            float sx = vr.X + (shimmer / 1.6f) * (vr.Width + S(80)) - S(80);
            using (var sb = new LinearGradientBrush(new RectangleF(sx, vr.Y, S(80), vr.Height), Color.FromArgb(0, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), LinearGradientMode.Horizontal))
            {
                sb.InterpolationColors = new ColorBlend { Positions = new[] { 0f, 0.5f, 1f }, Colors = new[] { Color.FromArgb(0, 255, 255, 255), Color.FromArgb(90, 255, 255, 255), Color.FromArgb(0, 255, 255, 255) } };
                var clip = g.Clip; using (var p = Theme.Round(vr, r.Height / 2)) { g.SetClip(p); g.FillRectangle(sb, sx, vr.Y, S(80), vr.Height); g.Clip = clip; }
            }
        }
        protected override void Dispose(bool disposing) { if (disposing) timer.Dispose(); base.Dispose(disposing); }
    }

    /// <summary>Natives Textfeld in einer abgerundeten Hülle.</summary>
    public class TTextBox : TControl
    {
        public readonly TextBox Box = new TextBox();
        public bool Error;
        public bool Multiline { get => Box.Multiline; set { Box.Multiline = value; if (value) Box.ScrollBars = ScrollBars.Vertical; PerformLayout(); } }
        string placeholder;
        /// <summary>Grauer Hinweistext im leeren Feld (Windows-Cue-Banner).</summary>
        public string Placeholder { get => placeholder; set { placeholder = value; ApplyCue(); } }
        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, string l);
        void ApplyCue()
        {
            if (!Core.AppInfo.IsWindows || !Box.IsHandleCreated || Box.Multiline) return;
            try { SendMessage(Box.Handle, 0x1501, (IntPtr)1, Core.Lang.Tr(placeholder ?? "")); } catch { }
        }
        public TTextBox()
        {
            Box.HandleCreated += (s, e) => ApplyCue();
            Box.BorderStyle = BorderStyle.None; Box.BackColor = Theme.Surface; Box.ForeColor = Theme.Text; Box.Font = Theme.Font(14);
            Controls.Add(Box);
            Box.GotFocus += (s, e) => Invalidate(); Box.LostFocus += (s, e) => Invalidate();
            Cursor = Cursors.IBeam;
        }
        public override string Text { get => Box.Text; set => Box.Text = value; }
        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (Box.Multiline) Box.SetBounds((int)S(12), (int)S(10), Width - (int)S(18), Height - (int)S(20));
            else Box.SetBounds((int)S(12), (Height - Box.PreferredHeight) / 2, Width - (int)S(24), Box.PreferredHeight);
        }
        protected override void OnClick(EventArgs e) { base.OnClick(e); Box.Focus(); }
        protected override void Draw(Graphics g)
        {
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            if (Box.BackColor != Theme.Surface) { Box.BackColor = Theme.Surface; Box.ForeColor = Theme.Text; }
            Theme.FillRound(g, r, S(10), Theme.Surface);
            var c = Error ? Theme.Critical : Box.Focused ? Theme.Accent : Theme.BorderStrong;
            Theme.StrokeRound(g, r, S(10), c, Box.Focused || Error ? S(1.5f) : S(1));
        }
    }

    /// <summary>Kinder, die ihre Höhe selbst bestimmen.</summary>
    public interface IArrange { int Arrange(int width); }

    /// <summary>Scrollbarer Bereich mit schmaler, selbst gezeichneter Leiste.</summary>
    public class ScrollHost : TControl
    {
        public readonly TControl Inner;
        readonly ThinBar bar;
        int offset, contentH;
        public ScrollHost(TControl inner)
        {
            Inner = inner; Controls.Add(inner);
            bar = new ThinBar(this); Controls.Add(bar); bar.BringToFront();
        }
        public int Offset => offset;
        public int ContentHeight => contentH;
        public void Relayout()
        {
            if (Width <= 0) return;
            contentH = (Inner as IArrange)?.Arrange(Width) ?? Height;
            Inner.SetBounds(0, -offset, Width, Math.Max(Height, contentH));
            Clamp();
            bar.SetBounds(Width - (int)S(10), 0, (int)S(10), Height);
            bar.Visible = contentH > Height + 1;
            bar.Invalidate();
        }
        void Clamp()
        {
            int max = Math.Max(0, contentH - Height);
            int o = Math.Max(0, Math.Min(max, offset));
            if (o != offset) offset = o;
            if (Inner.Top != -offset) Inner.Top = -offset;
        }
        public void ScrollTo(int y) { offset = y; Clamp(); bar.Invalidate(); }
        public int ScrollY => offset;
        public void ScrollBy(int delta) => ScrollTo(offset + (int)(delta * 0.6f));
        protected override void OnResize(EventArgs e) { base.OnResize(e); Relayout(); }
        protected override void OnMouseWheel(MouseEventArgs e) { ScrollBy(-e.Delta); }

        class ThinBar : TControl
        {
            readonly ScrollHost host; bool drag; int dragStart, dragOffset;
            public ThinBar(ScrollHost h) { host = h; }
            RectangleF Thumb()
            {
                float h = Height; float ch = Math.Max(1, host.contentH);
                float th = Math.Max(S(40), h * h / ch);
                float y = (h - th) * host.offset / Math.Max(1, ch - h);
                return new RectangleF(S(3), y + S(2), S(Hover || drag ? 6 : 4), th - S(4));
            }
            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics; Theme.Prepare(g);
                g.Clear(host.SurfaceColor);
                var t = Thumb();
                Theme.FillRound(g, t, t.Width / 2, Theme.Alpha(Theme.Text3, Hover || drag ? 150 : 90));
            }
            protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); drag = true; dragStart = e.Y; dragOffset = host.offset; Capture = true; }
            protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); drag = false; Capture = false; Invalidate(); }
            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                if (!drag) return;
                float ch = Math.Max(1, host.contentH); float th = Thumb().Height + S(4);
                float k = (ch - Height) / Math.Max(1, Height - th);
                host.ScrollTo(dragOffset + (int)((e.Y - dragStart) * k));
            }
        }
    }

    /// <summary>Rahmenloses Fenster mit Schatten, abgerundeten Ecken (Windows 11) und Ziehen/Größe ändern.</summary>
    public class BorderlessForm : Form
    {
        public bool Resizable = true;
        public BorderlessForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            BackColor = Theme.Bg;
            DoubleBuffered = true;
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.CenterScreen;
            try { Icon = Theme.AppIcon; } catch { }
            SetStyle(ControlStyles.ResizeRedraw, true);
        }
        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.Style |= 0x00020000 | 0x00080000; // WS_MINIMIZEBOX | WS_SYSMENU (Klick auf Taskleiste minimiert)
                cp.ClassStyle |= 0x00020000;          // CS_DROPSHADOW
                return cp;
            }
        }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Core.Native.TryRoundCorners(Handle); }

        /// <summary>Fenster weich einblenden (nur Windows, nur wenn Animationen an sind).</summary>
        public bool FadeIn = true;
        /// <summary>Hauptfenster, das hinter modalen Dialogen abgedunkelt wird.</summary>
        public static Form ScrimHost;
        Scrim scrim;
        protected override void OnFormClosed(FormClosedEventArgs e) { scrim?.Close(); scrim = null; base.OnFormClosed(e); }
        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            // Dialoge: Hauptfenster dahinter leicht abdunkeln, damit der Fokus klar ist
            var host = ScrimHost;
            if (Modal && Core.AppInfo.IsWindows && host != null && host != this && !host.IsDisposed && host.Visible && host.WindowState != FormWindowState.Minimized)
                try { scrim = new Scrim(host); scrim.Show(host); } catch { scrim = null; }
            if (!FadeIn || !Anim.Enabled || !Core.AppInfo.IsWindows) return;
            try
            {
                Opacity = 0;
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var t = new Timer { Interval = 15 };
                t.Tick += (s, ev) =>
                {
                    double k = Math.Min(1, sw.Elapsed.TotalSeconds / 0.16);
                    if (IsDisposed) { t.Dispose(); return; }
                    Opacity = k >= 1 ? 1 : Anim.EaseOut((float)k);
                    if (k >= 1) { t.Stop(); t.Dispose(); }
                };
                t.Start();
            }
            catch { Opacity = 1; }
        }

        public void BeginDrag()
        {
            if (!Core.AppInfo.IsWindows) { ManualDrag(); return; }
            Core.Native.ReleaseCapture();
            Core.Native.SendMessage(Handle, Core.Native.WM_NCLBUTTONDOWN, (IntPtr)Core.Native.HTCAPTION, IntPtr.Zero);
        }

        public void ToggleMaximize()
        {
            if (!Resizable) return;
            if (!Core.AppInfo.IsWindows) { ToggleMaximizeSelf(); return; }
            WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized;
        }

        /// <summary>Maximiert? Unter macOS/Linux maximiert Corenook selbst (siehe ToggleMaximizeSelf).</summary>
        public bool IsMaximized => Core.AppInfo.IsWindows ? WindowState == FormWindowState.Maximized : selfMax;

        // macOS (XQuartz) und Linux: Den Fenstermanager nicht maximieren lassen – XQuartz zeigt dann nur ein schwarzes
        // Fenster, und ohne Fenstermanager passiert gar nichts. Stattdessen setzt Corenook die Größe selbst.
        bool selfMax; Rectangle restoreBounds;
        void ToggleMaximizeSelf()
        {
            if (selfMax) { selfMax = false; Bounds = restoreBounds; }
            else
            {
                restoreBounds = Bounds;
                var area = UnixWorkArea();
                if (area.Width < 200 || area.Height < 200) return;
                selfMax = true;
                if (MinimumSize.Width > area.Width || MinimumSize.Height > area.Height)
                    MinimumSize = new Size(Math.Min(MinimumSize.Width, area.Width), Math.Min(MinimumSize.Height, area.Height));
                Bounds = area;
            }
            Invalidate(true);
        }

        // macOS 26.0–26.4 (Fehler in macOS, behoben in 26.5): Nach einer Größenänderung meldet XQuartz nicht, dass neu
        // gezeichnet werden muss – das Fenster bleibt schwarz. Corenook zeichnet deshalb danach mehrmals selbst neu und
        // lässt XQuartz alle Flächen neu anfordern (XClearArea mit Expose, wie im XQuartz-Fehlerbericht empfohlen).
        static readonly bool OnMac = !Core.AppInfo.IsWindows && System.IO.Directory.Exists("/System/Library/CoreServices");
        Timer macRepaint; int macRepaintStep;
        static readonly int[] MacRepaintDelays = { 40, 150, 400, 900, 1800 };
        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            if (OnMac && IsHandleCreated) ScheduleMacRepaint();
        }
        void ScheduleMacRepaint()
        {
            macRepaintStep = 0;
            if (macRepaint == null)
            {
                macRepaint = new Timer();
                macRepaint.Tick += (s, e) =>
                {
                    macRepaint.Stop();
                    if (IsDisposed) return;
                    ForceRepaint();
                    if (++macRepaintStep < MacRepaintDelays.Length) { macRepaint.Interval = MacRepaintDelays[macRepaintStep]; macRepaint.Start(); }
                };
                Disposed += (s, e) => { macRepaint?.Dispose(); macRepaint = null; };
            }
            macRepaint.Stop(); macRepaint.Interval = MacRepaintDelays[0]; macRepaint.Start();
        }
        [System.Runtime.InteropServices.DllImport("libX11")] static extern int XClearArea(IntPtr display, IntPtr window, int x, int y, int width, int height, bool exposures);
        [System.Runtime.InteropServices.DllImport("libX11")] static extern int XFlush(IntPtr display);
        static IntPtr x11Display; static bool x11Tried;
        void ForceRepaint()
        {
            try
            {
                if (!x11Tried)
                {
                    x11Tried = true;
                    var t = typeof(Form).Assembly.GetType("System.Windows.Forms.XplatUIX11");
                    var f = t?.GetField("DisplayHandle", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
                    if (f != null) x11Display = (IntPtr)f.GetValue(null);
                }
                if (x11Display != IntPtr.Zero)
                {
                    void Clear(Control c) { if (c.IsHandleCreated && c.Visible) { XClearArea(x11Display, c.Handle, 0, 0, 0, 0, true); foreach (Control k in c.Controls) Clear(k); } }
                    Clear(this);
                    XFlush(x11Display);
                }
            }
            catch { x11Display = IntPtr.Zero; }
            Invalidate(true);
        }

        static Rectangle? macInsets; // links, oben, rechts, unten: Menüleiste und Dock
        Rectangle UnixWorkArea()
        {
            Screen scr;
            try { scr = Screen.FromControl(this); } catch { scr = Screen.PrimaryScreen; }
            var b = scr.Bounds; var w = scr.WorkingArea;
            bool mac = System.IO.Directory.Exists("/System/Library/CoreServices");
            if (!mac) return w.Width > 0 && w.Height > 0 ? w : b;
            if (macInsets == null)
            {
                macInsets = new Rectangle(0, 25, 0, 0);
                try
                {
                    // Menüleiste und Dock aus AppKit (XQuartz rechnet in Punkten, wie AppKit)
                    var js = "ObjC.import('AppKit');var s=$.NSScreen.mainScreen,f=s.frame,v=s.visibleFrame;" +
                             "[v.origin.x-f.origin.x,(f.origin.y+f.size.height)-(v.origin.y+v.size.height),(f.origin.x+f.size.width)-(v.origin.x+v.size.width),v.origin.y-f.origin.y].map(Math.round).join(' ')";
                    var psi = new System.Diagnostics.ProcessStartInfo("osascript", "-l JavaScript -e \"" + js + "\"") { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true };
                    string text;
                    using (var pr = System.Diagnostics.Process.Start(psi))
                    {
                        // Höchstens 3 s warten, damit das Fenster nie hängen bleibt
                        var rd = pr.StandardOutput.ReadToEndAsync();
                        if (!rd.Wait(3000)) { try { pr.Kill(); } catch { } text = ""; } else text = rd.Result;
                    }
                    var outp = text.Trim().Split(' ');
                    if (outp.Length == 4 && int.TryParse(outp[0], out int l) && int.TryParse(outp[1], out int t) && int.TryParse(outp[2], out int r) && int.TryParse(outp[3], out int bo))
                        macInsets = new Rectangle(l, t, r, bo);
                }
                catch { }
            }
            var i = macInsets.Value;
            return new Rectangle(b.X + i.X, b.Y + i.Y, b.Width - i.X - i.Width, b.Height - i.Y - i.Height);
        }

        // Fenster ohne Windows ziehen: solange die linke Maustaste gedrückt ist, folgt das Fenster dem Mauszeiger
        Timer dragTimer;
        void ManualDrag()
        {
            if (dragTimer != null) return;
            var start = Cursor.Position; var origin = Location; bool moved = false;
            dragTimer = new Timer { Interval = 10 };
            dragTimer.Tick += (s, e) =>
            {
                if ((Control.MouseButtons & MouseButtons.Left) == 0 || IsDisposed) { dragTimer.Stop(); dragTimer.Dispose(); dragTimer = null; return; }
                var p = Cursor.Position; int dx = p.X - start.X, dy = p.Y - start.Y;
                if (!moved && Math.Abs(dx) < 3 && Math.Abs(dy) < 3) return;
                if (!moved && selfMax)
                {
                    // Aus dem Maximieren herausziehen: alte Größe, Fenster bleibt relativ zum Mauszeiger
                    selfMax = false;
                    float rx = (start.X - Left) / (float)Math.Max(1, Width);
                    var sz = restoreBounds.Size;
                    origin = new Point(start.X - (int)(sz.Width * rx), Top);
                    Bounds = new Rectangle(origin, sz);
                    Invalidate(true);
                }
                moved = true;
                Location = new Point(origin.X + dx, origin.Y + dy);
            };
            dragTimer.Start();
        }

        // Vollbild exakt auf den Arbeitsbereich des Bildschirms, auf dem das Fenster liegt (in echten Pixeln, auch bei Skalierung).
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] struct MONITORINFO { public int cbSize; public RECT Monitor, Work; public int Flags; }
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] struct MINMAXINFO { public Point Reserved, MaxSize, MaxPosition, MinTrackSize, MaxTrackSize; }
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, int flags);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr mon, ref MONITORINFO mi);
        bool WorkArea(out RECT mon, out RECT work)
        {
            mon = work = default;
            try
            {
                var mi = new MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf(typeof(MONITORINFO)) };
                if (!GetMonitorInfo(MonitorFromWindow(Handle, 2 /*NEAREST*/), ref mi)) return false;
                mon = mi.Monitor; work = mi.Work; return true;
            }
            catch { return false; }
        }
        FormWindowState lastState = FormWindowState.Normal;
        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (WindowState == lastState || !Core.AppInfo.IsWindows) return;
            lastState = WindowState;
            // Im Vollbild keine runden Ecken und keinen Fensterrand – sonst scheint der Desktop an den Rändern durch
            bool max = WindowState == FormWindowState.Maximized;
            try
            {
                int pref = max ? 1 /*DWMWCP_DONOTROUND*/ : 2 /*ROUND*/; Core.Native.DwmSetWindowAttribute(Handle, 33, ref pref, 4);
                int border = max ? unchecked((int)0xFFFFFFFE) /*DWMWA_COLOR_NONE*/ : unchecked((int)0xFFFFFFFF) /*Standard*/; Core.Native.DwmSetWindowAttribute(Handle, 34, ref border, 4);
            }
            catch { }
            Invalidate();
        }

        protected override void WndProc(ref Message m)
        {
            const int WM_NCHITTEST = 0x84, WM_GETMINMAXINFO = 0x24;
            if (m.Msg == WM_GETMINMAXINFO && Core.AppInfo.IsWindows && WorkArea(out var mon, out var work))
            {
                base.WndProc(ref m);
                var mmi = (MINMAXINFO)System.Runtime.InteropServices.Marshal.PtrToStructure(m.LParam, typeof(MINMAXINFO));
                mmi.MaxPosition = new Point(work.L - mon.L, work.T - mon.T);
                mmi.MaxSize = new Point(work.R - work.L, work.B - work.T);
                mmi.MaxTrackSize = new Point(Math.Max(mmi.MaxTrackSize.X, mmi.MaxSize.X), Math.Max(mmi.MaxTrackSize.Y, mmi.MaxSize.Y));
                // Mindestgröße nie größer als der Bildschirm (kleine Laptops mit hoher Skalierung)
                mmi.MinTrackSize = new Point(Math.Min(mmi.MinTrackSize.X, mmi.MaxSize.X), Math.Min(mmi.MinTrackSize.Y, mmi.MaxSize.Y));
                System.Runtime.InteropServices.Marshal.StructureToPtr(mmi, m.LParam, false);
                m.Result = IntPtr.Zero;
                return;
            }
            if (m.Msg == WM_NCHITTEST && Resizable && WindowState == FormWindowState.Normal)
            {
                base.WndProc(ref m);
                var p = PointToClient(new Point((short)((long)m.LParam & 0xFFFF), (short)(((long)m.LParam >> 16) & 0xFFFF)));
                int b = (int)(6 * Theme.Scale);
                bool l = p.X < b, r = p.X >= Width - b, t = p.Y < b, bo = p.Y >= Height - b;
                if (t && l) m.Result = (IntPtr)13; else if (t && r) m.Result = (IntPtr)14;
                else if (bo && l) m.Result = (IntPtr)16; else if (bo && r) m.Result = (IntPtr)17;
                else if (l) m.Result = (IntPtr)10; else if (r) m.Result = (IntPtr)11;
                else if (t) m.Result = (IntPtr)12; else if (bo) m.Result = (IntPtr)15;
                return;
            }
            base.WndProc(ref m);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (!IsMaximized)
                using (var p = new Pen(Theme.BorderStrong)) e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
        }
    }

    /// <summary>Hellblauer Bestätigungsdialog im Corenook-Stil.</summary>
    /// <summary>Halbtransparente Abdunkelung über dem Hauptfenster, solange ein Dialog offen ist.</summary>
    sealed class Scrim : Form
    {
        const double Target = 0.32;
        public Scrim(Form over)
        {
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual;
            BackColor = Color.Black; Opacity = Anim.Enabled ? 0 : Target;
            Bounds = over.Bounds;
            if (Anim.Enabled)
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var t = new Timer { Interval = 15 };
                t.Tick += (s, e) => { if (IsDisposed) { t.Dispose(); return; } double k = Math.Min(1, sw.Elapsed.TotalSeconds / 0.18); Opacity = Target * Anim.EaseOut((float)k); if (k >= 1) { t.Stop(); t.Dispose(); } };
                t.Start();
            }
        }
        protected override bool ShowWithoutActivation => true;
        protected override CreateParams CreateParams { get { var cp = base.CreateParams; cp.ExStyle |= 0x08000000 | 0x80; return cp; } } // NOACTIVATE | TOOLWINDOW
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Core.Native.TryRoundCorners(Handle); }
    }

    public class TDialog : BorderlessForm
    {
        public static DialogResult Ask(IWin32Window owner, string title, string text, string ok, string cancel, bool danger = false)
        {
            using (var d = new TDialog(title, text, ok, cancel, danger)) return d.ShowDialog(owner);
        }
        readonly string title, text;
        public TDialog(string title, string text, string ok, string cancel, bool danger)
        {
            this.title = title; this.text = text; Resizable = false; ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Theme.Surface;
            float dw = Theme.S(text != null && text.Length > 320 ? 540 : 440); // lange Erklärungen etwas breiter
            float textH = Theme.WrapHeight(text, Theme.Font(14), dw - Theme.S(48));
            ClientSize = new Size((int)dw, (int)Math.Max(Theme.S(210), Theme.S(24 + 40 + 24 + 64) + textH + Theme.S(4)));
            var okB = new TButton(ok, danger ? ButtonKind.Danger : ButtonKind.Primary);
            okB.Click += (s, e) => { DialogResult = DialogResult.OK; Close(); };
            Controls.Add(okB);
            int x = ClientSize.Width - (int)Theme.S(24);
            okB.SetBounds(x - okB.PreferredWidth() - 8, ClientSize.Height - (int)Theme.S(64), okB.PreferredWidth() + 8, (int)Theme.S(40));
            x = okB.Left - (int)Theme.S(10);
            if (cancel != null)
            {
                var cB = new TButton(cancel, ButtonKind.Secondary);
                cB.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
                Controls.Add(cB);
                cB.SetBounds(x - cB.PreferredWidth(), okB.Top, cB.PreferredWidth(), okB.Height);
            }
            MouseDown += (s, e) => BeginDrag();
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Theme.Prepare(g);
            g.Clear(Theme.Surface);
            float pad = Theme.S(24);
            Theme.DrawText(g, title, Theme.Font(18, true), Theme.Text, new RectangleF(pad, pad, Width - pad * 2, Theme.S(28)));
            Theme.Paragraphs(g, text, Theme.Font(14), Theme.Text2, new RectangleF(pad, pad + Theme.S(40), Width - pad * 2, Height - pad - Theme.S(40) - Theme.S(72)));
            using (var p = new Pen(Theme.BorderStrong)) g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
        }
    }

    /// <summary>Fängt Mausrad-Nachrichten ab und gibt sie an das Element unter dem Zeiger.</summary>
    public class WheelFilter : IMessageFilter
    {
        readonly Form form;
        public WheelFilter(Form f) { form = f; }
        public bool PreFilterMessage(ref Message m)
        {
            if (m.Msg != 0x020A) return false;
            int delta = (short)(((long)m.WParam >> 16) & 0xFFFF);
            if (Form.ActiveForm != form && Form.ActiveForm != null) return false;
            return TControl.RouteWheel(form, delta);
        }
    }
}
