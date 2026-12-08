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
            list.Add(Safe("hosts", "Hosts-Datei", Hosts));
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

        // ---------------- Hosts-Datei ----------------
        // Die Hosts-Datei leitet Webadressen um, bevor der DNS-Server gefragt wird. Schadsoftware nutzt das, um z. B.
        // Bank-Seiten auf gefälschte Server umzuleiten oder Updates von Virenscannern zu blockieren.
        static readonly string[] SecurityDomains = { "microsoft.com", "windowsupdate.com", "windows.com", "live.com", "msftconnecttest.com", "defender", "avast", "avg.com", "avira", "bitdefender", "eset", "kaspersky", "malwarebytes", "mcafee", "norton", "sophos", "trendmicro", "gdata", "f-secure", "virustotal" };
        static readonly string[] SensitiveDomains = { "bank", "sparkasse", "volksbank", "paypal", "amazon", "google", "apple.com", "icloud", "facebook", "instagram", "steam", "epicgames", "ebay", "dhl", "netflix", "outlook", "gmx", "web.de", "t-online" };

        public sealed class HostsEntry { public string Ip, Host; public bool Block; public int Line; }
        public static string HostsPath => System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), @"drivers\etc\hosts");

        public static List<HostsEntry> ParseHosts(IEnumerable<string> lines)
        {
            var res = new List<HostsEntry>(); int n = 0;
            foreach (var raw in lines)
            {
                n++;
                var l = raw; int hash = l.IndexOf('#'); if (hash >= 0) l = l.Substring(0, hash);
                var parts = l.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length < 2) continue;
                var ip = parts[0];
                bool block = ip == "0.0.0.0" || ip == "127.0.0.1" || ip == "::1" || ip == "::" || ip.StartsWith("127.");
                for (int i = 1; i < parts.Length; i++)
                {
                    var h = parts[i].ToLowerInvariant();
                    if (h == "localhost" || h == "localhost.localdomain" || h == "local" || h == "broadcasthost" || h == "ip6-localhost" || h == "ip6-loopback") continue;
                    res.Add(new HostsEntry { Ip = ip, Host = h, Block = block, Line = n });
                }
            }
            return res;
        }

        static bool Matches(string host, string[] list) => list.Any(d => host.Contains(d));

        /// <summary>Bewertet die Einträge der Hosts-Datei.</summary>
        public static SecItem RateHosts(List<HostsEntry> e, Func<string> fix)
        {
            var redirSensitive = e.Where(x => !x.Block && (Matches(x.Host, SensitiveDomains) || Matches(x.Host, SecurityDomains))).ToList();
            var blockSecurity = e.Where(x => x.Block && Matches(x.Host, SecurityDomains) && !x.Host.Contains("telemetry") && !x.Host.Contains("vortex") && !x.Host.Contains("watson") && !x.Host.Contains("settings-win")).ToList();
            var redirOther = e.Where(x => !x.Block && !redirSensitive.Contains(x)).ToList();
            var blocks = e.Count(x => x.Block);
            string Few(IEnumerable<HostsEntry> l) => string.Join(", ", l.Select(x => x.Host).Distinct().Take(3)) + (l.Select(x => x.Host).Distinct().Count() > 3 ? " …" : "");
            const string explain = "Die Hosts-Datei (C:\\Windows\\System32\\drivers\\etc\\hosts) legt fest, zu welchem Server eine Webadresse führt – noch bevor das Internet gefragt wird. Schadsoftware trägt dort gerne Umleitungen ein, z. B. von Bank-Seiten auf gefälschte Server, oder sperrt die Update-Server von Virenscannern.\n\nWerbeblocker und manche Programme tragen absichtlich Sperren ein – das ist harmlos. Beim Zurücksetzen legt Corenook eine Sicherung im selben Ordner an.";
            if (redirSensitive.Count > 0)
                return new SecItem { Level = Level.Bad, Status = "Umleitung gefunden", Detail = "Umgeleitet: " + Few(redirSensitive) + " – das ist typisch für Schadsoftware.", Explain = explain, FixText = "Zurücksetzen", Fix = fix };
            if (blockSecurity.Count > 0)
                return new SecItem { Level = Level.Bad, Status = "Schutz blockiert", Detail = "Gesperrt: " + Few(blockSecurity) + " – Updates von Windows oder Virenschutz werden verhindert.", Explain = explain, FixText = "Zurücksetzen", Fix = fix };
            if (redirOther.Count > 0)
                return new SecItem { Level = Level.Warn, Status = redirOther.Count == 1 ? "1 Umleitung" : redirOther.Count + " Umleitungen", Detail = "Umgeleitet: " + Few(redirOther) + ". Hast du das nicht selbst eingetragen, setze die Datei zurück.", Explain = explain, FixText = "Zurücksetzen", Fix = fix };
            if (blocks > 0)
                return new SecItem { Level = Level.Good, Status = "In Ordnung", Detail = blocks + " Adressen werden gesperrt (z. B. Werbung oder Telemetrie) – keine verdächtigen Umleitungen.", Explain = explain, FixText = "Zurücksetzen", Fix = fix };
            return new SecItem { Level = Level.Good, Status = "Unverändert", Detail = "Keine Umleitungen – die Hosts-Datei ist im Originalzustand.", Explain = explain };
        }

        static SecItem Hosts()
        {
            var path = HostsPath;
            if (!System.IO.File.Exists(path)) return new SecItem { Level = Level.Good, Status = "Unverändert", Detail = "Keine Hosts-Datei vorhanden – es gibt keine Umleitungen." };
            return RateHosts(ParseHosts(System.IO.File.ReadAllLines(path)), ResetHosts);
        }

        const string DefaultHosts = "# Copyright (c) 1993-2009 Microsoft Corp.\r\n#\r\n# This is a sample HOSTS file used by Microsoft TCP/IP for Windows.\r\n#\r\n# localhost name resolution is handled within DNS itself.\r\n#\t127.0.0.1       localhost\r\n#\t::1             localhost\r\n";

        /// <summary>Hosts-Datei sichern und auf den Windows-Standard zurücksetzen. Liefert Fehlermeldung oder null.</summary>
        public static string ResetHosts()
        {
            try
            {
                var path = HostsPath;
                if (System.IO.File.Exists(path))
                {
                    var bak = path + ".corenook-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".bak";
                    var attr = System.IO.File.GetAttributes(path);
                    if ((attr & System.IO.FileAttributes.ReadOnly) != 0) System.IO.File.SetAttributes(path, attr & ~System.IO.FileAttributes.ReadOnly);
                    System.IO.File.Copy(path, bak, true);
                }
                System.IO.File.WriteAllText(path, DefaultHosts, new System.Text.UTF8Encoding(false));
                Shell.Run("ipconfig.exe", "/flushdns", 15000);
                Log.Write("Hosts-Datei zurückgesetzt");
                return null;
            }
            catch (UnauthorizedAccessException) { return "Windows hat das Ändern verweigert. Vermutlich schützt ein Virenscanner die Datei – setze sie dort zurück oder deaktiviere den Schutz kurz."; }
            catch (Exception ex) { return "Zurücksetzen fehlgeschlagen: " + ex.Message; }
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
            DemoHosts(),
        };
        static SecItem DemoHosts() { var s = RateHosts(ParseHosts(new[] { "127.0.0.1 localhost", "0.0.0.0 ads.example.net", "0.0.0.0 tracker.example.com", "192.168.178.40 nas.local" }), () => null); s.Key = "hosts"; s.Title = "Hosts-Datei"; return s; }
    }
}
