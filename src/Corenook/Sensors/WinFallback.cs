using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using Corenook.Core;

namespace Corenook.Sensors
{
    /// <summary>
    /// Ergänzt fehlende Werte aus Windows-eigenen Quellen – ohne Treiber und auf jeder Prozessor-Architektur
    /// (ARM64 wie Snapdragon, x86, x64). Greift nur dort, wo LibreHardwareMonitor nichts liefert:
    /// CPU-Temperatur über ACPI-Thermalzonen, CPU-Last und -Takt über Leistungsindikatoren,
    /// Grafik-Last über „GPU Engine“, Arbeitsspeicher über GlobalMemoryStatusEx und SSD-Temperatur über die Windows-Speicherverwaltung.
    /// </summary>
    public sealed class WinFallback : IDisposable
    {
        sealed class Zone { public string Name; public PerformanceCounter Pc; public bool Precise; }
        readonly List<Zone> zones = new List<Zone>();
        PerformanceCounter cpuUtil, cpuPerf;
        float baseMhz = float.NaN;
        string cpuName, gpuName; bool gpuIntegrated;
        readonly Dictionary<string, PerformanceCounter> gpuEngines = new Dictionary<string, PerformanceCounter>();
        DateTime gpuEnum = DateTime.MinValue, diskRead = DateTime.MinValue;
        List<(string name, float temp)> diskTemps = new List<(string, float)>();
        bool opened;
        volatile bool diskBusy;
        /// <summary>Welche Werte zuletzt aus Windows-Quellen kamen (für die Anzeige der Quelle).</summary>
        public readonly HashSet<string> Used = new HashSet<string>();

        public void Open()
        {
            if (opened || !AppInfo.IsWindows) return;
            opened = true;
            try
            {
                using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0"))
                {
                    cpuName = (k?.GetValue("ProcessorNameString") as string)?.Trim();
                    if (k?.GetValue("~MHz") is int mhz && mhz > 0) baseMhz = mhz;
                }
            }
            catch { }
            try
            {
                if (PerformanceCounterCategory.Exists("Thermal Zone Information"))
                {
                    var cat = new PerformanceCounterCategory("Thermal Zone Information");
                    foreach (var inst in cat.GetInstanceNames().OrderBy(x => x))
                    {
                        bool precise = cat.CounterExists("High Precision Temperature");
                        var pc = new PerformanceCounter("Thermal Zone Information", precise ? "High Precision Temperature" : "Temperature", inst, true);
                        zones.Add(new Zone { Name = inst, Pc = pc, Precise = precise });
                    }
                }
            }
            catch (Exception ex) { Log.Write("Thermalzonen: " + ex.Message); }
            try { cpuUtil = new PerformanceCounter("Processor Information", "% Processor Utility", "_Total", true); cpuUtil.NextValue(); }
            catch { try { cpuUtil = new PerformanceCounter("Processor", "% Processor Time", "_Total", true); cpuUtil.NextValue(); } catch { cpuUtil = null; } }
            try { cpuPerf = new PerformanceCounter("Processor Information", "% Processor Performance", "_Total", true); cpuPerf.NextValue(); } catch { cpuPerf = null; }
            try
            {
                using (var s = new System.Management.ManagementObjectSearcher("SELECT Name, PNPDeviceID FROM Win32_VideoController"))
                    foreach (System.Management.ManagementObject o in s.Get())
                    {
                        var n = (o["Name"] as string ?? "").Trim();
                        if (n.Length == 0 || n.IndexOf("Basic", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Remote", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                        if (gpuName == null) gpuName = n;
                    }
            }
            catch { }
            gpuIntegrated = gpuName != null && (Has(gpuName, "Adreno") || Has(gpuName, "Qualcomm") || Has(gpuName, "Intel") && !Has(gpuName, "Arc A") && !Has(gpuName, "Arc B") || Has(gpuName, "Radeon(TM) Graphics") || Has(gpuName, "Radeon Graphics") || Has(gpuName, "Mali"));
            Log.Write("Windows-Sensoren: " + zones.Count + " Thermalzone(n), CPU-Last " + (cpuUtil != null ? "ja" : "nein") + ", Architektur " + Platform.Describe());
        }

        static bool Has(string s, string p) => s != null && s.IndexOf(p, StringComparison.OrdinalIgnoreCase) >= 0;
        static bool Ok(float v, float lo, float hi) => !float.IsNaN(v) && v > lo && v < hi;

        /// <summary>Liest die Thermalzonen in °C. Zonen mit unmöglichen Werten werden übersprungen.</summary>
        public List<(string name, float c)> ZoneTemps()
        {
            var res = new List<(string, float)>();
            foreach (var z in zones)
            {
                try
                {
                    float raw = z.Pc.NextValue();
                    float c = z.Precise ? raw / 10f - 273.15f : raw - 273.15f;
                    if (Ok(c, 5, 125)) res.Add((Clean(z.Name), c));
                }
                catch { }
            }
            return res;
        }
        static string Clean(string inst) { var n = inst.Replace("\\_TZ.", "").Replace("_TZ.", "").Trim('\\', '.', ' '); return n.Length == 0 ? inst : n; }
        static bool CpuZone(string n) => Has(n, "CPU") || Has(n, "PROC") || Has(n, "TCPU") || Has(n, "SOC") || Has(n, "PKG") || Has(n, "CPUZ");

        public void Fill(List<SensorReading> list)
        {
            if (!opened) return;
            Used.Clear();
            var cpuHw = list.FirstOrDefault(r => r.HwKind == HwKind.Cpu)?.Hardware ?? cpuName ?? "Prozessor";
            void Add(string hw, HwKind k, SKind sk, string name, float v, bool integrated = false)
                => list.Add(new SensorReading { Id = "win/" + hw + "/" + name + "/" + sk, Hardware = hw, HwKind = k, Kind = sk, Name = name, Value = v, Min = v, Max = v, Integrated = integrated });

            // ---- Temperaturen aus ACPI-Thermalzonen ----
            bool cpuTemp = list.Any(r => r.HwKind == HwKind.Cpu && r.Kind == SKind.Temperature && Ok(r.Value, 5, 125));
            bool boardTemp = list.Any(r => r.HwKind == HwKind.Board && r.Kind == SKind.Temperature && Ok(r.Value, 10, 110));
            if ((!cpuTemp || !boardTemp) && zones.Count > 0)
            {
                var zt = ZoneTemps();
                if (zt.Count > 0)
                {
                    var cpuZ = zt.Where(z => CpuZone(z.name)).OrderByDescending(z => z.c).FirstOrDefault();
                    if (cpuZ.name == null) cpuZ = zt.OrderByDescending(z => z.c).First();
                    if (!cpuTemp) { Add(cpuHw, HwKind.Cpu, SKind.Temperature, "CPU (Windows-Thermalzone)", cpuZ.c); Used.Add("cpu-temp"); }
                    // Weitere Zonen als Gehäuse-/Mainboard-Temperatur (typisch bei Laptops ohne Super-I/O-Chip)
                    var rest = zt.Where(z => z.name != cpuZ.name).ToList();
                    if (!boardTemp && rest.Count > 0)
                    {
                        foreach (var z in rest) Add("Thermalzonen (Windows)", HwKind.Board, SKind.Temperature, "System " + z.name, z.c);
                        Used.Add("board-temp");
                    }
                }
            }

            // ---- Grafik-Temperatur ----
            // Integrierte Grafik (Adreno, Intel, Radeon Graphics) sitzt im selben Chip wie die CPU.
            // Gibt es keinen eigenen Sensor, zeigt Corenook die Chip-Temperatur – gekennzeichnet als „Chip-Temperatur“.
            var gpusNow = list.Where(r => r.HwKind == HwKind.Gpu).ToList();
            bool onlyIntegrated = gpusNow.Count == 0 ? gpuIntegrated : gpusNow.All(r => r.Integrated);
            bool gpuTemp = gpusNow.Any(r => r.Kind == SKind.Temperature && Ok(r.Value, 5, 125));
            if (!gpuTemp && onlyIntegrated && (gpusNow.Count > 0 || gpuName != null))
            {
                string gHw = gpusNow.FirstOrDefault()?.Hardware ?? gpuName;
                var gz = zones.Count > 0 ? ZoneTemps().Where(z => Has(z.name, "GPU") || Has(z.name, "GFX")).OrderByDescending(z => z.c).FirstOrDefault() : default;
                float chip = list.Where(r => r.HwKind == HwKind.Cpu && r.Kind == SKind.Temperature && Ok(r.Value, 5, 125)).Select(r => r.Value).DefaultIfEmpty(float.NaN).Max();
                float v = gz.name != null ? gz.c : chip;
                if (!float.IsNaN(v)) { Add(gHw, HwKind.Gpu, SKind.Temperature, gz.name != null ? "GPU (Windows-Thermalzone)" : "GPU (Chip-Temperatur)", v, true); Used.Add(gz.name != null ? "gpu-temp" : "gpu-temp-shared"); }
            }

            // ---- Prozessor-Last und -Takt ----
            if (!list.Any(r => r.HwKind == HwKind.Cpu && r.Kind == SKind.Load && r.Name == "CPU Total") && cpuUtil != null)
            {
                try { Add(cpuHw, HwKind.Cpu, SKind.Load, "CPU Total", Math.Max(0, Math.Min(100, cpuUtil.NextValue()))); Used.Add("cpu-load"); } catch { }
            }
            if (!list.Any(r => r.HwKind == HwKind.Cpu && r.Kind == SKind.Clock) && cpuPerf != null && !float.IsNaN(baseMhz))
            {
                try { var mhz = cpuPerf.NextValue() / 100f * baseMhz; if (Ok(mhz, 100, 10000)) { Add(cpuHw, HwKind.Cpu, SKind.Clock, "Kerne (Durchschnitt)", mhz); Used.Add("cpu-clock"); } } catch { }
            }

            // ---- Grafik-Last über die Windows-Leistungsindikatoren (z. B. Adreno auf Snapdragon) ----
            if (!list.Any(r => r.HwKind == HwKind.Gpu) && gpuName != null)
            {
                float g = GpuLoad();
                if (!float.IsNaN(g)) { Add(gpuName, HwKind.Gpu, SKind.Load, "GPU Core", g, gpuIntegrated); Used.Add("gpu-load"); }
            }

            // ---- Arbeitsspeicher ----
            if (!list.Any(r => r.HwKind == HwKind.Memory && r.Kind == SKind.Load && r.Name == "Memory"))
            {
                var m = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX)) };
                try { if (GlobalMemoryStatusEx(ref m)) { Add("Arbeitsspeicher", HwKind.Memory, SKind.Load, "Memory", m.dwMemoryLoad); Used.Add("ram"); } } catch { }
            }

            // ---- SSD-Temperatur über die Windows-Speicherverwaltung (alle 30 s) ----
            if (!list.Any(r => r.HwKind == HwKind.Storage && r.Kind == SKind.Temperature && Ok(r.Value, 5, 100)))
            {
                // Im Hintergrund lesen: die Abfragen (v. a. PowerShell beim ersten Mal) dürfen die Live-Werte nicht aufhalten
                if ((DateTime.Now - diskRead).TotalSeconds > 30 && !diskBusy)
                {
                    diskRead = DateTime.Now; diskBusy = true;
                    System.Threading.Tasks.Task.Run(() => { try { diskTemps = ReadDiskTemps(); } catch { } finally { diskBusy = false; } });
                }
                foreach (var d in diskTemps) Add(d.name, HwKind.Storage, SKind.Temperature, "Temperature", d.temp);
                if (diskTemps.Count > 0) Used.Add("disk-temp");
            }
        }

        float GpuLoad()
        {
            try
            {
                if ((DateTime.Now - gpuEnum).TotalSeconds > 10)
                {
                    gpuEnum = DateTime.Now;
                    if (!PerformanceCounterCategory.Exists("GPU Engine")) return float.NaN;
                    var names = new PerformanceCounterCategory("GPU Engine").GetInstanceNames().Where(n => n.EndsWith("engtype_3D", StringComparison.OrdinalIgnoreCase)).ToList();
                    foreach (var old in gpuEngines.Keys.Except(names).ToList()) { try { gpuEngines[old].Dispose(); } catch { } gpuEngines.Remove(old); }
                    foreach (var n in names.Where(n => !gpuEngines.ContainsKey(n)))
                        try { var pc = new PerformanceCounter("GPU Engine", "Utilization Percentage", n, true); pc.NextValue(); gpuEngines[n] = pc; } catch { }
                }
                if (gpuEngines.Count == 0) return float.NaN;
                // Pro Grafikchip (luid) aufsummieren, den ausgelastetsten nehmen
                var per = new Dictionary<string, float>();
                foreach (var kv in gpuEngines.ToList())
                {
                    float v; try { v = kv.Value.NextValue(); } catch { continue; }
                    int i = kv.Key.IndexOf("luid_", StringComparison.OrdinalIgnoreCase), j = kv.Key.IndexOf("_phys", StringComparison.OrdinalIgnoreCase);
                    var luid = i >= 0 && j > i ? kv.Key.Substring(i, j - i) : "";
                    per.TryGetValue(luid, out var sum); per[luid] = sum + v;
                }
                return per.Count == 0 ? float.NaN : Math.Min(100, per.Values.Max());
            }
            catch { return float.NaN; }
        }

        // ---- SSD-Temperatur direkt vom Speichertreiber (NVMe/SATA, ab Windows 10, jede Architektur) ----
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr tmpl);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool DeviceIoControl(Microsoft.Win32.SafeHandles.SafeFileHandle h, uint code, byte[] inBuf, int inSize, byte[] outBuf, int outSize, out int returned, IntPtr ov);
        const uint IOCTL_STORAGE_QUERY_PROPERTY = 0x002D1400;
        static byte[] Query(Microsoft.Win32.SafeHandles.SafeFileHandle h, int propertyId, int size)
        {
            var q = new byte[12]; BitConverter.GetBytes(propertyId).CopyTo(q, 0); // QueryType 0 = Standard
            var o = new byte[size];
            return DeviceIoControl(h, IOCTL_STORAGE_QUERY_PROPERTY, q, q.Length, o, o.Length, out int n, IntPtr.Zero) && n >= 8 ? o : null;
        }
        static string Str(byte[] b, int offsetField)
        {
            int off = BitConverter.ToInt32(b, offsetField);
            if (off <= 0 || off >= b.Length) return "";
            int end = off; while (end < b.Length && b[end] != 0) end++;
            return System.Text.Encoding.ASCII.GetString(b, off, end - off).Trim();
        }
        /// <summary>NVMe-Gesundheitswerte (SMART-Logseite 2) über die Protokoll-Abfrage von Windows – so liest auch CrystalDiskInfo.
        /// propertyId 49 = Adapter (stornvme, häufigster Weg), 50 = Gerät. Byte 1–2 der Logseite: Gesamttemperatur in Kelvin.</summary>
        static float NvmeTemp(Microsoft.Win32.SafeHandles.SafeFileHandle h, int propertyId)
        {
            const int hdr = 8, spec = 40, log = 512;
            var buf = new byte[hdr + spec + log];
            BitConverter.GetBytes(propertyId).CopyTo(buf, 0);
            BitConverter.GetBytes(0).CopyTo(buf, 4);       // QueryType = PropertyStandardQuery
            BitConverter.GetBytes(3).CopyTo(buf, 8);       // ProtocolType = NVMe
            BitConverter.GetBytes(2).CopyTo(buf, 12);      // DataType = Logseite
            BitConverter.GetBytes(2).CopyTo(buf, 16);      // Logseite 2 = SMART/Gesundheit
            BitConverter.GetBytes(spec).CopyTo(buf, 24);   // ProtocolDataOffset (ab Beginn von STORAGE_PROTOCOL_SPECIFIC_DATA)
            BitConverter.GetBytes(log).CopyTo(buf, 28);    // ProtocolDataLength
            if (!DeviceIoControl(h, IOCTL_STORAGE_QUERY_PROPERTY, buf, buf.Length, buf, buf.Length, out int n, IntPtr.Zero) || n < hdr + spec) return float.NaN;
            int off = BitConverter.ToInt32(buf, hdr + 16), len = BitConverter.ToInt32(buf, hdr + 20);
            int at = hdr + off;
            if (off <= 0 || len < 3 || at + 3 > buf.Length) return float.NaN;
            int kelvin = BitConverter.ToUInt16(buf, at + 1);
            return kelvin > 273 && kelvin < 400 ? kelvin - 273 : float.NaN;
        }

        /// <summary>Temperatur aus der allgemeinen Abfrage (52 = Gerät, 51 = Adapter).</summary>
        static float TempProperty(Microsoft.Win32.SafeHandles.SafeFileHandle h, int propertyId)
        {
            var t = Query(h, propertyId, 512);
            if (t == null || BitConverter.ToUInt16(t, 12) == 0) return float.NaN;
            float c = BitConverter.ToInt16(t, 26); // erstes STORAGE_TEMPERATURE_INFO.Temperature in °C
            return c > 5 && c < 100 ? c : float.NaN;
        }

        static bool diskLogged;
        /// <summary>Name des ersten Laufwerks – wird auch angezeigt, wenn keine Temperatur lesbar ist.</summary>
        public static string DiskName;

        /// <summary>Temperatur aller physischen Laufwerke: mehrere Treiber-Abfragen nacheinander.</summary>
        public static List<(string, float)> ReadDiskTempsIoctl(List<string> log)
        {
            var res = new List<(string, float)>();
            int missing = 0;
            for (int i = 0; i < 32 && missing < 4; i++)
            {
                bool found = false, opened = false;
                string name = "";
                // Erst ohne Zugriffsrechte, dann Lesen, dann Lesen+Schreiben (NVMe-Abfragen verlangen das bei manchen Treibern)
                foreach (uint access in new uint[] { 0, 0x80000000, 0xC0000000 })
                {
                    if (found) break;
                    try
                    {
                        using (var h = CreateFile(@"\\.\PhysicalDrive" + i, access, 3, IntPtr.Zero, 3 /*OPEN_EXISTING*/, 0, IntPtr.Zero))
                        {
                            if (h.IsInvalid) { int err = Marshal.GetLastWin32Error(); if (err != 2) log.Add("Laufwerk " + i + ": Öffnen mit Rechten " + access.ToString("X") + " fehlgeschlagen (Fehler " + err + ")"); continue; }
                            opened = true;
                            if (name.Length == 0) { var d = Query(h, 0 /*StorageDeviceProperty*/, 1024); name = d != null ? (Str(d, 12) + " " + Str(d, 16)).Trim() : ""; if (name.Length > 0 && DiskName == null) DiskName = name; }
                            foreach (var (how, read) in new (string, Func<float>)[]
                            {
                                ("Temperaturabfrage Gerät", () => TempProperty(h, 52)),
                                ("Temperaturabfrage Adapter", () => TempProperty(h, 51)),
                                ("NVMe-Gesundheitswerte (Adapter)", () => NvmeTemp(h, 49)),
                                ("NVMe-Gesundheitswerte (Gerät)", () => NvmeTemp(h, 50)),
                            })
                            {
                                float c = float.NaN;
                                try { c = read(); } catch { }
                                if (c > 5 && c < 100)
                                {
                                    res.Add((name.Length > 0 ? name : "Laufwerk " + i, c));
                                    log.Add("Laufwerk " + i + " (" + name + "): " + c + " °C über " + how);
                                    found = true; break;
                                }
                            }
                            if (!found && access == 0xC0000000) log.Add("Laufwerk " + i + " (" + name + "): Treiber liefert keine Temperatur (Fehler " + Marshal.GetLastWin32Error() + ")");
                        }
                    }
                    catch (Exception ex) { log.Add("Laufwerk " + i + ": " + ex.Message); }
                }
                missing = opened ? 0 : missing + 1;
            }
            return res;
        }

        /// <summary>Windows-Speicherverwaltung über PowerShell (Get-StorageReliabilityCounter) – derselbe Weg wie „Einstellungen → Datenträger“.</summary>
        static List<(string, float)> ReadDiskTempsPowerShell(List<string> log)
        {
            var res = new List<(string, float)>();
            var r = Shell.PowerShell("Get-PhysicalDisk | ForEach-Object { $c = $_ | Get-StorageReliabilityCounter -ErrorAction SilentlyContinue; $_.FriendlyName + '|' + $c.Temperature }", 20000);
            foreach (var line in (r.Output ?? "").Split('\n'))
            {
                var p = line.Trim().Split('|');
                if (p.Length < 2) continue;
                if (DiskName == null && p[0].Length > 0) DiskName = p[0];
                if (float.TryParse(p[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var c) && c > 5 && c < 100) res.Add((p[0], c));
            }
            log.Add("PowerShell: " + (res.Count > 0 ? string.Join(", ", res.Select(x => x.Item1 + " " + x.Item2 + " °C")) : "keine Temperatur" + (string.IsNullOrWhiteSpace(r.Output) ? " (keine Ausgabe, Exit " + r.Exit + ")" : " (" + r.Output.Trim().Replace("\r", "").Replace("\n", "; ") + ")")));
            return res;
        }

        static List<(string, float)> ReadDiskTemps()
        {
            var log = new List<string>();
            var res = new List<(string, float)>();
            try { res = ReadDiskTempsIoctl(log); } catch (Exception ex) { log.Add("Treiber: " + ex.Message); }
            if (res.Count == 0)
            {
                try
                {
                    var scope = new System.Management.ManagementScope(@"\\.\root\Microsoft\Windows\Storage");
                    using (var s = new System.Management.ManagementObjectSearcher(scope, new System.Management.ObjectQuery("SELECT * FROM MSFT_PhysicalDisk")))
                        foreach (System.Management.ManagementObject d in s.Get())
                        {
                            string name = (d["FriendlyName"] as string ?? "Datenträger").Trim();
                            if (DiskName == null) DiskName = name;
                            foreach (System.Management.ManagementObject rc in d.GetRelated("MSFT_StorageReliabilityCounter"))
                            {
                                var t = rc["Temperature"];
                                if (t != null) { float c = Convert.ToSingle(t); if (c > 5 && c < 100) res.Add((name, c)); }
                            }
                        }
                    log.Add("Speicherverwaltung (WMI): " + (res.Count > 0 ? "ok" : "keine Temperatur"));
                }
                catch (Exception ex) { log.Add("Speicherverwaltung (WMI): " + ex.Message); }
            }
            if (res.Count == 0 && !diskLogged) // PowerShell nur einmal versuchen – braucht ein paar Sekunden
            {
                try { res = ReadDiskTempsPowerShell(log); } catch (Exception ex) { log.Add("PowerShell: " + ex.Message); }
            }
            if (DiskName == null)
            {
                try
                {
                    using (var s = new System.Management.ManagementObjectSearcher("SELECT Model FROM Win32_DiskDrive"))
                        foreach (System.Management.ManagementObject o in s.Get()) { DiskName = (o["Model"] as string)?.Trim(); if (!string.IsNullOrEmpty(DiskName)) break; }
                }
                catch { }
            }
            if (!diskLogged) { diskLogged = true; Log.Write("SSD-Temperatur: " + (log.Count == 0 ? "keine Laufwerke gefunden" : string.Join("; ", log)) + " | Laufwerk: " + (DiskName ?? "unbekannt")); }
            return res;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct MEMORYSTATUSEX { public uint dwLength, dwMemoryLoad; public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual; }
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX m);

        public void Dispose()
        {
            foreach (var z in zones) try { z.Pc.Dispose(); } catch { }
            foreach (var p in gpuEngines.Values) try { p.Dispose(); } catch { }
            try { cpuUtil?.Dispose(); } catch { }
            try { cpuPerf?.Dispose(); } catch { }
        }
    }
}
