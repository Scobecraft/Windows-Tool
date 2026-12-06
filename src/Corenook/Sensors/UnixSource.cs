using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Corenook.Core;

namespace Corenook.Sensors
{
    /// <summary>
    /// Echte Sensoren unter Linux und macOS – ohne Treiber und ohne Administratorrechte.
    /// Linux: /sys/class/hwmon (CPU, Grafik, NVMe, Mainboard, Lüfter), /sys/class/thermal, /proc/stat, /proc/meminfo, nvidia-smi.
    /// macOS: Prozessorlast über den Mach-Kernel, Arbeitsspeicher über vm_stat, Temperaturen über die HID-Sensoren
    /// (Apple Silicon), Grafiklast über ioreg.
    /// </summary>
    public sealed class UnixSource : ISensorSource
    {
        public string Description => AppInfo.IsMac ? "macOS-Sensoren" : "Linux-Sensoren (hwmon)";
        string cpuName = "Prozessor", gpuName;
        readonly Dictionary<string, (float min, float max)> mm = new Dictionary<string, (float, float)>();

        public void Open()
        {
            try { cpuName = AppInfo.IsMac ? Run("sysctl", "-n machdep.cpu.brand_string").Trim() : CpuNameLinux(); } catch { }
            if (string.IsNullOrWhiteSpace(cpuName)) cpuName = "Prozessor";
            try { gpuName = AppInfo.IsMac ? MacGpuName() : null; } catch { }
            Log.Write("Sensoren: " + Description + ", CPU " + cpuName);
        }

        public void Read(List<SensorReading> into)
        {
            try { if (AppInfo.IsMac) ReadMac(into); else ReadLinux(into); }
            catch (Exception ex) { Log.Write("Sensoren lesen: " + ex.Message); }
            foreach (var r in into)
            {
                if (float.IsNaN(r.Value)) continue;
                if (!mm.TryGetValue(r.Id, out var m)) m = (r.Value, r.Value);
                m = (Math.Min(m.min, r.Value), Math.Max(m.max, r.Value)); mm[r.Id] = m; r.Min = m.min; r.Max = m.max;
            }
        }

        static void Add(List<SensorReading> into, string hw, HwKind hk, SKind k, string name, float v, bool integrated = false)
        {
            if (float.IsNaN(v) || float.IsInfinity(v)) return;
            into.Add(new SensorReading { Id = "unix/" + hk + "/" + hw + "/" + k + "/" + name, Hardware = hw, HwKind = hk, Kind = k, Name = name, Value = v, Integrated = integrated });
        }

        // ================= Linux =================
        long[] lastStat;
        static string CpuNameLinux()
        {
            foreach (var l in File.ReadLines("/proc/cpuinfo"))
                if (l.StartsWith("model name", StringComparison.OrdinalIgnoreCase) || l.StartsWith("Model", StringComparison.Ordinal) || l.StartsWith("Hardware", StringComparison.Ordinal))
                { int i = l.IndexOf(':'); if (i > 0) return l.Substring(i + 1).Trim(); }
            return "Prozessor";
        }
        static string ReadText(string p) { try { return File.ReadAllText(p).Trim(); } catch { return null; } }
        static float ReadNum(string p, float div = 1) => float.TryParse(ReadText(p), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v / div : float.NaN;

        static readonly string[] CpuChips = { "coretemp", "k10temp", "zenpower", "cpu_thermal", "cpu-thermal", "soc_thermal", "x86_pkg_temp" };
        static readonly string[] GpuChips = { "amdgpu", "radeon", "nouveau", "i915", "xe" };
        static readonly string[] DiskChips = { "nvme", "drivetemp" };

        void ReadLinux(List<SensorReading> into)
        {
            // ---- Prozessorlast aus /proc/stat ----
            var line = File.ReadLines("/proc/stat").FirstOrDefault(x => x.StartsWith("cpu "));
            if (line != null)
            {
                var v = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Skip(1).Select(x => long.TryParse(x, out var n) ? n : 0).ToArray();
                if (lastStat != null && v.Length >= 5)
                {
                    long idle = v[3] + (v.Length > 4 ? v[4] : 0), total = v.Sum();
                    long pIdle = lastStat[3] + (lastStat.Length > 4 ? lastStat[4] : 0), pTotal = lastStat.Sum();
                    if (total > pTotal) Add(into, cpuName, HwKind.Cpu, SKind.Load, "CPU Total", 100f * (1 - (float)(idle - pIdle) / (total - pTotal)));
                }
                lastStat = v;
            }
            // ---- Takt ----
            var freqs = new List<float>();
            try { foreach (var d in Directory.GetDirectories("/sys/devices/system/cpu", "cpu*")) { float f = ReadNum(Path.Combine(d, "cpufreq/scaling_cur_freq"), 1000); if (!float.IsNaN(f)) freqs.Add(f); } } catch { }
            if (freqs.Count > 0) Add(into, cpuName, HwKind.Cpu, SKind.Clock, "CPU Clock", freqs.Average());
            // ---- Arbeitsspeicher ----
            try
            {
                var mem = File.ReadLines("/proc/meminfo").Select(l => l.Split(':')).Where(p => p.Length == 2).ToDictionary(p => p[0].Trim(), p => float.TryParse(p[1].Replace("kB", "").Trim(), out var n) ? n : float.NaN);
                if (mem.TryGetValue("MemTotal", out var tot) && mem.TryGetValue("MemAvailable", out var av) && tot > 0) Add(into, "Arbeitsspeicher", HwKind.Memory, SKind.Load, "Memory", 100f * (1 - av / tot));
            }
            catch { }
            // ---- hwmon ----
            bool cpuTemp = false;
            if (Directory.Exists("/sys/class/hwmon"))
                foreach (var d in Directory.GetDirectories("/sys/class/hwmon").OrderBy(x => x))
                {
                    string chip = ReadText(Path.Combine(d, "name")) ?? "";
                    string dev = chip;
                    HwKind kind = CpuChips.Contains(chip) ? HwKind.Cpu : GpuChips.Contains(chip) ? HwKind.Gpu : DiskChips.Contains(chip) ? HwKind.Storage : HwKind.Board;
                    string hw = kind == HwKind.Cpu ? cpuName : kind == HwKind.Gpu ? GpuNameFor(d, chip) : kind == HwKind.Storage ? DiskNameFor(d, chip) : BoardName();
                    string[] files; try { files = Directory.GetFiles(d); } catch { continue; }
                    foreach (var f in files.Where(x => Path.GetFileName(x).StartsWith("temp") && x.EndsWith("_input")).OrderBy(x => x))
                    {
                        float c = ReadNum(f, 1000);
                        if (!(c > -40 && c < 150)) continue;
                        string label = ReadText(f.Replace("_input", "_label")) ?? "";
                        string name = kind == HwKind.Cpu ? (label.StartsWith("Package") || label == "Tctl" || label == "Tdie" || label.Length == 0 ? "CPU Package" : "Core " + label)
                                    : kind == HwKind.Gpu ? (label.IndexOf("junction", StringComparison.OrdinalIgnoreCase) >= 0 ? "GPU Hot Spot" : label.IndexOf("mem", StringComparison.OrdinalIgnoreCase) >= 0 ? "GPU Memory" : "GPU Core")
                                    : kind == HwKind.Storage ? (label.Length == 0 || label == "Composite" ? "Temperature" : label)
                                    : (chip == "acpitz" ? "System" : (label.Length > 0 ? label : chip));
                        Add(into, hw, kind, SKind.Temperature, name, c, kind == HwKind.Gpu && chip == "i915");
                        if (kind == HwKind.Cpu) cpuTemp = true;
                    }
                    foreach (var f in files.Where(x => Path.GetFileName(x).StartsWith("fan") && x.EndsWith("_input")).OrderBy(x => x))
                    {
                        float rpm = ReadNum(f); if (float.IsNaN(rpm) || rpm < 0) continue;
                        string label = ReadText(f.Replace("_input", "_label"));
                        Add(into, kind == HwKind.Gpu ? hw : BoardName(), kind == HwKind.Gpu ? HwKind.Gpu : HwKind.Board, SKind.Fan, string.IsNullOrEmpty(label) ? (kind == HwKind.Cpu ? "CPU Fan" : "Fan " + Path.GetFileName(f).Substring(3).Replace("_input", "")) : label, rpm);
                    }
                    foreach (var f in files.Where(x => Path.GetFileName(x).StartsWith("power") && (x.EndsWith("_average") || x.EndsWith("_input"))).Take(1))
                    {
                        float w = ReadNum(f, 1000000);
                        if (w > 0 && w < 1000) Add(into, hw, kind, SKind.Power, kind == HwKind.Gpu ? "GPU Package" : "Package", w);
                    }
                    if (kind == HwKind.Gpu)
                    {
                        float busy = ReadNum(Path.Combine(d, "device/gpu_busy_percent"));
                        if (!float.IsNaN(busy)) Add(into, hw, HwKind.Gpu, SKind.Load, "GPU Core", busy);
                    }
                }
            // ---- Thermalzonen, falls hwmon keine CPU-Temperatur kennt (z. B. ARM-Boards) ----
            if (!cpuTemp && Directory.Exists("/sys/class/thermal"))
                foreach (var z in Directory.GetDirectories("/sys/class/thermal", "thermal_zone*"))
                {
                    string type = ReadText(Path.Combine(z, "type")) ?? "";
                    float c = ReadNum(Path.Combine(z, "temp"), 1000);
                    if (!(c > 0 && c < 150)) continue;
                    bool isCpu = type.IndexOf("cpu", StringComparison.OrdinalIgnoreCase) >= 0 || type.IndexOf("pkg", StringComparison.OrdinalIgnoreCase) >= 0 || type.IndexOf("soc", StringComparison.OrdinalIgnoreCase) >= 0;
                    Add(into, isCpu ? cpuName : BoardName(), isCpu ? HwKind.Cpu : HwKind.Board, SKind.Temperature, isCpu ? "CPU Package" : type, c);
                }
            // ---- NVIDIA (proprietärer Treiber hat kein hwmon) ----
            NvidiaSmi(into);
        }

        string boardName;
        string BoardName()
        {
            if (boardName != null) return boardName;
            string v = ReadText("/sys/class/dmi/id/board_vendor"), n = ReadText("/sys/class/dmi/id/board_name"), p = ReadText("/sys/class/dmi/id/product_name");
            boardName = ((v ?? "") + " " + (string.IsNullOrEmpty(n) ? p : n)).Trim();
            if (boardName.Length == 0) boardName = "Mainboard";
            return boardName;
        }
        readonly Dictionary<string, string> devNames = new Dictionary<string, string>();
        string GpuNameFor(string hwmon, string chip)
        {
            if (devNames.TryGetValue(hwmon, out var n)) return n;
            n = chip == "amdgpu" || chip == "radeon" ? "AMD Radeon" : chip == "nouveau" ? "NVIDIA" : "Intel Grafik";
            try
            {
                var slot = Path.GetFileName(ReadLink(Path.Combine(hwmon, "device")) ?? "");
                var o = Run("lspci", "-s " + slot);
                int i = o.IndexOf(": "); if (i > 0) n = o.Substring(i + 2).Trim().Replace("Advanced Micro Devices, Inc. ", "").Replace("[AMD/ATI] ", "");
            }
            catch { }
            return devNames[hwmon] = n;
        }
        string DiskNameFor(string hwmon, string chip)
        {
            if (devNames.TryGetValue(hwmon, out var n)) return n;
            n = ReadText(Path.Combine(hwmon, "device/model")) ?? ReadText(Path.Combine(hwmon, "device/device/model"));
            if (string.IsNullOrEmpty(n)) n = chip == "nvme" ? "NVMe-SSD" : "Laufwerk";
            return devNames[hwmon] = n.Trim();
        }
        static string ReadLink(string p) { try { var o = Run("readlink", "-f " + p); return o.Trim(); } catch { return null; } }

        DateTime nvLast = DateTime.MinValue; string nvOut; bool nvMissing;
        void NvidiaSmi(List<SensorReading> into)
        {
            if (nvMissing) return;
            if ((DateTime.Now - nvLast).TotalSeconds >= 2)
            {
                nvLast = DateTime.Now;
                try { nvOut = Run("nvidia-smi", "--query-gpu=name,temperature.gpu,utilization.gpu,power.draw,fan.speed --format=csv,noheader,nounits", 3000); }
                catch { nvMissing = true; return; }
            }
            foreach (var l in (nvOut ?? "").Split('\n'))
            {
                var p = l.Split(',').Select(x => x.Trim()).ToArray(); if (p.Length < 4) continue;
                float F(string s) => float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : float.NaN;
                Add(into, p[0], HwKind.Gpu, SKind.Temperature, "GPU Core", F(p[1]));
                Add(into, p[0], HwKind.Gpu, SKind.Load, "GPU Core", F(p[2]));
                Add(into, p[0], HwKind.Gpu, SKind.Power, "GPU Package", F(p[3]));
            }
        }

        // ================= macOS =================
        [DllImport("/usr/lib/libSystem.dylib")] static extern IntPtr mach_host_self();
        [DllImport("/usr/lib/libSystem.dylib")] static extern int host_statistics(IntPtr host, int flavor, int[] info, ref int count);
        uint[] lastTicks;
        DateTime vmLast = DateTime.MinValue, gpuLast = DateTime.MinValue; float ramPct = float.NaN, gpuPct = float.NaN;
        MacHid hid; bool hidFailed;

        void ReadMac(List<SensorReading> into)
        {
            // Prozessorlast: HOST_CPU_LOAD_INFO (user, system, idle, nice)
            try
            {
                var info = new int[4]; int count = 4;
                if (host_statistics(mach_host_self(), 3, info, ref count) == 0)
                {
                    var t = info.Select(x => (uint)x).ToArray();
                    if (lastTicks != null)
                    {
                        double busy = (t[0] - lastTicks[0]) + (t[1] - lastTicks[1]) + (t[3] - lastTicks[3]), idle = t[2] - lastTicks[2];
                        if (busy + idle > 0) Add(into, cpuName, HwKind.Cpu, SKind.Load, "CPU Total", (float)(100 * busy / (busy + idle)));
                    }
                    lastTicks = t;
                }
            }
            catch { }
            // Arbeitsspeicher (alle 5 s)
            if ((DateTime.Now - vmLast).TotalSeconds >= 5) { vmLast = DateTime.Now; try { ramPct = MacRam(); } catch { } }
            Add(into, "Arbeitsspeicher", HwKind.Memory, SKind.Load, "Memory", ramPct);
            // Grafiklast (alle 2 s)
            if ((DateTime.Now - gpuLast).TotalSeconds >= 2)
            {
                gpuLast = DateTime.Now;
                try
                {
                    var o = Run("ioreg", "-r -d 1 -c IOAccelerator", 3000);
                    var m = System.Text.RegularExpressions.Regex.Match(o, "\"Device Utilization %\"=(\\d+)");
                    gpuPct = m.Success ? float.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : float.NaN;
                }
                catch { }
            }
            if (gpuName != null) Add(into, gpuName, HwKind.Gpu, SKind.Load, "GPU Core", gpuPct, true);
            // Temperaturen über die HID-Sensoren (Apple Silicon)
            if (!hidFailed)
            {
                try
                {
                    if (hid == null) hid = new MacHid();
                    var temps = hid.Read();
                    var cpu = temps.Where(x => x.name.StartsWith("PMU tdie", StringComparison.OrdinalIgnoreCase) || x.name.StartsWith("pACC", StringComparison.OrdinalIgnoreCase) || x.name.StartsWith("eACC", StringComparison.OrdinalIgnoreCase)).Select(x => x.c).Where(c => c > 0 && c < 130).ToList();
                    if (cpu.Count > 0) { Add(into, cpuName, HwKind.Cpu, SKind.Temperature, "CPU Package", cpu.Max()); Add(into, cpuName, HwKind.Cpu, SKind.Temperature, "Core Average", cpu.Average()); }
                    var gpu = temps.Where(x => x.name.IndexOf("GPU", StringComparison.OrdinalIgnoreCase) >= 0).Select(x => x.c).Where(c => c > 0 && c < 130).ToList();
                    if (gpu.Count > 0 && gpuName != null) Add(into, gpuName, HwKind.Gpu, SKind.Temperature, "GPU Core", gpu.Max(), true);
                    else if (cpu.Count > 0 && gpuName != null) Add(into, gpuName, HwKind.Gpu, SKind.Temperature, "GPU Core", cpu.Max(), true); // integriert: Chip-Temperatur
                    var nand = temps.Where(x => x.name.IndexOf("NAND", StringComparison.OrdinalIgnoreCase) >= 0).Select(x => x.c).Where(c => c > 0 && c < 100).ToList();
                    if (nand.Count > 0) Add(into, "Apple SSD", HwKind.Storage, SKind.Temperature, "Temperature", nand.Max());
                    var dev = temps.Where(x => x.name.StartsWith("PMU tdev", StringComparison.OrdinalIgnoreCase)).Select(x => x.c).Where(c => c > 0 && c < 120).ToList();
                    if (dev.Count > 0) Add(into, MacModel(), HwKind.Board, SKind.Temperature, "System", dev.Average());
                }
                catch (Exception ex) { hidFailed = true; Log.Write("macOS-Temperaturen nicht lesbar: " + ex.Message); }
            }
        }

        static float MacRam()
        {
            long total = long.Parse(Run("sysctl", "-n hw.memsize").Trim(), CultureInfo.InvariantCulture);
            var o = Run("vm_stat", "");
            long page = 4096; var pm = System.Text.RegularExpressions.Regex.Match(o, "page size of (\\d+)"); if (pm.Success) page = long.Parse(pm.Groups[1].Value);
            long P(string key) { var m = System.Text.RegularExpressions.Regex.Match(o, key + ":\\s+(\\d+)"); return m.Success ? long.Parse(m.Groups[1].Value) : 0; }
            long used = (P("Pages active") + P("Pages wired down") + P("Pages occupied by compressor")) * page;
            return total > 0 ? 100f * used / total : float.NaN;
        }
        static string MacGpuName()
        {
            var o = Run("system_profiler", "SPDisplaysDataType", 8000);
            var m = System.Text.RegularExpressions.Regex.Match(o, "Chipset Model:\\s*(.+)");
            return m.Success ? m.Groups[1].Value.Trim() : "Apple Grafik";
        }
        static string macModel;
        static string MacModel() { if (macModel == null) { try { macModel = Run("sysctl", "-n hw.model").Trim(); } catch { } if (string.IsNullOrEmpty(macModel)) macModel = "Mac"; } return macModel; }

        /// <summary>Kurz ein Programm starten und die Ausgabe lesen.</summary>
        public static string Run(string exe, string args, int timeoutMs = 5000)
        {
            using (var p = Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true }))
            {
                var o = p.StandardOutput.ReadToEndAsync();
                if (!p.WaitForExit(timeoutMs)) { try { p.Kill(); } catch { } throw new TimeoutException(exe); }
                return o.Result;
            }
        }

        public int SetFans(float? percent) => 0;
        public List<FanControlInfo> Controls(List<SensorReading> readings) => new List<FanControlInfo>();
        public bool SetControl(string id, float? percent) => false;
        public void Dispose() { try { hid?.Dispose(); } catch { } }
    }

    /// <summary>Temperatursensoren auf Apple-Silicon-Macs über IOHIDEventSystemClient (dieselbe Quelle wie die Aktivitätsanzeige-Tools).</summary>
    sealed class MacHid : IDisposable
    {
        const string IOKit = "/System/Library/Frameworks/IOKit.framework/IOKit";
        const string CF = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
        [DllImport(IOKit)] static extern IntPtr IOHIDEventSystemClientCreate(IntPtr allocator);
        [DllImport(IOKit)] static extern int IOHIDEventSystemClientSetMatching(IntPtr client, IntPtr matching);
        [DllImport(IOKit)] static extern IntPtr IOHIDEventSystemClientCopyServices(IntPtr client);
        [DllImport(IOKit)] static extern IntPtr IOHIDServiceClientCopyProperty(IntPtr service, IntPtr key);
        [DllImport(IOKit)] static extern IntPtr IOHIDServiceClientCopyEvent(IntPtr service, long type, int options, long timestamp);
        [DllImport(IOKit)] static extern double IOHIDEventGetFloatValue(IntPtr ev, int field);
        [DllImport(CF)] static extern IntPtr CFStringCreateWithCString(IntPtr alloc, string s, uint encoding);
        [DllImport(CF)] static extern IntPtr CFNumberCreate(IntPtr alloc, int type, ref int value);
        [DllImport(CF)] static extern IntPtr CFDictionaryCreate(IntPtr alloc, IntPtr[] keys, IntPtr[] values, long count, IntPtr keyCb, IntPtr valueCb);
        [DllImport(CF)] static extern long CFArrayGetCount(IntPtr arr);
        [DllImport(CF)] static extern IntPtr CFArrayGetValueAtIndex(IntPtr arr, long i);
        [DllImport(CF)] static extern bool CFStringGetCString(IntPtr s, byte[] buf, long size, uint encoding);
        [DllImport(CF)] static extern void CFRelease(IntPtr p);
        [DllImport("/usr/lib/libSystem.dylib")] static extern IntPtr dlopen(string path, int mode);
        [DllImport("/usr/lib/libSystem.dylib")] static extern IntPtr dlsym(IntPtr handle, string name);
        const uint Utf8 = 0x08000100;
        const int TemperatureEvent = 15;
        readonly IntPtr client, productKey;

        public MacHid()
        {
            client = IOHIDEventSystemClientCreate(IntPtr.Zero);
            if (client == IntPtr.Zero) throw new InvalidOperationException("IOHIDEventSystemClientCreate fehlgeschlagen");
            var cf = dlopen(CF, 1);
            IntPtr keyCb = dlsym(cf, "kCFTypeDictionaryKeyCallBacks"), valCb = dlsym(cf, "kCFTypeDictionaryValueCallBacks");
            int page = 0xff00, usage = 5; // Apple-Herstellerseite, Temperatursensoren
            var keys = new[] { CFStringCreateWithCString(IntPtr.Zero, "PrimaryUsagePage", Utf8), CFStringCreateWithCString(IntPtr.Zero, "PrimaryUsage", Utf8) };
            var vals = new[] { CFNumberCreate(IntPtr.Zero, 9, ref page), CFNumberCreate(IntPtr.Zero, 9, ref usage) };
            var dict = CFDictionaryCreate(IntPtr.Zero, keys, vals, 2, keyCb, valCb);
            IOHIDEventSystemClientSetMatching(client, dict);
            productKey = CFStringCreateWithCString(IntPtr.Zero, "Product", Utf8);
        }

        public List<(string name, float c)> Read()
        {
            var res = new List<(string, float)>();
            var services = IOHIDEventSystemClientCopyServices(client);
            if (services == IntPtr.Zero) return res;
            try
            {
                long n = CFArrayGetCount(services);
                var buf = new byte[256];
                for (long i = 0; i < n; i++)
                {
                    var svc = CFArrayGetValueAtIndex(services, i);
                    var nameRef = IOHIDServiceClientCopyProperty(svc, productKey);
                    string name = "";
                    if (nameRef != IntPtr.Zero) { if (CFStringGetCString(nameRef, buf, buf.Length, Utf8)) name = System.Text.Encoding.UTF8.GetString(buf, 0, Array.IndexOf(buf, (byte)0) is int z && z >= 0 ? z : buf.Length); CFRelease(nameRef); }
                    var ev = IOHIDServiceClientCopyEvent(svc, TemperatureEvent, 0, 0);
                    if (ev == IntPtr.Zero) continue;
                    double c = IOHIDEventGetFloatValue(ev, TemperatureEvent << 16);
                    CFRelease(ev);
                    if (c > 0 && c < 150) res.Add((name, (float)c));
                }
            }
            finally { CFRelease(services); }
            return res;
        }
        public void Dispose() { }
    }
}
