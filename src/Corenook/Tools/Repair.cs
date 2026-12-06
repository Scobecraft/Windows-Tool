using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;
using Corenook.Core;

namespace Corenook.Tools
{
    public sealed class RepairStep
    {
        public string Key, Title, Short, Explain, Duration; public bool Restart, Pro;
        /// <summary>Führt den Schritt aus; Zeilen gehen an log. Liefert (ok, Zusammenfassung).</summary>
        public Func<Action<string>, CancellationToken, (bool ok, string summary)> Run;
    }

    /// <summary>Reparatur-Assistent: Windows-Bordmittel verständlich verpackt.</summary>
    public static class Repair
    {
        public static readonly List<RepairStep> Steps = new List<RepairStep>
        {
            new RepairStep
            {
                Key = "sfc", Title = "Systemdateien prüfen und reparieren", Short = "SFC – findet beschädigte Windows-Dateien und ersetzt sie", Duration = "10–20 Min.",
                Explain = "Die „Systemdatei-Überprüfung“ (sfc /scannow) vergleicht alle geschützten Windows-Dateien mit sauberen Kopien und ersetzt beschädigte. Hilft bei Abstürzen, Bluescreens und Programmen, die nicht mehr starten. Wenn SFC Fehler nicht beheben kann, zuerst „Windows-Abbild reparieren“ ausführen und danach SFC erneut.",
                Run = (log, ct) =>
                {
                    var r = Fake(log, ct, "Überprüfung 100 % abgeschlossen.", "Der Windows-Ressourcenschutz hat keine Integritätsverletzungen gefunden.") ?? Shell.Run("sfc.exe", "/scannow", 60 * 60000, l => log(Clean(l)), ct, Encoding.Unicode);
                    var o = r.Output;
                    if (r.Cancelled) return (false, "Abgebrochen");
                    if (Regex.IsMatch(o, "keine Integritätsverletzungen|did not find any integrity violations", RegexOptions.IgnoreCase)) return (true, "Keine beschädigten Dateien gefunden.");
                    if (Regex.IsMatch(o, "erfolgreich repariert|successfully repaired", RegexOptions.IgnoreCase)) return (true, "Beschädigte Dateien wurden repariert. Bitte neu starten.");
                    if (Regex.IsMatch(o, "konnte einige|unable to fix|nicht reparieren", RegexOptions.IgnoreCase)) return (false, "Einige Dateien ließen sich nicht reparieren. Führe „Windows-Abbild reparieren“ aus und danach diesen Schritt erneut.");
                    return (r.Exit == 0, r.Exit == 0 ? "Fertig." : "SFC wurde mit Code " + r.Exit + " beendet. Administratorrechte nötig?");
                }
            },
            new RepairStep
            {
                Key = "dism", Title = "Windows-Abbild reparieren", Short = "DISM – lädt saubere Systemdateien von Windows Update", Duration = "10–30 Min.",
                Explain = "DISM prüft den Komponentenspeicher, aus dem Windows seine Dateien repariert, und lädt beschädigte Teile über Windows Update neu herunter. Braucht eine Internetverbindung. Danach am besten noch einmal „Systemdateien prüfen“.",
                Run = (log, ct) =>
                {
                    var r = Fake(log, ct, "[==========================100.0%==========================]", "Der Wiederherstellungsvorgang wurde erfolgreich abgeschlossen.") ?? Shell.Run("DISM.exe", "/Online /Cleanup-Image /RestoreHealth", 90 * 60000, l => log(Clean(l)), ct);
                    if (r.Cancelled) return (false, "Abgebrochen");
                    if (r.Exit == 0) return (true, "Das Windows-Abbild ist in Ordnung bzw. wurde repariert.");
                    if (r.Exit == unchecked((int)0x800F081F)) return (false, "Die Quelldateien wurden nicht gefunden. Prüfe die Internetverbindung oder führe zuerst „Windows Update zurücksetzen“ aus.");
                    return (false, "DISM wurde mit Fehler 0x" + ((uint)r.Exit).ToString("X8") + " beendet.");
                }
            },
            new RepairStep
            {
                Key = "wu", Title = "Windows Update zurücksetzen", Short = "Hilft, wenn Updates hängen oder immer wieder fehlschlagen", Duration = "1–2 Min.", Restart = true,
                Explain = "Stoppt die Update-Dienste, benennt den Download-Zwischenspeicher (SoftwareDistribution) und den Signatur-Speicher (catroot2) um und startet alles neu. Windows lädt die Updates danach frisch herunter. Der Update-Verlauf in den Einstellungen ist danach leer – installierte Updates bleiben natürlich erhalten.",
                Run = (log, ct) =>
                {
                    if (AppInfo.Fake) { Fake(log, ct, "Dienste gestoppt", "Ordner umbenannt", "Dienste gestartet"); return (true, "Windows Update wurde zurückgesetzt. Starte den PC neu und suche dann nach Updates."); }
                    var svcs = new[] { "wuauserv", "cryptSvc", "bits", "msiserver" };
                    foreach (var s in svcs) { log("Stoppe Dienst " + s + " …"); Shell.Run("net.exe", "stop " + s + " /y", 60000, null, ct); }
                    var win = Environment.GetFolderPath(Environment.SpecialFolder.Windows); var stamp = DateTime.Now.ToString("yyyyMMddHHmm"); bool ok = true;
                    foreach (var d in new[] { Path.Combine(win, "SoftwareDistribution"), Path.Combine(win, "System32", "catroot2") })
                    {
                        try { if (Directory.Exists(d)) { Directory.Move(d, d + ".corenook-" + stamp); log("Umbenannt: " + d); } }
                        catch (Exception ex) { ok = false; log("Konnte " + d + " nicht umbenennen: " + ex.Message); }
                    }
                    foreach (var s in svcs) { log("Starte Dienst " + s + " …"); Shell.Run("net.exe", "start " + s, 60000, null, ct); }
                    return ok ? (true, "Windows Update wurde zurückgesetzt. Starte den PC neu und suche dann nach Updates.") : (false, "Teilweise fehlgeschlagen – ein Ordner war noch in Benutzung. Nach einem Neustart erneut versuchen.");
                }
            },
            new RepairStep
            {
                Key = "net", Title = "Netzwerk zurücksetzen", Short = "Hilft bei „Kein Internet“, obwohl WLAN/Kabel verbunden ist", Duration = "1 Min.", Restart = true,
                Explain = "Setzt Winsock und den TCP/IP-Stapel auf Werkseinstellungen zurück, leert den DNS-Zwischenspeicher und holt eine neue IP-Adresse. Feste IP-Einstellungen und VPN-Adapter müssen danach eventuell neu eingerichtet werden. Die Verbindung ist kurz unterbrochen.",
                Run = (log, ct) =>
                {
                    if (AppInfo.Fake) { Fake(log, ct, "Winsock-Katalog zurückgesetzt", "TCP/IP zurückgesetzt", "DNS-Zwischenspeicher geleert", "Neue IP-Adresse angefordert"); return (true, "Netzwerk zurückgesetzt. Bitte neu starten."); }
                    bool ok = true;
                    foreach (var (exe, args) in new[] { ("netsh.exe", "winsock reset"), ("netsh.exe", "int ip reset"), ("ipconfig.exe", "/flushdns"), ("ipconfig.exe", "/release"), ("ipconfig.exe", "/renew") })
                    {
                        log("> " + Path.GetFileNameWithoutExtension(exe) + " " + args);
                        var r = Shell.Run(exe, args, 120000, l => log(l), ct);
                        if (r.Exit != 0 && !args.StartsWith("/re")) ok = false;
                    }
                    return ok ? (true, "Netzwerk zurückgesetzt. Bitte neu starten.") : (false, "Einige Befehle sind fehlgeschlagen (Administratorrechte nötig?).");
                }
            },
            new RepairStep
            {
                Key = "dns", Title = "DNS-Zwischenspeicher leeren", Short = "Hilft, wenn einzelne Webseiten nicht laden", Duration = "Sekunden",
                Explain = "Windows merkt sich, zu welcher Adresse ein Webseitenname gehört. Veraltete Einträge führen dazu, dass einzelne Seiten nicht erreichbar sind. Leeren ist völlig harmlos.",
                Run = (log, ct) =>
                {
                    var r = Fake(log, ct, "Der DNS-Auflösungscache wurde geleert.") ?? Shell.Run("ipconfig.exe", "/flushdns", 30000, l => log(l), ct);
                    return r.Exit == 0 ? (true, "DNS-Zwischenspeicher geleert.") : (false, "Fehlgeschlagen.");
                }
            },
            new RepairStep
            {
                Key = "store", Title = "Microsoft Store reparieren", Short = "Hilft, wenn der Store nicht öffnet oder Apps nicht laden", Duration = "1–2 Min.",
                Explain = "Leert den Zwischenspeicher des Microsoft Store (wsreset) und registriert die Store-App neu. Deine installierten Apps bleiben erhalten.",
                Run = (log, ct) =>
                {
                    if (AppInfo.Fake) { Fake(log, ct, "Store-Zwischenspeicher geleert", "Store-App neu registriert"); return (true, "Microsoft Store repariert."); }
                    log("Leere Store-Zwischenspeicher (wsreset) …");
                    Shell.Run("wsreset.exe", "-i", 120000, l => log(l), ct);
                    log("Registriere Store-App neu …");
                    var r = Shell.PowerShell("Get-AppxPackage -AllUsers Microsoft.WindowsStore | ForEach-Object { Add-AppxPackage -DisableDevelopmentMode -Register \"$($_.InstallLocation)\\AppXManifest.xml\" -ErrorAction SilentlyContinue }; 'fertig'", 300000, l => log(l), ct);
                    try { Shell.Run("taskkill.exe", "/IM WinStore.App.exe /F", 10000); } catch { }
                    return r.Exit == 0 ? (true, "Microsoft Store repariert. Öffne ihn zum Testen.") : (false, "Neu registrieren fehlgeschlagen.");
                }
            },
            new RepairStep
            {
                Key = "chk", Title = "Laufwerk C: auf Fehler prüfen", Short = "CHKDSK – prüft das Dateisystem im laufenden Betrieb", Duration = "2–10 Min.", Pro = true,
                Explain = "Prüft das Dateisystem auf Fehler, ohne den PC neu zu starten (chkdsk /scan). Werden Fehler gefunden, plant Windows die Reparatur für den nächsten Neustart ein.",
                Run = (log, ct) =>
                {
                    var r = Fake(log, ct, "Phase 1: Basisdateisystem-Struktur wird untersucht ...", "Das Dateisystem wurde überprüft. Es wurden keine Probleme festgestellt.") ?? Shell.Run("chkdsk.exe", "C: /scan", 60 * 60000, l => log(Clean(l)), ct);
                    if (Regex.IsMatch(r.Output, "keine Probleme|found no problems", RegexOptions.IgnoreCase)) return (true, "Keine Fehler im Dateisystem.");
                    if (r.Exit == 0) return (true, "Prüfung abgeschlossen.");
                    return (false, "Es wurden Probleme gefunden. Führe „chkdsk C: /f“ aus und starte neu – oder lass Windows die Reparatur beim nächsten Start erledigen.");
                }
            },
        };

        static string Clean(string l) => Regex.Replace(l, @"\s+", " ").Trim();

        /// <summary>Im Demo-Modus Ausgabe simulieren (sonst null).</summary>
        static Shell.Result Fake(Action<string> log, CancellationToken ct, params string[] lines)
        {
            if (!AppInfo.Fake) return null;
            var sb = new StringBuilder();
            for (int i = 0; i < 6 && !ct.IsCancellationRequested; i++) { log("Arbeite … " + (i + 1) * 15 + " %"); Thread.Sleep(350); }
            foreach (var l in lines) { log(l); sb.AppendLine(l); Thread.Sleep(200); }
            return new Shell.Result { Exit = ct.IsCancellationRequested ? -1 : 0, Output = sb.ToString(), Cancelled = ct.IsCancellationRequested };
        }
    }

    public sealed class RestorePoint { public int Seq; public string Description; public DateTime Created; public int Type; }

    /// <summary>Wiederherstellungspunkte auflisten, anlegen und löschen.</summary>
    public static class RestorePoints
    {
        static readonly List<RestorePoint> demo = new List<RestorePoint>
        {
            new RestorePoint { Seq = 41, Description = "Windows Update", Created = DateTime.Now.AddDays(-3), Type = 18 },
            new RestorePoint { Seq = 42, Description = "Corenook – vor Datenschutz-Änderungen", Created = DateTime.Now.AddDays(-2).AddHours(-5), Type = 12 },
            new RestorePoint { Seq = 43, Description = "Installed NVIDIA Graphics Driver", Created = DateTime.Now.AddHours(-20), Type = 0 },
        };

        public static List<RestorePoint> List(out string error)
        {
            error = null;
            if (AppInfo.Fake) return demo.OrderByDescending(r => r.Created).ToList();
            var res = new List<RestorePoint>();
            try
            {
                using (var s = new ManagementObjectSearcher(@"root\default", "SELECT * FROM SystemRestore"))
                    foreach (ManagementObject o in s.Get())
                        res.Add(new RestorePoint { Seq = Convert.ToInt32(o["SequenceNumber"]), Description = (string)o["Description"], Created = ManagementDateTimeConverter.ToDateTime((string)o["CreationTime"]), Type = Convert.ToInt32(o["RestorePointType"]) });
            }
            catch (Exception ex) { error = ex.Message; }
            return res.OrderByDescending(r => r.Created).ToList();
        }

        /// <summary>Ist der Computerschutz für das Systemlaufwerk an?</summary>
        public static bool Enabled()
        {
            if (AppInfo.Fake) return true;
            try
            {
                using (var k = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64).OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore"))
                    return k != null && Convert.ToInt32(k.GetValue("RPSessionInterval", 0)) == 1;
            }
            catch { return true; }
        }

        public static bool Enable(out string error)
        {
            error = null; if (AppInfo.Fake) return true;
            var sys = Path.GetPathRoot(Environment.SystemDirectory);
            var r = Shell.PowerShell("Enable-ComputerRestore -Drive " + Shell.Q(sys) + "; vssadmin Resize ShadowStorage /For=" + sys.TrimEnd('\\') + " /On=" + sys.TrimEnd('\\') + " /MaxSize=8% | Out-Null; 'ok'", 60000);
            if (r.Exit != 0) error = "Computerschutz ließ sich nicht einschalten.";
            return r.Exit == 0;
        }

        public static bool Create(string description, out string message)
        {
            if (AppInfo.Fake) { demo.Add(new RestorePoint { Seq = demo.Max(d => d.Seq) + 1, Description = description, Created = DateTime.Now, Type = 12 }); message = "Wiederherstellungspunkt erstellt (Demo)."; return true; }
            // Windows legt sonst höchstens einen Punkt pro 24 Stunden an – für manuelles Anlegen kurz aufheben
            const string key = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore";
            object old = null;
            try { using (var k = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64).CreateSubKey(key)) { old = k.GetValue("SystemRestorePointCreationFrequency"); k.SetValue("SystemRestorePointCreationFrequency", 0, RegistryValueKind.DWord); } } catch { }
            try { return Corenook.Privacy.Tweaks.CreateRestorePoint(out message, description); }
            finally
            {
                try { using (var k = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64).CreateSubKey(key)) { if (old == null) k.DeleteValue("SystemRestorePointCreationFrequency", false); else k.SetValue("SystemRestorePointCreationFrequency", old, RegistryValueKind.DWord); } } catch { }
            }
        }

        [DllImport("srclient.dll")] static extern int SRRemoveRestorePoint(int seq);

        public static bool Delete(RestorePoint p, out string error)
        {
            error = null;
            if (AppInfo.Fake) { demo.RemoveAll(d => d.Seq == p.Seq); return true; }
            try { int r = SRRemoveRestorePoint(p.Seq); if (r != 0) error = "Windows hat das Löschen abgelehnt (Code " + r + ")."; return r == 0; }
            catch (Exception ex) { error = ex.Message; return false; }
        }

        public static string TypeName(int t) => t switch { 0 => "Programm installiert", 1 => "Programm entfernt", 7 => "Automatisch", 10 => "Treiber installiert", 12 => "Manuell", 13 => "Abgebrochen", 18 => "Windows Update", _ => "Sonstiges" };
    }
}
