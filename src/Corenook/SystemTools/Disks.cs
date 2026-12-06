using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using Corenook.Core;

namespace Corenook.SystemTools
{
    public enum DiskHealth { Unknown, Good, Caution, Bad }

    public class SmartAttr
    {
        public int Id; public string Name; public int Current, Worst, Threshold; public long Raw;
        public bool Failing => Threshold > 0 && Current > 0 && Current <= Threshold;
        public bool Watch;  // kritisches Attribut mit Rohwert > 0
    }

    public class DiskInfo
    {
        public int Number;
        public string Model = "", Serial = "", Firmware = "", Bus = "", Letters = "";
        public bool Ssd, Nvme, Removable;
        public long Size;
        public double TempC = double.NaN, TempMaxC = double.NaN;
        public long PowerOnHours = -1, PowerCycles = -1, UnsafeShutdowns = -1, MediaErrors = -1;
        public int LifePercent = -1;           // verbleibende Lebensdauer (SSD)
        public int AvailableSpare = -1, SpareThreshold = -1;
        public long ReadBytes = -1, WrittenBytes = -1;
        public long Reallocated = -1, Pending = -1, Uncorrectable = -1, CrcErrors = -1;
        public int CriticalWarning;            // NVMe-Bitmaske
        public string WinHealth = "";          // Healthy / Warning / Unhealthy
        public DiskHealth Health;
        public readonly List<string> Reasons = new List<string>();
        public readonly List<SmartAttr> Attrs = new List<SmartAttr>();
        public bool SmartAvailable => Attrs.Count > 0 || Nvme && LifePercent >= 0 || PowerOnHours >= 0;
        public string Kind => Nvme ? "NVMe-SSD" : Ssd ? "SATA-SSD" : Removable ? "USB-Laufwerk" : Bus == "USB" ? "USB-Festplatte" : "Festplatte (HDD)";
    }

    /// <summary>Laufwerks-Gesundheit wie CrystalDiskInfo: SMART (SATA) und Health-Log (NVMe), bewertet in Gut / Vorsicht / Schlecht.</summary>
    public static class Disks
    {
        public static bool Demo;

        public static readonly Dictionary<int, string> AttrNames = new Dictionary<int, string>
        {
            [0x01] = "Lesefehlerrate", [0x02] = "Durchsatzleistung", [0x03] = "Anlaufzeit", [0x04] = "Start/Stopp-Zähler",
            [0x05] = "Neu zugewiesene Sektoren", [0x07] = "Suchfehlerrate", [0x08] = "Suchzeit-Leistung", [0x09] = "Betriebsstunden",
            [0x0A] = "Anlauf-Wiederholungen", [0x0B] = "Kalibrier-Wiederholungen", [0x0C] = "Einschaltvorgänge",
            [0xA0] = "Nicht korrigierbare Sektoren (Lesen/Schreiben)", [0xA1] = "Gültige Reserveblöcke", [0xA3] = "Erstmalig ungültige Blöcke",
            [0xA4] = "Gesamte Löschzyklen", [0xA5] = "Maximale Löschzyklen", [0xA6] = "Minimale Löschzyklen", [0xA7] = "Durchschnittliche Löschzyklen",
            [0xA8] = "SATA-PHY-Fehler", [0xA9] = "Restlebensdauer", [0xAA] = "Verfügbare Reserveblöcke", [0xAB] = "Programmierfehler",
            [0xAC] = "Löschfehler", [0xAD] = "Verschleißausgleich", [0xAE] = "Unerwartete Stromausfälle", [0xAF] = "Stromausfallschutz",
            [0xB1] = "Verschleißzähler", [0xB3] = "Genutzte Reserveblöcke", [0xB4] = "Ungenutzte Reserveblöcke", [0xB5] = "Programmierfehler",
            [0xB6] = "Löschfehler", [0xB7] = "SATA-Herunterstufungen", [0xB8] = "Ende-zu-Ende-Fehler", [0xBB] = "Gemeldete nicht korrigierbare Fehler",
            [0xBC] = "Befehls-Zeitüberschreitungen", [0xBD] = "Hohe Flughöhe", [0xBE] = "Luftstrom-Temperatur", [0xBF] = "Erschütterungen",
            [0xC0] = "Notabschaltungen", [0xC1] = "Lade-/Entladezyklen", [0xC2] = "Temperatur", [0xC3] = "Hardware-ECC korrigiert",
            [0xC4] = "Neuzuweisungs-Ereignisse", [0xC5] = "Ausstehende Sektoren", [0xC6] = "Nicht korrigierbare Sektoren", [0xC7] = "Übertragungsfehler (CRC, Kabel)",
            [0xC8] = "Schreibfehlerrate", [0xCA] = "Restlebensdauer", [0xCE] = "Flughöhe", [0xD2] = "RAID-Fehler", [0xE6] = "Lebensdauer-Kurve",
            [0xE7] = "Restlebensdauer", [0xE8] = "Verfügbare Reserve", [0xE9] = "Medienverschleiß", [0xEA] = "Durchschnittliche Löschzyklen",
            [0xF0] = "Kopf-Flugstunden", [0xF1] = "Geschriebene Daten (gesamt)", [0xF2] = "Gelesene Daten (gesamt)", [0xF9] = "NAND-Schreibvorgänge",
            [0xFA] = "Lesefehler-Wiederholungen", [0xFE] = "Freifall-Schutz",
        };
        // Attribute, bei denen schon ein Rohwert > 0 auf echten Verschleiß hindeutet (wie CrystalDiskInfo)
        static readonly int[] Critical = { 0x05, 0xC5, 0xC6 };

        public static List<DiskInfo> Read()
        {
            if (Demo) return DemoDisks();
            if (!AppInfo.IsWindows) return ReadUnix();
            var list = new List<DiskInfo>();
            try { ReadWmi(list); } catch (Exception ex) { Log.Write("Laufwerke (WMI): " + ex.Message); }
            foreach (var d in list)
            {
                try { if (d.Nvme) ReadNvme(d); } catch (Exception ex) { Log.Write("NVMe-Health " + d.Number + ": " + ex.Message); }
                Evaluate(d);
            }
            return list.OrderBy(d => d.Number).ToList();
        }

        // ---------------- WMI ----------------
        static IEnumerable<System.Management.ManagementObject> Q(string ns, string wql)
        {
            var res = new List<System.Management.ManagementObject>();
            try { using (var s = new System.Management.ManagementObjectSearcher(ns, wql)) foreach (System.Management.ManagementObject o in s.Get()) res.Add(o); }
            catch (Exception ex) { Log.Write("WMI " + wql + ": " + ex.Message); }
            return res;
        }
        static T V<T>(System.Management.ManagementBaseObject o, string p, T def = default(T))
        {
            try { var v = o[p]; if (v == null) return def; return (T)Convert.ChangeType(v, typeof(T)); } catch { return def; }
        }

        static void ReadWmi(List<DiskInfo> list)
        {
            const string st = @"root\Microsoft\Windows\Storage";
            var pnp = new Dictionary<int, string>();
            foreach (var o in Q(@"root\cimv2", "SELECT Index, Model, SerialNumber, FirmwareRevision, Size, InterfaceType, PNPDeviceID, MediaType FROM Win32_DiskDrive"))
            {
                var d = new DiskInfo
                {
                    Number = V<int>(o, "Index"), Model = (V<string>(o, "Model") ?? "").Trim(), Serial = (V<string>(o, "SerialNumber") ?? "").Trim(),
                    Firmware = (V<string>(o, "FirmwareRevision") ?? "").Trim(), Size = V<long>(o, "Size"), Bus = V<string>(o, "InterfaceType") ?? "",
                    Removable = (V<string>(o, "MediaType") ?? "").IndexOf("Removable", StringComparison.OrdinalIgnoreCase) >= 0,
                };
                pnp[d.Number] = V<string>(o, "PNPDeviceID") ?? "";
                list.Add(d);
            }
            foreach (var o in Q(st, "SELECT DeviceId, FriendlyName, MediaType, BusType, HealthStatus, SerialNumber, FirmwareVersion, Size FROM MSFT_PhysicalDisk"))
            {
                if (!int.TryParse(V<string>(o, "DeviceId"), out int n)) continue;
                var d = list.FirstOrDefault(x => x.Number == n);
                if (d == null) { d = new DiskInfo { Number = n }; list.Add(d); }
                if (string.IsNullOrEmpty(d.Model)) d.Model = V<string>(o, "FriendlyName") ?? "";
                int media = V<int>(o, "MediaType"), bus = V<int>(o, "BusType");
                d.Ssd = media == 4; d.Nvme = bus == 17; if (d.Nvme) d.Ssd = true;
                d.Bus = bus == 17 ? "NVMe" : bus == 11 ? "SATA" : bus == 7 ? "USB" : bus == 8 ? "RAID" : bus == 10 ? "SAS" : bus == 3 ? "ATA" : d.Bus;
                d.WinHealth = new[] { "Healthy", "Warning", "Unhealthy" }.ElementAtOrDefault(V<int>(o, "HealthStatus")) ?? "";
                if (string.IsNullOrEmpty(d.Firmware)) d.Firmware = V<string>(o, "FirmwareVersion") ?? "";
                if (string.IsNullOrEmpty(d.Serial)) d.Serial = (V<string>(o, "SerialNumber") ?? "").Trim();
                if (d.Size <= 0) d.Size = V<long>(o, "Size");
            }
            foreach (var o in Q(st, "SELECT DeviceId, Temperature, TemperatureMax, Wear, PowerOnHours, StartStopCycleCount, ReadErrorsUncorrected, WriteErrorsUncorrected FROM MSFT_StorageReliabilityCounter"))
            {
                if (!int.TryParse(V<string>(o, "DeviceId"), out int n)) continue;
                var d = list.FirstOrDefault(x => x.Number == n); if (d == null) continue;
                int t = V<int>(o, "Temperature"); if (t > 0 && t < 120) d.TempC = t;
                int tm = V<int>(o, "TemperatureMax"); if (tm > 0 && tm < 120) d.TempMaxC = tm;
                long poh = V<long>(o, "PowerOnHours"); if (poh > 0) d.PowerOnHours = poh;
                int wear = V<int>(o, "Wear"); if (d.Ssd && wear > 0 && wear <= 100) d.LifePercent = 100 - wear;
                long unc = V<long>(o, "ReadErrorsUncorrected") + V<long>(o, "WriteErrorsUncorrected"); if (unc > 0) d.Uncorrectable = unc;
            }
            var letters = new Dictionary<int, List<string>>();
            foreach (var o in Q(st, "SELECT DiskNumber, DriveLetter FROM MSFT_Partition"))
            {
                int n = V<int>(o, "DiskNumber"); var ch = V<char>(o, "DriveLetter");
                if (ch == '\0' || !char.IsLetter(ch)) continue;
                if (!letters.TryGetValue(n, out var l)) letters[n] = l = new List<string>();
                l.Add(char.ToUpperInvariant(ch) + ":");
            }
            foreach (var d in list) if (letters.TryGetValue(d.Number, out var l)) d.Letters = string.Join(" ", l.OrderBy(x => x));

            // SATA-SMART (nur ATA-Laufwerke liefern das)
            var thresholds = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            foreach (var o in Q(@"root\wmi", "SELECT InstanceName, VendorSpecific FROM MSStorageDriver_FailurePredictThresholds"))
                if (o["VendorSpecific"] is byte[] b) thresholds[V<string>(o, "InstanceName") ?? ""] = b;
            foreach (var o in Q(@"root\wmi", "SELECT InstanceName, VendorSpecific FROM MSStorageDriver_FailurePredictData"))
            {
                var inst = V<string>(o, "InstanceName") ?? ""; if (!(o["VendorSpecific"] is byte[] data)) continue;
                var key = inst.EndsWith("_0") ? inst.Substring(0, inst.Length - 2) : inst;
                var n = pnp.Where(p => p.Value.Equals(key, StringComparison.OrdinalIgnoreCase)).Select(p => (int?)p.Key).FirstOrDefault();
                var d = n.HasValue ? list.FirstOrDefault(x => x.Number == n.Value) : null; if (d == null) continue;
                thresholds.TryGetValue(inst, out var th);
                ParseAta(d, data, th);
            }
        }

        /// <summary>Wertet die 512-Byte-SMART-Tabelle aus (30 Einträge à 12 Byte ab Offset 2).</summary>
        public static void ParseAta(DiskInfo d, byte[] data, byte[] th)
        {
            d.Attrs.Clear();
            for (int i = 0; i < 30; i++)
            {
                int o = 2 + i * 12; if (o + 12 > data.Length) break;
                int id = data[o]; if (id == 0) continue;
                long raw = 0; for (int k = 5; k >= 0; k--) raw = (raw << 8) | data[o + 5 + k];
                var a = new SmartAttr { Id = id, Current = data[o + 3], Worst = data[o + 4], Raw = raw, Name = AttrNames.TryGetValue(id, out var nm) ? nm : "Herstellerspezifisch" };
                if (th != null) for (int k = 0; k < 30; k++) { int t = 2 + k * 12; if (t + 2 <= th.Length && th[t] == id) { a.Threshold = th[t + 1]; break; } }
                d.Attrs.Add(a);
            }
            long R(int id) { var a = d.Attrs.FirstOrDefault(x => x.Id == id); return a == null ? -1 : a.Raw; }
            int Cur(int id) { var a = d.Attrs.FirstOrDefault(x => x.Id == id); return a == null ? -1 : a.Current; }
            if (R(0x09) >= 0) d.PowerOnHours = R(0x09) & 0xFFFFFFFF;
            if (R(0x0C) >= 0) d.PowerCycles = R(0x0C) & 0xFFFFFFFF;
            if (R(0xC0) >= 0) d.UnsafeShutdowns = R(0xC0) & 0xFFFFFFFF; else if (R(0xAE) >= 0) d.UnsafeShutdowns = R(0xAE) & 0xFFFFFFFF;
            d.Reallocated = R(0x05) & 0xFFFFFFFF; d.Pending = R(0xC5) & 0xFFFFFFFF; d.Uncorrectable = Math.Max(d.Uncorrectable, R(0xC6) & 0xFFFFFFFF); d.CrcErrors = R(0xC7) & 0xFFFFFFFF;
            if (R(0x05) < 0) d.Reallocated = -1; if (R(0xC5) < 0) d.Pending = -1; if (R(0xC7) < 0) d.CrcErrors = -1;
            if (R(0xC2) >= 0 && double.IsNaN(d.TempC)) { var t = R(0xC2) & 0xFF; if (t > 0 && t < 120) d.TempC = t; }
            // Lebensdauer: erster vorhandener Normwert
            foreach (var id in new[] { 0xE7, 0xA9, 0xCA, 0xB1, 0xAD, 0xE9 })
                if (d.Ssd && Cur(id) > 0 && Cur(id) <= 100) { d.LifePercent = Cur(id); break; }
            // Geschriebene/gelesene Daten (meist in LBA = 512 Byte; manche Hersteller in GB oder 32 MB)
            if (R(0xF1) > 0) d.WrittenBytes = Lba(d, R(0xF1));
            if (R(0xF2) > 0) d.ReadBytes = Lba(d, R(0xF2));
            foreach (var a in d.Attrs) a.Watch = Critical.Contains(a.Id) && (a.Raw & 0xFFFFFFFF) > 0;
        }
        static long Lba(DiskInfo d, long raw)
        {
            long b = raw * 512;
            // Plausibilität: mehr als 5000-faches der Kapazität → Einheit ist vermutlich GB bzw. 32 MiB
            if (d.Size > 0 && b < d.Size / 50 && raw < 10_000_000) return raw * 1_000_000_000L;
            return b;
        }

        // ---------------- NVMe Health-Log (wie CrystalDiskInfo, per IOCTL_STORAGE_QUERY_PROPERTY) ----------------
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr tmpl);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool DeviceIoControl(SafeFileHandle h, uint code, byte[] inBuf, int inSize, byte[] outBuf, int outSize, out int returned, IntPtr ov);

        static void ReadNvme(DiskInfo d)
        {
            const int SpecSize = 40, LogSize = 512;
            using (var h = CreateFile(@"\\.\PhysicalDrive" + d.Number, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
            {
                if (h.IsInvalid) return;
                var buf = new byte[8 + SpecSize + LogSize];
                void U(int off, int v) => BitConverter.GetBytes(v).CopyTo(buf, off);
                U(0, 50);              // StorageDeviceProtocolSpecificProperty
                U(4, 0);               // PropertyStandardQuery
                U(8, 3);               // ProtocolTypeNvme
                U(12, 2);              // NVMeDataTypeLogPage
                U(16, 2);              // NVME_LOG_PAGE_HEALTH_INFO
                U(20, 0);
                U(24, SpecSize);       // ProtocolDataOffset (ab Beginn der Struktur)
                U(28, LogSize);        // ProtocolDataLength
                if (!DeviceIoControl(h, 0x002D1400, buf, buf.Length, buf, buf.Length, out int ret, IntPtr.Zero) || ret < 8 + SpecSize + 200) return;
                int off = BitConverter.ToInt32(buf, 8 + 16); // zurückgegebener ProtocolDataOffset
                int b = 8 + (off > 0 ? off : SpecSize);
                ParseNvmeLog(d, buf, b);
            }
        }

        public static void ParseNvmeLog(DiskInfo d, byte[] buf, int b)
        {
            long L(int o) => BitConverter.ToInt64(buf, b + o); // untere 64 Bit der 128-Bit-Zähler genügen
            d.CriticalWarning = buf[b];
            int kelvin = buf[b + 1] | buf[b + 2] << 8; if (kelvin > 273 && kelvin < 400) d.TempC = kelvin - 273;
            d.AvailableSpare = buf[b + 3]; d.SpareThreshold = buf[b + 4];
            int used = buf[b + 5]; d.LifePercent = Math.Max(0, 100 - used);
            d.ReadBytes = L(32) * 512000L; d.WrittenBytes = L(48) * 512000L;
            d.PowerCycles = L(112); d.PowerOnHours = L(128); d.UnsafeShutdowns = L(144); d.MediaErrors = L(160);
            d.Attrs.Clear();
            void A(int id, string name, long raw) => d.Attrs.Add(new SmartAttr { Id = id, Name = name, Raw = raw });
            A(0x01, "Kritische Warnung", d.CriticalWarning); A(0x02, "Temperatur (°C)", (long)(double.IsNaN(d.TempC) ? 0 : d.TempC));
            A(0x03, "Verfügbare Reserve (%)", d.AvailableSpare); A(0x04, "Reserve-Schwelle (%)", d.SpareThreshold); A(0x05, "Verschleiß (%)", used);
            A(0x06, "Gelesene Dateneinheiten", L(32)); A(0x07, "Geschriebene Dateneinheiten", L(48)); A(0x08, "Lesebefehle", L(64)); A(0x09, "Schreibbefehle", L(80));
            A(0x0A, "Controller-Arbeitszeit (min)", L(96)); A(0x0B, "Einschaltvorgänge", d.PowerCycles); A(0x0C, "Betriebsstunden", d.PowerOnHours);
            A(0x0D, "Unerwartete Abschaltungen", d.UnsafeShutdowns); A(0x0E, "Medien- und Datenfehler", d.MediaErrors); A(0x0F, "Fehlerprotokoll-Einträge", L(176));
            foreach (var a in d.Attrs) a.Watch = a.Id == 0x01 && a.Raw > 0 || a.Id == 0x0E && a.Raw > 0;
        }

        // ---------------- Bewertung ----------------
        // ---------------- Linux / macOS ----------------
        static string Run(string exe, string args) { try { return Corenook.Sensors.UnixSource.Run(exe, args, 15000); } catch { return ""; } }
        static List<DiskInfo> ReadUnix()
        {
            var list = new List<DiskInfo>();
            if (AppInfo.IsMac)
            {
                var o = Run("system_profiler", "SPNVMeDataType SPSerialATADataType");
                int n = 0;
                foreach (var block in System.Text.RegularExpressions.Regex.Split(o, @"\n(?=\s{8}\S[^:]*:\s*\n)"))
                {
                    string F(string k) { var m = System.Text.RegularExpressions.Regex.Match(block, "^\\s*" + k + ":\\s*(.+)$", System.Text.RegularExpressions.RegexOptions.Multiline); return m.Success ? m.Groups[1].Value.Trim() : ""; }
                    var model = F("Model"); if (model.Length == 0) continue;
                    var d = new DiskInfo { Number = n++, Model = model, Serial = F("Serial Number"), Firmware = F("Revision"), Bus = block.Contains("NVM") || o.Contains("NVMExpress") ? "NVMe" : "SATA", Ssd = true };
                    d.Nvme = d.Bus == "NVMe";
                    var cap = System.Text.RegularExpressions.Regex.Match(F("Capacity"), "\\(([\\d.,]+) bytes\\)"); if (cap.Success) long.TryParse(cap.Groups[1].Value.Replace(".", "").Replace(",", ""), out d.Size);
                    var smart = F("S.M.A.R.T. [Ss]tatus"); d.WinHealth = smart == "Verified" ? "Healthy" : smart.Length > 0 ? "Warning" : "";
                    Evaluate(d); list.Add(d);
                }
                return list;
            }
            foreach (var line in Run("lsblk", "-d -b -P -o NAME,SIZE,ROTA,TRAN,MODEL,SERIAL,RM,TYPE,REV").Split('\n'))
            {
                var kv = System.Text.RegularExpressions.Regex.Matches(line, "(\\w+)=\"([^\"]*)\"").Cast<System.Text.RegularExpressions.Match>().ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value);
                if (!kv.TryGetValue("TYPE", out var type) || type != "disk") continue;
                var name = kv["NAME"]; if (name.StartsWith("loop") || name.StartsWith("zram") || name.StartsWith("ram")) continue;
                var d = new DiskInfo { Number = list.Count, Model = kv.TryGetValue("MODEL", out var m2) && m2.Trim().Length > 0 ? m2.Trim() : name, Serial = kv.TryGetValue("SERIAL", out var se) ? se : "", Firmware = kv.TryGetValue("REV", out var rv) ? rv.Trim() : "",
                    Bus = (kv.TryGetValue("TRAN", out var tr) ? tr : "").ToUpperInvariant(), Letters = "/dev/" + name };
                long.TryParse(kv.TryGetValue("SIZE", out var sz) ? sz : "0", out d.Size);
                if (d.Size < 1_000_000_000) continue; // Mini-Geräte (z. B. Konfigurationslaufwerke virtueller Maschinen) auslassen
                d.Nvme = name.StartsWith("nvme"); if (d.Nvme) d.Bus = "NVMe";
                d.Ssd = d.Nvme || (kv.TryGetValue("ROTA", out var ro) && ro == "0");
                d.Removable = kv.TryGetValue("RM", out var rm) && rm == "1";
                // Temperatur über hwmon (ohne Administratorrechte)
                try
                {
                    // Nur feste Orte prüfen – rekursive Suche in /sys läuft über Verknüpfungen endlos
                    var dev = "/sys/block/" + name + "/device";
                    var cand = new List<string>();
                    foreach (var root in new[] { dev, dev + "/hwmon", dev + "/device", dev + "/device/hwmon" })
                        if (System.IO.Directory.Exists(root)) cand.AddRange(System.IO.Directory.GetDirectories(root, "hwmon*", System.IO.SearchOption.TopDirectoryOnly));
                    foreach (var h in cand)
                    {
                        var f = System.IO.Path.Combine(h, "temp1_input");
                        if (System.IO.File.Exists(f) && double.TryParse(System.IO.File.ReadAllText(f).Trim(), out var mc)) { d.TempC = mc / 1000; break; }
                    }
                }
                catch { }
                // Gesundheitswerte über smartctl, falls installiert und erlaubt
                var j = Run("smartctl", "-H -A /dev/" + name);
                if (j.Contains("PASSED")) d.WinHealth = "Healthy"; else if (j.Contains("FAILED")) d.WinHealth = "Unhealthy";
                var poh = System.Text.RegularExpressions.Regex.Match(j, "Power On Hours:\\s*([\\d.,]+)"); if (poh.Success) long.TryParse(poh.Groups[1].Value.Replace(".", "").Replace(",", ""), out d.PowerOnHours);
                var used = System.Text.RegularExpressions.Regex.Match(j, "Percentage Used:\\s*(\\d+)%"); if (used.Success) d.LifePercent = Math.Max(0, 100 - int.Parse(used.Groups[1].Value));
                Evaluate(d); list.Add(d);
            }
            return list;
        }

        public static void Evaluate(DiskInfo d)
        {
            d.Reasons.Clear();
            var h = DiskHealth.Good;
            void Bad(string r) { h = DiskHealth.Bad; d.Reasons.Add(r); }
            void Caution(string r) { if (h != DiskHealth.Bad) h = DiskHealth.Caution; d.Reasons.Add(r); }
            if (d.WinHealth == "Unhealthy") Bad("Windows meldet das Laufwerk als fehlerhaft.");
            else if (d.WinHealth == "Warning") Caution("Windows meldet eine Warnung für dieses Laufwerk.");
            foreach (var a in d.Attrs.Where(a => a.Failing)) Bad("„" + a.Name + "“ hat die Hersteller-Grenze erreicht.");
            if (d.Nvme)
            {
                if ((d.CriticalWarning & 0x04) != 0) Bad("Die SSD meldet: Zuverlässigkeit beeinträchtigt.");
                if ((d.CriticalWarning & 0x08) != 0) Bad("Die SSD hat sich in den Nur-Lesen-Modus geschaltet.");
                if ((d.CriticalWarning & 0x01) != 0 || d.AvailableSpare >= 0 && d.SpareThreshold > 0 && d.AvailableSpare <= d.SpareThreshold) Bad("Die Reserve-Speicherzellen sind fast aufgebraucht.");
                if ((d.CriticalWarning & 0x02) != 0) Caution("Die SSD war zu heiß oder zu kalt.");
                if (d.MediaErrors > 0) Caution(d.MediaErrors + " Medien- bzw. Datenfehler aufgetreten.");
            }
            if (d.Reallocated > 0) Caution(d.Reallocated + " defekte Sektoren wurden bereits ersetzt.");
            if (d.Pending > 0) Caution(d.Pending + " Sektoren sind unsicher und warten auf Prüfung.");
            if (d.Uncorrectable > 0) Caution(d.Uncorrectable + " Sektoren konnten nicht gelesen werden.");
            if (d.LifePercent >= 0 && d.LifePercent <= 10) Caution("Nur noch " + d.LifePercent + " % Lebensdauer übrig.");
            if (h == DiskHealth.Good && !d.SmartAvailable && string.IsNullOrEmpty(d.WinHealth)) h = DiskHealth.Unknown;
            d.Health = h;
        }

        public static string HealthText(DiskHealth h) => h == DiskHealth.Good ? "Gut" : h == DiskHealth.Caution ? "Vorsicht" : h == DiskHealth.Bad ? "Schlecht" : "Unbekannt";

        /// <summary>Verständliche Zusammenfassung für die Einfach-Ansicht.</summary>
        public static string Explain(DiskInfo d)
        {
            switch (d.Health)
            {
                case DiskHealth.Good:
                    var s = "Das Laufwerk ist gesund";
                    s += d.LifePercent >= 0 ? " – noch " + d.LifePercent + " % Lebensdauer übrig." : ", keine Fehler gefunden.";
                    if (d.LifePercent >= 0 && d.LifePercent < 100 && d.PowerOnHours > 200)
                    {
                        double hoursLeft = d.PowerOnHours * d.LifePercent / (double)(100 - d.LifePercent);
                        double years = hoursLeft / 2920; // 8 Stunden am Tag
                        s += years > 10 ? " Bei deiner bisherigen Nutzung hält es noch weit über 10 Jahre." : " Bei deiner bisherigen Nutzung (8 Stunden am Tag) reicht das für etwa " + Math.Max(1, years).ToString("0", AppInfo.De) + " weitere Jahre.";
                    }
                    return s;
                case DiskHealth.Caution:
                    return "Das Laufwerk zeigt erste Verschleißspuren: " + string.Join(" ", d.Reasons) + " Sichere wichtige Dateien regelmäßig und behalte den Zustand im Auge.";
                case DiskHealth.Bad:
                    return "Achtung: " + string.Join(" ", d.Reasons) + " Sichere deine Daten jetzt und plane einen Austausch ein.";
                default:
                    return AppInfo.IsLinux && !Demo ? "Für Gesundheitswerte braucht Corenook unter Linux das Paket „smartmontools“ und Administratorrechte (z. B. sudo apt install smartmontools, dann Corenook mit sudo starten)." : "Dieses Laufwerk gibt keine Gesundheitsdaten preis (häufig bei USB-Gehäusen und RAID-Controllern).";
            }
        }

        // ---------------- Demo ----------------
        static List<DiskInfo> DemoDisks()
        {
            var nv = new DiskInfo { Number = 0, Model = "Samsung SSD 990 PRO 2TB", Serial = "S73WNJ0W612345K", Firmware = "4B2QJXD7", Bus = "NVMe", Nvme = true, Ssd = true, Size = 2_000_398_934_016, Letters = "C:" };
            var log = new byte[512];
            log[0] = 0; int k = 273 + 36; log[1] = (byte)(k & 0xFF); log[2] = (byte)(k >> 8); log[3] = 100; log[4] = 10; log[5] = 3;
            void L(int o, long v) => BitConverter.GetBytes(v).CopyTo(log, o);
            L(32, 31_482_113); L(48, 24_106_771); L(64, 412_334_901); L(80, 538_120_442); L(96, 1_204); L(112, 1_877); L(128, 6_412); L(144, 41); L(160, 0); L(176, 2);
            ParseNvmeLog(nv, log, 0); nv.WinHealth = "Healthy"; nv.TempMaxC = 68;

            var sata = new DiskInfo { Number = 1, Model = "Crucial CT1000MX500SSD1", Serial = "2117E59AB3C4", Firmware = "M3CR043", Bus = "SATA", Ssd = true, Size = 1_000_204_886_016, Letters = "D:" };
            var hdd = new DiskInfo { Number = 2, Model = "WDC WD20EZRZ-00Z5HB0", Serial = "WD-WCC4M1KX4567", Firmware = "80.00A80", Bus = "SATA", Size = 2_000_398_934_016, Letters = "E:" };
            ParseAta(sata, Table((0x01, 100, 100, 0, 0), (0x05, 100, 100, 10, 0), (0x09, 100, 100, 0, 9_874), (0x0C, 100, 100, 0, 2_103), (0xAB, 100, 100, 0, 0), (0xAC, 100, 100, 0, 0),
                (0xAD, 94, 94, 0, 91), (0xAE, 100, 100, 0, 58), (0xB4, 0, 0, 0, 95), (0xB7, 100, 100, 0, 0), (0xB8, 100, 100, 0, 0), (0xBB, 100, 100, 0, 0), (0xC2, 66, 49, 0, 34), (0xC4, 100, 100, 0, 0),
                (0xC5, 100, 100, 0, 0), (0xC6, 100, 100, 0, 0), (0xC7, 100, 100, 0, 0), (0xCA, 94, 94, 1, 6), (0xCE, 100, 100, 0, 0), (0xF6, 100, 100, 0, 39_214_558_220), (0xF7, 100, 100, 0, 1_404_221_005), (0xF8, 100, 100, 0, 2_291_550_114)),
                Th((0x05, 10), (0xCA, 1)));
            sata.WrittenBytes = 18_420_000_000_000; sata.ReadBytes = 22_910_000_000_000; sata.WinHealth = "Healthy";
            ParseAta(hdd, Table((0x01, 200, 200, 51, 0), (0x03, 172, 168, 21, 4_375), (0x04, 97, 97, 0, 3_288), (0x05, 199, 199, 140, 8), (0x07, 200, 200, 0, 0), (0x09, 61, 61, 0, 28_731),
                (0x0A, 100, 100, 0, 0), (0x0B, 100, 100, 0, 0), (0x0C, 97, 97, 0, 3_244), (0xC0, 200, 200, 0, 112), (0xC1, 154, 154, 0, 140_882), (0xC2, 116, 98, 0, 36), (0xC4, 199, 199, 0, 8),
                (0xC5, 200, 200, 0, 0), (0xC6, 100, 253, 0, 0), (0xC7, 200, 200, 0, 0), (0xC8, 100, 253, 0, 0)),
                Th((0x01, 51), (0x03, 21), (0x05, 140), (0x07, 0)));
            hdd.WinHealth = "Healthy";
            var res = new List<DiskInfo> { nv, sata, hdd };
            foreach (var d in res) Evaluate(d);
            return res;
        }
        static byte[] Table(params (int id, int cur, int worst, int th, long raw)[] a)
        {
            var b = new byte[512];
            for (int i = 0; i < a.Length; i++)
            {
                int o = 2 + i * 12; b[o] = (byte)a[i].id; b[o + 3] = (byte)a[i].cur; b[o + 4] = (byte)a[i].worst;
                for (int k = 0; k < 6; k++) b[o + 5 + k] = (byte)(a[i].raw >> (8 * k));
            }
            return b;
        }
        static byte[] Th(params (int id, int th)[] a)
        {
            var b = new byte[512];
            for (int i = 0; i < a.Length; i++) { int o = 2 + i * 12; b[o] = (byte)a[i].id; b[o + 1] = (byte)a[i].th; }
            return b;
        }
    }
}
