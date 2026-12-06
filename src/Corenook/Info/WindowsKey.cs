using System;
using System.Linq;
using Microsoft.Win32;
using Corenook.Core;

namespace Corenook.Info
{
    public sealed class LicenseInfo
    {
        public string Edition = "", InstalledKey = "", FirmwareKey = "", PartialKey = "", Channel = "", Status = "";
        public bool Activated; public bool IsGeneric;
        public string BestKey => !string.IsNullOrEmpty(FirmwareKey) ? FirmwareKey : InstalledKey;
    }

    /// <summary>Liest den Windows-Produktschlüssel aus dem UEFI/BIOS und den Lizenzstatus.</summary>
    public static class WindowsKey
    {
        // Allgemeine Installationsschlüssel von Microsoft – werden bei digitaler Lizenz angezeigt, sind aber keine eigene Lizenz
        static readonly string[] Generic =
        {
            "YTMG3-N6DKC-DKB77-7M9GH-8HVX7", "VK7JG-NPHTM-C97JM-9MPGT-3V66T", "BT79Q-G7N6G-PGBYW-4YWX6-6F4BT", "3KHY7-WNT83-DGQKR-F7HPR-844BM",
            "NPPR9-FWDCX-D2C8J-H872K-2YT43", "W269N-WFGWX-YVC9B-4J6C9-T83GX", "TX9XD-98N7V-6WMQ6-BX7FG-H8Q99", "7HNRX-D7KGG-3K4RQ-4WPJ4-YTDFH",
            "DXG7C-N36C4-C4HTG-X4T3X-2YV77", "YNMGQ-8RYV3-4PGQ3-C8XTP-7CFBY", "8PTT6-RNW4C-6V7J2-C2D3X-MHBPB", "NW6C2-QMPVW-D7KKK-3GKT6-VCFB2",
        };

        public static LicenseInfo Read(bool demo)
        {
            if (demo || !AppInfo.IsWindows)
                return new LicenseInfo { Edition = "Windows 11 Pro", FirmwareKey = "XXXXX-DEMO0-KEY00-NICHT-ECHT0", PartialKey = "3V66T", Channel = "Retail", Status = "Aktiviert (digitale Lizenz)", Activated = true, IsGeneric = true };
            var li = new LicenseInfo();
            try
            {
                using (var k = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64).OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                {
                    li.Edition = Convert.ToString(k?.GetValue("ProductName")) ?? "";
                    if (Environment.OSVersion.Version.Build >= 22000) li.Edition = li.Edition.Replace("Windows 10", "Windows 11");
                }
            }
            catch (Exception ex) { Log.Write("Produktschlüssel (Registry): " + ex.Message); }
            try
            {
                using (var s = new System.Management.ManagementObjectSearcher("SELECT OA3xOriginalProductKey FROM SoftwareLicensingService"))
                    foreach (System.Management.ManagementObject o in s.Get()) { li.FirmwareKey = Convert.ToString(o["OA3xOriginalProductKey"])?.Trim() ?? ""; o.Dispose(); }
            }
            catch (Exception ex) { Log.Write("Produktschlüssel (Firmware): " + ex.Message); }
            try
            {
                using (var s = new System.Management.ManagementObjectSearcher("SELECT Description, PartialProductKey, LicenseStatus FROM SoftwareLicensingProduct WHERE ApplicationID='55c92734-d682-4d71-983e-d6ec3f16059f' AND PartialProductKey IS NOT NULL"))
                    foreach (System.Management.ManagementObject o in s.Get())
                    {
                        li.PartialKey = Convert.ToString(o["PartialProductKey"]);
                        var desc = Convert.ToString(o["Description"]) ?? "";
                        li.Channel = desc.Contains("RETAIL") ? "Retail (einzeln gekauft)" : desc.Contains("OEM") ? "OEM (beim PC dabei)" : desc.Contains("VOLUME") ? "Volumenlizenz (Firma/Schule)" : desc;
                        int st = Convert.ToInt32(o["LicenseStatus"]);
                        li.Activated = st == 1;
                        li.Status = st switch { 1 => "Aktiviert", 0 => "Nicht lizenziert", 2 => "Kulanzzeitraum", 3 => "Zusätzlicher Kulanzzeitraum", 4 => "Nicht originaler Kulanzzeitraum", 5 => "Benachrichtigungsmodus", _ => "Erweiterter Kulanzzeitraum" };
                        o.Dispose();
                    }
            }
            catch (Exception ex) { Log.Write("Lizenzstatus: " + ex.Message); }
            // Kein Auslesen des vollständigen Schlüssels aus der Registrierung mehr: Virenscanner halten das für Datendiebstahl.
            // Windows nennt die letzten 5 Zeichen – daran erkennen wir die allgemeinen Microsoft-Schlüssel.
            li.IsGeneric = !string.IsNullOrEmpty(li.PartialKey) && Generic.Any(g => g.EndsWith(li.PartialKey, StringComparison.OrdinalIgnoreCase));
            if (li.IsGeneric && li.Activated) li.Status = "Aktiviert (digitale Lizenz)";
            return li;
        }
    }
}
