# Corenook

Corenook ist ein All-in-one-Werkzeug für Windows-PCs: PC-Check, Temperaturen, Lüftersteuerung, Benchmark, Programme, Laufwerke, Aufräumen, Reparatur, Datenschutz und mehr – mit eigenem Installer, eigener Webseite und eigenem Update-Server. Die Oberfläche ist komplett auf Deutsch.

## Funktionen

- **PC-Check:** Prüft in rund einer Minute Temperaturen, Laufwerke, Speicherplatz, Sicherheit, Windows-Updates, Autostart, Fehlerprotokoll, Treiber und veraltete Programme. Ergebnis: eine Note von 0 bis 100 und eine Liste mit Knöpfen zur Lösung.
- **Live-Übersicht:** Temperaturen, Lüfter und Auslastung. Es gibt die Ansichten Einfach, Voll und Profi.
- **Langzeittest:** Aufzeichnung im Hintergrund mit Diagrammen und einer Zeitachse. Sie zeigt Temperaturen, Lüfter, die Top-Prozesse und Warnungen.
- **Benchmark:** Belastungstest mit einer Bewertung der Kühlung, dazu ein Lüftertest (alle Lüfter 10 Sekunden auf 100 %).
- **Lüftersteuerung:** Profile Leise, Ausgewogen und Leistung, eigene Kurven in der Profi-Ansicht. Beim Beenden, bei einem Fehler oder ohne Temperaturwert übernimmt wieder das BIOS.
- **Programme:** Aktualisieren über winget („Alle aktualisieren“), sauber deinstallieren mit Restesuche, Programme-Paket für neue PCs.
- **Speicherplatz:** Kachel-Ansicht der größten Ordner, größte Dateien, doppelte Dateien.
- **Laufwerke:** Gesundheit und SMART-Werte (ähnlich CrystalDiskInfo) und ein Laufwerks-Benchmark (ähnlich CrystalDiskMark).
- **Aufräumen:** Temporäre Dateien, Browser-Zwischenspeicher, Update-Reste und Papierkorb.
- **Sicherheit:** Virenschutz, Firewall, Benutzerkontensteuerung, Secure Boot, TPM, BitLocker, Remotedesktop und ausstehende Windows-Updates – mit Knopf zum Beheben.
- **Reparatur:** SFC, DISM, Windows Update und Netzwerk zurücksetzen, DNS-Cache leeren, Store reparieren, Datenträgerprüfung. Dazu Wiederherstellungspunkte anlegen, ansehen und löschen.
- **Hardware-Tests:** Monitor (Vollbild-Testbilder), Tastatur und Maus (inkl. Abfragerate), Lautsprecher und Mikrofon, Webcam, Arbeitsspeicher (Windows-Speicherdiagnose).
- **Werkzeuge (Profi):** Prozess-Erklärer mit Signaturprüfung, „Datei in Benutzung“ (welches Programm sperrt eine Datei), Handy-Ansicht mit QR-Code.
- **Berichte als PDF**
- **In-Game-Overlay**
- **PC-Info:**
  - Komponenten mit Preisen und geschätztem PC-Wert
  - Akku
  - Windows-Key
  - Upgrade-Berater, optional mit KI über Ollama
- **System:**
  - Treiber-Updates
  - Autostart mit Startzeit-Analyse (Verlauf und Bremser)
  - Datenschutz-Einstellungen (76 Anpassungen, mit Wiederherstellungspunkt und „Alles zurücksetzen“)
  - IP-Scanner
  - Speedtest
  - DNS-Test und -Umschalter, gespeicherte WLAN-Passwörter
  - Fehlerprotokoll mit Erklärungen
- **Darstellung:** Dunkler und heller Modus, 8 Themes und 8 Akzentfarben.
- **Updates und Feedback:** Updates über den eigenen Server (Kanäle Stabil und Beta), Feedback mit Bildern, Absturzberichte, anonyme Statistik, Änderungsprotokoll nach jedem Update.

## Aufbau

| Ordner | Inhalt |
|---|---|
| `src/Corenook` | Die App (.NET Framework 4.8, WinForms) |
| `src/CorenookSetup` | Der Installer, der Updater und das Deinstallationsprogramm |
| `server/` | Webseite mit Download und rechtlichen Seiten, PHP-Server für Updates und Feedback. Siehe `server/README.md`. |
| `third_party/` | PawnIO-Treiber-Setup für die Sensoren |
| `assets/` | Logo und Icon (`tools/logo.py` zeichnet das Logo in allen Größen neu) |

## Bauen

Du brauchst das .NET SDK 8 oder neuer. Es läuft unter Windows und Linux.

```bash
./build.sh
```

Das Ergebnis liegt in `dist/`: `Corenook-Setup-<Version>.exe` und eine passende `latest.json`.
Der Update-Server `https://wintool.scobecraft.pro/corenook` ist fest eingebaut; mit `CORENOOK_SERVER=…` lässt er sich beim Bauen ändern.
Optional: `CORENOOK_VERSION=1.2.0` setzt die Versionsnummer, `CORENOOK_SIGN_PFX` / `CORENOOK_SIGN_PFX_BASE64` + `CORENOOK_SIGN_PASSWORD` signieren die EXE-Dateien (braucht `osslsigncode`).

### Automatisch mit GitHub Actions

Ein Tag wie `v1.2.0` (oder `v1.3.0-beta` für den Beta-Kanal) startet `.github/workflows/release.yml`: bauen, signieren, GitHub-Release anlegen und – mit dem Secret `CORENOOK_DEPLOY_KEY` – direkt auf dem Corenook-Server veröffentlichen. Details in `server/README.md`.
