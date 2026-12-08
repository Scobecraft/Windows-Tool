using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Corenook.Core;

namespace Corenook.Tools
{
    public sealed class DeviceProblem
    {
        public string Name, Id, Class, HardwareId;
        public int Code;
        public Level Level;
        public string Title, Explain;
        public string Fix;   // "enable", "restart", "reinstall", "driver", "reboot" oder null
        public string FixText => Fix == "enable" ? "Aktivieren" : Fix == "restart" ? "Neu starten" : Fix == "reinstall" ? "Neu einrichten" : Fix == "driver" ? "Treiber suchen" : Fix == "reboot" ? "PC neu starten" : null;
    }

    /// <summary>Geräte mit Fehlercode im Geräte-Manager – mit verständlicher Erklärung und passender Lösung.</summary>
    public static class DeviceProblems
    {
        public static List<DeviceProblem> Find()
        {
            if (AppInfo.Fake) return Demo();
            return Read();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static List<DeviceProblem> Read()
        {
            var res = new List<DeviceProblem>();
            using (var s = new System.Management.ManagementObjectSearcher("SELECT Name, PNPDeviceID, PNPClass, ConfigManagerErrorCode, HardwareID, Present FROM Win32_PnPEntity WHERE ConfigManagerErrorCode <> 0"))
                foreach (System.Management.ManagementObject o in s.Get())
                    using (o)
                    {
                        int code = Convert.ToInt32(o["ConfigManagerErrorCode"] ?? 0);
                        if (code == 0 || code == 45) continue; // 45 = Gerät gerade nicht angeschlossen
                        try { if (o["Present"] is bool pr && !pr) continue; } catch { }
                        string hw = null;
                        try { hw = (o["HardwareID"] as string[])?.FirstOrDefault(); } catch { }
                        var p = new DeviceProblem
                        {
                            Name = Convert.ToString(o["Name"]), Id = Convert.ToString(o["PNPDeviceID"]), Class = Convert.ToString(o["PNPClass"]), Code = code, HardwareId = hw,
                        };
                        if (string.IsNullOrWhiteSpace(p.Name)) p.Name = "Unbekanntes Gerät";
                        Describe(p); res.Add(p);
                    }
            return res.OrderByDescending(p => p.Level == Level.Bad).ThenByDescending(p => p.Level == Level.Warn).ThenBy(p => p.Name).ToList();
        }

        static void Describe(DeviceProblem p)
        {
            p.Level = Level.Warn; p.Fix = "reinstall";
            switch (p.Code)
            {
                case 1: p.Title = "Nicht richtig eingerichtet"; p.Explain = "Der Treiber passt nicht oder fehlt teilweise. Neu einrichten lässt Windows den Treiber neu laden; hilft das nicht, Treiber suchen."; break;
                case 3: p.Title = "Treiber beschädigt"; p.Explain = "Der Treiber ist beschädigt oder dem PC ging der Speicher aus. Neu einrichten installiert ihn neu."; break;
                case 10: p.Title = "Startet nicht (Code 10)"; p.Explain = "Das Gerät lässt sich nicht starten – meist ein unpassender oder veralteter Treiber. Erst neu einrichten, sonst den Treiber vom Hersteller installieren."; break;
                case 12: p.Title = "Nicht genug freie Ressourcen"; p.Explain = "Zwei Geräte streiten sich um dieselben Ressourcen. Oft hilft ein BIOS-Update oder ein anderes Gerät abzustecken."; p.Fix = null; break;
                case 14: p.Title = "Neustart nötig"; p.Explain = "Das Gerät funktioniert erst nach einem Neustart des PCs richtig."; p.Fix = "reboot"; p.Level = Level.Info; break;
                case 18: case 19: p.Title = "Treiber muss neu installiert werden"; p.Explain = "Die Einträge für dieses Gerät sind fehlerhaft. Neu einrichten behebt das meistens."; break;
                case 21: p.Title = "Wird gerade entfernt"; p.Explain = "Windows entfernt dieses Gerät gerade. Nach einem Neustart sollte der Eintrag weg sein."; p.Fix = "reboot"; p.Level = Level.Info; break;
                case 22: p.Title = "Deaktiviert"; p.Explain = "Das Gerät wurde im Geräte-Manager ausgeschaltet. Wenn du das nicht absichtlich gemacht hast, kannst du es wieder aktivieren."; p.Fix = "enable"; p.Level = Level.Info; break;
                case 24: p.Title = "Nicht vorhanden oder nicht bereit"; p.Explain = "Das Gerät antwortet nicht – evtl. ist es nicht richtig angeschlossen oder der Treiber fehlt."; break;
                case 28: p.Title = "Kein Treiber installiert"; p.Explain = "Für dieses Gerät gibt es keinen Treiber. Corenook sucht über Windows Update danach – oder lade ihn beim Hersteller (Hardware-ID kopieren und danach suchen)."; p.Fix = "driver"; break;
                case 29: p.Title = "Im BIOS ausgeschaltet"; p.Explain = "Die Firmware (BIOS/UEFI) hat das Gerät abgeschaltet. Einschalten geht nur im BIOS-Menü."; p.Fix = null; p.Level = Level.Info; break;
                case 31: p.Title = "Treiber lädt nicht (Code 31)"; p.Explain = "Windows kann den Treiber nicht laden. Neu einrichten oder einen aktuellen Treiber installieren."; break;
                case 32: p.Title = "Treiber-Dienst deaktiviert"; p.Explain = "Der Dienst des Treibers ist ausgeschaltet. Neu einrichten stellt ihn meist wieder her."; break;
                case 37: case 39: p.Title = "Treiber fehlerhaft (Code " + p.Code + ")"; p.Explain = "Der Treiber fehlt, ist beschädigt oder passt nicht. Neu einrichten oder Treiber neu installieren."; break;
                case 40: case 41: p.Title = "Treiber nicht gefunden (Code " + p.Code + ")"; p.Explain = "Der Treiber ist zwar eingetragen, wurde aber nicht gefunden. Neu einrichten hilft meistens."; break;
                case 43: p.Title = "Von Windows gestoppt (Code 43)"; p.Explain = "Das Gerät hat Fehler gemeldet. Bei USB-Geräten: anderen Anschluss/Kabel probieren. Bei Grafikkarten: Treiber neu installieren – hilft das nicht, kann die Hardware defekt sein."; p.Fix = "restart"; p.Level = Level.Bad; break;
                case 47: p.Title = "Zum sicheren Entfernen vorbereitet"; p.Explain = "Das Gerät wurde „sicher entfernt“. Abstecken und wieder anstecken – dann geht es wieder."; p.Fix = null; p.Level = Level.Info; break;
                case 48: p.Title = "Treiber von Windows blockiert"; p.Explain = "Windows hat den Treiber wegen bekannter Probleme gesperrt. Installiere eine neuere Version vom Hersteller."; p.Fix = "driver"; p.Level = Level.Bad; break;
                case 52: p.Title = "Treiber nicht signiert"; p.Explain = "Windows kann die digitale Signatur des Treibers nicht prüfen und lädt ihn nicht. Installiere den offiziellen Treiber vom Hersteller."; p.Fix = "driver"; p.Level = Level.Bad; break;
                default: p.Title = "Fehler (Code " + p.Code + ")"; p.Explain = "Das Gerät meldet ein Problem. Neu einrichten lässt Windows es neu erkennen."; break;
            }
        }

        /// <summary>Führt die Lösung aus. Gibt Fehlertext oder null zurück.</summary>
        public static string Apply(DeviceProblem p)
        {
            if (AppInfo.Fake) return null;
            Shell.Result r;
            switch (p.Fix)
            {
                case "enable": r = Shell.Run("pnputil.exe", "/enable-device " + Shell.Arg(p.Id), 60000); break;
                case "restart": r = Shell.Run("pnputil.exe", "/restart-device " + Shell.Arg(p.Id), 60000); break;
                case "reinstall":
                    r = Shell.Run("pnputil.exe", "/remove-device " + Shell.Arg(p.Id), 60000);
                    if (r.Ok) r = Shell.Run("pnputil.exe", "/scan-devices", 120000);
                    break;
                case "reboot": Shell.Run("shutdown.exe", "/r /t 30 /c \"Corenook: Neustart für Geräteeinrichtung\"", 10000); return null;
                default: return "Für diesen Fehler gibt es keine automatische Lösung.";
            }
            Log.Write("Gerät " + p.Fix + " " + p.Id + ": " + r.Exit + " " + r.Output?.Trim());
            if (r.Ok) return null;
            var o = (r.Output ?? "").Trim();
            if (r.Exit == 3010 || o.IndexOf("reboot", StringComparison.OrdinalIgnoreCase) >= 0 || o.IndexOf("Neustart", StringComparison.OrdinalIgnoreCase) >= 0) return "Erledigt – wirkt nach einem Neustart des PCs.";
            if (o.IndexOf("Invalid", StringComparison.OrdinalIgnoreCase) >= 0 || o.IndexOf("Ungültig", StringComparison.OrdinalIgnoreCase) >= 0)
                return "Diese Windows-Version kennt den Befehl noch nicht. Öffne den Geräte-Manager und wähle beim Gerät „Gerät deinstallieren“ bzw. „Aktivieren“.";
            return "Hat nicht geklappt (" + r.Exit + "): " + (o.Length > 200 ? o.Substring(0, 200) + " …" : o);
        }

        static List<DeviceProblem> Demo()
        {
            var l = new List<DeviceProblem>
            {
                new DeviceProblem { Name = "PCI-Datencontroller", Id = @"PCI\VEN_8086&DEV_A3A3&SUBSYS_86941043&REV_00\3&11583659&0&FC", HardwareId = @"PCI\VEN_8086&DEV_A3A3&SUBSYS_86941043&REV_00", Class = "Other", Code = 28 },
                new DeviceProblem { Name = "Unbekanntes USB-Gerät (Fehler beim Anfordern einer Gerätebeschreibung)", Id = @"USB\VID_0000&PID_0002\5&2A7E1B2&0&4", Class = "USB", Code = 43 },
                new DeviceProblem { Name = "Intel(R) Wireless Bluetooth(R)", Id = @"USB\VID_8087&PID_0026\5&2A7E1B2&0&14", Class = "Bluetooth", Code = 22 },
            };
            foreach (var p in l) Describe(p);
            return l;
        }
    }
}
