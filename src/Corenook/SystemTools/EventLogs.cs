using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Corenook.Core;

namespace Corenook.SystemTools
{
    public enum LogLevel { Critical, Error, Warning }

    public sealed class LogEntry
    {
        public string Log, Source, Message; public long EventId; public LogLevel Level; public DateTime Time;
    }

    /// <summary>Gleiche Fehler (Quelle + Ereignis-ID) zusammengefasst.</summary>
    public sealed class LogGroup
    {
        public string Log, Source; public long EventId; public LogLevel Level;
        public int Count; public DateTime First, Last; public string Sample;
        public KbEntry Kb;
        public int Importance => (Kb?.Severity ?? (Level == LogLevel.Critical ? 3 : Level == LogLevel.Error ? 2 : 1)) * 1000 + Math.Min(999, Count);
    }

    public sealed class KbEntry
    {
        public string Source; public long[] Ids; public string Title, Explain, Fix; public int Severity; // 0 harmlos, 1 gering, 2 mittel, 3 ernst
    }

    /// <summary>Liest die Windows-Ereignisprotokolle und erklärt bekannte Fehler.</summary>
    public static class EventLogs
    {
        public static bool Demo;

        static readonly List<KbEntry> Kb = new List<KbEntry>
        {
            K("Microsoft-Windows-Kernel-Power", new long[] { 41 }, 3, "PC ist unerwartet ausgegangen",
              "Windows wurde neu gestartet, ohne vorher sauber herunterzufahren – durch Absturz, Einfrieren, Stromausfall oder Ausschalten am Knopf.",
              "Tritt es unter Last (Spiele) auf: Netzteil und Temperaturen prüfen – ein Langzeittest oder Benchmark in Corenook zeigt, ob es zu heiß wird.\nÜbertaktung und XMP/EXPO testweise im BIOS ausschalten.\nGrafik- und Chipsatztreiber aktualisieren (Seite „Treiber“).\nKommt es nur beim Aufwachen aus dem Standby: „Schnellstart“ in den Energieoptionen deaktivieren."),
            K("EventLog", new long[] { 6008 }, 2, "Vorheriges Herunterfahren war unerwartet",
              "Begleitmeldung zu einem Absturz oder harten Ausschalten. Sie sagt nur, dass es passiert ist – die Ursache steht meist in einem Eintrag kurz davor.",
              "Schau nach Einträgen von „Kernel-Power 41“, „BugCheck“ oder „WHEA-Logger“ zur gleichen Zeit."),
            K("Microsoft-Windows-WER-SystemErrorReporting", new long[] { 1001 }, 3, "Bluescreen (Systemabsturz)",
              "Windows ist mit einem Bluescreen abgestürzt. Die Meldung enthält den Fehlercode (BugCheck), der auf die Ursache hinweist.",
              "Den Fehlercode (z. B. 0x0000009f, 0x00000124) aus der Meldung im Internet suchen.\nTreiber aktualisieren, vor allem Grafik, Chipsatz und WLAN.\nArbeitsspeicher prüfen: „Windows-Speicherdiagnose“ starten.\nSystemdateien prüfen: Eingabeaufforderung als Admin, „sfc /scannow“."),
            K("BugCheck", new long[] { 1001 }, 3, "Bluescreen (Systemabsturz)",
              "Windows ist mit einem Bluescreen abgestürzt und hat ein Speicherabbild geschrieben.",
              "Treiber aktualisieren (Grafik, Chipsatz, WLAN), Arbeitsspeicher mit der Windows-Speicherdiagnose testen, Übertaktung zurücknehmen."),
            K("Microsoft-Windows-WHEA-Logger", new long[] { 18, 1 }, 3, "Schwerer Hardwarefehler",
              "Der Prozessor hat einen Hardwarefehler gemeldet, der nicht korrigiert werden konnte. Meist instabile Übertaktung, zu wenig Spannung, Überhitzung oder ein defektes Bauteil.",
              "Übertaktung, Undervolting und PBO/XMP im BIOS zurücksetzen.\nBIOS aktualisieren.\nTemperaturen mit einem Corenook-Benchmark prüfen.\nBei Intel 13./14. Generation: neuestes BIOS mit Microcode-Update installieren."),
            K("Microsoft-Windows-WHEA-Logger", new long[] { 17, 19, 47 }, 1, "Korrigierter Hardwarefehler",
              "Ein Hardwarefehler wurde automatisch korrigiert, meist auf dem PCIe-Bus (z. B. Grafikkarte oder NVMe-SSD). Einzeln harmlos.",
              "Häufen sich die Meldungen: BIOS und Chipsatztreiber aktualisieren. Bei PCIe-Fehlern hilft oft, im BIOS den PCIe-Modus des Slots fest auf Gen 4 zu stellen oder „ASPM“ auszuschalten."),
            K("disk", new long[] { 7 }, 3, "Fehlerhafter Block auf einem Laufwerk",
              "Das Laufwerk konnte einen Bereich nicht lesen. Das kann auf einen beginnenden Defekt hindeuten.",
              "Sofort eine Datensicherung machen!\nZustand prüfen: z. B. mit CrystalDiskInfo (SMART-Werte).\nKabel (SATA) tauschen. Steigt die Zahl der Fehler, das Laufwerk ersetzen."),
            K("disk", new long[] { 51, 153 }, 2, "Laufwerk antwortet verzögert",
              "Lese- oder Schreibvorgänge mussten wiederholt werden. Ursachen: Kabel, Energiesparmodus, Treiber oder ein alterndes Laufwerk.",
              "SATA-Kabel und Anschluss tauschen, Firmware der SSD aktualisieren, Chipsatz-/Speichertreiber aktualisieren. Zustand mit CrystalDiskInfo prüfen."),
            K("Ntfs", new long[] { 55, 98, 137 }, 2, "Dateisystem beschädigt",
              "Windows hat Fehler im Dateisystem eines Laufwerks gefunden.",
              "Eingabeaufforderung als Administrator: „chkdsk C: /f“ (Laufwerk anpassen) und neu starten. Vorher Daten sichern."),
            K("volmgr", new long[] { 161, 46 }, 1, "Absturzabbild konnte nicht geschrieben werden",
              "Nach einem Absturz konnte Windows keine Speicherabbild-Datei schreiben – meist, weil die Auslagerungsdatei zu klein oder deaktiviert ist.",
              "Systemeigenschaften → Erweitert → Leistung → Virtueller Arbeitsspeicher: „Automatisch verwalten“ aktivieren."),
            K("Display", new long[] { 4101 }, 2, "Grafiktreiber hat nicht mehr reagiert",
              "Der Grafiktreiber ist abgestürzt und wurde neu gestartet (Bildschirm wurde kurz schwarz).",
              "Grafiktreiber sauber neu installieren (z. B. mit DDU) und die neueste Version vom Hersteller laden.\nGPU-Übertaktung zurücknehmen.\nGPU-Temperatur mit dem Corenook-Benchmark prüfen."),
            K("nvlddmkm", new long[] { 13, 14, 153, 0 }, 2, "NVIDIA-Grafiktreiber-Fehler",
              "Der NVIDIA-Treiber hat einen Fehler gemeldet oder wurde zurückgesetzt. Ursachen: Treiberfehler, Übertaktung, Überhitzung oder zu schwaches Netzteil.",
              "Treiber mit DDU entfernen und neu installieren, Übertaktung zurücknehmen, im NVIDIA-Treiber den Energiemodus testweise auf „Maximale Leistung“, Netzteil prüfen."),
            K("amdkmdag", new long[] { 4101, 4097 }, 2, "AMD-Grafiktreiber-Fehler",
              "Der AMD-Grafiktreiber ist abgestürzt und wurde neu gestartet.",
              "AMD Software sauber neu installieren (Option „Werkseinstellungen“), Übertaktung/Undervolting in Adrenalin zurücksetzen, Temperaturen prüfen."),
            K("Application Error", new long[] { 1000 }, 1, "Programm ist abgestürzt",
              "Ein Programm wurde unerwartet beendet. Der Name steht in der Meldung.",
              "Betroffenes Programm aktualisieren oder neu installieren. Stürzen viele verschiedene Programme ab: Arbeitsspeicher testen und „sfc /scannow“ ausführen."),
            K("Application Hang", new long[] { 1002 }, 1, "Programm reagierte nicht mehr",
              "Ein Programm hing und wurde von Windows oder dir geschlossen.",
              "Programm aktualisieren. Passiert es oft: genug freier Arbeitsspeicher? Langsame Festplatte (HDD)?"),
            K(".NET Runtime", new long[] { 1026, 1023 }, 1, ".NET-Programm abgestürzt",
              "Ein Programm auf .NET-Basis ist wegen eines Fehlers beendet worden.",
              "Programm aktualisieren. .NET-Laufzeit über Windows Update aktuell halten."),
            K("Service Control Manager", new long[] { 7000, 7009, 7011 }, 1, "Dienst konnte nicht starten",
              "Ein Windows-Dienst ist beim Start nicht rechtzeitig hochgekommen. Oft Überbleibsel deinstallierter Programme oder langsamer Start.",
              "Gehört der Dienst zu einem deinstallierten Programm, kann die Meldung ignoriert werden. Sonst das zugehörige Programm neu installieren."),
            K("Service Control Manager", new long[] { 7031, 7034, 7023, 7024 }, 1, "Dienst wurde unerwartet beendet",
              "Ein Windows-Dienst ist abgestürzt. Einzelne Meldungen sind meist harmlos.",
              "Häufig derselbe Dienst: zugehöriges Programm/Treiber aktualisieren, „sfc /scannow“ und „DISM /Online /Cleanup-Image /RestoreHealth“ ausführen."),
            K("Microsoft-Windows-DistributedCOM", new long[] { 10016, 10010, 10005 }, 0, "DCOM-Berechtigung (harmlos)",
              "Sehr häufige Meldung, die laut Microsoft ignoriert werden kann. Sie hat keinen Einfluss auf die Stabilität.",
              "Nichts zu tun."),
            K("Microsoft-Windows-Kernel-PnP", new long[] { 219 }, 0, "Gerätetreiber verzögert geladen",
              "Ein Gerät wurde beim Start nicht sofort gefunden – meist USB-Geräte. In der Regel harmlos.",
              "Nur wenn ein Gerät tatsächlich nicht funktioniert: Treiber neu installieren."),
            K("Microsoft-Windows-DNS-Client", new long[] { 1014 }, 0, "Namensauflösung hat zu lange gedauert",
              "Eine Internetadresse konnte nicht rechtzeitig aufgelöst werden. Kommt bei kurzen Verbindungsabbrüchen vor.",
              "Bei häufigem Auftreten: Router neu starten oder einen anderen DNS-Server (z. B. 1.1.1.1) eintragen."),
            K("Netwtw10", new long[] { 5002, 6062, 7021 }, 1, "Intel-WLAN-Treiber-Meldung",
              "Der Intel-WLAN-Treiber meldet Verbindungs- oder Firmwareprobleme.",
              "WLAN-Treiber direkt von Intel aktualisieren, im Geräte-Manager „Computer kann das Gerät ausschalten“ deaktivieren."),
            K("Netwtw14", new long[] { 5002, 6062, 7021 }, 1, "Intel-WLAN-Treiber-Meldung",
              "Der Intel-WLAN-Treiber meldet Verbindungs- oder Firmwareprobleme.",
              "WLAN-Treiber direkt von Intel aktualisieren, Energiesparen für den WLAN-Adapter im Geräte-Manager ausschalten."),
            K("Microsoft-Windows-TPM-WMI", new long[] { 1796, 1801, 1808 }, 1, "Secure-Boot-Zertifikate nicht aktualisiert",
              "Windows konnte die Secure-Boot-Zertifikate in der Firmware nicht aktualisieren. Das ist für die Sicherheit relevant, aber nicht akut.",
              "BIOS/UEFI auf die neueste Version aktualisieren und Windows Update ausführen."),
            K("Microsoft-Windows-Time-Service", new long[] { 129, 134, 36 }, 0, "Uhrzeit konnte nicht abgeglichen werden",
              "Der Zeitserver war kurzzeitig nicht erreichbar.",
              "Meist harmlos. Bei falscher Uhrzeit: Einstellungen → Zeit → „Jetzt synchronisieren“."),
            K("Microsoft-Windows-Windows Defender", new long[] { 1116, 1117 }, 2, "Defender hat eine Bedrohung gefunden",
              "Der Virenschutz hat etwas Schädliches gefunden und (bei 1117) bereits entfernt oder unter Quarantäne gestellt.",
              "Windows-Sicherheit öffnen → Schutzverlauf ansehen. Einen vollständigen Scan starten."),
            K("Microsoft-Windows-WindowsUpdateClient", new long[] { 20, 31 }, 1, "Windows-Update fehlgeschlagen",
              "Ein Update konnte nicht installiert werden.",
              "Einstellungen → Windows Update → „Problembehandlung“. Hilft das nicht: „DISM /Online /Cleanup-Image /RestoreHealth“ und danach „sfc /scannow“."),
            K("ESENT", new long[] { 455, 490, 489 }, 0, "Datenbankmeldung (meist harmlos)",
              "Ein Windows-Dienst konnte eine interne Datenbankdatei nicht öffnen – häufig nach Updates.",
              "In der Regel nichts zu tun."),
            K("storahci", new long[] { 129 }, 2, "Speicher-Controller wurde zurückgesetzt",
              "Ein Laufwerk hat nicht rechtzeitig geantwortet und der Controller wurde zurückgesetzt. Mögliche Ursache: Kabel, Energiesparen oder Laufwerk.",
              "SATA-Kabel tauschen, Chipsatztreiber aktualisieren, in den Energieoptionen „Festplatte ausschalten nach“ auf „Nie“."),
            K("stornvme", new long[] { 11, 129 }, 2, "NVMe-SSD antwortet nicht",
              "Die NVMe-SSD hat nicht rechtzeitig geantwortet.",
              "SSD-Firmware mit dem Herstellertool aktualisieren, BIOS aktualisieren, SSD-Temperatur in Corenook prüfen."),
        };

        static KbEntry K(string src, long[] ids, int sev, string title, string explain, string fix) =>
            new KbEntry { Source = src, Ids = ids, Severity = sev, Title = title, Explain = explain, Fix = fix };

        public static KbEntry Lookup(string source, long id) =>
            Kb.FirstOrDefault(k => k.Source.Equals(source, StringComparison.OrdinalIgnoreCase) && k.Ids.Contains(id))
            ?? Kb.FirstOrDefault(k => k.Source.Equals(source, StringComparison.OrdinalIgnoreCase) && k.Ids.Contains(0));

        public static List<LogGroup> Read(int days, bool warnings, Action<double> progress)
        {
            var since = DateTime.Now.AddDays(-days);
            var entries = new List<LogEntry>();
            if (Demo || !AppInfo.IsWindows) entries = DemoEntries(since);
            else
            {
                var logs = new[] { "System", "Application" };
                for (int li = 0; li < logs.Length; li++)
                {
                    try
                    {
                        using (var log = new EventLog(logs[li]))
                        {
                            var all = log.Entries; int n = all.Count;
                            // Neueste stehen hinten – rückwärts lesen bis zum Zeitraum-Anfang
                            for (int i = n - 1; i >= 0; i--)
                            {
                                EventLogEntry e;
                                try { e = all[i]; } catch { continue; }
                                if (e.TimeGenerated < since) break;
                                if ((n - i) % 500 == 0) progress((li + Math.Min(1, (n - i) / 20000.0)) / logs.Length);
                                LogLevel lvl;
                                if (e.EntryType == EventLogEntryType.Error) lvl = LogLevel.Error;
                                else if (e.EntryType == EventLogEntryType.Warning && warnings) lvl = LogLevel.Warning;
                                else if (e.EntryType == 0 && (e.InstanceId & 0x3FFFFFFF) == 41) lvl = LogLevel.Critical;
                                else continue;
                                long id = e.InstanceId & 0xFFFF;
                                if (e.Source == "Microsoft-Windows-Kernel-Power" && id == 41) lvl = LogLevel.Critical;
                                string msg; try { msg = e.Message; } catch { msg = ""; }
                                entries.Add(new LogEntry { Log = logs[li], Source = e.Source, EventId = id, Level = lvl, Time = e.TimeGenerated, Message = msg ?? "" });
                            }
                        }
                    }
                    catch (Exception ex) { Log.Write("Ereignisprotokoll " + logs[li] + ": " + ex.Message); }
                }
            }
            progress(1);
            return entries.GroupBy(e => e.Log + "|" + e.Source + "|" + e.EventId).Select(g =>
            {
                var latest = g.OrderByDescending(x => x.Time).First();
                return new LogGroup
                {
                    Log = latest.Log, Source = latest.Source, EventId = latest.EventId, Level = g.Min(x => x.Level), Count = g.Count(),
                    First = g.Min(x => x.Time), Last = latest.Time, Sample = Clean(latest.Message), Kb = Lookup(latest.Source, latest.EventId),
                };
            }).OrderByDescending(g => g.Importance).ThenByDescending(g => g.Last).ToList();
        }

        static string Clean(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = s.Replace("\r", "").Trim();
            return s.Length > 1500 ? s.Substring(0, 1500) + " …" : s;
        }

        public static string SearchUrl(LogGroup g) => "https://www.bing.com/search?q=" + Uri.EscapeDataString("Windows Ereignis " + g.Source + " " + g.EventId);

        static List<LogEntry> DemoEntries(DateTime since)
        {
            var now = DateTime.Now; var l = new List<LogEntry>(); var rnd = new Random(7);
            void Add(string log, string src, long id, LogLevel lvl, int count, string msg)
            { for (int i = 0; i < count; i++) { var t = now.AddHours(-rnd.Next(1, 24 * 28)); if (t >= since) l.Add(new LogEntry { Log = log, Source = src, EventId = id, Level = lvl, Time = t, Message = msg }); } }
            Add("System", "Microsoft-Windows-Kernel-Power", 41, LogLevel.Critical, 2, "Das System wurde neu gestartet, ohne dass es zuvor ordnungsgemäß heruntergefahren wurde. Dieser Fehler kann auftreten, wenn das System nicht mehr reagiert hat, abgestürzt ist oder die Stromzufuhr unerwartet unterbrochen wurde.");
            Add("System", "EventLog", 6008, LogLevel.Error, 2, "Das System wurde zuvor am 12.11.2026 um 21:14:07 unerwartet heruntergefahren.");
            Add("System", "Display", 4101, LogLevel.Warning, 3, "Der Anzeigetreiber nvlddmkm reagiert nicht mehr und wurde wiederhergestellt.");
            Add("System", "Microsoft-Windows-WHEA-Logger", 17, LogLevel.Warning, 14, "Ein korrigierter Hardwarefehler ist aufgetreten. Komponente: PCI Express Root Port. Fehlerquelle: Advanced Error Reporting (PCI Express).");
            Add("System", "Microsoft-Windows-DistributedCOM", 10016, LogLevel.Warning, 41, "Durch die anwendungsspezifischen Berechtigungseinstellungen wird keine Berechtigung für Lokal Aktivierung für die COM-Serveranwendung … erteilt.");
            Add("Application", "Application Error", 1000, LogLevel.Error, 5, "Name der fehlerhaften Anwendung: Discord.exe, Version: 1.0.9172.0, Zeitstempel: 0x6712a3c1. Name des fehlerhaften Moduls: ntdll.dll. Ausnahmecode: 0xc0000005");
            Add("System", "Service Control Manager", 7000, LogLevel.Error, 4, "Der Dienst \"Razer Synapse Service\" wurde aufgrund folgenden Fehlers nicht gestartet: Das System kann die angegebene Datei nicht finden.");
            Add("System", "Microsoft-Windows-DNS-Client", 1014, LogLevel.Warning, 6, "Timeout bei der Namensauflösung für den Namen telemetry.example.com, da keiner der konfigurierten DNS-Server geantwortet hat.");
            Add("Application", "MyOldApp", 300, LogLevel.Error, 2, "Unbekannter Fehler beim Starten des Moduls 'sync'.");
            return l;
        }
    }
}
