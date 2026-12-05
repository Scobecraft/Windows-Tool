using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Corenook.Core;
using Corenook.Recording;
using Corenook.Sensors;

namespace Corenook.UI
{
    [Flags]
    public enum OverlayItem { CpuTemp = 1, GpuTemp = 2, CpuLoad = 4, GpuLoad = 8, Ram = 16, Fan = 32, Board = 64, Disk = 128, Power = 256, Clock = 512, Time = 1024 }

    /// <summary>Zeichnet das Overlay. Wird auch für die Vorschau in den Einstellungen benutzt.</summary>
    public static class OverlayRenderer
    {
        public static readonly (OverlayItem item, string name)[] Items =
        {
            (OverlayItem.CpuTemp, "CPU-Temperatur"), (OverlayItem.GpuTemp, "GPU-Temperatur"), (OverlayItem.CpuLoad, "CPU-Last"), (OverlayItem.GpuLoad, "GPU-Last"),
            (OverlayItem.Ram, "Arbeitsspeicher"), (OverlayItem.Fan, "Lüfter"), (OverlayItem.Board, "Mainboard"), (OverlayItem.Disk, "SSD"),
            (OverlayItem.Power, "Leistungsaufnahme"), (OverlayItem.Clock, "Takt"), (OverlayItem.Time, "Uhrzeit"),
        };
        static readonly float[] Sizes = { 0.8f, 1f, 1.25f, 1.55f };
        static readonly int[] BgAlpha = { 0, 110, 175, 235 };

        static List<(string label, Color labelCol, string value, Color valueCol)> Lines(float[] c, OverlayItem items)
        {
            var l = new List<(string, Color, string, Color)>();
            var cpuCol = Color.FromArgb(0x5C, 0xA8, 0xFF); var gpuCol = Color.FromArgb(0xFF, 0x8A, 0x3D);
            Color HeatCol(Metric m, float v) => float.IsNaN(v) ? Color.FromArgb(200, 210, 225) : HeatScale.Classify(m, v) switch { Heat.Normal => Color.White, Heat.Warm => Color.FromArgb(0xFF, 0xD0, 0x4A), Heat.Hot => Color.FromArgb(0xFF, 0x9A, 0x6A), _ => Color.FromArgb(0xFF, 0x5C, 0x5C) };
            string V(Metric m) => Fmt.Metric(m, c[(int)m]);
            bool Has(OverlayItem i) => (items & i) != 0;
            if (Has(OverlayItem.CpuTemp) || Has(OverlayItem.CpuLoad) || Has(OverlayItem.Clock) && !float.IsNaN(c[(int)Metric.CpuClock]))
            {
                var parts = new List<string>();
                if (Has(OverlayItem.CpuTemp)) parts.Add(Fmt.Temp(c[(int)Metric.CpuTemp]));
                if (Has(OverlayItem.CpuLoad)) parts.Add(V(Metric.CpuLoad));
                if (Has(OverlayItem.Power) && !float.IsNaN(c[(int)Metric.CpuPower])) parts.Add(V(Metric.CpuPower));
                if (Has(OverlayItem.Clock) && !float.IsNaN(c[(int)Metric.CpuClock])) parts.Add(V(Metric.CpuClock));
                l.Add(("CPU", cpuCol, string.Join("   ", parts), Has(OverlayItem.CpuTemp) ? HeatCol(Metric.CpuTemp, c[(int)Metric.CpuTemp]) : Color.White));
            }
            if (Has(OverlayItem.GpuTemp) || Has(OverlayItem.GpuLoad))
            {
                var parts = new List<string>();
                if (Has(OverlayItem.GpuTemp)) parts.Add(Fmt.Temp(c[(int)Metric.GpuTemp]));
                if (Has(OverlayItem.GpuLoad)) parts.Add(V(Metric.GpuLoad));
                if (Has(OverlayItem.Power) && !float.IsNaN(c[(int)Metric.GpuPower])) parts.Add(V(Metric.GpuPower));
                l.Add(("GPU", gpuCol, string.Join("   ", parts), Has(OverlayItem.GpuTemp) ? HeatCol(Metric.GpuTemp, c[(int)Metric.GpuTemp]) : Color.White));
            }
            if (Has(OverlayItem.Ram)) l.Add(("RAM", Color.FromArgb(0x9F, 0x8C, 0xFF), V(Metric.RamLoad), Color.White));
            if (Has(OverlayItem.Board) && !float.IsNaN(c[(int)Metric.BoardTemp])) l.Add(("MB", Color.FromArgb(0x2E, 0xD3, 0xAE), Fmt.Temp(c[(int)Metric.BoardTemp]), HeatCol(Metric.BoardTemp, c[(int)Metric.BoardTemp])));
            if (Has(OverlayItem.Disk) && !float.IsNaN(c[(int)Metric.DiskTemp])) l.Add(("SSD", Color.FromArgb(0xB7, 0xA8, 0xFF), Fmt.Temp(c[(int)Metric.DiskTemp]), HeatCol(Metric.DiskTemp, c[(int)Metric.DiskTemp])));
            if (Has(OverlayItem.Fan) && !float.IsNaN(c[(int)Metric.Fan])) l.Add(("FAN", Color.FromArgb(0x9D, 0xB4, 0xD0), V(Metric.Fan), Color.White));
            if (Has(OverlayItem.Time)) l.Add(("", Color.White, DateTime.Now.ToString("HH:mm"), Color.FromArgb(200, 215, 235)));
            if (l.Count == 0) l.Add(("Corenook", Color.FromArgb(0x5C, 0xC4, 0xFF), "keine Werte gewählt", Color.White));
            return l;
        }

        /// <summary>Erzeugt ein 32-Bit-ARGB-Bild des Overlays (vormultipliziert nutzbar für UpdateLayeredWindow).</summary>
        public static Bitmap Render(float[] cur, int size, int bg, OverlayItem items, float scale)
        {
            float k = Sizes[Math.Max(0, Math.Min(3, size))] * scale;
            var lines = Lines(cur, items);
            using (var lf = new Font(Theme.Font(13, true).FontFamily, 12.5f * k, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var vf = new Font(Theme.Font(13, true).FontFamily, 14f * k, FontStyle.Bold, GraphicsUnit.Pixel))
            {
                float pad = 9 * k, lineH = 21 * k, labelW = 0, valueW = 0;
                using (var tmp = new Bitmap(1, 1)) using (var tg = Graphics.FromImage(tmp))
                    foreach (var ln in lines)
                    {
                        labelW = Math.Max(labelW, tg.MeasureString(ln.label, lf, 1000, StringFormat.GenericTypographic).Width);
                        valueW = Math.Max(valueW, tg.MeasureString(ln.value, vf, 1000, StringFormat.GenericTypographic).Width);
                    }
                float gap = labelW > 0 ? 10 * k : 0;
                int w = (int)Math.Ceiling(pad * 2 + labelW + gap + valueW + 4), h = (int)Math.Ceiling(pad * 2 + lineH * lines.Count);
                var bmp = new Bitmap(Math.Max(8, w), Math.Max(8, h), PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                    g.Clear(Color.Transparent);
                    int a = BgAlpha[Math.Max(0, Math.Min(3, bg))];
                    if (a > 0) using (var p = Theme.Round(new RectangleF(0, 0, bmp.Width - 1, bmp.Height - 1), 8 * k)) using (var b = new SolidBrush(Color.FromArgb(a, 10, 16, 28))) g.FillPath(b, p);
                    float y = pad;
                    foreach (var ln in lines)
                    {
                        void Txt(string s, Font f, Color col, float x)
                        {
                            if (a < 120) using (var sb = new SolidBrush(Color.FromArgb(200, 0, 0, 0))) g.DrawString(s, f, sb, x + 1.2f * k, y + 1.2f * k, StringFormat.GenericTypographic);
                            using (var b = new SolidBrush(col)) g.DrawString(s, f, b, x, y, StringFormat.GenericTypographic);
                        }
                        if (ln.label.Length > 0) Txt(ln.label, lf, ln.labelCol, pad);
                        y -= 1.5f * k; Txt(ln.value, vf, ln.valueCol, pad + labelW + gap); y += 1.5f * k;
                        y += lineH;
                    }
                }
                return bmp;
            }
        }
    }

    /// <summary>Durchklickbares, immer obenliegendes Fenster mit Live-Werten über Spielen.</summary>
    public sealed class OverlayForm : Form
    {
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
        const int GWL_EXSTYLE = -20, WS_EX_LAYERED = 0x80000, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x8000000, WS_EX_TOPMOST = 0x8;
        readonly Timer topTimer = new Timer { Interval = 2000 };
        bool edit; Point dragStart; Point formStart; bool dragging;
        public event Action PositionChanged;

        public OverlayForm()
        {
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true; StartPosition = FormStartPosition.Manual;
            Text = "Corenook Overlay";
            topTimer.Tick += (s, e) => { if (Visible) try { Native.SetWindowPos(Handle, (IntPtr)(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010); } catch { } };
            topTimer.Start();
        }
        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ExStyle |= WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TOPMOST; return cp; }
        }
        protected override bool ShowWithoutActivation => true;

        /// <summary>Im Bearbeitungsmodus lässt sich das Overlay mit der Maus verschieben.</summary>
        public bool EditMode
        {
            get => edit;
            set
            {
                edit = value;
                if (!IsHandleCreated) return;
                int ex = GetWindowLong(Handle, GWL_EXSTYLE);
                ex = value ? ex & ~WS_EX_TRANSPARENT : ex | WS_EX_TRANSPARENT;
                SetWindowLong(Handle, GWL_EXSTYLE, ex);
                Cursor = value ? Cursors.SizeAll : Cursors.Default;
                RenderNow();
            }
        }

        public void RenderNow()
        {
            if (!IsHandleCreated || !AppInfo.IsWindows) return;
            var s = Settings.Current;
            using (var bmp = OverlayRenderer.Render(App.Hub.Current, s.OverlaySize, edit ? 3 : s.OverlayBg, (OverlayItem)s.OverlayItems, Theme.Scale))
            {
                if (edit)
                    using (var g = Graphics.FromImage(bmp)) using (var p = new Pen(Theme.AccentLight, 2) { DashStyle = DashStyle.Dash }) g.DrawRectangle(p, 1, 1, bmp.Width - 3, bmp.Height - 3);
                var pos = Position(bmp.Size);
                if (!dragging) Location = pos;
                Apply(bmp, dragging ? Location : pos);
            }
        }

        Point Position(Size sz)
        {
            var s = Settings.Current; var wa = Screen.PrimaryScreen.Bounds; int m = (int)(s.OverlayMargin * Theme.Scale);
            switch (s.OverlayCorner)
            {
                case 1: return new Point(wa.Right - sz.Width - m, wa.Top + m);
                case 2: return new Point(wa.Left + m, wa.Bottom - sz.Height - m);
                case 3: return new Point(wa.Right - sz.Width - m, wa.Bottom - sz.Height - m);
                case 4: return new Point(Math.Max(wa.Left, Math.Min(wa.Right - sz.Width, s.OverlayX)), Math.Max(wa.Top, Math.Min(wa.Bottom - sz.Height, s.OverlayY)));
                default: return new Point(wa.Left + m, wa.Top + m);
            }
        }

        void Apply(Bitmap bmp, Point pos)
        {
            IntPtr screen = Native.GetDC(IntPtr.Zero), mem = Native.CreateCompatibleDC(screen), hb = IntPtr.Zero, old = IntPtr.Zero;
            try
            {
                hb = bmp.GetHbitmap(Color.FromArgb(0));
                old = Native.SelectObject(mem, hb);
                var size = new Native.SIZE(bmp.Width, bmp.Height); var src = new Native.POINT(0, 0); var dst = new Native.POINT(pos.X, pos.Y);
                var blend = new Native.BLENDFUNCTION { BlendOp = 0, BlendFlags = 0, SourceConstantAlpha = 255, AlphaFormat = 1 };
                Native.UpdateLayeredWindow(Handle, screen, ref dst, ref size, mem, ref src, 0, ref blend, 2);
            }
            finally
            {
                Native.ReleaseDC(IntPtr.Zero, screen);
                if (hb != IntPtr.Zero) { Native.SelectObject(mem, old); Native.DeleteObject(hb); }
                Native.DeleteDC(mem);
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (edit && e.Button == MouseButtons.Left) { dragging = true; dragStart = Cursor.Position; formStart = Location; Capture = true; }
            if (edit && e.Button == MouseButtons.Right) { EditMode = false; PositionChanged?.Invoke(); }
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!dragging) return;
            var p = Cursor.Position;
            Location = new Point(formStart.X + p.X - dragStart.X, formStart.Y + p.Y - dragStart.Y);
            RenderNow();
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (!dragging) return;
            dragging = false; Capture = false;
            var s = Settings.Current; s.OverlayCorner = 4; s.OverlayX = Location.X; s.OverlayY = Location.Y; s.Save();
            PositionChanged?.Invoke();
        }
        protected override void Dispose(bool disposing) { if (disposing) topTimer.Dispose(); base.Dispose(disposing); }
    }

    /// <summary>Verwaltet Overlay-Fenster und Tastenkürzel.</summary>
    public static class Overlay
    {
        static OverlayForm form;
        public const int HotkeyId = 0x5445;
        public static event Action StateChanged;
        public static bool Visible => form != null && form.Visible;

        public static void Apply()
        {
            var s = Settings.Current;
            if (!AppInfo.IsWindows) { StateChanged?.Invoke(); return; }
            if (s.OverlayEnabled)
            {
                if (form == null) { form = new OverlayForm(); form.PositionChanged += () => StateChanged?.Invoke(); }
                if (!form.Visible) form.Show();
                form.RenderNow();
            }
            else if (form != null) { form.EditMode = false; form.Hide(); }
            StateChanged?.Invoke();
        }
        public static void Shutdown() { try { form?.Close(); form?.Dispose(); } catch { } form = null; }
        public static void Toggle() { Settings.Current.OverlayEnabled = !Settings.Current.OverlayEnabled; Settings.Current.Save(); Apply(); }
        public static void Tick() { if (form != null && form.Visible) form.RenderNow(); }
        public static bool Editing => form != null && form.EditMode;
        public static void SetEdit(bool on)
        {
            if (on && !Settings.Current.OverlayEnabled) { Settings.Current.OverlayEnabled = true; Settings.Current.Save(); Apply(); }
            if (form != null) form.EditMode = on;
            StateChanged?.Invoke();
        }
        public static void RegisterHotkey(IntPtr hwnd)
        {
            if (!AppInfo.IsWindows) return;
            try { Native.UnregisterHotKey(hwnd, HotkeyId); if (Settings.Current.OverlayHotkey) Native.RegisterHotKey(hwnd, HotkeyId, 0x0002 | 0x0004 | 0x4000, (int)Keys.T); } catch { }
        }
    }
}
