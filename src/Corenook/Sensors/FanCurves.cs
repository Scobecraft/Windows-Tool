using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;

namespace Corenook.Sensors
{
    /// <summary>Ein steuerbarer Lüfterausgang (z. B. „CPU Fan“ am Mainboard oder der Grafikkartenlüfter).</summary>
    public class FanControlInfo
    {
        public string Id, Name, Hardware;
        public bool Gpu;
        /// <summary>Aktueller Steuerwert in % (NaN = unbekannt).</summary>
        public float Percent = float.NaN;
        /// <summary>Drehzahl des zugehörigen Lüfters (NaN = kein Tacho-Signal).</summary>
        public float Rpm = float.NaN;
    }

    /// <summary>Lüfterkurve: Temperatur (°C) → Drehzahl (%), linear zwischen den Punkten.</summary>
    public class FanCurve
    {
        public List<PointF> Points = new List<PointF>();
        public FanCurve() { }
        public FanCurve(params float[] tp) { for (int i = 0; i + 1 < tp.Length; i += 2) Points.Add(new PointF(tp[i], tp[i + 1])); }
        public FanCurve Clone() => new FanCurve { Points = new List<PointF>(Points) };

        public float Eval(float temp)
        {
            if (Points.Count == 0 || float.IsNaN(temp)) return float.NaN;
            var p = Points.OrderBy(x => x.X).ToList();
            if (temp <= p[0].X) return p[0].Y;
            for (int i = 1; i < p.Count; i++)
                if (temp <= p[i].X)
                {
                    float t = (temp - p[i - 1].X) / Math.Max(0.01f, p[i].X - p[i - 1].X);
                    return p[i - 1].Y + (p[i].Y - p[i - 1].Y) * t;
                }
            return p[p.Count - 1].Y;
        }

        public string Format() => string.Join(";", Points.Select(p => p.X.ToString("0", CultureInfo.InvariantCulture) + ":" + p.Y.ToString("0", CultureInfo.InvariantCulture)));
        public static FanCurve Parse(string s, FanCurve fallback)
        {
            try
            {
                var c = new FanCurve();
                foreach (var part in (s ?? "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var xy = part.Split(':');
                    c.Points.Add(new PointF(float.Parse(xy[0], CultureInfo.InvariantCulture), float.Parse(xy[1], CultureInfo.InvariantCulture)));
                }
                if (c.Points.Count < 2) return fallback.Clone();
                c.Normalize();
                return c;
            }
            catch { return fallback.Clone(); }
        }
        /// <summary>Punkte sortieren und in sinnvolle Grenzen bringen: steigend, 20–100 °C, 0–100 %, letzter Punkt ≥ 80 %.</summary>
        public void Normalize()
        {
            Points = Points.Select(p => new PointF(Math.Max(20, Math.Min(100, p.X)), Math.Max(0, Math.Min(100, p.Y)))).OrderBy(p => p.X).ToList();
            for (int i = 1; i < Points.Count; i++)
                if (Points[i].Y < Points[i - 1].Y) Points[i] = new PointF(Points[i].X, Points[i - 1].Y);
        }
    }

    public enum FanProfile { Auto, Quiet, Balanced, Performance, Custom }

    public static class FanProfiles
    {
        public static string Name(FanProfile p) => p switch
        {
            FanProfile.Auto => "Automatisch (BIOS)", FanProfile.Quiet => "Leise", FanProfile.Balanced => "Ausgewogen",
            FanProfile.Performance => "Leistung", _ => "Eigene Kurve"
        };
        public static string Describe(FanProfile p) => p switch
        {
            FanProfile.Auto => "Das BIOS bzw. die Grafikkarte regelt die Lüfter wie ab Werk. Corenook greift nicht ein.",
            FanProfile.Quiet => "Lüfter bleiben lange leise und drehen erst bei hoher Temperatur auf. Gut für Büro und Filme.",
            FanProfile.Balanced => "Guter Kompromiss aus Ruhe und Kühlung – passt für die meisten.",
            FanProfile.Performance => "Lüfter drehen früh hoch. Der PC bleibt kühler und taktet länger hoch, ist aber lauter.",
            _ => "Deine eigene Kurve: ziehe die Punkte im Diagramm mit der Maus."
        };
        // Kurven für CPU-/Gehäuselüfter (nach CPU-Temperatur) und Grafikkartenlüfter (nach GPU-Temperatur)
        public static FanCurve Cpu(FanProfile p) => p switch
        {
            FanProfile.Quiet => new FanCurve(40, 20, 60, 30, 75, 55, 85, 100),
            FanProfile.Performance => new FanCurve(35, 40, 55, 60, 70, 85, 80, 100),
            _ => new FanCurve(40, 25, 60, 40, 75, 70, 85, 100),
        };
        public static FanCurve Gpu(FanProfile p) => p switch
        {
            FanProfile.Quiet => new FanCurve(50, 0, 62, 30, 75, 55, 84, 100),
            FanProfile.Performance => new FanCurve(40, 35, 58, 55, 70, 80, 80, 100),
            _ => new FanCurve(50, 25, 65, 45, 75, 70, 84, 100),
        };
    }

    public static class FanSetup
    {
        public static FanCurve CustomCpu => FanCurve.Parse(Core.Settings.Current.FanCurveCpu, FanProfiles.Cpu(FanProfile.Balanced));
        public static FanCurve CustomGpu => FanCurve.Parse(Core.Settings.Current.FanCurveGpu, FanProfiles.Gpu(FanProfile.Balanced));
        /// <summary>Gespeichertes Profil auf den Sensor-Hub anwenden.</summary>
        public static void Apply(SensorHub hub, FanProfile p)
        {
            if (p == FanProfile.Auto) hub.SetFanCurves(null, null);
            else if (p == FanProfile.Custom) hub.SetFanCurves(CustomCpu, CustomGpu);
            else hub.SetFanCurves(FanProfiles.Cpu(p), FanProfiles.Gpu(p));
        }
    }

    /// <summary>
    /// Regelt die Lüfter nach Kurve. Läuft im Sensor-Thread.
    /// Sicherheit: fehlt die Temperatur, geht der Lüfter zurück ans BIOS; ab der Warnschwelle läuft er auf 100 %;
    /// bei einem Fehler wird die Steuerung ganz abgegeben. Beim Beenden setzt die Sensorquelle alles auf Automatik zurück.
    /// </summary>
    public sealed class FanEngine
    {
        public volatile FanCurve CpuCurve, GpuCurve;   // null = Automatik
        public bool Active => CpuCurve != null || GpuCurve != null;
        public volatile bool Paused;                     // z. B. während des Lüftertests
        public string LastError;
        readonly Dictionary<string, float> applied = new Dictionary<string, float>();
        readonly Dictionary<string, int> missing = new Dictionary<string, int>();
        bool wasActive;

        public void Forget() { lock (applied) applied.Clear(); }

        /// <summary>Ein Regelschritt. dt = Sekunden seit dem letzten Schritt.</summary>
        public void Step(ISensorSource src, List<FanControlInfo> controls, float[] row, float dt)
        {
            if (Paused) return;
            var cpu = CpuCurve; var gpu = GpuCurve;
            if (cpu == null && gpu == null)
            {
                if (wasActive) { try { src.SetFans(null); } catch { } Forget(); wasActive = false; }
                return;
            }
            wasActive = true;
            try
            {
                foreach (var c in controls)
                {
                    var curve = c.Gpu ? gpu : cpu;
                    if (curve == null) { Release(src, c.Id); continue; }
                    float temp = c.Gpu ? row[(int)Metric.GpuTemp] : row[(int)Metric.CpuTemp];
                    if (float.IsNaN(temp))
                    {
                        missing.TryGetValue(c.Id, out var n); missing[c.Id] = ++n;
                        if (n >= 3) Release(src, c.Id);  // keine Temperatur → BIOS übernimmt
                        continue;
                    }
                    missing[c.Id] = 0;
                    float target = curve.Eval(temp);
                    float warn = c.Gpu ? Metrics.Warn(Metric.GpuTemp) : Metrics.Warn(Metric.CpuTemp);
                    if (!float.IsNaN(warn) && temp >= warn - 2) target = 100;
                    float last;
                    bool has; lock (applied) has = applied.TryGetValue(c.Id, out last);
                    if (!has) last = float.IsNaN(c.Percent) ? target : c.Percent;
                    // schnell hoch, langsam runter (kein Aufheulen bei kurzen Spitzen)
                    float next = target > last ? Math.Min(target, last + 25 * dt) : Math.Max(target, last - 4 * dt);
                    if (has && Math.Abs(next - last) < 0.5f) continue;
                    if (src.SetControl(c.Id, next)) lock (applied) applied[c.Id] = next;
                }
            }
            catch (Exception ex)
            {
                LastError = ex.Message; CpuCurve = null; GpuCurve = null;
                Core.Log.Write("Lüfterkurve abgeschaltet: " + ex);
                try { src.SetFans(null); } catch { }
                Forget(); wasActive = false;
            }
        }

        void Release(ISensorSource src, string id)
        {
            bool had; lock (applied) had = applied.Remove(id);
            if (had) try { src.SetControl(id, null); } catch { }
        }
    }
}
