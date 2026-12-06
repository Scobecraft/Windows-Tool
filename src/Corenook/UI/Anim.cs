using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows.Forms;

namespace Corenook.UI
{
    /// <summary>
    /// Gemeinsamer Takt für alle Animationen: ein einziger Timer, der nur läuft, solange sich etwas bewegt.
    /// Jede Animation ist ein <see cref="Tween"/>, der seinen Wert zeitbasiert zum Ziel gleiten lässt.
    /// </summary>
    public static class Anim
    {
        /// <summary>Animationen an/aus (Einstellungen → Darstellung). Aus = Werte springen sofort.</summary>
        public static bool Enabled = true;
        static readonly List<Tween> active = new List<Tween>();
        static readonly Timer timer = new Timer { Interval = 15 };
        static readonly Stopwatch clock = Stopwatch.StartNew();
        static double last;

        static Anim() { timer.Tick += (s, e) => Step(); }

        internal static void Add(Tween t)
        {
            if (active.Contains(t)) return;
            active.Add(t);
            if (!timer.Enabled) { last = clock.Elapsed.TotalSeconds; timer.Start(); }
        }

        static void Step()
        {
            double now = clock.Elapsed.TotalSeconds;
            float dt = (float)Math.Min(0.05, now - last); last = now;
            for (int i = active.Count - 1; i >= 0; i--)
                if (active[i].Advance(dt)) active.RemoveAt(i);
            if (active.Count == 0) timer.Stop();
        }

        // Ease-Funktionen für zeitbasierte Übergänge (0..1)
        public static float EaseOut(float t) { t = Clamp(t); return 1 - (1 - t) * (1 - t) * (1 - t); }
        public static float EaseInOut(float t) { t = Clamp(t); return t < 0.5f ? 4 * t * t * t : 1 - (float)Math.Pow(-2 * t + 2, 3) / 2; }
        public static float Clamp(float t) => t < 0 ? 0 : t > 1 ? 1 : t;
        public static float Lerp(float a, float b, float t) => a + (b - a) * t;
    }

    /// <summary>
    /// Ein animierter Wert. <c>To(x)</c> lässt ihn weich (kritisch gedämpft) zum Ziel gleiten,
    /// währenddessen wird <c>Changed</c> bzw. das Besitzer-Steuerelement neu gezeichnet.
    /// </summary>
    public sealed class Tween
    {
        public float Value { get; private set; }
        public float Target { get; private set; }
        /// <summary>Wie schnell der Wert folgt (höher = schneller). 18 ≈ 150 ms.</summary>
        public float Speed;
        readonly Control owner;
        public event Action Changed;
        public bool Moving => Math.Abs(Target - Value) > 0.0005f;

        public Tween(Control owner, float value = 0, float speed = 18)
        {
            this.owner = owner; Value = Target = value; Speed = speed;
        }

        public void To(float target)
        {
            Target = target;
            // Ohne Animation nur bei echter Änderung neu zeichnen (sonst Endlosschleife, wenn To() im Zeichnen aufgerufen wird)
            if (!Anim.Enabled) { if (Value != target) Set(target); else Target = target; return; }
            if (Moving) Anim.Add(this);
        }
        /// <summary>Sofort setzen, ohne Animation.</summary>
        public void Set(float value)
        {
            Value = Target = value;
            Redraw();
        }

        internal bool Advance(float dt)
        {
            if (owner != null && owner.IsDisposed) return true;
            float k = 1 - (float)Math.Exp(-Speed * dt);
            Value += (Target - Value) * k;
            bool done = !Moving;
            if (done) Value = Target;
            Redraw();
            return done;
        }

        void Redraw()
        {
            Changed?.Invoke();
            if (owner != null && !owner.IsDisposed && owner.IsHandleCreated) owner.Invalidate();
        }

        public static implicit operator float(Tween t) => t.Value;
    }
}
