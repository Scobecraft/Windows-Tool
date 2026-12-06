using System;
using System.Collections.Generic;
using System.Linq;
using System.Management;
using System.Threading;
using Microsoft.Win32;
using Corenook.Core;

namespace Corenook.Tools
{
    public enum Level { Good, Info, Warn, Bad, Unknown }

    public sealed class SecItem
    {
        public string Key, Title, Status, Detail, Explain, FixText; public Level Level;
        public Func<string> Fix; // null = keine Ein-Klick-Lösung; liefert Fehlermeldung oder null
    }

    /// <summary>Sicherheits-Check: Virenschutz, Firewall, Verschlüsselung, Secure Boot, TPM, Benutzerkontensteuerung, Updates.</summary>
    public static class Security
    {
        public static List<SecItem> Check()
        {
            if (AppInfo.Fake) { Thread.Sleep(900); return Demo(); }
            var list = new List<SecItem>();
            list.Add(Safe("av", "Virenschutz", Antivirus));
            list.Add(Safe("fw", "Firewall", Firewall));
            list.Add(Safe("uac", "Benutzerkontensteuerung", Uac));
            list.Add(Safe("sb", "Secure Boot", SecureBoot));
            list.Add(Safe("tpm", "TPM-Sicherheitschip", Tpm));
            list.Add(Safe("bl", "Laufwerksverschlüsselung", BitLocker));
            list.Add(Safe("rdp", "Remotedesktop", Rdp));
            return list;
        }

        static SecItem Safe(string key, string title, Func<SecItem> f)
        {
            try { var s = f(); s.Key = key; s.Title = title; return s; }
            catch (Exception ex) { Log.Write("Sicherheit " + key + ": " + ex.Message); return new SecItem { Key = key, Title = title, Level = Level.Unknown, Status = "Nicht prüfbar", Detail = "Konnte nicht ausgelesen werden." }; }
        }

        static object RegVal(string key, string name) { using (var k = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64).OpenSubKey(key)) return k?.GetValue(name); }

        static SecItem Antivirus()
        {
            var prods = new List<(string name, bool on, bool current)>();
            try
            {
                using (var s = new ManagementObjectSearcher(@"root\SecurityCenter2", "SELECT displayName, productState FROM AntiVirusProduct"))
                    foreach (ManagementObject o in s.Get())
                    {
                        uint st = Convert.ToUInt32(o["productState"]);
                        prods.Add(((string)o["displayName"], ((st >> 12) & 0xF) == 1, ((st >> 4) & 0xF) == 0));
                    }
            }
            catch { }
            var active = prods.FirstOrDefault(p => p.on);
            var fixDef = (Func<string>)(() => Shell.Start("windowsdefender:") ? null : "Windows-Sicherheit ließ sich nicht öffnen.");
            if (active.name != null)
                return active.current
                    ? new SecItem { Level = Level.Good, Status = "Aktiv", Detail = active.name + " schützt deinen PC und ist aktuell." }
                    : new SecItem { Level = Level.Warn, Status = "Veraltet", Detail = active.name + " ist aktiv, die Virendefinitionen sind aber nicht aktuell.", Explain = "Öffne dein Virenschutzprogramm und starte die Aktualisierung. Bei Microsoft Defender: Windows-Sicherheit → Viren- & Bedrohungsschutz → Schutzupdates.", FixText = "Windows-Sicherheit öffnen", Fix = fixDef };
            return new SecItem { Level = Level.Bad, Status = "Aus", Detail = prods.Count > 0 ? "Installiert, aber kein Virenschutz ist eingeschaltet: " + string.Join(", ", prods.Select(p => p.name)) : "Kein aktiver Virenschutz gefunden.", Explain = "Ohne Virenschutz kann Schadsoftware ungehindert laufen. Schalte den Echtzeitschutz von Microsoft Defender wieder ein (Windows-Sicherheit → Viren- & Bedrohungsschutz → Einstellungen verwalten).", FixText = "Windows-Sicherheit öffnen", Fix = fixDef };
        }

        static SecItem Firewall()
        {
            var off = new List<string>();
            foreach (var (k, n) in new[] { ("DomainProfile", "Domäne"), ("StandardProfile", "Privat"), ("PublicProfile", "Öffentlich") })
                if (Convert.ToInt32(RegVal(@"SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy\" + k, "EnableFirewall") ?? 1) == 0) off.Add(n);
            string third = null;
            try { using (var s = new ManagementObjectSearcher(@"root\SecurityCenter2", "SELECT displayName, productState FROM FirewallProduct")) foreach (ManagementObject o in s.Get()) if (((Convert.ToUInt32(o["productState"]) >> 12) & 0xF) == 1) third = (string)o["displayName"]; } catch { }
            if (off.Count == 0) return new SecItem { Level = Level.Good, Status = "An", Detail = "Die Windows-Firewall ist für alle Netzwerke eingeschaltet." };
            if (third != null) return new SecItem { Level = Level.Good, Status = "An", Detail = third + " übernimmt die Firewall." };
            return new SecItem
            {
                Level = Level.Bad, Status = "Teilweise aus", Detail = "Ausgeschaltet für: " + string.Join(", ", off) + ".",
                Explain = "Die Firewall blockiert unerwünschte Zugriffe aus dem Netzwerk. Sie sollte immer an sein – besonders im öffentlichen WLAN.",
                FixText = "Firewall einschalten", Fix = () => { var r = Shell.Run("netsh.exe", "advfirewall set allprofiles state on", 20000); return r.Exit == 0 ? null : "Einschalten fehlgeschlagen (Administratorrechte nötig)."; }
            };
        }

        static SecItem Uac()
        {
            int lua = Convert.ToInt32(RegVal(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "EnableLUA") ?? 1);
            int prompt = Convert.ToInt32(RegVal(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "ConsentPromptBehaviorAdmin") ?? 5);
            const string key = @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System";
            Func<string> fix = () =>
            {
                var a = Shell.Run("reg.exe", "add \"" + key + "\" /v EnableLUA /t REG_DWORD /d 1 /f", 15000);
                var b = Shell.Run("reg.exe", "add \"" + key + "\" /v ConsentPromptBehaviorAdmin /t REG_DWORD /d 5 /f", 15000);
                return a.Exit == 0 && b.Exit == 0 ? null : "Ändern fehlgeschlagen (Administratorrechte nötig).";
            };
            if (lua == 0) return new SecItem { Level = Level.Bad, Status = "Aus", Detail = "Programme bekommen ohne Nachfrage volle Rechte.", Explain = "Die Benutzerkontensteuerung fragt nach, bevor ein Programm Änderungen am System vornimmt. Ohne sie kann Schadsoftware unbemerkt alles verändern. Nach dem Einschalten ist ein Neustart nötig.", FixText = "Einschalten", Fix = fix };
            if (prompt == 0) return new SecItem { Level = Level.Warn, Status = "Ohne Nachfrage", Detail = "Die Nachfrage für Administratoren ist abgeschaltet.", Explain = "Programme erhalten Administratorrechte, ohne dass du gefragt wirst. Empfohlen ist die Standardeinstellung „Nur benachrichtigen, wenn Apps Änderungen vornehmen“.", FixText = "Standard wiederherstellen", Fix = fix };
            return new SecItem { Level = Level.Good, Status = "An", Detail = "Windows fragt nach, bevor Programme Änderungen vornehmen." };
        }

        static SecItem SecureBoot()
        {
            var v = RegVal(@"SYSTEM\CurrentControlSet\Control\SecureBoot\State", "UEFISecureBootEnabled");
            if (v == null) return new SecItem { Level = Level.Info, Status = "Nicht verfügbar", Detail = "Der PC startet im alten BIOS-Modus (Legacy/CSM).", Explain = "Secure Boot verhindert, dass beim Start manipulierte Software geladen wird. Es braucht den UEFI-Startmodus. Die Umstellung ist ein Eingriff im BIOS und sollte nur mit Anleitung erfolgen." };
            if (Convert.ToInt32(v) == 1) return new SecItem { Level = Level.Good, Status = "An", Detail = "Beim Start wird nur vertrauenswürdige Software geladen." };
            return new SecItem { Level = Level.Warn, Status = "Aus", Detail = "Secure Boot ist im BIOS/UEFI ausgeschaltet.", Explain = "Secure Boot schützt vor Schadsoftware, die sich schon vor Windows einnistet (Rootkits). Du kannst es im BIOS/UEFI unter „Boot“ oder „Security“ einschalten. Manche Spiele (Anti-Cheat) setzen es inzwischen voraus." };
        }

        static SecItem Tpm()
        {
            try
            {
                using (var s = new ManagementObjectSearcher(@"root\CIMV2\Security\MicrosoftTpm", "SELECT * FROM Win32_Tpm"))
                    foreach (ManagementObject o in s.Get())
                    {
                        bool en = o["IsEnabled_InitialValue"] is bool b && b;
                        var spec = (o["SpecVersion"] as string ?? "").Split(',')[0].Trim();
                        if (en) return new SecItem { Level = Level.Good, Status = "TPM " + spec, Detail = "Der Sicherheitschip ist aktiv (wird u. a. für Windows 11, BitLocker und Windows Hello gebraucht)." };
                        return new SecItem { Level = Level.Warn, Status = "Deaktiviert", Detail = "Ein TPM ist vorhanden, aber ausgeschaltet.", Explain = "Schalte den TPM im BIOS/UEFI ein (oft „fTPM“ bei AMD oder „PTT“ bei Intel). Er ist Voraussetzung für Windows 11." };
                    }
            }
            catch { }
            return new SecItem { Level = Level.Warn, Status = "Nicht gefunden", Detail = "Kein aktiver TPM-Chip gefunden.", Explain = "Viele PCs haben einen TPM, der nur im BIOS/UEFI eingeschaltet werden muss (AMD: „fTPM“, Intel: „PTT“)." };
        }

        static SecItem BitLocker()
        {
            try
            {
                var sys = Environment.GetFolderPath(Environment.SpecialFolder.Windows).Substring(0, 2);
                using (var s = new ManagementObjectSearcher(@"root\CIMV2\Security\MicrosoftVolumeEncryption", "SELECT DriveLetter, ProtectionStatus FROM Win32_EncryptableVolume"))
                    foreach (ManagementObject o in s.Get())
                        if (string.Equals(o["DriveLetter"] as string, sys, StringComparison.OrdinalIgnoreCase))
                            return Convert.ToInt32(o["ProtectionStatus"]) == 1
                                ? new SecItem { Level = Level.Good, Status = "Verschlüsselt", Detail = "Laufwerk " + sys + " ist mit BitLocker geschützt. Bewahre den Wiederherstellungsschlüssel gut auf." }
                                : new SecItem { Level = Level.Info, Status = "Nicht verschlüsselt", Detail = "Laufwerk " + sys + " ist nicht verschlüsselt.", Explain = "Bei Laptops empfehlenswert: Wird das Gerät gestohlen, kann niemand deine Dateien lesen. Vor dem Einschalten unbedingt den Wiederherstellungsschlüssel sichern.", FixText = "BitLocker öffnen", Fix = () => Shell.Start("control.exe", "/name Microsoft.BitLockerDriveEncryption") ? null : "Ließ sich nicht öffnen." };
            }
            catch { }
            return new SecItem { Level = Level.Info, Status = "Nicht verfügbar", Detail = "BitLocker gibt es nur in Windows Pro/Enterprise. In Windows Home heißt es ggf. „Geräteverschlüsselung“ (Einstellungen → Datenschutz & Sicherheit)." };
        }

        static SecItem Rdp()
        {
            int deny = Convert.ToInt32(RegVal(@"SYSTEM\CurrentControlSet\Control\Terminal Server", "fDenyTSConnections") ?? 1);
            if (deny == 1) return new SecItem { Level = Level.Good, Status = "Aus", Detail = "Niemand kann sich per Remotedesktop auf deinen PC verbinden." };
            return new SecItem
            {
                Level = Level.Info, Status = "An", Detail = "Andere Geräte können sich per Remotedesktop anmelden.",
                Explain = "Wenn du das nicht bewusst nutzt, schalte es aus – offene Remotezugänge sind ein beliebtes Angriffsziel.",
                FixText = "Ausschalten", Fix = () => Shell.Run("reg.exe", "add \"HKLM\\SYSTEM\\CurrentControlSet\\Control\\Terminal Server\" /v fDenyTSConnections /t REG_DWORD /d 1 /f", 15000).Exit == 0 ? null : "Ausschalten fehlgeschlagen."
            };
        }

        /// <summary>Ausstehende Windows-Updates zählen (dauert 10–60 s). -1 = unbekannt.</summary>
        public static SecItem WindowsUpdates(CancellationToken ct)
        {
            var it = new SecItem { Key = "wu", Title = "Windows-Updates" };
            Func<string> open = () => Shell.Start("ms-settings:windowsupdate") ? null : "Ließ sich nicht öffnen.";
            if (AppInfo.Fake) { Thread.Sleep(2200); it.Level = Level.Warn; it.Status = "2 ausstehend"; it.Detail = "Kumulatives Update für Windows 11 und ein Update für Microsoft Defender warten auf die Installation."; it.FixText = "Windows Update öffnen"; it.Fix = open; it.Explain = "Updates schließen Sicherheitslücken. Installiere sie zeitnah – meist ist danach ein Neustart nötig."; return it; }
            try
            {
                dynamic session = Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.Session"));
                session.ClientApplicationID = "Corenook";
                dynamic searcher = session.CreateUpdateSearcher();
                dynamic result = searcher.Search("IsInstalled=0 and Type='Software' and IsHidden=0");
                int n = result.Updates.Count; var names = new List<string>(); bool critical = false;
                for (int i = 0; i < n; i++)
                {
                    dynamic u = result.Updates.Item(i); try { names.Add((string)u.Title); } catch { }
                    try { var sev = (string)u.MsrcSeverity; if (sev == "Critical" || sev == "Important") critical = true; } catch { }
                }
                if (n == 0) { it.Level = Level.Good; it.Status = "Aktuell"; it.Detail = "Keine ausstehenden Windows-Updates."; }
                else
                {
                    it.Level = critical ? Level.Bad : Level.Warn; it.Status = n + " ausstehend";
                    it.Detail = string.Join(" · ", names.Take(3).Select(x => x.Length > 70 ? x.Substring(0, 70) + "…" : x)) + (n > 3 ? " …" : "");
                    it.Explain = "Updates schließen Sicherheitslücken. Installiere sie zeitnah – meist ist danach ein Neustart nötig."; it.FixText = "Windows Update öffnen"; it.Fix = open;
                }
            }
            catch (Exception ex) { Log.Write("Windows-Updates: " + ex.Message); it.Level = Level.Unknown; it.Status = "Nicht prüfbar"; it.Detail = "Der Windows-Update-Dienst hat nicht geantwortet."; it.FixText = "Windows Update öffnen"; it.Fix = open; }
            return it;
        }

        static List<SecItem> Demo() => new List<SecItem>
        {
            new SecItem { Key = "av", Title = "Virenschutz", Level = Level.Good, Status = "Aktiv", Detail = "Microsoft Defender Antivirus schützt deinen PC und ist aktuell." },
            new SecItem { Key = "fw", Title = "Firewall", Level = Level.Bad, Status = "Teilweise aus", Detail = "Ausgeschaltet für: Öffentlich.", Explain = "Die Firewall blockiert unerwünschte Zugriffe aus dem Netzwerk. Sie sollte immer an sein – besonders im öffentlichen WLAN.", FixText = "Firewall einschalten", Fix = () => null },
            new SecItem { Key = "uac", Title = "Benutzerkontensteuerung", Level = Level.Good, Status = "An", Detail = "Windows fragt nach, bevor Programme Änderungen vornehmen." },
            new SecItem { Key = "sb", Title = "Secure Boot", Level = Level.Warn, Status = "Aus", Detail = "Secure Boot ist im BIOS/UEFI ausgeschaltet.", Explain = "Secure Boot schützt vor Schadsoftware, die sich schon vor Windows einnistet (Rootkits). Du kannst es im BIOS/UEFI unter „Boot“ oder „Security“ einschalten." },
            new SecItem { Key = "tpm", Title = "TPM-Sicherheitschip", Level = Level.Good, Status = "TPM 2.0", Detail = "Der Sicherheitschip ist aktiv (wird u. a. für Windows 11, BitLocker und Windows Hello gebraucht)." },
            new SecItem { Key = "bl", Title = "Laufwerksverschlüsselung", Level = Level.Info, Status = "Nicht verschlüsselt", Detail = "Laufwerk C: ist nicht verschlüsselt.", Explain = "Bei Laptops empfehlenswert: Wird das Gerät gestohlen, kann niemand deine Dateien lesen.", FixText = "BitLocker öffnen", Fix = () => null },
            new SecItem { Key = "rdp", Title = "Remotedesktop", Level = Level.Good, Status = "Aus", Detail = "Niemand kann sich per Remotedesktop auf deinen PC verbinden." },
        };
    }
}
