using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Corenook.Core;

namespace Corenook.Tools
{
    public sealed class AppUpdate
    {
        public string Name, Id, Version, Available, Source;
        public string State = ""; // "", "läuft", "ok", "fehler"
        public string Message;
    }

    /// <summary>Programme über den Windows-Paketmanager (winget) aktualisieren und installieren.</summary>
    public static class Winget
    {
        const string Agree = " --accept-source-agreements --disable-interactivity";
        public static string LastError;

        public static bool Available()
        {
            if (AppInfo.Fake) return true;
            var r = Shell.Run("winget.exe", "--version", 20000, enc: Encoding.UTF8);
            return r.Exit == 0;
        }

        /// <summary>Veraltete Programme suchen. null = winget fehlt/Fehler (siehe LastError).</summary>
        public static List<AppUpdate> Outdated(CancellationToken ct = default)
        {
            LastError = null;
            if (AppInfo.Fake)
            {
                Thread.Sleep(1800);
                return new List<AppUpdate>
                {
                    new AppUpdate { Name = "Mozilla Firefox (x64 de)", Id = "Mozilla.Firefox.de", Version = "132.0.1", Available = "133.0", Source = "winget" },
                    new AppUpdate { Name = "7-Zip 24.07 (x64)", Id = "7zip.7zip", Version = "24.07", Available = "24.09", Source = "winget" },
                    new AppUpdate { Name = "Discord", Id = "Discord.Discord", Version = "1.0.9171", Available = "1.0.9175", Source = "winget" },
                    new AppUpdate { Name = "VLC media player", Id = "VideoLAN.VLC", Version = "3.0.20", Available = "3.0.21", Source = "winget" },
                    new AppUpdate { Name = "Notepad++ (64-bit x64)", Id = "Notepad++.Notepad++", Version = "8.6.9", Available = "8.7.4", Source = "winget" },
                };
            }
            var r = Shell.Run("winget.exe", "upgrade" + Agree, 180000, null, ct, Encoding.UTF8);
            if (r.Error != null) { LastError = "Der Windows-Paketmanager (winget) wurde nicht gefunden. Installiere bzw. aktualisiere „App-Installer“ aus dem Microsoft Store."; return null; }
            if (r.Cancelled) return new List<AppUpdate>();
            if (r.TimedOut) { LastError = "winget hat nicht rechtzeitig geantwortet. Prüfe die Internetverbindung und versuche es erneut."; return null; }
            return ParseTable(r.Output, 5).Select(c => new AppUpdate { Name = c[0], Id = c[1], Version = c[2], Available = c[3], Source = c.Length > 4 ? c[4] : "" })
                .Where(a => a.Id.Length > 0 && !a.Id.Contains(" ") && a.Available.Length > 0 && !a.Version.StartsWith("<") && !a.Version.Equals("Unknown", StringComparison.OrdinalIgnoreCase) && !a.Version.Equals("Unbekannt", StringComparison.OrdinalIgnoreCase)).ToList();
        }

        /// <summary>Liest eine winget-Tabelle (Kopfzeile, Strichlinie, Zeilen) anhand der Spaltenpositionen.</summary>
        public static List<string[]> ParseTable(string output, int cols)
        {
            var rows = new List<string[]>();
            // Fortschrittsanzeigen werden mit \r überschrieben – nur den letzten Teil je Zeile nehmen
            var lines = output.Replace("\r\n", "\n").Split('\n').Select(l => { int i = l.LastIndexOf('\r'); return i >= 0 ? l.Substring(i + 1) : l; }).ToList();
            int dash = lines.FindIndex(l => Regex.IsMatch(l.Trim(), "^-{10,}$"));
            if (dash < 1) return rows;
            var head = lines[dash - 1];
            // Spaltenköpfe sind einzelne Wörter (Name, ID, Version, Verfügbar, Quelle) – Wortanfänge = Spaltenanfänge
            var starts = Regex.Matches(head, @"\S+").Cast<Match>().Select(m => m.Index).ToList();
            if (starts.Count < 3) return rows;
            for (int i = dash + 1; i < lines.Count; i++)
            {
                var l = lines[i];
                if (l.Trim().Length == 0) break;
                if (l.Length < starts[Math.Min(2, starts.Count - 1)]) continue;
                var cells = new string[starts.Count];
                for (int c = 0; c < starts.Count; c++)
                {
                    int a = starts[c], b = c + 1 < starts.Count ? starts[c + 1] : l.Length;
                    cells[c] = a >= l.Length ? "" : l.Substring(a, Math.Min(b, l.Length) - a).Trim();
                }
                // Namen mit Zeichen doppelter Breite verschieben die Spalten – dann an Leerzeichen neu ausrichten
                if (cells.Length > 1 && cells[1].Contains(" ")) continue;
                rows.Add(cells.Length >= cols ? cells : cells.Concat(Enumerable.Repeat("", cols - cells.Length)).ToArray());
            }
            return rows;
        }

        /// <summary>Ein Paket aktualisieren oder installieren. Liefert null bei Erfolg, sonst eine verständliche Fehlermeldung.</summary>
        public static string Run(string verb, string id, Action<string> progress, CancellationToken ct)
        {
            if (AppInfo.Fake)
            {
                for (int i = 0; i <= 10 && !ct.IsCancellationRequested; i++) { progress?.Invoke(i < 5 ? "Wird heruntergeladen … " + i * 20 + " %" : "Wird installiert …"); Thread.Sleep(250); }
                return id.StartsWith("Discord") && verb == "upgrade" ? Explain(unchecked((int)0x8A150101), "") : null;
            }
            var r = Shell.Run("winget.exe", verb + " --id " + Quote(id) + " -e --silent --accept-package-agreements" + Agree, 30 * 60000, l =>
            {
                var t = l.Trim();
                if (t.Length > 1 && !Regex.IsMatch(t, @"^[-\\|/ ]+$")) progress?.Invoke(t.Length > 90 ? t.Substring(0, 90) + "…" : t);
            }, ct, Encoding.UTF8);
            if (r.Cancelled) return "Abgebrochen";
            if (r.Error != null) return "winget konnte nicht gestartet werden: " + r.Error;
            if (r.TimedOut) return "Hat zu lange gedauert (über 30 Minuten) und wurde abgebrochen.";
            return r.Exit == 0 ? null : Explain(r.Exit, r.Output);
        }

        static string Quote(string s) => "\"" + s.Replace("\"", "") + "\"";

        public static string Explain(int code, string output)
        {
            switch ((uint)code)
            {
                case 0x8A15002B: return "Für dieses Programm gibt es über winget kein passendes Update.";
                case 0x8A150011: return "Die heruntergeladene Datei passt nicht zur erwarteten Prüfsumme. Später erneut versuchen.";
                case 0x8A150014: return "Das Paket wurde nicht gefunden.";
                case 0x8A150101: return "Das Programm läuft gerade. Schließe es und versuche es erneut.";
                case 0x8A150102: return "Gerade läuft schon eine andere Installation. Warte kurz und versuche es erneut.";
                case 0x8A150103: return "Eine Datei des Programms wird gerade verwendet. Schließe das Programm.";
                case 0x8A150104: return "Es fehlt eine benötigte Komponente.";
                case 0x8A150105: return "Nicht genug Speicherplatz.";
                case 0x8A150106: return "Nicht genug Arbeitsspeicher.";
                case 0x8A150107: return "Keine Internetverbindung.";
                case 0x8A150109: return "Erfolgreich – zum Abschließen ist ein Neustart nötig.";
                case 0x8A15010A: return "Ein Neustart ist nötig, bevor das Update installiert werden kann.";
                case 0x8A15010C: return "Die Installation wurde abgebrochen.";
                case 0x8A15010D: return "Ist bereits auf dem neuesten Stand.";
                case 0x8A150061: return "Ist bereits installiert.";
                case 0x8A15010F: return "Von einer Richtlinie (z. B. Firma/Schule) blockiert.";
                case 0x8A150056: return "Dieses Programm kann winget nicht selbst aktualisieren – bitte im Programm selbst nach Updates suchen.";
            }
            var last = (output ?? "").Split('\n').Select(x => x.Trim()).Where(x => x.Length > 3 && !Regex.IsMatch(x, @"^[-\\|/ █▒]+")).LastOrDefault();
            return "Fehler 0x" + ((uint)code).ToString("X8") + (last != null ? ": " + last : "");
        }
    }
}

namespace Corenook.Tools
{
    /// <summary>Beliebte Programme für einen neuen PC (alle über winget installierbar).</summary>
    public static class Bundle
    {
        public sealed class Item { public string Name, Id, Desc; public bool Pro; }
        public static readonly (string cat, Item[] items)[] Catalog =
        {
            ("Browser", new[] { I("Google Chrome", "Google.Chrome", "Schnell, mit Google-Konto synchronisiert"), I("Mozilla Firefox", "Mozilla.Firefox.de", "Datenschutzfreundlich, deutsch"), I("Brave", "Brave.Brave", "Mit eingebautem Werbeblocker"), I("Opera GX", "Opera.OperaGX", "Browser für Gamer") }),
            ("Kommunikation", new[] { I("Discord", "Discord.Discord", "Sprach- und Textchat"), I("Zoom", "Zoom.Zoom", "Videokonferenzen"), I("Signal", "OpenWhisperSystems.Signal", "Verschlüsselter Messenger"), I("Mozilla Thunderbird", "Mozilla.Thunderbird.de", "E-Mail-Programm") }),
            ("Spiele", new[] { I("Steam", "Valve.Steam", "Größte Spieleplattform"), I("Epic Games Launcher", "EpicGames.EpicGamesLauncher", "Mit wöchentlichen Gratis-Spielen"), I("GOG Galaxy", "GOG.Galaxy", "Spiele ohne Kopierschutz"), I("EA app", "ElectronicArts.EADesktop", "Für EA-Spiele"), I("Ubisoft Connect", "Ubisoft.Connect", "Für Ubisoft-Spiele") }),
            ("Medien", new[] { I("VLC media player", "VideoLAN.VLC", "Spielt praktisch jedes Video ab"), I("Spotify", "Spotify.Spotify", "Musik-Streaming"), I("OBS Studio", "OBSProject.OBSStudio", "Bildschirm aufnehmen und streamen"), I("Audacity", "Audacity.Audacity", "Audio bearbeiten"), I("GIMP", "GIMP.GIMP", "Bildbearbeitung"), I("Paint.NET", "dotPDN.PaintDotNet", "Einfache Bildbearbeitung"), I("HandBrake", "HandBrake.HandBrake", "Videos umwandeln", true) }),
            ("Werkzeuge", new[] { I("7-Zip", "7zip.7zip", "Archive packen und entpacken"), I("Notepad++", "Notepad++.Notepad++", "Besserer Texteditor"), I("Microsoft PowerToys", "Microsoft.PowerToys", "Nützliche Windows-Extras"), I("Everything", "voidtools.Everything", "Dateien blitzschnell finden"), I("ShareX", "ShareX.ShareX", "Screenshots und Bildschirmvideos"), I("TreeSize Free", "JAMSoftware.TreeSize.Free", "Speicherplatz analysieren", true) }),
            ("Büro & Sicherheit", new[] { I("LibreOffice", "TheDocumentFoundation.LibreOffice", "Kostenloses Office-Paket"), I("Adobe Acrobat Reader", "Adobe.Acrobat.Reader.64-bit", "PDFs lesen und ausfüllen"), I("SumatraPDF", "SumatraPDF.SumatraPDF", "Schlanker PDF-Leser"), I("KeePassXC", "KeePassXCTeam.KeePassXC", "Passwort-Manager (offline)"), I("Bitwarden", "Bitwarden.Bitwarden", "Passwort-Manager (Cloud)") }),
            ("Entwicklung", new[] { I("Visual Studio Code", "Microsoft.VisualStudioCode", "Code-Editor", true), I("Git", "Git.Git", "Versionsverwaltung", true), I("Python 3", "Python.Python.3.12", "Programmiersprache", true), I("Node.js LTS", "OpenJS.NodeJS.LTS", "JavaScript-Laufzeit", true), I("Windows Terminal", "Microsoft.WindowsTerminal", "Moderne Konsole", true) }),
        };
        static Item I(string n, string id, string d, bool pro = false) => new Item { Name = n, Id = id, Desc = d, Pro = pro };
    }
}
