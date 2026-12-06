using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Corenook.Core;
using Corenook.Sensors;

namespace Corenook.Info
{
    /// <summary>PC-Info und Akku unter Linux (/proc, /sys, lspci, lsblk) und macOS (sysctl, system_profiler, ioreg, pmset).</summary>
    static class UnixInfo
    {
        static string Run(string exe, string args, int ms = 8000) { try { return UnixSource.Run(exe, args, ms); } catch { return ""; } }
        static string Text(string p) { try { return File.ReadAllText(p).Trim(); } catch { return ""; } }
        static string Gb(double gb) => gb >= 1000 ? (gb / 1000).ToString("0.#", AppInfo.De) + " TB" : gb.ToString("0", AppInfo.De) + " GB";
        static string Field(string text, string key) { var m = Regex.Match(text, "^\\s*" + Regex.Escape(key) + "\\s*:\\s*(.+)$", RegexOptions.Multiline); return m.Success ? m.Groups[1].Value.Trim() : ""; }

        public static Inventory Read()
        {
            var inv = AppInfo.IsMac ? ReadMac() : ReadLinux();
            inv.Battery = ReadBattery();
            if (inv.Battery != null) inv.IsLaptop = true;
            foreach (var p in inv.Parts) p.Db = HardwareDb.Match(p);
            return inv;
        }

        // ================= Linux =================
        static Inventory ReadLinux()
        {
            var inv = new Inventory();
            string vendor = Text("/sys/class/dmi/id/sys_vendor"), product = Text("/sys/class/dmi/id/product_name");
            inv.Computer = (vendor + " " + product).Trim();
            if (inv.Computer.Length == 0) inv.Computer = Environment.MachineName;
            int chassis = int.TryParse(Text("/sys/class/dmi/id/chassis_type"), out var ct) ? ct : 0;
            inv.IsLaptop = chassis == 8 || chassis == 9 || chassis == 10 || chassis == 14 || chassis == 31 || chassis == 32;

            // Prozessor
            var cpuinfo = Text("/proc/cpuinfo");
            var cpu = new Part { Kind = PartKind.Cpu, Title = "Prozessor", Name = Field(cpuinfo, "model name") };
            if (cpu.Name.Length == 0) cpu.Name = Field(cpuinfo, "Model");
            if (cpu.Name.Length == 0) cpu.Name = "Prozessor";
            int threads = Environment.ProcessorCount;
            int cores = Regex.Matches(cpuinfo, "^core id", RegexOptions.Multiline).Cast<Match>().Count() > 0
                ? cpuinfo.Split('\n').Where(l => l.StartsWith("core id")).Distinct().Count() * Math.Max(1, cpuinfo.Split('\n').Where(l => l.StartsWith("physical id")).Distinct().Count())
                : threads;
            cpu.Props.Add(("Kerne / Threads", cores + " / " + threads));
            var maxf = Text("/sys/devices/system/cpu/cpu0/cpufreq/cpuinfo_max_freq");
            if (double.TryParse(maxf, out var mf)) cpu.Props.Add(("Höchsttakt", (mf / 1e6).ToString("0.0", AppInfo.De) + " GHz"));
            cpu.Props.Add(("Architektur", Run("uname", "-m").Trim()));
            inv.Parts.Add(cpu);

            // Grafik
            foreach (var l in Run("lspci", "").Split('\n').Where(l => l.Contains("VGA compatible") || l.Contains("3D controller") || l.Contains("Display controller")))
            {
                int i = l.IndexOf(": "); if (i < 0) continue;
                var name = l.Substring(i + 2).Trim().Replace("Advanced Micro Devices, Inc. ", "").Replace("[AMD/ATI] ", "").Replace("NVIDIA Corporation ", "NVIDIA ").Replace("Intel Corporation ", "Intel ");
                name = Regex.Replace(name, "\\s*\\(rev [0-9a-f]+\\)", "");
                var g = new Part { Kind = PartKind.Gpu, Title = "Grafik", Name = name };
                inv.Parts.Add(g);
            }

            // Arbeitsspeicher
            var memKb = Regex.Match(Text("/proc/meminfo"), "MemTotal:\\s+(\\d+)");
            if (memKb.Success) inv.RamGb = Math.Round(double.Parse(memKb.Groups[1].Value) / 1048576.0);
            var ram = new Part { Kind = PartKind.Ram, Title = "Arbeitsspeicher", Name = inv.RamGb.ToString("0", AppInfo.De) + " GB", SizeGb = inv.RamGb };
            inv.Parts.Add(ram);

            // Mainboard / BIOS
            string bv = Text("/sys/class/dmi/id/board_vendor"), bn = Text("/sys/class/dmi/id/board_name");
            if ((bv + bn).Length > 0) inv.Parts.Add(new Part { Kind = PartKind.Board, Title = "Mainboard", Name = (bv + " " + bn).Trim() });
            string biosV = Text("/sys/class/dmi/id/bios_vendor"), biosVer = Text("/sys/class/dmi/id/bios_version");
            if ((biosV + biosVer).Length > 0) { var b = new Part { Kind = PartKind.Bios, Title = "BIOS/UEFI", Name = (biosV + " " + biosVer).Trim() }; var d = Text("/sys/class/dmi/id/bios_date"); if (d.Length > 0) b.Props.Add(("Stand", d)); inv.Parts.Add(b); }

            // Laufwerke
            foreach (var l in Run("lsblk", "-d -b -n -o NAME,SIZE,ROTA,TYPE,TRAN,MODEL").Split('\n'))
            {
                var p = l.Split(new[] { ' ' }, 6, StringSplitOptions.RemoveEmptyEntries);
                if (p.Length < 4 || p[3] != "disk" || p[0].StartsWith("loop") || p[0].StartsWith("zram") || p[0].StartsWith("ram")) continue;
                double gb = double.TryParse(p[1], out var by) ? by / 1e9 : 0;
                if (gb < 1) continue;
                string tran = p.Length > 4 ? p[4] : "", model = p.Length > 5 ? p[5].Trim() : p[0];
                string type = tran == "nvme" || p[0].StartsWith("nvme") ? "NVMe-SSD" : p[2] == "0" ? "SSD" : "HDD";
                if (tran == "usb") type = "USB-Laufwerk";
                var s = new Part { Kind = PartKind.Storage, Title = "Laufwerk", Name = model.Length > 0 ? model : p[0], SizeGb = Math.Round(gb), Detail = type };
                s.Props.Add(("Typ", type)); s.Props.Add(("Größe", Gb(gb))); s.Props.Add(("Gerät", "/dev/" + p[0]));
                inv.Parts.Add(s);
                if (inv.SystemDriveType.Length == 0) { inv.SystemDriveType = type; inv.SystemDriveIsHdd = type == "HDD"; }
            }

            // Betriebssystem
            var osr = Text("/etc/os-release");
            var pretty = Regex.Match(osr, "^PRETTY_NAME=\"?([^\"\\n]+)", RegexOptions.Multiline);
            inv.Os = pretty.Success ? pretty.Groups[1].Value : "Linux";
            var os = new Part { Kind = PartKind.Os, Title = "Betriebssystem", Name = inv.Os };
            os.Props.Add(("Kernel", Run("uname", "-r").Trim()));
            os.Props.Add(("Architektur", Run("uname", "-m").Trim()));
            var de = Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP"); if (!string.IsNullOrEmpty(de)) os.Props.Add(("Desktop", de));
            inv.Parts.Add(os);
            return inv;
        }

        // ================= macOS =================
        static Inventory ReadMac()
        {
            var inv = new Inventory { IsLaptop = Run("sysctl", "-n hw.model").IndexOf("Book", StringComparison.OrdinalIgnoreCase) >= 0 };
            var hw = Run("system_profiler", "SPHardwareDataType", 15000);
            inv.Computer = (Field(hw, "Model Name") + " " + Field(hw, "Model Identifier")).Trim();
            if (inv.Computer.Length == 0) inv.Computer = Run("sysctl", "-n hw.model").Trim();

            var cpu = new Part { Kind = PartKind.Cpu, Title = "Prozessor", Name = Run("sysctl", "-n machdep.cpu.brand_string").Trim() };
            if (cpu.Name.Length == 0) cpu.Name = Field(hw, "Chip");
            string cores = Field(hw, "Total Number of Cores"); if (cores.Length > 0) cpu.Props.Add(("Kerne", cores.Replace("performance", "Leistung").Replace("efficiency", "Effizienz")));
            cpu.Props.Add(("Architektur", Run("uname", "-m").Trim() == "arm64" ? "Apple Silicon (ARM64)" : "Intel (x64)"));
            inv.Parts.Add(cpu);

            var disp = Run("system_profiler", "SPDisplaysDataType", 15000);
            foreach (Match m in Regex.Matches(disp, "Chipset Model:\\s*(.+)"))
            {
                var g = new Part { Kind = PartKind.Gpu, Title = "Grafik", Name = m.Groups[1].Value.Trim() };
                var cores2 = Field(disp, "Total Number of Cores"); if (cores2.Length > 0) g.Props.Add(("Grafikkerne", cores2));
                var res = Field(disp, "Resolution"); if (res.Length > 0) g.Props.Add(("Bildschirm", res));
                inv.Parts.Add(g);
            }

            if (long.TryParse(Run("sysctl", "-n hw.memsize").Trim(), out var mem)) inv.RamGb = Math.Round(mem / 1073741824.0);
            inv.Parts.Add(new Part { Kind = PartKind.Ram, Title = "Arbeitsspeicher", Name = inv.RamGb.ToString("0", AppInfo.De) + " GB", SizeGb = inv.RamGb });

            var st = Run("system_profiler", "SPNVMeDataType SPSerialATADataType", 15000);
            foreach (Match m in Regex.Matches(st, "Model:\\s*(.+)"))
            {
                var name = m.Groups[1].Value.Trim();
                var s = new Part { Kind = PartKind.Storage, Title = "Laufwerk", Name = name, Detail = "SSD" };
                s.Props.Add(("Typ", "SSD"));
                inv.Parts.Add(s);
                if (inv.SystemDriveType.Length == 0) inv.SystemDriveType = "SSD";
            }

            string ver = Run("sw_vers", "-productVersion").Trim();
            inv.Os = "macOS " + ver;
            var os = new Part { Kind = PartKind.Os, Title = "Betriebssystem", Name = inv.Os };
            os.Props.Add(("Build", Run("sw_vers", "-buildVersion").Trim()));
            os.Props.Add(("Architektur", Run("uname", "-m").Trim()));
            inv.Parts.Add(os);
            return inv;
        }

        // ================= Akku =================
        public static BatteryInfo ReadBattery()
        {
            try { return AppInfo.IsMac ? MacBattery() : LinuxBattery(); }
            catch (Exception ex) { Log.Write("Akku: " + ex.Message); return null; }
        }

        static BatteryInfo LinuxBattery()
        {
            if (!Directory.Exists("/sys/class/power_supply")) return null;
            var dir = Directory.GetDirectories("/sys/class/power_supply").FirstOrDefault(d => Text(Path.Combine(d, "type")) == "Battery" && Text(Path.Combine(d, "scope")) != "Device");
            if (dir == null) return null;
            double R(string f, double div) => double.TryParse(Text(Path.Combine(dir, f)), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v / div : double.NaN;
            var b = new BatteryInfo { Name = Text(Path.Combine(dir, "model_name")), Maker = Text(Path.Combine(dir, "manufacturer")), Chemistry = Text(Path.Combine(dir, "technology")) };
            if (b.Name.Length == 0) b.Name = Path.GetFileName(dir);
            if (b.Chemistry == "Li-ion") b.Chemistry = "Lithium-Ionen"; else if (b.Chemistry == "Li-poly") b.Chemistry = "Lithium-Polymer";
            double volt = R("voltage_now", 1e6);
            b.VoltageV = volt;
            // Energie (µWh) oder Ladung (µAh × Spannung)
            double full = R("energy_full", 1e6), design = R("energy_full_design", 1e6), now = R("energy_now", 1e6), power = R("power_now", 1e6);
            if (double.IsNaN(full))
            {
                double vd = R("voltage_min_design", 1e6); if (double.IsNaN(vd)) vd = volt;
                full = R("charge_full", 1e6) * vd; design = R("charge_full_design", 1e6) * vd; now = R("charge_now", 1e6) * vd;
                power = R("current_now", 1e6) * volt;
            }
            b.FullWh = full; b.DesignWh = design; b.RemainingWh = now;
            int cap = (int)R("capacity", 1); b.ChargePct = cap >= 0 && cap <= 100 ? cap : (full > 0 ? (int)Math.Round(now / full * 100) : -1);
            int cyc = (int)R("cycle_count", 1); if (cyc > 0) b.Cycles = cyc;
            string status = Text(Path.Combine(dir, "status"));
            b.Charging = status == "Charging";
            b.OnAc = status != "Discharging";
            if (power > 0) { b.RateW = b.Charging ? power : -power; if (!b.OnAc && now > 0) b.RuntimeMin = (int)(now / power * 60); }
            return b;
        }

        static BatteryInfo MacBattery()
        {
            var io = Run("ioreg", "-rn AppleSmartBattery", 5000);
            if (!io.Contains("AppleSmartBattery") && io.Trim().Length == 0) return null;
            long N(string key) { var m = Regex.Match(io, "\"" + Regex.Escape(key) + "\" = (-?\\d+)"); return m.Success ? long.Parse(m.Groups[1].Value) : long.MinValue; }
            if (N("CycleCount") == long.MinValue && N("CurrentCapacity") == long.MinValue) return null;
            double mv = N("Voltage") > 0 ? N("Voltage") / 1000.0 : 11.4;
            long rawMax = N("AppleRawMaxCapacity"); if (rawMax <= 0) rawMax = N("MaxCapacity");
            long rawCur = N("AppleRawCurrentCapacity"); if (rawCur <= 0) rawCur = N("CurrentCapacity");
            var b = new BatteryInfo
            {
                Name = "Akku " + Run("sysctl", "-n hw.model").Trim(), Maker = "Apple", Chemistry = "Lithium-Ionen",
                DesignWh = N("DesignCapacity") > 0 ? N("DesignCapacity") * mv / 1000 : double.NaN,
                FullWh = rawMax > 100 ? rawMax * mv / 1000 : double.NaN,
                RemainingWh = rawCur > 100 ? rawCur * mv / 1000 : double.NaN,
                VoltageV = mv, Cycles = N("CycleCount") >= 0 ? (int)N("CycleCount") : -1,
            };
            var pm = Run("pmset", "-g batt");
            var pct = Regex.Match(pm, "(\\d+)%"); if (pct.Success) b.ChargePct = int.Parse(pct.Groups[1].Value);
            b.OnAc = pm.Contains("AC Power"); b.Charging = pm.Contains("; charging");
            var rem = Regex.Match(pm, "(\\d+):(\\d+) remaining"); if (rem.Success && !b.OnAc) b.RuntimeMin = int.Parse(rem.Groups[1].Value) * 60 + int.Parse(rem.Groups[2].Value);
            long amp = N("InstantAmperage"); if (amp != long.MinValue && amp != 0) { if (amp > int.MaxValue) amp -= 1L << 32; b.RateW = amp / 1000.0 * mv; }
            return b;
        }
    }
}
