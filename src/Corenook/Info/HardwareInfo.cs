using System;
using System.Collections.Generic;
using System.Linq;
using Corenook.Core;

namespace Corenook.Info
{
    public enum PartKind { Cpu, Gpu, Ram, Board, Storage, Os, Bios, Battery, Other }

    public sealed class Part
    {
        public PartKind Kind; public string Title, Name, Detail;
        public readonly List<(string k, string v)> Props = new List<(string, string)>();
        public double SizeGb;             // RAM/Speicher
        public string Socket = "";
        public bool IsLaptopGpu;
        public DbEntry Db;                // Treffer aus der Hardware-Datenbank
    }

    public sealed class BatteryInfo
    {
        public string Name = "", Maker = "", Chemistry = "";
        public double DesignWh = double.NaN, FullWh = double.NaN, RemainingWh = double.NaN, RateW = double.NaN, VoltageV = double.NaN;
        public int Cycles = -1, ChargePct = -1, RuntimeMin = -1;
        public bool Charging, OnAc;
        public double HealthPct => DesignWh > 0 && FullWh > 0 ? Math.Min(100, FullWh / DesignWh * 100) : double.NaN;
    }

    public sealed class Inventory
    {
        public readonly List<Part> Parts = new List<Part>();
        public BatteryInfo Battery;
        public bool IsLaptop;
        public string Computer = "", Os = "";
        public double RamGb; public int RamModules, RamSpeed, RamConfiguredSpeed; public string RamType = "";
        public bool SystemDriveIsHdd; public string SystemDriveType = "";
        public bool Simulated;
        public Part Cpu => Parts.FirstOrDefault(p => p.Kind == PartKind.Cpu);
        public Part Gpu => Parts.Where(p => p.Kind == PartKind.Gpu).OrderBy(p => p.Db == null ? 1 : 0).ThenByDescending(p => p.Db?.Perf ?? 0).FirstOrDefault();

        static List<Dictionary<string, object>> Query(string ns, string wql)
        {
            var res = new List<Dictionary<string, object>>();
            try
            {
                using (var s = new System.Management.ManagementObjectSearcher(ns, wql))
                    foreach (System.Management.ManagementObject o in s.Get())
                    {
                        var d = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                        foreach (var p in o.Properties) d[p.Name] = p.Value;
                        res.Add(d);
                        o.Dispose();
                    }
            }
            catch (Exception ex) { Log.Write("WMI " + wql + ": " + ex.Message); }
            return res;
        }
        static string S(Dictionary<string, object> d, string k) => d != null && d.TryGetValue(k, out var v) && v != null ? Convert.ToString(v).Trim() : "";
        static double N(Dictionary<string, object> d, string k) { try { return d != null && d.TryGetValue(k, out var v) && v != null ? Convert.ToDouble(v) : double.NaN; } catch { return double.NaN; } }
        static DateTime WmiDate(string s) { try { return System.Management.ManagementDateTimeConverter.ToDateTime(s); } catch { return DateTime.MinValue; } }

        public static Inventory Read(bool demo)
        {
            if (demo) return Demo();
            if (!AppInfo.IsWindows) return UnixInfo.Read();
            var inv = new Inventory();
            const string cim = @"root\CIMV2";
            var cs = Query(cim, "SELECT Manufacturer, Model, PCSystemType FROM Win32_ComputerSystem").FirstOrDefault();
            inv.Computer = (S(cs, "Manufacturer") + " " + S(cs, "Model")).Trim();
            inv.IsLaptop = N(cs, "PCSystemType") == 2;

            foreach (var c in Query(cim, "SELECT Name, NumberOfCores, NumberOfLogicalProcessors, MaxClockSpeed, SocketDesignation, L3CacheSize FROM Win32_Processor"))
            {
                var p = new Part { Kind = PartKind.Cpu, Title = "Prozessor", Name = Clean(S(c, "Name")), Socket = S(c, "SocketDesignation") };
                p.Props.Add(("Kerne / Threads", S(c, "NumberOfCores") + " / " + S(c, "NumberOfLogicalProcessors")));
                p.Props.Add(("Basistakt", (N(c, "MaxClockSpeed") / 1000).ToString("0.0#", AppInfo.De) + " GHz"));
                if (N(c, "L3CacheSize") > 0) p.Props.Add(("L3-Cache", (N(c, "L3CacheSize") / 1024).ToString("0.#", AppInfo.De) + " MB"));
                if (p.Socket.Length > 0) p.Props.Add(("Sockel", p.Socket));
                inv.Parts.Add(p);
            }
            foreach (var g in Query(cim, "SELECT Name, AdapterRAM, DriverVersion, DriverDate, CurrentHorizontalResolution, CurrentVerticalResolution, CurrentRefreshRate FROM Win32_VideoController"))
            {
                var name = Clean(S(g, "Name"));
                if (name.IndexOf("Basic Display", StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf("Remote", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                var p = new Part { Kind = PartKind.Gpu, Title = "Grafikkarte", Name = name, IsLaptopGpu = name.IndexOf("Laptop", StringComparison.OrdinalIgnoreCase) >= 0 };
                // AdapterRAM ist bei >4 GB oft falsch (32 Bit) – der genaue Wert steht in der Registry
                double vram = QueryVramGb(name);
                if (double.IsNaN(vram)) { var ar = N(g, "AdapterRAM"); if (ar > 0) vram = ar / 1073741824.0; }
                if (!double.IsNaN(vram)) p.Props.Add(("Grafikspeicher", vram.ToString("0", AppInfo.De) + " GB"));
                p.SizeGb = double.IsNaN(vram) ? 0 : vram;
                p.Props.Add(("Treiber", S(g, "DriverVersion") + (WmiDate(S(g, "DriverDate")) > DateTime.MinValue ? " vom " + WmiDate(S(g, "DriverDate")).ToString("d. MMM yyyy", AppInfo.De) : "")));
                if (N(g, "CurrentHorizontalResolution") > 0) p.Props.Add(("Bildschirm", S(g, "CurrentHorizontalResolution") + " × " + S(g, "CurrentVerticalResolution") + " @ " + S(g, "CurrentRefreshRate") + " Hz"));
                inv.Parts.Add(p);
            }
            var mods = Query(cim, "SELECT Capacity, Speed, ConfiguredClockSpeed, Manufacturer, PartNumber, SMBIOSMemoryType, DeviceLocator FROM Win32_PhysicalMemory");
            inv.RamModules = mods.Count;
            inv.RamGb = mods.Sum(m => N(m, "Capacity")) / 1073741824.0;
            inv.RamSpeed = (int)mods.Select(m => N(m, "Speed")).Where(v => !double.IsNaN(v)).DefaultIfEmpty(0).Max();
            inv.RamConfiguredSpeed = (int)mods.Select(m => N(m, "ConfiguredClockSpeed")).Where(v => !double.IsNaN(v)).DefaultIfEmpty(0).Max();
            int mt = (int)mods.Select(m => N(m, "SMBIOSMemoryType")).Where(v => !double.IsNaN(v)).DefaultIfEmpty(0).Max();
            inv.RamType = mt == 34 ? "DDR5" : mt == 26 ? "DDR4" : mt == 24 ? "DDR3" : "";
            if (mods.Count > 0)
            {
                var p = new Part { Kind = PartKind.Ram, Title = "Arbeitsspeicher", Name = inv.RamGb.ToString("0", AppInfo.De) + " GB " + inv.RamType, SizeGb = inv.RamGb };
                p.Props.Add(("Module", mods.Count + " × " + (N(mods[0], "Capacity") / 1073741824.0).ToString("0", AppInfo.De) + " GB"));
                p.Props.Add(("Takt (aktiv / möglich)", inv.RamConfiguredSpeed + " / " + inv.RamSpeed + " MT/s"));
                foreach (var m in mods.Take(4)) p.Props.Add((S(m, "DeviceLocator"), (S(m, "Manufacturer") + " " + S(m, "PartNumber")).Trim()));
                inv.Parts.Add(p);
            }
            var bb = Query(cim, "SELECT Manufacturer, Product FROM Win32_BaseBoard").FirstOrDefault();
            if (bb != null) inv.Parts.Add(new Part { Kind = PartKind.Board, Title = "Mainboard", Name = (S(bb, "Manufacturer") + " " + S(bb, "Product")).Trim() });
            var bios = Query(cim, "SELECT SMBIOSBIOSVersion, ReleaseDate, Manufacturer FROM Win32_BIOS").FirstOrDefault();
            if (bios != null)
            {
                var p = new Part { Kind = PartKind.Bios, Title = "BIOS/UEFI", Name = S(bios, "Manufacturer") + " " + S(bios, "SMBIOSBIOSVersion") };
                var d = WmiDate(S(bios, "ReleaseDate")); if (d > DateTime.MinValue) p.Props.Add(("Stand", d.ToString("d. MMMM yyyy", AppInfo.De)));
                inv.Parts.Add(p);
            }
            // Laufwerke mit Typ (SSD/HDD, NVMe/SATA)
            var phys = Query(@"root\Microsoft\Windows\Storage", "SELECT FriendlyName, MediaType, BusType, Size, DeviceId FROM MSFT_PhysicalDisk");
            string sysDisk = SystemDiskNumber();
            foreach (var d in phys)
            {
                int media = (int)N(d, "MediaType"), bus = (int)N(d, "BusType");
                string type = media == 3 ? "HDD" : media == 4 ? (bus == 17 ? "NVMe-SSD" : "SATA-SSD") : bus == 17 ? "NVMe-SSD" : bus == 7 ? "USB" : "Laufwerk";
                var p = new Part { Kind = PartKind.Storage, Title = "Laufwerk", Name = S(d, "FriendlyName"), SizeGb = N(d, "Size") / 1e9 };
                p.Props.Add(("Typ", type)); p.Props.Add(("Größe", (p.SizeGb >= 1000 ? (p.SizeGb / 1000).ToString("0.#", AppInfo.De) + " TB" : p.SizeGb.ToString("0", AppInfo.De) + " GB")));
                if (S(d, "DeviceId") == sysDisk) { p.Props.Add(("Windows-Laufwerk", "ja")); inv.SystemDriveType = type; inv.SystemDriveIsHdd = type == "HDD"; }
                p.Detail = type;
                inv.Parts.Add(p);
            }
            var os = Query(cim, "SELECT Caption, Version, BuildNumber, InstallDate, OSArchitecture FROM Win32_OperatingSystem").FirstOrDefault();
            if (os != null)
            {
                var p = new Part { Kind = PartKind.Os, Title = "Betriebssystem", Name = S(os, "Caption").Replace("Microsoft ", "") };
                p.Props.Add(("Build", S(os, "BuildNumber") + DisplayVersion()));
                p.Props.Add(("Architektur", Platform.Describe()));
                var d = WmiDate(S(os, "InstallDate")); if (d > DateTime.MinValue) p.Props.Add(("Installiert am", d.ToString("d. MMMM yyyy", AppInfo.De)));
                inv.Os = p.Name;
                inv.Parts.Add(p);
            }
            inv.Battery = ReadBattery();
            if (inv.Battery != null) inv.IsLaptop = true;
            foreach (var p in inv.Parts) p.Db = HardwareDb.Match(p);
            return inv;
        }

        static string DisplayVersion()
        {
            try { using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion")) { var v = k?.GetValue("DisplayVersion") as string; return string.IsNullOrEmpty(v) ? "" : " (" + v + ")"; } }
            catch { return ""; }
        }

        static double QueryVramGb(string name)
        {
            try
            {
                using (var cls = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}"))
                    foreach (var sub in cls.GetSubKeyNames().Where(n => n.Length == 4))
                        using (var k = cls.OpenSubKey(sub))
                        {
                            if (!(k?.GetValue("DriverDesc") is string desc) || Clean(desc) != name) continue;
                            var v = k.GetValue("HardwareInformation.qwMemorySize");
                            if (v is long l) return l / 1073741824.0;
                            if (v is byte[] b && b.Length >= 8) return BitConverter.ToInt64(b, 0) / 1073741824.0;
                        }
            }
            catch { }
            return double.NaN;
        }

        static string SystemDiskNumber()
        {
            try
            {
                var drive = Environment.GetEnvironmentVariable("SystemDrive")?.TrimEnd('\\', ':') ?? "C";
                var part = Query(@"root\Microsoft\Windows\Storage", "SELECT DiskNumber FROM MSFT_Partition WHERE DriveLetter='" + drive + "'").FirstOrDefault();
                return part == null ? "" : S(part, "DiskNumber");
            }
            catch { return ""; }
        }

        static BatteryInfo DemoBattery() => new BatteryInfo { Name = "Demo-Akku (simuliert)", Maker = "Simuliert", Chemistry = "Lithium-Ionen", DesignWh = 80, FullWh = 66.4, RemainingWh = 51.2, Cycles = 312, ChargePct = 77, RateW = -14.6, VoltageV = 15.8, RuntimeMin = 210 };
        /// <summary>Nur den Akku lesen (schnell, für die Akku-Seite mit Aktualisierung).</summary>
        public static BatteryInfo ReadBatteryOnly(bool demo)
        {
            if (demo) return DemoBattery();
            if (!AppInfo.IsWindows) return UnixInfo.ReadBattery();
            try { return ReadBattery(); } catch (Exception ex) { Log.Write("Akku: " + ex.Message); return null; }
        }
        static BatteryInfo ReadBattery()
        {
            var wb = Query(@"root\CIMV2", "SELECT Name, EstimatedChargeRemaining, EstimatedRunTime, BatteryStatus, Chemistry, DeviceID FROM Win32_Battery").FirstOrDefault();
            if (wb == null) return null;
            var b = new BatteryInfo { Name = S(wb, "Name"), ChargePct = (int)N(wb, "EstimatedChargeRemaining") };
            var rt = N(wb, "EstimatedRunTime"); if (!double.IsNaN(rt) && rt < 71582788) b.RuntimeMin = (int)rt;
            int st = (int)N(wb, "BatteryStatus"); b.OnAc = st == 2 || st >= 6; b.Charging = st >= 6 && st <= 9;
            int chem = (int)N(wb, "Chemistry");
            b.Chemistry = chem == 6 ? "Lithium-Ionen" : chem == 8 ? "Lithium-Polymer" : chem == 3 ? "Blei" : chem == 4 ? "NiCd" : chem == 5 ? "NiMH" : chem == 7 ? "Zink-Luft" : "Lithium";
            const string w = @"root\WMI";
            var st2 = Query(w, "SELECT DesignedCapacity, ManufactureName, DeviceName FROM BatteryStaticData").FirstOrDefault();
            if (st2 != null) { b.DesignWh = N(st2, "DesignedCapacity") / 1000; b.Maker = S(st2, "ManufactureName"); if (S(st2, "DeviceName").Length > 0) b.Name = S(st2, "DeviceName"); }
            var full = Query(w, "SELECT FullChargedCapacity FROM BatteryFullChargedCapacity").FirstOrDefault();
            if (full != null) b.FullWh = N(full, "FullChargedCapacity") / 1000;
            var cyc = Query(w, "SELECT CycleCount FROM BatteryCycleCount").FirstOrDefault();
            if (cyc != null) b.Cycles = (int)N(cyc, "CycleCount");
            var status = Query(w, "SELECT RemainingCapacity, ChargeRate, DischargeRate, Voltage, Charging, PowerOnline FROM BatteryStatus").FirstOrDefault();
            if (status != null)
            {
                b.RemainingWh = N(status, "RemainingCapacity") / 1000;
                var cr = N(status, "ChargeRate"); var dr = N(status, "DischargeRate");
                b.RateW = (cr > 0 ? cr : dr > 0 ? -dr : 0) / 1000;
                b.VoltageV = N(status, "Voltage") / 1000;
                if (status.TryGetValue("Charging", out var c) && c is bool cb) b.Charging = cb;
                if (status.TryGetValue("PowerOnline", out var po) && po is bool pb) b.OnAc = pb;
            }
            return b;
        }

        public static string Clean(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = s.Replace("(R)", "").Replace("(TM)", "").Replace("(tm)", "").Replace("CPU @", "@");
            int at = s.IndexOf(" @", StringComparison.Ordinal); if (at > 0) s = s.Substring(0, at);
            s = System.Text.RegularExpressions.Regex.Replace(s, @"\s+(\d+)-Core Processor", "");
            s = System.Text.RegularExpressions.Regex.Replace(s, @"\s+Processor$", "");
            return System.Text.RegularExpressions.Regex.Replace(s, @"\s{2,}", " ").Trim();
        }

        static Inventory Demo()
        {
            var inv = new Inventory { Simulated = true, Computer = "Demo-Laptop", Os = "Windows 11 Pro", RamGb = 32, RamModules = 2, RamSpeed = 6000, RamConfiguredSpeed = 4800, RamType = "DDR5", SystemDriveType = "NVMe-SSD", IsLaptop = true };
            var cpu = new Part { Kind = PartKind.Cpu, Title = "Prozessor", Name = "AMD Ryzen 7 7800X3D", Socket = "AM5" };
            cpu.Props.Add(("Kerne / Threads", "8 / 16")); cpu.Props.Add(("Basistakt", "4,2 GHz")); cpu.Props.Add(("L3-Cache", "96 MB")); cpu.Props.Add(("Sockel", "AM5"));
            var gpu = new Part { Kind = PartKind.Gpu, Title = "Grafikkarte", Name = "NVIDIA GeForce RTX 4070", SizeGb = 12 };
            gpu.Props.Add(("Grafikspeicher", "12 GB")); gpu.Props.Add(("Treiber", "32.0.15.7680")); gpu.Props.Add(("Bildschirm", "2560 × 1440 @ 165 Hz"));
            var ram = new Part { Kind = PartKind.Ram, Title = "Arbeitsspeicher", Name = "32 GB DDR5", SizeGb = 32 };
            ram.Props.Add(("Module", "2 × 16 GB")); ram.Props.Add(("Takt (aktiv / möglich)", "4800 / 6000 MT/s"));
            var board = new Part { Kind = PartKind.Board, Title = "Mainboard", Name = "MSI MAG B650 TOMAHAWK WIFI" };
            var bios = new Part { Kind = PartKind.Bios, Title = "BIOS/UEFI", Name = "American Megatrends 7D75v1H" }; bios.Props.Add(("Stand", "12. März 2024"));
            var ssd = new Part { Kind = PartKind.Storage, Title = "Laufwerk", Name = "Samsung SSD 990 PRO 2TB", SizeGb = 2000, Detail = "NVMe-SSD" }; ssd.Props.Add(("Typ", "NVMe-SSD")); ssd.Props.Add(("Größe", "2 TB")); ssd.Props.Add(("Windows-Laufwerk", "ja"));
            var hdd = new Part { Kind = PartKind.Storage, Title = "Laufwerk", Name = "WDC WD40EZAZ", SizeGb = 4000, Detail = "HDD" }; hdd.Props.Add(("Typ", "HDD")); hdd.Props.Add(("Größe", "4 TB"));
            var os = new Part { Kind = PartKind.Os, Title = "Betriebssystem", Name = "Windows 11 Pro" }; os.Props.Add(("Build", "26100 (24H2)")); os.Props.Add(("Architektur", "x64 (64 Bit)"));
            inv.Parts.AddRange(new[] { cpu, gpu, ram, board, ssd, hdd, os, bios });
            inv.Battery = DemoBattery();
            foreach (var p in inv.Parts) p.Db = HardwareDb.Match(p);
            return inv;
        }
    }
}
