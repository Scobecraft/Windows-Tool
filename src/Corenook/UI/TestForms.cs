using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Corenook.Core;

namespace Corenook.UI
{
    /// <summary>Monitor-Test im Vollbild: Pixelfehler, Farben, Verläufe, Schärfe, Bewegung.</summary>
    public class MonitorTestForm : Form
    {
        public static void Run(Form owner)
        {
            using (var f = new MonitorTestForm())
            {
                var scr = Screen.FromControl(owner ?? (Control)new Form());
                f.Bounds = scr.Bounds;
                f.ShowDialog(owner);
            }
        }

        static readonly (string name, string hint)[] Screens =
        {
            ("Schwarz", "Helle Punkte auf Schwarz sind „hängende“ Pixel. Achte auch auf helle Ränder (Lichthöfe)."),
            ("Weiß", "Dunkle Punkte auf Weiß sind tote Pixel. Ist das Weiß überall gleich hell?"),
            ("Rot", "Einzelne Punkte in anderer Farbe sind Subpixel-Fehler."),
            ("Grün", "Einzelne Punkte in anderer Farbe sind Subpixel-Fehler."),
            ("Blau", "Einzelne Punkte in anderer Farbe sind Subpixel-Fehler."),
            ("Dunkelgrau", "Ist die Fläche gleichmäßig? Hellere Wolken oder Ecken deuten auf ungleichmäßige Ausleuchtung."),
            ("Graustufen-Verlauf", "Der Verlauf sollte weich sein – sichtbare Stufen (Banding) sprechen für geringe Farbtiefe."),
            ("Farbverläufe", "Rot, Grün, Blau und Weiß sollten gleichmäßig von dunkel nach hell laufen."),
            ("Schwarzwert", "Du solltest möglichst viele der dunklen Felder (1–20) vom Hintergrund unterscheiden können."),
            ("Weißwert", "Du solltest möglichst viele der hellen Felder (235–254) vom Hintergrund unterscheiden können."),
            ("Schärfe", "Feine Linien und Schachbrett sollten klar und flimmerfrei sein. Unscharf? Prüfe die Auflösung (nativ) und Skalierung."),
            ("Bewegung", "Ziehen die Balken lange Schlieren nach (Ghosting)? Leichte Unschärfe ist normal, farbige Säume nicht."),
        };
        int idx;
        readonly Timer timer = new Timer { Interval = 10 };
        readonly Stopwatch clock = Stopwatch.StartNew();
        double hintUntil, cursorHideAt;
        bool cursorHidden;
        Point lastMouse;

        public MonitorTestForm()
        {
            FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.Manual; BackColor = Color.Black;
            DoubleBuffered = true; KeyPreview = true; ShowInTaskbar = false; TopMost = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            timer.Tick += (s, e) =>
            {
                double t = clock.Elapsed.TotalSeconds;
                if (!cursorHidden && t > cursorHideAt) { Cursor.Hide(); cursorHidden = true; }
                if (Screens[idx].name == "Bewegung" || t < hintUntil + 0.5) Invalidate();
            };
            timer.Start();
            ShowHint();
        }

        void ShowHint() { hintUntil = clock.Elapsed.TotalSeconds + 3.5; cursorHideAt = clock.Elapsed.TotalSeconds + 2; if (cursorHidden) { Cursor.Show(); cursorHidden = false; } Invalidate(); }
        void Go(int d) { idx += d; if (idx < 0) idx = 0; if (idx >= Screens.Length) { Close(); return; } ShowHint(); }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            switch (keyData)
            {
                case Keys.Escape: Close(); return true;
                case Keys.Right: case Keys.Space: case Keys.Enter: case Keys.Down: case Keys.PageDown: Go(1); return true;
                case Keys.Left: case Keys.Back: case Keys.Up: case Keys.PageUp: Go(-1); return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); Go(e.Button == MouseButtons.Right ? -1 : 1); }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (Math.Abs(e.X - lastMouse.X) + Math.Abs(e.Y - lastMouse.Y) > 6) { lastMouse = e.Location; ShowHint(); }
        }
        protected override void OnFormClosed(FormClosedEventArgs e) { timer.Dispose(); if (cursorHidden) Cursor.Show(); base.OnFormClosed(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; var r = ClientRectangle; int w = r.Width, h = r.Height;
            switch (Screens[idx].name)
            {
                case "Schwarz": g.Clear(Color.Black); break;
                case "Weiß": g.Clear(Color.White); break;
                case "Rot": g.Clear(Color.FromArgb(255, 0, 0)); break;
                case "Grün": g.Clear(Color.FromArgb(0, 255, 0)); break;
                case "Blau": g.Clear(Color.FromArgb(0, 0, 255)); break;
                case "Dunkelgrau": g.Clear(Color.FromArgb(28, 28, 28)); break;
                case "Graustufen-Verlauf":
                    using (var b = new LinearGradientBrush(new Rectangle(0, 0, w, h / 2), Color.Black, Color.White, 0f)) g.FillRectangle(b, 0, 0, w, h / 2);
                    for (int i = 0; i < 32; i++) using (var b = new SolidBrush(Gray(i * 255 / 31))) g.FillRectangle(b, i * w / 32, h / 2, w / 32 + 1, h - h / 2);
                    break;
                case "Farbverläufe":
                    var cols = new[] { Color.Red, Color.Lime, Color.Blue, Color.White };
                    for (int i = 0; i < 4; i++)
                        using (var b = new LinearGradientBrush(new Rectangle(0, 0, w, h / 4 + 1), Color.Black, cols[i], 0f)) g.FillRectangle(b, 0, i * h / 4, w, h / 4 + 1);
                    break;
                case "Schwarzwert": Steps(g, w, h, 0, Enumerable.Range(1, 20).ToArray(), Color.White); break;
                case "Weißwert": Steps(g, w, h, 255, Enumerable.Range(235, 20).ToArray(), Color.Black); break;
                case "Schärfe": Sharp(g, w, h); break;
                case "Bewegung": Motion(g, w, h); break;
            }
            // Hinweis unten (verschwindet nach ein paar Sekunden)
            double t = clock.Elapsed.TotalSeconds; float a = (float)Math.Max(0, Math.Min(1, hintUntil - t + 0.5) * 1);
            if (a > 0)
            {
                var s = Screens[idx]; float S1 = Theme.S(1);
                var box = new RectangleF(w / 2f - 380 * S1, h - 150 * S1, 760 * S1, 110 * S1);
                using (var path = Theme.Round(box, 14 * S1)) using (var b = new SolidBrush(Color.FromArgb((int)(215 * a), 20, 24, 32))) g.FillPath(b, path);
                var tc = Color.FromArgb((int)(255 * a), 240, 244, 250); var tc2 = Color.FromArgb((int)(220 * a), 190, 198, 212);
                Theme.DrawText(g, (idx + 1) + " / " + Screens.Length + "  ·  " + s.name, Theme.Font(15, true), tc, new RectangleF(box.X + 22 * S1, box.Y + 14 * S1, box.Width - 44 * S1, 24 * S1));
                Theme.DrawText(g, s.hint, Theme.Font(12.5f), tc2, new RectangleF(box.X + 22 * S1, box.Y + 42 * S1, box.Width - 44 * S1, 40 * S1));
                Theme.DrawText(g, "Klick, Leertaste oder → = weiter  ·  ← = zurück  ·  Esc = beenden", Theme.Font(11.5f), tc2, new RectangleF(box.X + 22 * S1, box.Bottom - 26 * S1, box.Width - 44 * S1, 20 * S1));
            }
        }
        static Color Gray(int v) => Color.FromArgb(v, v, v);

        static void Steps(Graphics g, int w, int h, int bg, int[] vals, Color label)
        {
            g.Clear(Gray(bg));
            int cols = 10, rows = 2; float cw = w * 0.8f / cols, ch = h * 0.22f;
            float x0 = w * 0.1f, y0 = h * 0.22f;
            for (int i = 0; i < vals.Length; i++)
            {
                float x = x0 + (i % cols) * cw, y = y0 + (i / cols) * (ch + h * 0.08f);
                using (var b = new SolidBrush(Gray(vals[i]))) g.FillRectangle(b, x + 6, y, cw - 12, ch);
                Theme.DrawText(g, vals[i].ToString(), Theme.Font(11), Color.FromArgb(90, label), new RectangleF(x, y + ch + 4, cw, 18), StringAlignment.Center);
            }
            _ = rows;
        }

        static void Sharp(Graphics g, int w, int h)
        {
            g.Clear(Color.White);
            g.SmoothingMode = SmoothingMode.None; g.PixelOffsetMode = PixelOffsetMode.None;
            using (var p = new Pen(Color.Black, 1))
            {
                for (int x = 0; x < w / 3; x += 2) g.DrawLine(p, x, 0, x, h / 2);           // senkrechte 1-px-Linien
                for (int y = 0; y < h / 2; y += 2) g.DrawLine(p, w / 3, y, 2 * w / 3, y);   // waagerechte 1-px-Linien
            }
            using (var b = new SolidBrush(Color.Black))
                for (int y = 0; y < h / 2; y += 2) for (int x = 2 * w / 3 + (y / 2 % 2); x < w; x += 2) g.FillRectangle(b, x, y, 1, 1);
            // Text in kleinen Größen
            float yy = h / 2f + 30;
            foreach (var size in new[] { 7f, 8f, 9f, 10f, 12f, 14f, 18f })
            {
                using (var f = new Font("Segoe UI", size, GraphicsUnit.Point)) g.DrawString(size + " pt – Franz jagt im komplett verwahrlosten Taxi quer durch Bayern 0123456789", f, Brushes.Black, 40, yy);
                yy += size * 2.4f;
            }
        }

        void Motion(Graphics g, int w, int h)
        {
            g.Clear(Color.FromArgb(40, 44, 52));
            double t = clock.Elapsed.TotalSeconds;
            int lanes = 3; float lh = h / (float)lanes;
            var speeds = new[] { 480, 960, 1920 };
            for (int i = 0; i < lanes; i++)
            {
                float y = i * lh;
                if (i % 2 == 1) using (var b = new SolidBrush(Color.FromArgb(52, 56, 66))) g.FillRectangle(b, 0, y, w, lh);
                float bw = Math.Min(160, w / 10f), x = (float)((t * speeds[i]) % (w + bw)) - bw;
                using (var b = new SolidBrush(Color.White)) g.FillRectangle(b, x, y + lh * 0.3f, bw, lh * 0.4f);
                using (var b = new SolidBrush(Color.FromArgb(0, 160, 255))) g.FillRectangle(b, x + bw * 0.35f, y + lh * 0.42f, bw * 0.3f, lh * 0.16f);
                Theme.DrawText(g, speeds[i] + " Pixel/s", Theme.Font(12, true), Color.FromArgb(200, 220, 225, 235), new RectangleF(20, y + 14, 200, 20));
            }
        }
    }

    /// <summary>Tastatur- und Maustest: jede gedrückte Taste wird markiert, Maustasten, Mausrad und Abfragerate.</summary>
    public class InputTestForm : BorderlessForm, IMessageFilter
    {
        public static void Run(IWin32Window owner) { using (var f = new InputTestForm()) f.ShowDialog(owner); }

        class Key { public string Code, Label; public RectangleF R; }
        readonly List<Key> keys = new List<Key>();
        readonly HashSet<string> tested = new HashSet<string>(), down = new HashSet<string>();
        readonly HashSet<MouseButtons> mTested = new HashSet<MouseButtons>(), mDown = new HashSet<MouseButtons>();
        int wheelUp, wheelDown, wheelLeft, wheelRight;
        readonly TButton reset, close;
        string lastKey = "";
        // Abfragerate (Raw Input)
        int rawCount; readonly Stopwatch rawClock = Stopwatch.StartNew(); double rawWindowStart; readonly List<double> rates = new List<double>(); double rateNow, rateMax;
        readonly Timer tick = new Timer { Interval = 100 };
        bool rawOk;

        public InputTestForm()
        {
            Resizable = false; ShowInTaskbar = false; StartPosition = FormStartPosition.CenterParent; BackColor = Theme.Surface;
            ClientSize = new Size((int)Theme.S(1140), (int)Theme.S(700));
            reset = new TButton("Zurücksetzen", ButtonKind.Secondary) { Icon = Icons.Refresh };
            close = new TButton("Schließen", ButtonKind.Primary);
            Controls.Add(reset); Controls.Add(close);
            reset.Click += (s, e) => { tested.Clear(); mTested.Clear(); wheelUp = wheelDown = wheelLeft = wheelRight = 0; rates.Clear(); rateMax = 0; Invalidate(); };
            close.Click += (s, e) => Close();
            int y = ClientSize.Height - (int)Theme.S(62), bh = (int)Theme.S(40);
            int cw = close.PreferredWidth() + 8; close.SetBounds(ClientSize.Width - (int)Theme.S(24) - cw, y, cw, bh);
            int rw = reset.PreferredWidth() + 8; reset.SetBounds(close.Left - (int)Theme.S(10) - rw, y, rw, bh);
            BuildLayout();
            Application.AddMessageFilter(this);
            tick.Tick += (s, e) => UpdateRate();
            tick.Start();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (!AppInfo.IsWindows) return;
            try
            {
                var dev = new RAWINPUTDEVICE[] { new RAWINPUTDEVICE { UsagePage = 1, Usage = 2, Flags = 0, Target = Handle } };
                rawOk = RegisterRawInputDevices(dev, 1, Marshal.SizeOf(typeof(RAWINPUTDEVICE)));
            }
            catch (Exception ex) { Log.Write("Raw Input: " + ex.Message); }
        }
        protected override void OnDeactivate(EventArgs e) { base.OnDeactivate(e); down.Clear(); mDown.Clear(); Invalidate(); }
        protected override void OnFormClosed(FormClosedEventArgs e) { Application.RemoveMessageFilter(this); tick.Dispose(); base.OnFormClosed(e); }

        [StructLayout(LayoutKind.Sequential)] struct RAWINPUTDEVICE { public ushort UsagePage, Usage; public int Flags; public IntPtr Target; }
        [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterRawInputDevices(RAWINPUTDEVICE[] devices, int count, int size);

        void UpdateRate()
        {
            double t = rawClock.Elapsed.TotalSeconds, span = t - rawWindowStart;
            if (span < 0.25) return;
            double r = rawCount / span; rawCount = 0; rawWindowStart = t;
            if (r > 20) { rates.Add(r); if (rates.Count > 20) rates.RemoveAt(0); rateNow = rates.Skip(Math.Max(0, rates.Count - 4)).Average(); rateMax = Math.Max(rateMax, r); }
            else rateNow = 0;
            Invalidate(new Rectangle((int)Theme.S(24), (int)Theme.S(440), (int)Theme.S(1100), (int)Theme.S(190)));
        }

        // ---------- Tastenlayout (deutsch, ISO) ----------
        void BuildLayout()
        {
            float u = Theme.S(42), gap = Theme.S(4), x0 = Theme.S(28), y0 = Theme.S(86);
            void K(string code, string label, float x, float y, float wU = 1, float hU = 1) =>
                keys.Add(new Key { Code = code, Label = label, R = new RectangleF(x0 + x * u, y0 + y * u, wU * u - gap, hU * u - gap) });
            string Sc(int sc, bool ext = false) => (ext ? "e" : "s") + sc.ToString("x2");
            // Reihe 0
            K(Sc(0x01), "Esc", 0, 0);
            string[] f = { "F1", "F2", "F3", "F4", "F5", "F6", "F7", "F8", "F9", "F10", "F11", "F12" };
            int[] fsc = { 0x3B, 0x3C, 0x3D, 0x3E, 0x3F, 0x40, 0x41, 0x42, 0x43, 0x44, 0x57, 0x58 };
            for (int i = 0; i < 12; i++) K(Sc(fsc[i]), f[i], 2 + i + (i / 4) * 0.5f, 0);
            K("vk2c", "Druck", 15.5f, 0); K(Sc(0x46), "Rollen", 16.5f, 0); K("vk13", "Pause", 17.5f, 0);
            // Reihe 1
            float r1 = 1.25f;
            string[] n1 = { "^", "1", "2", "3", "4", "5", "6", "7", "8", "9", "0", "ß", "´" };
            int[] s1 = { 0x29, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09, 0x0A, 0x0B, 0x0C, 0x0D };
            for (int i = 0; i < n1.Length; i++) K(Sc(s1[i]), n1[i], i, r1);
            K(Sc(0x0E), "⟵", 13, r1, 2);
            K(Sc(0x52, true), "Einfg", 15.5f, r1); K(Sc(0x47, true), "Pos1", 16.5f, r1); K(Sc(0x49, true), "Bild↑", 17.5f, r1);
            K("vk90", "Num", 19, r1); K(Sc(0x35, true), "/", 20, r1); K(Sc(0x37), "*", 21, r1); K(Sc(0x4A), "−", 22, r1);
            // Reihe 2
            float r2 = r1 + 1;
            K(Sc(0x0F), "Tab", 0, r2, 1.5f);
            string[] n2 = { "Q", "W", "E", "R", "T", "Z", "U", "I", "O", "P", "Ü", "+" };
            for (int i = 0; i < n2.Length; i++) K(Sc(0x10 + i), n2[i], 1.5f + i, r2);
            K(Sc(0x1C), "Enter", 13.5f, r2, 1.5f);
            K(Sc(0x53, true), "Entf", 15.5f, r2); K(Sc(0x4F, true), "Ende", 16.5f, r2); K(Sc(0x51, true), "Bild↓", 17.5f, r2);
            K(Sc(0x47), "7", 19, r2); K(Sc(0x48), "8", 20, r2); K(Sc(0x49), "9", 21, r2); K(Sc(0x4E), "+", 22, r2, 1, 2);
            // Reihe 3
            float r3 = r2 + 1;
            K(Sc(0x3A), "Feststell", 0, r3, 1.75f);
            string[] n3 = { "A", "S", "D", "F", "G", "H", "J", "K", "L", "Ö", "Ä", "#" };
            int[] s3 = { 0x1E, 0x1F, 0x20, 0x21, 0x22, 0x23, 0x24, 0x25, 0x26, 0x27, 0x28, 0x2B };
            for (int i = 0; i < n3.Length; i++) K(Sc(s3[i]), n3[i], 1.75f + i, r3);
            K(Sc(0x1C), "", 13.75f, r3 - 0.12f, 1.25f, 1.12f); // unterer Teil der ISO-Enter-Taste
            K(Sc(0x4B), "4", 19, r3); K(Sc(0x4C), "5", 20, r3); K(Sc(0x4D), "6", 21, r3);
            // Reihe 4
            float r4 = r3 + 1;
            K(Sc(0x2A), "⇧", 0, r4, 1.25f); K(Sc(0x56), "<", 1.25f, r4);
            string[] n4 = { "Y", "X", "C", "V", "B", "N", "M", ",", ".", "-" };
            int[] s4 = { 0x2C, 0x2D, 0x2E, 0x2F, 0x30, 0x31, 0x32, 0x33, 0x34, 0x35 };
            for (int i = 0; i < n4.Length; i++) K(Sc(s4[i]), n4[i], 2.25f + i, r4);
            K(Sc(0x36), "⇧", 12.25f, r4, 2.75f);
            K(Sc(0x48, true), "↑", 16.5f, r4);
            K(Sc(0x4F), "1", 19, r4); K(Sc(0x50), "2", 20, r4); K(Sc(0x51), "3", 21, r4); K(Sc(0x1C, true), "Enter", 22, r4, 1, 2);
            // Reihe 5
            float r5 = r4 + 1;
            K(Sc(0x1D), "Strg", 0, r5, 1.25f); K("vk5b", "Win", 1.25f, r5, 1.25f); K(Sc(0x38), "Alt", 2.5f, r5, 1.25f);
            K(Sc(0x39), "", 3.75f, r5, 6.25f);
            K(Sc(0x38, true), "AltGr", 10, r5, 1.25f); K("vk5c", "Win", 11.25f, r5, 1.25f); K("vk5d", "Menü", 12.5f, r5, 1.25f); K(Sc(0x1D, true), "Strg", 13.75f, r5, 1.25f);
            K(Sc(0x4B, true), "←", 15.5f, r5); K(Sc(0x50, true), "↓", 16.5f, r5); K(Sc(0x4D, true), "→", 17.5f, r5);
            K(Sc(0x52), "0", 19, r5, 2); K(Sc(0x53), ",", 21, r5);
        }

        int TotalKeys => keys.Select(k => k.Code).Distinct().Count();

        static string CodeOf(Message m)
        {
            int vk = (int)m.WParam & 0xFF; long lp = m.LParam.ToInt64();
            int sc = (int)((lp >> 16) & 0xFF); bool ext = ((lp >> 24) & 1) == 1;
            if (!AppInfo.IsWindows) sc -= 8; // Mono/X11 liefert X-Keycodes (= Scancode + 8)
            if (vk == 0x2C || vk == 0x13 || vk == 0x90 || vk == 0x5B || vk == 0x5C || vk == 0x5D) return "vk" + vk.ToString("x2");
            return (ext ? "e" : "s") + sc.ToString("x2");
        }

        public bool PreFilterMessage(ref Message m)
        {
            if (!Visible || !ContainsFocus && Form.ActiveForm != this) return false;
            switch (m.Msg)
            {
                case 0x100: case 0x104: // WM_KEYDOWN, WM_SYSKEYDOWN
                    { var c = CodeOf(m); if (down.Add(c) | tested.Add(c)) { lastKey = keys.FirstOrDefault(k => k.Code == c)?.Label ?? c; Invalidate(); } return true; }
                case 0x101: case 0x105: // WM_KEYUP, WM_SYSKEYUP
                    { var c = CodeOf(m); tested.Add(c); down.Remove(c); down.Remove((c[0] == 'e' ? "s" : "e") + c.Substring(1)); Invalidate(); return true; }
                case 0x20E: // WM_MOUSEHWHEEL
                    { int d = (short)((m.WParam.ToInt64() >> 16) & 0xFFFF); if (d > 0) wheelRight++; else wheelLeft++; Invalidate(); return false; }
                case 0x00FF: // WM_INPUT
                    rawCount++; return false;
            }
            return false;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            mDown.Add(e.Button); mTested.Add(e.Button); Invalidate();
            if (e.Button == MouseButtons.Left && e.Y < Theme.S(60)) BeginDrag();
        }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); mDown.Remove(e.Button); Invalidate(); }
        protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); if (e.Delta > 0) wheelUp++; else wheelDown++; Invalidate(); }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (!rawOk) rawCount++; }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Theme.Prepare(g); g.Clear(Theme.Surface);
            float S(float v) => Theme.S(v);
            Theme.DrawText(g, "Tastatur- und Maustest", Theme.Font(18, true), Theme.Text, new RectangleF(S(28), S(22), S(600), S(30)));
            Theme.DrawText(g, "Drücke nacheinander alle Tasten – getestete Tasten werden grün. Die Fn-Taste meldet sich nicht bei Windows und lässt sich nicht testen.", Theme.Font(12.5f), Theme.Text3, new RectangleF(S(28), S(52), S(1080), S(20)));
            int ok = keys.Select(k => k.Code).Distinct().Count(c => tested.Contains(c));
            Theme.DrawText(g, ok + " von " + TotalKeys + " Tasten", Theme.Font(14, true), ok == TotalKeys ? Theme.Good : Theme.Text, new RectangleF(ClientSize.Width - S(330), S(24), S(300), S(24)), StringAlignment.Far);
            foreach (var k in keys)
            {
                bool isDown = down.Contains(k.Code), isTested = tested.Contains(k.Code);
                var fill = isDown ? Theme.Accent : isTested ? Theme.Mix(Theme.Surface2, Theme.Good, 0.35f) : Theme.Surface2;
                using (var path = Theme.Round(k.R, S(6))) using (var b = new SolidBrush(fill)) g.FillPath(b, path);
                if (!isDown && !isTested) using (var path = Theme.Round(k.R, S(6))) using (var p = new Pen(Theme.Border)) g.DrawPath(p, path);
                if (!string.IsNullOrEmpty(k.Label))
                    Theme.DrawText(g, k.Label, Theme.Font(k.Label.Length > 3 ? 10.5f : 12.5f, true), isDown ? Color.White : isTested ? Theme.Text : Theme.Text2, k.R, StringAlignment.Center, StringAlignment.Center);
            }
            // Maus
            float my = S(450);
            Theme.DrawText(g, "Maus", Theme.Font(15, true), Theme.Text, new RectangleF(S(28), my - S(4), S(200), S(24)));
            var body = new RectangleF(S(44), my + S(32), S(116), S(170));
            using (var path = Theme.Round(body, S(56))) using (var b = new SolidBrush(Theme.Surface2)) g.FillPath(b, path);
            void Btn(MouseButtons mb, RectangleF r, string label)
            {
                var fill = mDown.Contains(mb) ? Theme.Accent : mTested.Contains(mb) ? Theme.Mix(Theme.Surface2, Theme.Good, 0.45f) : Theme.Surface3;
                using (var path = Theme.Round(r, S(8))) using (var b = new SolidBrush(fill)) g.FillPath(b, path);
                Theme.DrawText(g, label, Theme.Font(10.5f, true), mDown.Contains(mb) ? Color.White : Theme.Text2, r, StringAlignment.Center, StringAlignment.Center);
            }
            Btn(MouseButtons.Left, new RectangleF(body.X + S(6), body.Y + S(8), S(50), S(62)), "L");
            Btn(MouseButtons.Right, new RectangleF(body.Right - S(56), body.Y + S(8), S(50), S(62)), "R");
            Btn(MouseButtons.Middle, new RectangleF(body.X + S(50), body.Y + S(20), S(20), S(36)), "M");
            Btn(MouseButtons.XButton2, new RectangleF(body.X - S(14), body.Y + S(84), S(20), S(30)), "4");
            Btn(MouseButtons.XButton1, new RectangleF(body.X - S(14), body.Y + S(120), S(20), S(30)), "5");
            float tx = S(200);
            var mbs = new[] { (MouseButtons.Left, "Links"), (MouseButtons.Right, "Rechts"), (MouseButtons.Middle, "Mitte (Rad drücken)"), (MouseButtons.XButton2, "Seite vorne"), (MouseButtons.XButton1, "Seite hinten") };
            for (int i = 0; i < mbs.Length; i++)
            {
                bool t = mTested.Contains(mbs[i].Item1);
                using (var b = new SolidBrush(t ? Theme.Good : Theme.Text3)) g.FillEllipse(b, tx, my + S(40) + i * S(26), S(9), S(9));
                Theme.DrawText(g, mbs[i].Item2 + (t ? " – funktioniert" : ""), Theme.Font(12.5f), t ? Theme.Text : Theme.Text3, new RectangleF(tx + S(18), my + S(33) + i * S(26), S(260), S(22)));
            }
            float wx = S(500);
            Theme.DrawText(g, "Mausrad", Theme.Font(13, true), Theme.Text, new RectangleF(wx, my + S(32), S(200), S(22)));
            Theme.DrawText(g, "↑ hoch: " + wheelUp + "   ↓ runter: " + wheelDown, Theme.Font(12.5f), Theme.Text2, new RectangleF(wx, my + S(58), S(260), S(22)));
            Theme.DrawText(g, "↔ seitlich: " + (wheelLeft + wheelRight == 0 ? "–" : "links " + wheelLeft + ", rechts " + wheelRight), Theme.Font(12.5f), Theme.Text2, new RectangleF(wx, my + S(82), S(260), S(22)));
            Theme.Paragraphs(g, "Zählt jeder Raster-Schritt genau eins weiter? Springt der Wert zurück, ist das Rad verschmutzt oder defekt.", Theme.Font(11.5f), Theme.Text3, new RectangleF(wx, my + S(112), S(260), S(60)));
            float px = S(800);
            Theme.DrawText(g, "Abfragerate", Theme.Font(13, true), Theme.Text, new RectangleF(px, my + S(32), S(300), S(22)));
            Theme.DrawText(g, rateNow > 0 ? ((int)Math.Round(rateNow)) + " Hz" : "–", Theme.Font(26, true), Theme.Text, new RectangleF(px, my + S(56), S(300), S(40)));
            Theme.DrawText(g, rateMax > 0 ? "Höchstwert " + (int)Math.Round(rateMax) + " Hz · " + Nominal(rateMax) : "Bewege die Maus schnell im Kreis", Theme.Font(12.5f), Theme.Text2, new RectangleF(px, my + S(98), S(320), S(22)));
            Theme.Paragraphs(g, rawOk || !AppInfo.IsWindows ? "Gemessen über Raw Input. Gaming-Mäuse schaffen 500–8000 Hz, Büromäuse meist 125 Hz." : "Nur grob gemessen (Raw Input nicht verfügbar).", Theme.Font(11.5f), Theme.Text3, new RectangleF(px, my + S(124), S(300), S(60)));
            if (lastKey != "") Theme.DrawText(g, "Zuletzt: " + lastKey, Theme.Font(12.5f), Theme.Text3, new RectangleF(S(28), ClientSize.Height - S(52), S(400), S(22)));
        }
        static string Nominal(double hz) { int[] std = { 125, 250, 500, 1000, 2000, 4000, 8000 }; var n = std.OrderBy(s => Math.Abs(s - hz)).First(); return "vermutlich " + n + " Hz"; }
    }
}
