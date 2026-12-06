using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Corenook.Core;

namespace Corenook.Sensors
{
    public enum HwKind { Cpu, Gpu, Board, Storage, Memory, Other }
    public enum SKind { Temperature, Load, Clock, Fan, Power, Voltage, Other }

    public enum Metric { CpuTemp, GpuTemp, BoardTemp, DiskTemp, CpuLoad, GpuLoad, RamLoad, CpuPower, GpuPower, CpuClock, GpuHotspot, Fan }

    public static class Metrics
    {
        public const int Count = 12;
        public static readonly Metric[] Temps = { Metric.CpuTemp, Metric.GpuTemp, Metric.BoardTemp, Metric.DiskTemp };
        public static string Short(Metric m) => m switch
        {
            Metric.CpuTemp => "CPU", Metric.GpuTemp => "Grafikkarte", Metric.BoardTemp => "Mainboard", Metric.DiskTemp => "SSD",
            Metric.CpuLoad => "CPU", Metric.GpuLoad => "Grafikkarte", Metric.RamLoad => "Arbeitsspeicher",
            Metric.CpuPower => "CPU", Metric.GpuPower => "Grafikkarte", Metric.CpuClock => "CPU-Takt",
            Metric.GpuHotspot => "GPU-Hotspot", Metric.Fan => "Lüfter", _ => m.ToString()
        };
        public static string CsvHeader(Metric m) => m switch
        {
            Metric.CpuTemp => "CPU °C", Metric.GpuTemp => "GPU °C", Metric.BoardTemp => "Mainboard °C", Metric.DiskTemp => "SSD °C",
            Metric.CpuLoad => "CPU %", Metric.GpuLoad => "GPU %", Metric.RamLoad => "RAM %",
            Metric.CpuPower => "CPU W", Metric.GpuPower => "GPU W", Metric.CpuClock => "CPU MHz",
            Metric.GpuHotspot => "GPU Hotspot °C", Metric.Fan => "Lüfter U/min", _ => m.ToString()
        };
        public static bool IsTemp(Metric m) => m == Metric.CpuTemp || m == Metric.GpuTemp || m == Metric.BoardTemp || m == Metric.DiskTemp || m == Metric.GpuHotspot;
        public static float Warn(Metric m)
        {
            var s = Settings.Current;
            return m switch { Metric.CpuTemp => s.CpuWarn, Metric.GpuTemp => s.GpuWarn, Metric.GpuHotspot => s.GpuWarn + 12, Metric.BoardTemp => s.BoardWarn, Metric.DiskTemp => s.DiskWarn, _ => float.NaN };
        }
        public static float[] NewRow() { var r = new float[Count]; for (int i = 0; i < Count; i++) r[i] = float.NaN; return r; }
    }

    /// <summary>Temperaturklassen: Normal / Warm / Sehr warm / Kritisch, relativ zur Warnschwelle.</summary>
    public enum Heat { Normal, Warm, Hot, Critical }
    public static class HeatScale
    {
        public static Heat Classify(Metric m, float c)
        {
            float w = Metrics.Warn(m);
            if (float.IsNaN(w) || float.IsNaN(c)) return Heat.Normal;
            float step = (m == Metric.CpuTemp || m == Metric.GpuTemp || m == Metric.GpuHotspot) ? 10 : 10;
            if (c >= w) return Heat.Critical;
            if (c >= w - step) return Heat.Hot;
            if (c >= w - 2 * step) return Heat.Warm;
            return Heat.Normal;
        }
        public static string Label(Heat h) => h switch { Heat.Normal => "Normal", Heat.Warm => "Warm", Heat.Hot => "Sehr warm", _ => "Kritisch" };
        /// <summary>Untere Grenze (°C) der Klasse h für Metrik m.</summary>
        public static float Lower(Metric m, Heat h)
        {
            float w = Metrics.Warn(m);
            return h switch { Heat.Normal => float.NegativeInfinity, Heat.Warm => w - 20, Heat.Hot => w - 10, _ => w };
        }
    }

    public class SensorReading
    {
        public string Id, Hardware, Name;
        public HwKind HwKind;
        public SKind Kind;
        public bool Integrated; // z. B. iGPU
        public float Value = float.NaN, Min = float.NaN, Max = float.NaN;
    }

    public interface ISensorSource : IDisposable
    {
        void Open();
        void Read(List<SensorReading> into);
        string Description { get; }
        /// <summary>Alle steuerbaren Lüfter auf einen festen Wert (0–100 %) setzen, null = zurück auf Automatik. Gibt die Anzahl steuerbarer Lüfter zurück.</summary>
        int SetFans(float? percent);
        /// <summary>Alle steuerbaren Lüfterausgänge mit aktuellem Wert.</summary>
        List<FanControlInfo> Controls(List<SensorReading> readings);
        /// <summary>Einen Ausgang auf % setzen (null = Automatik). true bei Erfolg.</summary>
        bool SetControl(string id, float? percent);
    }

    /// <summary>Echte Sensoren über LibreHardwareMonitorLib (nur Windows).</summary>
    public sealed class LhmSource : ISensorSource
    {
        LibreHardwareMonitor.Hardware.Computer pc;
        readonly WinFallback win = new WinFallback();
        public string Description => (pc != null ? "LibreHardwareMonitor" : "ohne LibreHardwareMonitor") + " + Windows-Sensoren (" + Platform.Describe() + ")";
        public void Open()
        {
            // CPU- und Mainboard-Sensoren lesen x86-Register (CPUID, MSR, Super-I/O). Auf ARM64 (z. B. Snapdragon)
            // gibt es die nicht – unter Emulation kämen dort falsche Werte heraus. Dann übernehmen die Windows-Sensoren.
            bool x86 = Platform.X86Hardware;
            try
            {
                pc = new LibreHardwareMonitor.Hardware.Computer
                {
                    IsCpuEnabled = x86, IsGpuEnabled = true, IsMotherboardEnabled = x86,
                    IsStorageEnabled = true, IsMemoryEnabled = true, IsControllerEnabled = x86,
                };
                pc.Open();
            }
            catch (Exception ex) { Log.Write("LibreHardwareMonitor konnte nicht starten: " + ex.Message); try { pc?.Close(); } catch { } pc = null; }
            try { win.Open(); } catch (Exception ex) { Log.Write("Windows-Sensoren: " + ex.Message); }
        }
        public void Read(List<SensorReading> into)
        {
            if (pc != null)
                foreach (var hw in pc.Hardware)
                {
                    try { hw.Update(); } catch { }
                    Collect(hw, hw, into);
                    foreach (var sub in hw.SubHardware)
                    {
                        try { sub.Update(); } catch { }
                        Collect(hw, sub, into);
                    }
                }
            // Fehlende oder unmögliche Werte aus Windows-eigenen Quellen ergänzen
            try { win.Fill(into); } catch (Exception ex) { Log.Write("Windows-Sensoren: " + ex.Message); }
        }
        /// <summary>Kamen Werte aus den Windows-Sensoren (Näherung statt Hardware-Register)?</summary>
        public bool UsesWindowsSensors(string what) => win.Used.Contains(what);
        static void Collect(LibreHardwareMonitor.Hardware.IHardware root, LibreHardwareMonitor.Hardware.IHardware hw, List<SensorReading> into)
        {
            var t = root.HardwareType;
            HwKind k;
            bool integrated = false;
            switch (t)
            {
                case LibreHardwareMonitor.Hardware.HardwareType.Cpu: k = HwKind.Cpu; break;
                case LibreHardwareMonitor.Hardware.HardwareType.GpuNvidia:
                case LibreHardwareMonitor.Hardware.HardwareType.GpuAmd: k = HwKind.Gpu; break;
                case LibreHardwareMonitor.Hardware.HardwareType.GpuIntel: k = HwKind.Gpu; integrated = true; break;
                case LibreHardwareMonitor.Hardware.HardwareType.Motherboard: k = HwKind.Board; break;
                case LibreHardwareMonitor.Hardware.HardwareType.Storage: k = HwKind.Storage; break;
                case LibreHardwareMonitor.Hardware.HardwareType.Memory: k = HwKind.Memory; break;
                default: k = HwKind.Other; break;
            }
            if (k == HwKind.Gpu && t == LibreHardwareMonitor.Hardware.HardwareType.GpuAmd && root.Name.IndexOf("Radeon(TM) Graphics", StringComparison.OrdinalIgnoreCase) >= 0)
                integrated = true;
            foreach (var s in hw.Sensors)
            {
                SKind sk;
                switch (s.SensorType)
                {
                    case LibreHardwareMonitor.Hardware.SensorType.Temperature: sk = SKind.Temperature; break;
                    case LibreHardwareMonitor.Hardware.SensorType.Load: sk = SKind.Load; break;
                    case LibreHardwareMonitor.Hardware.SensorType.Clock: sk = SKind.Clock; break;
                    case LibreHardwareMonitor.Hardware.SensorType.Fan: sk = SKind.Fan; break;
                    case LibreHardwareMonitor.Hardware.SensorType.Power: sk = SKind.Power; break;
                    case LibreHardwareMonitor.Hardware.SensorType.Voltage: sk = SKind.Voltage; break;
                    default: continue;
                }
                into.Add(new SensorReading
                {
                    Id = s.Identifier.ToString(), Hardware = hw == root ? root.Name : root.Name + " · " + hw.Name, Name = s.Name,
                    HwKind = k, Kind = sk, Integrated = integrated,
                    Value = s.Value ?? float.NaN, Min = s.Min ?? float.NaN, Max = s.Max ?? float.NaN,
                });
            }
        }
        public int SetFans(float? percent)
        {
            int n = 0;
            if (pc == null) return 0;
            void Walk(LibreHardwareMonitor.Hardware.IHardware hw)
            {
                foreach (var s in hw.Sensors)
                {
                    if (s.SensorType != LibreHardwareMonitor.Hardware.SensorType.Control || s.Control == null) continue;
                    try
                    {
                        if (percent.HasValue) s.Control.SetSoftware(percent.Value); else s.Control.SetDefault();
                        n++;
                    }
                    catch (Exception ex) { Log.Write("Lüftersteuerung " + s.Name + ": " + ex.Message); }
                }
                foreach (var sub in hw.SubHardware) Walk(sub);
            }
            foreach (var hw in pc.Hardware) Walk(hw);
            return n;
        }
        public List<FanControlInfo> Controls(List<SensorReading> readings)
        {
            var res = new List<FanControlInfo>();
            if (pc == null) return res;
            void Walk(LibreHardwareMonitor.Hardware.IHardware root, LibreHardwareMonitor.Hardware.IHardware hw)
            {
                foreach (var s in hw.Sensors)
                {
                    if (s.SensorType != LibreHardwareMonitor.Hardware.SensorType.Control || s.Control == null) continue;
                    var t = root.HardwareType;
                    bool gpu = t == LibreHardwareMonitor.Hardware.HardwareType.GpuNvidia || t == LibreHardwareMonitor.Hardware.HardwareType.GpuAmd || t == LibreHardwareMonitor.Hardware.HardwareType.GpuIntel;
                    // Passenden Drehzahlsensor über die Nummer finden („Fan Control #2“ ↔ „Fan #2“)
                    float rpm = float.NaN;
                    var fan = hw.Sensors.FirstOrDefault(f => f.SensorType == LibreHardwareMonitor.Hardware.SensorType.Fan && f.Index == s.Index)
                           ?? hw.Sensors.FirstOrDefault(f => f.SensorType == LibreHardwareMonitor.Hardware.SensorType.Fan && Num(f.Name) == Num(s.Name) && Num(s.Name) != null);
                    if (fan?.Value != null) rpm = fan.Value.Value;
                    string name = fan?.Name ?? s.Name.Replace(" Control", "");
                    res.Add(new FanControlInfo { Id = s.Identifier.ToString(), Name = name, Hardware = root.Name, Gpu = gpu, Percent = s.Value ?? float.NaN, Rpm = rpm });
                }
                foreach (var sub in hw.SubHardware) Walk(root, sub);
            }
            foreach (var hw in pc.Hardware) Walk(hw, hw);
            return res;
        }
        static string Num(string n) { var m = System.Text.RegularExpressions.Regex.Match(n ?? "", @"#?(\d+)\s*$"); return m.Success ? m.Groups[1].Value : null; }
        public bool SetControl(string id, float? percent)
        {
            if (pc == null) return false;
            LibreHardwareMonitor.Hardware.ISensor found = null;
            void Walk(LibreHardwareMonitor.Hardware.IHardware hw)
            {
                foreach (var s in hw.Sensors) if (s.SensorType == LibreHardwareMonitor.Hardware.SensorType.Control && s.Identifier.ToString() == id) found = s;
                foreach (var sub in hw.SubHardware) Walk(sub);
            }
            foreach (var hw in pc.Hardware) Walk(hw);
            if (found?.Control == null) return false;
            if (percent.HasValue) found.Control.SetSoftware(Math.Max(0, Math.Min(100, percent.Value))); else found.Control.SetDefault();
            return true;
        }
        public void Dispose() { try { SetFans(null); } catch { } try { pc?.Close(); } catch { } try { win.Dispose(); } catch { } }
    }

    /// <summary>Simulierte Werte für Vorschau/Entwicklung (Start mit --demo).</summary>
    public sealed class DemoSource : ISensorSource
    {
        readonly Random rnd = new Random(7);
        double t, load = 0.15, gload = 0.05, cpuT = 42, gpuT = 38, boardT = 33, ssdT = 36;
        readonly Dictionary<string, (float min, float max)> mm = new Dictionary<string, (float, float)>();
        public string Description => "Demo (simuliert)";
        public void Open() { }
        double boost, boostTarget;
        public int SetFans(float? percent) { boostTarget = percent.HasValue ? percent.Value / 100.0 : 0; lock (ctl) { ctl.Clear(); } return 3; }
        readonly Dictionary<string, float> ctl = new Dictionary<string, float>();      // gesetzte Werte je Ausgang
        readonly Dictionary<string, double> ctlNow = new Dictionary<string, double>();  // träge Drehzahl-Nachführung
        static readonly (string id, string name, string hw, bool gpu)[] demoCtl =
        {
            ("demo/cpufan", "CPU Fan", "MSI MAG B650 TOMAHAWK WIFI", false),
            ("demo/sys1", "System Fan #1", "MSI MAG B650 TOMAHAWK WIFI", false),
            ("demo/gpu1", "GPU Fan 1", "NVIDIA GeForce RTX 4070", true),
        };
        readonly Dictionary<string, (float rpm, float pct)> lastFan = new Dictionary<string, (float, float)>();
        public List<FanControlInfo> Controls(List<SensorReading> readings)
        {
            lock (lastFan) return demoCtl.Select(c => { lastFan.TryGetValue(c.id, out var v); return new FanControlInfo { Id = c.id, Name = c.name, Hardware = c.hw, Gpu = c.gpu, Rpm = v.rpm, Percent = v.pct }; }).ToList();
        }
        public bool SetControl(string id, float? percent) { lock (ctl) { if (percent.HasValue) ctl[id] = percent.Value; else ctl.Remove(id); } return true; }
        double CtlFan(string id, double auto, double max, double min)
        {
            float set; bool has; lock (ctl) has = ctl.TryGetValue(id, out set);
            double target = has ? (set <= 0 ? 0 : min + (max - min) * set / 100.0) : auto;
            ctlNow.TryGetValue(id, out var cur); if (!ctlNow.ContainsKey(id)) cur = target;
            cur += (target - cur) * 0.35; ctlNow[id] = cur;
            float pct = has ? set : (float)Math.Max(0, Math.Min(100, (auto - min) / (max - min) * 100));
            lock (lastFan) lastFan[id] = ((float)cur, pct);
            return cur;
        }
        public void Read(List<SensorReading> into)
        {
            t += 1;
            // Lastphasen: zufällige Spitzen wie bei normaler Nutzung
            double target = 0.12 + 0.1 * Math.Sin(t / 40) + (Math.Sin(t / 170) > 0.6 ? 0.55 : 0) + (rnd.NextDouble() < 0.03 ? 0.5 : 0);
            load += (Math.Min(1, target) - load) * 0.25 + (rnd.NextDouble() - 0.5) * 0.05;
            load = Math.Max(0.02, Math.Min(1, load));
            double gt = (Math.Sin(t / 230) > 0.3 ? 0.85 : 0.04) + (rnd.NextDouble() - 0.5) * 0.06;
            gload += (gt - gload) * 0.2; gload = Math.Max(0, Math.Min(1, gload));
            cpuT += (38 + load * 48 - cpuT) * 0.18 + (rnd.NextDouble() - 0.5) * 1.2;
            gpuT += (34 + gload * 40 - gpuT) * 0.06 + (rnd.NextDouble() - 0.5) * 0.4;
            boardT += (31 + load * 9 + gload * 6 - boardT) * 0.02;
            ssdT += (35 + load * 10 - ssdT) * 0.015;
            const string cpu = "AMD Ryzen 7 7800X3D", gpu = "NVIDIA GeForce RTX 4070", board = "MSI MAG B650 TOMAHAWK WIFI", ssd = "Samsung SSD 990 PRO 2TB";
            void Add(string hw, HwKind k, SKind sk, string name, double v)
            {
                string id = hw + "/" + name + "/" + sk;
                float fv = (float)v;
                mm.TryGetValue(id, out var r);
                if (!mm.ContainsKey(id)) r = (fv, fv);
                r = (Math.Min(r.min, fv), Math.Max(r.max, fv)); mm[id] = r;
                into.Add(new SensorReading { Id = id, Hardware = hw, HwKind = k, Kind = sk, Name = name, Value = fv, Min = r.min, Max = r.max });
            }
            Add(cpu, HwKind.Cpu, SKind.Temperature, "Core (Tctl/Tdie)", cpuT);
            Add(cpu, HwKind.Cpu, SKind.Temperature, "CCD1 (Tdie)", cpuT - 3);
            Add(cpu, HwKind.Cpu, SKind.Load, "CPU Total", load * 100);
            for (int i = 1; i <= 8; i++) Add(cpu, HwKind.Cpu, SKind.Load, "CPU Core #" + i, Math.Max(0, Math.Min(100, load * 100 + (rnd.NextDouble() - 0.5) * 30)));
            for (int i = 1; i <= 8; i++) Add(cpu, HwKind.Cpu, SKind.Clock, "Core #" + i, 3600 + load * 1400 + rnd.Next(-80, 80));
            Add(cpu, HwKind.Cpu, SKind.Power, "Package", 22 + load * 68);
            Add(cpu, HwKind.Cpu, SKind.Voltage, "Core (SVI2 TFN)", 0.95 + load * 0.3);
            Add(gpu, HwKind.Gpu, SKind.Temperature, "GPU Core", gpuT);
            Add(gpu, HwKind.Gpu, SKind.Temperature, "GPU Hot Spot", gpuT + 11);
            Add(gpu, HwKind.Gpu, SKind.Load, "GPU Core", gload * 100);
            Add(gpu, HwKind.Gpu, SKind.Load, "GPU Memory", 12 + gload * 50);
            Add(gpu, HwKind.Gpu, SKind.Clock, "GPU Core", 210 + gload * 2500);
            Add(gpu, HwKind.Gpu, SKind.Power, "GPU Package", 14 + gload * 180);
            boost += (boostTarget - boost) * 0.45;
            double Fan(double normal, double max) => normal + (max - normal) * boost;
            Add(gpu, HwKind.Gpu, SKind.Fan, "GPU Fan 1", CtlFan("demo/gpu1", Fan(gload > 0.3 ? 900 + gload * 900 : 0, 3050), 3050, 600));
            Add(board + " · Nuvoton NCT6687D", HwKind.Board, SKind.Temperature, "System", boardT);
            Add(board + " · Nuvoton NCT6687D", HwKind.Board, SKind.Temperature, "VRM MOS", boardT + 9 + load * 6);
            Add(board + " · Nuvoton NCT6687D", HwKind.Board, SKind.Fan, "CPU Fan", CtlFan("demo/cpufan", Fan(650 + load * 900, 2380), 2380, 400));
            Add(board + " · Nuvoton NCT6687D", HwKind.Board, SKind.Fan, "System Fan #1", CtlFan("demo/sys1", Fan(720, 1810), 1810, 350));
            Add(board + " · Nuvoton NCT6687D", HwKind.Board, SKind.Fan, "System Fan #2", 0); // nicht angeschlossen
            Add(ssd, HwKind.Storage, SKind.Temperature, "Temperature", ssdT);
            Add(ssd, HwKind.Storage, SKind.Load, "Used Space", 61.4);
            Add("Generic Memory", HwKind.Memory, SKind.Load, "Memory", 38 + load * 12);
        }
        public void Dispose() { }
    }

    /// <summary>Ringpuffer für den Live-Verlauf.</summary>
    public sealed class LiveBuffer
    {
        readonly DateTime[] times; readonly float[][] rows; int start, count;
        public LiveBuffer(int capacity) { times = new DateTime[capacity]; rows = new float[capacity][]; }
        public int Count => count;
        public DateTime Time(int i) => times[(start + i) % times.Length];
        public float Value(int i, Metric m) => rows[(start + i) % rows.Length][(int)m];
        public void Add(DateTime t, float[] row)
        {
            int idx;
            if (count < times.Length) { idx = (start + count) % times.Length; count++; }
            else { idx = start; start = (start + 1) % times.Length; }
            times[idx] = t; rows[idx] = row;
        }
    }

    /// <summary>Liest die Sensoren auf einem Hintergrund-Thread und meldet neue Werte auf dem UI-Thread.</summary>
    public sealed class SensorHub : IDisposable
    {
        public event Action Updated;
        /// <summary>Jeder neue Messwert direkt im Sensor-Thread (Zeitpunkt der Messung, Werte) – läuft auch, wenn das Fenster hängt.</summary>
        public event Action<DateTime, float[]> RawSampled;
        /// <summary>Zeitpunkt der Messung des aktuellen Werts (nicht der Verarbeitung).</summary>
        public DateTime LastTime { get; private set; }
        public readonly LiveBuffer Live = new LiveBuffer(3600);
        public List<SensorReading> Readings { get; private set; } = new List<SensorReading>();
        public float[] Current { get; private set; } = Metrics.NewRow();
        public readonly float[] SessionMin = Metrics.NewRow(), SessionMax = Metrics.NewRow();
        public string CpuName = "", GpuName = "", BoardName = "", DiskName = "";
        public bool IsDemo { get; }
        /// <summary>CPU-Temperatur stammt aus einer Windows-Thermalzone (Näherung, z. B. auf ARM-Laptops oder ohne Treiber).</summary>
        public bool CpuTempApprox => AppInfo.IsWindows && LhmFlag("cpu-temp");
        /// <summary>Grafik-Temperatur ist die Chip-Temperatur (integrierte Grafik ohne eigenen Sensor).</summary>
        public bool GpuTempShared => AppInfo.IsWindows && LhmFlag("gpu-temp-shared");
        // Eigene Methode: Unter Linux/macOS darf der Typ LhmSource (und damit LibreHardwareMonitorLib) nie geladen werden
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        bool LhmFlag(string what) => source is LhmSource l && l.UsesWindowsSensors(what);
        public string Error { get; private set; }
        public bool HasData { get; private set; }

        readonly ISensorSource source;
        readonly SynchronizationContext ui;
        Thread thread;
        volatile bool running;
        readonly AutoResetEvent wake = new AutoResetEvent(false);

        public SensorHub(bool demo)
        {
            IsDemo = demo;
            ui = SynchronizationContext.Current ?? new SynchronizationContext();
            source = demo ? (ISensorSource)new DemoSource() : AppInfo.IsWindows ? CreateLhm() : new UnixSource();
        }
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static ISensorSource CreateLhm() => new LhmSource();

        public void Start()
        {
            // Demo: Verlauf der letzten 10 Minuten vorbelegen, damit Diagramme nicht leer starten
            if (IsDemo)
                try
                {
                    var pre = new DemoSource(); var now0 = DateTime.Now;
                    for (int i = 600; i > 0; i--) { var l = new List<SensorReading>(); pre.Read(l); var r = Extract(l, out _); Live.Add(now0.AddSeconds(-i), r); }
                }
                catch (Exception ex) { Log.Write("Demo-Verlauf: " + ex.Message); }
            running = true;
            thread = new Thread(Loop) { IsBackground = true, Name = "Corenook-Sensoren", Priority = ThreadPriority.BelowNormal };
            thread.Start();
        }

        readonly System.Collections.Concurrent.ConcurrentQueue<Action> jobs = new System.Collections.Concurrent.ConcurrentQueue<Action>();
        /// <summary>Lüfter auf festen Wert bzw. Automatik (null). Läuft im Sensor-Thread, liefert die Anzahl steuerbarer Lüfter.</summary>
        public System.Threading.Tasks.Task<int> SetFansAsync(float? percent)
        {
            var tcs = new System.Threading.Tasks.TaskCompletionSource<int>();
            jobs.Enqueue(() =>
            {
                // Während ein fester Wert gilt (Lüftertest), pausiert die Lüfterkurve
                Fans.Paused = percent.HasValue; Fans.Forget();
                try { tcs.TrySetResult(source.SetFans(percent)); } catch (Exception ex) { tcs.TrySetException(ex); }
            });
            wake.Set();
            return tcs.Task;
        }

        /// <summary>Lüfterkurven-Regelung (null-Kurven = BIOS).</summary>
        public readonly FanEngine Fans = new FanEngine();
        /// <summary>Steuerbare Lüfterausgänge vom letzten Durchlauf.</summary>
        public List<FanControlInfo> FanControls { get; private set; } = new List<FanControlInfo>();
        /// <summary>Lüfterkurven setzen (null = Automatik/BIOS). Wirkt ab dem nächsten Messdurchlauf.</summary>
        public void SetFanCurves(FanCurve cpu, FanCurve gpu) { Fans.CpuCurve = cpu; Fans.GpuCurve = gpu; Fans.LastError = null; wake.Set(); }
        double lastFanStep;
        /// <summary>Notfall (Absturz): Lüfter sofort zurück ans BIOS.</summary>
        public void EmergencyRelease() { Fans.CpuCurve = null; Fans.GpuCurve = null; try { source.SetFans(null); } catch { } }

        public void ResetMinMax()
        {
            for (int i = 0; i < Metrics.Count; i++) { SessionMin[i] = float.NaN; SessionMax[i] = float.NaN; }
            resetRequested = true;
        }
        volatile bool resetRequested;
        readonly Dictionary<string, (float min, float max)> ownMinMax = new Dictionary<string, (float, float)>();

        void Loop()
        {
            try { source.Open(); Log.Write("Sensorquelle geöffnet: " + source.Description); }
            catch (Exception ex) { Error = ex.Message; Log.Write("Sensoren konnten nicht geöffnet werden: " + ex); }
            var sw0 = System.Diagnostics.Stopwatch.StartNew();
            while (running)
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var list = new List<SensorReading>(256);
                while (jobs.TryDequeue(out var job)) job();
                try { if (Error == null) source.Read(list); }
                catch (Exception ex) { Log.Write("Sensorfehler: " + ex.Message); }
                if (resetRequested) { ownMinMax.Clear(); resetRequested = false; }
                foreach (var r in list)
                {
                    if (float.IsNaN(r.Value)) continue;
                    if (!ownMinMax.TryGetValue(r.Id, out var m)) m = (r.Value, r.Value);
                    m = (Math.Min(m.min, r.Value), Math.Max(m.max, r.Value));
                    ownMinMax[r.Id] = m; r.Min = m.min; r.Max = m.max;
                }
                var row = Extract(list, out var names);
                var now = DateTime.Now;
                List<FanControlInfo> ctls = null;
                if (Error == null)
                {
                    try { ctls = source.Controls(list); } catch (Exception ex) { Log.Write("Lüfterausgänge: " + ex.Message); }
                    double secs = sw0.Elapsed.TotalSeconds; float dt = (float)Math.Min(3, Math.Max(0.2, secs - lastFanStep)); lastFanStep = secs;
                    if (ctls != null) Fans.Step(source, ctls, row, dt);
                }
                try { RawSampled?.Invoke(now, row); } catch (Exception ex) { Log.Write("Messwert-Auswertung: " + ex.Message); }
                ui.Post(_ => { if (ctls != null) FanControls = ctls; Publish(now, list, row, names); }, null);
                int wait = Math.Max(200, Settings.Current.LiveIntervalMs - (int)sw.ElapsedMilliseconds);
                wake.WaitOne(wait);
            }
        }

        void Publish(DateTime t, List<SensorReading> list, float[] row, string[] names)
        {
            Readings = list; Current = row; LastTime = t;
            CpuName = names[0]; GpuName = names[1]; BoardName = names[2]; DiskName = names[3];
            for (int i = 0; i < Metrics.Count; i++)
            {
                if (float.IsNaN(row[i])) continue;
                if (float.IsNaN(SessionMin[i]) || row[i] < SessionMin[i]) SessionMin[i] = row[i];
                if (float.IsNaN(SessionMax[i]) || row[i] > SessionMax[i]) SessionMax[i] = row[i];
            }
            Live.Add(t, row);
            HasData = true;
            Updated?.Invoke();
        }

        static bool Valid(float v, float lo = 5, float hi = 125) => !float.IsNaN(v) && v > lo && v < hi;

        static float[] Extract(List<SensorReading> list, out string[] names)
        {
            var row = Metrics.NewRow();
            names = new[] { "", "", "", "" };

            // CPU
            var cpu = list.Where(r => r.HwKind == HwKind.Cpu).ToList();
            if (cpu.Count > 0) names[0] = cpu[0].Hardware;
            var cpuTemps = cpu.Where(r => r.Kind == SKind.Temperature && Valid(r.Value)).ToList();
            row[(int)Metric.CpuTemp] = Pick(cpuTemps, new[] { "CPU Package", "Core (Tctl/Tdie)", "Tctl/Tdie", "Tdie", "Tctl", "Core Max", "Core Average", "CPU Cores" }, true);
            row[(int)Metric.CpuLoad] = Pick(cpu.Where(r => r.Kind == SKind.Load).ToList(), new[] { "CPU Total" }, false);
            row[(int)Metric.CpuPower] = Pick(cpu.Where(r => r.Kind == SKind.Power && Valid(r.Value, 0, 1000)).ToList(), new[] { "CPU Package", "Package" }, false);
            var clocks = cpu.Where(r => r.Kind == SKind.Clock && r.Name.IndexOf("Bus", StringComparison.OrdinalIgnoreCase) < 0 && Valid(r.Value, 100, 10000)).Select(r => r.Value).ToList();
            if (clocks.Count > 0) row[(int)Metric.CpuClock] = clocks.Average();

            // GPU: dedizierte Karte bevorzugen
            var gpus = list.Where(r => r.HwKind == HwKind.Gpu).GroupBy(r => r.Hardware.Split('·')[0].Trim()).OrderBy(g => g.First().Integrated ? 1 : 0).ToList();
            if (gpus.Count > 0)
            {
                var g = gpus[0].ToList(); names[1] = gpus[0].Key;
                var gt = g.Where(r => r.Kind == SKind.Temperature && Valid(r.Value)).ToList();
                row[(int)Metric.GpuTemp] = Pick(gt, new[] { "GPU Core", "GPU Temperature", "GPU" }, false);
                row[(int)Metric.GpuHotspot] = Pick(gt.Where(r => r.Name.IndexOf("Hot", StringComparison.OrdinalIgnoreCase) >= 0).ToList(), new[] { "GPU Hot Spot" }, false);
                row[(int)Metric.GpuLoad] = Pick(g.Where(r => r.Kind == SKind.Load).ToList(), new[] { "GPU Core", "D3D 3D" }, false);
                row[(int)Metric.GpuPower] = Pick(g.Where(r => r.Kind == SKind.Power && Valid(r.Value, 0, 2000)).ToList(), new[] { "GPU Package", "GPU Power", "GPU Board Power" }, false);
            }

            // Mainboard
            var board = list.Where(r => r.HwKind == HwKind.Board).ToList();
            if (board.Count > 0) names[2] = board[0].Hardware.Split('·')[0].Trim();
            var bt = board.Where(r => r.Kind == SKind.Temperature && Valid(r.Value, 10, 110)).ToList();
            var pref = bt.FirstOrDefault(r => Has(r.Name, "System") || Has(r.Name, "Motherboard") || Has(r.Name, "Mainboard"))
                    ?? bt.FirstOrDefault(r => Has(r.Name, "PCH") || Has(r.Name, "Chipset"))
                    ?? bt.FirstOrDefault(r => !Has(r.Name, "CPU"));
            if (pref != null) row[(int)Metric.BoardTemp] = pref.Value;
            var fans = board.Where(r => r.Kind == SKind.Fan && Valid(r.Value, 50, 10000)).ToList();
            var cpuFan = fans.FirstOrDefault(r => Has(r.Name, "CPU")) ?? fans.FirstOrDefault();
            if (cpuFan != null) row[(int)Metric.Fan] = cpuFan.Value;

            // Datenträger: wärmster Datenträger
            var disks = list.Where(r => r.HwKind == HwKind.Storage && r.Kind == SKind.Temperature && Valid(r.Value, 5, 100))
                            .GroupBy(r => r.Hardware).Select(g => g.OrderBy(r => r.Name.Length).First()).OrderByDescending(r => r.Value).ToList();
            if (disks.Count > 0) { row[(int)Metric.DiskTemp] = disks[0].Value; names[3] = disks[0].Hardware; }
            else if (!string.IsNullOrEmpty(WinFallback.DiskName)) names[3] = WinFallback.DiskName + " · Temperatur nicht lesbar";

            var mem = list.FirstOrDefault(r => r.HwKind == HwKind.Memory && r.Kind == SKind.Load && r.Name == "Memory");
            if (mem != null) row[(int)Metric.RamLoad] = mem.Value;
            return row;
        }

        static bool Has(string s, string part) => s.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0;

        static float Pick(List<SensorReading> list, string[] names, bool maxFallback)
        {
            foreach (var n in names)
            {
                var r = list.FirstOrDefault(x => x.Name.Equals(n, StringComparison.OrdinalIgnoreCase) && !float.IsNaN(x.Value));
                if (r != null) return r.Value;
            }
            var valid = list.Where(x => !float.IsNaN(x.Value)).ToList();
            if (valid.Count == 0) return float.NaN;
            return maxFallback ? valid.Max(x => x.Value) : valid[0].Value;
        }

        public void Dispose()
        {
            running = false; wake.Set();
            try { thread?.Join(2000); } catch { }
            source.Dispose();
        }
    }
}
