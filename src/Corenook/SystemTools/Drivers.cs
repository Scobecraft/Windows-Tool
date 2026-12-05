using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Corenook.Core;

namespace Corenook.SystemTools
{
    public sealed class DriverUpdate
    {
        public string Id, Title, Manufacturer, Model, Class, Description;
        public DateTime Date; public long SizeBytes;
        public bool Selected = true;
        public string State = ""; // "", "Wird geladen", "Installiert", "Fehler"
        internal object Com;
    }

    public sealed class InstalledDriver
    {
        public string Device, Version, Provider, Class; public DateTime Date;
        public double AgeYears => Date == DateTime.MinValue ? double.NaN : (DateTime.Now - Date).TotalDays / 365.25;
    }

    /// <summary>Sucht Treiber-Updates über den Windows-Update-Dienst (Microsoft Update-Katalog) und installiert sie.</summary>
    public static class Drivers
    {
        public static bool Demo;

        /// <summary>Sucht nicht installierte Treiber-Updates. Dauert je nach Verbindung 10–90 Sekunden.</summary>
        public static Task<List<DriverUpdate>> SearchAsync(CancellationToken ct) => Task.Run(() =>
        {
            if (Demo || !AppInfo.IsWindows)
            {
                Thread.Sleep(2500);
                return new List<DriverUpdate>
                {
                    new DriverUpdate { Id = "d1", Title = "Realtek Semiconductor Corp. - Extension - 10.0.26100.21310", Manufacturer = "Realtek Semiconductor Corp.", Model = "Realtek High Definition Audio", Class = "Audio", Date = new DateTime(2026, 9, 18), SizeBytes = 38_200_000 },
                    new DriverUpdate { Id = "d2", Title = "Intel - Net - 23.110.0.5", Manufacturer = "Intel", Model = "Intel(R) Wi-Fi 6E AX210 160MHz", Class = "Net", Date = new DateTime(2026, 8, 2), SizeBytes = 21_700_000 },
                    new DriverUpdate { Id = "d3", Title = "Advanced Micro Devices, Inc. - System - 7.06.02.123", Manufacturer = "Advanced Micro Devices, Inc.", Model = "AMD GPIO Controller", Class = "System", Date = new DateTime(2026, 6, 11), SizeBytes = 410_000 },
                };
            }
            dynamic session = Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.Session"));
            session.ClientApplicationID = "Corenook";
            dynamic searcher = session.CreateUpdateSearcher();
            try { searcher.ServerSelection = 2; } catch { } // ssWindowsUpdate: auch optionale Treiber
            searcher.Online = true;
            dynamic result = searcher.Search("IsInstalled=0 and Type='Driver' and IsHidden=0");
            var list = new List<DriverUpdate>();
            int n = result.Updates.Count;
            for (int i = 0; i < n; i++)
            {
                if (ct.IsCancellationRequested) break;
                dynamic u = result.Updates.Item(i);
                var d = new DriverUpdate { Com = u };
                try { d.Id = (string)u.Identity.UpdateID; } catch { d.Id = Guid.NewGuid().ToString(); }
                try { d.Title = (string)u.Title; } catch { d.Title = "Treiber"; }
                try { d.Manufacturer = (string)u.DriverManufacturer; } catch { }
                try { d.Model = (string)u.DriverModel; } catch { }
                try { d.Class = (string)u.DriverClass; } catch { }
                try { d.Description = (string)u.Description; } catch { }
                try { d.Date = (DateTime)u.DriverVerDate; } catch { }
                try { d.SizeBytes = Convert.ToInt64(u.MaxDownloadSize); } catch { }
                list.Add(d);
            }
            Log.Write("Treibersuche: " + list.Count + " Updates gefunden");
            return list;
        }, ct);

        /// <summary>Lädt und installiert die ausgewählten Treiber nacheinander. Gibt zurück, ob ein Neustart nötig ist.</summary>
        public static Task<bool> InstallAsync(List<DriverUpdate> updates, Action<DriverUpdate, string> progress, CancellationToken ct) => Task.Run(() =>
        {
            bool reboot = false;
            if (Demo || !AppInfo.IsWindows)
            {
                foreach (var d in updates)
                {
                    if (ct.IsCancellationRequested) break;
                    progress(d, "Wird heruntergeladen …"); Thread.Sleep(1200);
                    progress(d, "Wird installiert …"); Thread.Sleep(1200);
                    progress(d, "Installiert");
                }
                return true;
            }
            dynamic session = Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.Session"));
            session.ClientApplicationID = "Corenook";
            foreach (var d in updates)
            {
                if (ct.IsCancellationRequested) break;
                try
                {
                    dynamic u = d.Com;
                    try { if (!(bool)u.EulaAccepted) u.AcceptEula(); } catch { }
                    dynamic coll = Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.UpdateColl"));
                    coll.Add(u);
                    progress(d, "Wird heruntergeladen …");
                    dynamic dl = session.CreateUpdateDownloader(); dl.Updates = coll;
                    dynamic dr = dl.Download();
                    if ((int)dr.ResultCode >= 4) { progress(d, "Download fehlgeschlagen"); continue; }
                    progress(d, "Wird installiert …");
                    dynamic inst = session.CreateUpdateInstaller(); inst.Updates = coll;
                    try { inst.ForceQuiet = true; } catch { }
                    dynamic ir = inst.Install();
                    int code = (int)ir.ResultCode;
                    if ((bool)ir.RebootRequired) reboot = true;
                    progress(d, code == 2 ? "Installiert" : code == 3 ? "Installiert (mit Warnungen)" : "Installation fehlgeschlagen");
                    Log.Write("Treiber " + d.Title + ": Ergebnis " + code);
                }
                catch (Exception ex)
                {
                    Log.Write("Treiberinstallation " + d.Title + ": " + ex.Message);
                    progress(d, "Fehler: " + Short(ex.Message));
                }
            }
            return reboot;
        }, ct);

        static string Short(string s) => s.Length > 60 ? s.Substring(0, 60) + "…" : s;

        /// <summary>Installierte Treiber wichtiger Geräteklassen mit Datum und Version.</summary>
        public static List<InstalledDriver> Installed()
        {
            if (Demo || !AppInfo.IsWindows)
                return new List<InstalledDriver>
                {
                    new InstalledDriver { Device = "NVIDIA GeForce RTX 4070", Version = "32.0.15.7680", Provider = "NVIDIA", Class = "Grafik", Date = new DateTime(2026, 7, 9) },
                    new InstalledDriver { Device = "Realtek High Definition Audio", Version = "6.0.9600.1", Provider = "Realtek Semiconductor Corp.", Class = "Audio", Date = new DateTime(2023, 11, 3) },
                    new InstalledDriver { Device = "Intel(R) Wi-Fi 6E AX210 160MHz", Version = "23.60.1.2", Provider = "Intel", Class = "Netzwerk", Date = new DateTime(2024, 6, 20) },
                    new InstalledDriver { Device = "Realtek Gaming 2.5GbE Family Controller", Version = "10.68.815.2023", Provider = "Realtek", Class = "Netzwerk", Date = new DateTime(2023, 8, 15) },
                    new InstalledDriver { Device = "AMD SMBus", Version = "5.12.0.38", Provider = "Advanced Micro Devices, Inc", Class = "System", Date = new DateTime(2022, 4, 4) },
                    new InstalledDriver { Device = "Samsung NVMe Controller", Version = "3.3.0.2003", Provider = "Samsung Electronics Co., Ltd", Class = "Speicher", Date = new DateTime(2021, 9, 2) },
                    new InstalledDriver { Device = "Bluetooth-Gerät (RFCOMM)", Version = "10.0.26100.1", Provider = "Microsoft", Class = "Bluetooth", Date = new DateTime(2006, 6, 21) },
                };
            var res = new List<InstalledDriver>();
            var classes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            { ["DISPLAY"] = "Grafik", ["MEDIA"] = "Audio", ["NET"] = "Netzwerk", ["BLUETOOTH"] = "Bluetooth", ["SCSIADAPTER"] = "Speicher", ["HDC"] = "Speicher", ["SYSTEM"] = "System", ["USB"] = "USB", ["CAMERA"] = "Kamera", ["IMAGE"] = "Kamera", ["BIOMETRIC"] = "Biometrie" };
            try
            {
                using (var s = new System.Management.ManagementObjectSearcher("SELECT DeviceName, DriverVersion, DriverProviderName, DeviceClass, DriverDate FROM Win32_PnPSignedDriver"))
                    foreach (System.Management.ManagementObject o in s.Get())
                    {
                        var cls = Convert.ToString(o["DeviceClass"]) ?? "";
                        var name = Convert.ToString(o["DeviceName"]) ?? "";
                        var prov = Convert.ToString(o["DriverProviderName"]) ?? "";
                        if (!classes.TryGetValue(cls, out var de) || string.IsNullOrWhiteSpace(name)) { o.Dispose(); continue; }
                        // Windows-Standardtreiber für Systemgeräte ausblenden – zu viele Einträge
                        if (de == "System" && prov.StartsWith("Microsoft", StringComparison.OrdinalIgnoreCase)) { o.Dispose(); continue; }
                        if (de == "USB" && prov.StartsWith("Microsoft", StringComparison.OrdinalIgnoreCase)) { o.Dispose(); continue; }
                        DateTime date = DateTime.MinValue;
                        try { var ds = Convert.ToString(o["DriverDate"]); if (!string.IsNullOrEmpty(ds)) date = System.Management.ManagementDateTimeConverter.ToDateTime(ds); } catch { }
                        res.Add(new InstalledDriver { Device = name.Trim(), Version = Convert.ToString(o["DriverVersion"]), Provider = prov, Class = de, Date = date });
                        o.Dispose();
                    }
            }
            catch (Exception ex) { Log.Write("Treiberliste: " + ex.Message); }
            return res.GroupBy(d => d.Device + d.Version).Select(g => g.First())
                .OrderBy(d => d.Class == "Grafik" ? 0 : 1).ThenBy(d => d.Class).ThenBy(d => d.Device).ToList();
        }

        /// <summary>Seite des Herstellers für aktuelle Grafiktreiber (Windows Update liefert oft ältere Versionen).</summary>
        public static (string name, string url) GpuVendorPage(string gpuName)
        {
            var n = (gpuName ?? "").ToLowerInvariant();
            if (n.Contains("nvidia") || n.Contains("geforce") || n.Contains("rtx") || n.Contains("gtx")) return ("NVIDIA App / GeForce-Treiber", "https://www.nvidia.com/de-de/drivers/");
            if (n.Contains("amd") || n.Contains("radeon")) return ("AMD Software: Adrenalin Edition", "https://www.amd.com/de/support/download/drivers.html");
            if (n.Contains("intel") || n.Contains("arc")) return ("Intel Treiber- und Support-Assistent", "https://www.intel.de/content/www/de/de/support/detect.html");
            return (null, null);
        }
    }
}
