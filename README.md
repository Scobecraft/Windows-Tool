# Tempy

Tempy ist ein Windows-Programm für PC-Temperaturen und Systempflege, mit eigenem Installer und eigenem Update-Server. Die Oberfläche ist komplett auf Deutsch.

## Funktionen

- **Live-Übersicht:** Temperaturen, Lüfter und Auslastung. Es gibt die Ansichten Einfach, Voll und Profi.
- **Langzeittest:** Aufzeichnung im Hintergrund mit Diagrammen und einer Zeitachse. Sie zeigt Temperaturen, Lüfter, die Top-Prozesse und Warnungen.
- **Benchmark:** Belastungstest mit einer Bewertung der Kühlung, dazu ein Lüftertest (alle Lüfter 10 Sekunden auf 100 %).
- **Laufwerke:** Gesundheit und SMART-Werte (ähnlich CrystalDiskInfo) und ein Laufwerks-Benchmark (ähnlich CrystalDiskMark).
- **Aufräumen:** Temporäre Dateien, Browser-Zwischenspeicher, Update-Reste und Papierkorb.
- **Berichte als PDF**
- **In-Game-Overlay**
- **PC-Info:**
  - Komponenten mit Preisen und geschätztem PC-Wert
  - Akku
  - Windows-Key
  - Upgrade-Berater, optional mit KI über Ollama
- **System:**
  - Treiber-Updates
  - Autostart
  - Datenschutz-Einstellungen (76 Anpassungen, mit Wiederherstellungspunkt und „Alles zurücksetzen“)
  - IP-Scanner
  - Speedtest
  - Fehlerprotokoll mit Erklärungen
- **Darstellung:** Dunkler und heller Modus, 8 Themes und 8 Akzentfarben.
- **Updates und Feedback:** Updates über den eigenen Server (Kanäle Stabil und Beta), Feedback mit Bildern, Absturzberichte, anonyme Statistik, Änderungsprotokoll nach jedem Update.

## Aufbau

| Ordner | Inhalt |
|---|---|
| `src/Tempy` | Die App (.NET Framework 4.8, WinForms) |
| `src/TempySetup` | Der Installer, der Updater und das Deinstallationsprogramm |
| `server/` | PHP-Server für Updates und Feedback. Siehe `server/README.md`. |
| `third_party/` | PawnIO-Treiber-Setup für die Sensoren |
| `assets/` | Icons |

## Bauen

Du brauchst das .NET SDK 8 oder neuer. Es läuft unter Windows und Linux.

```bash
./build.sh
```

Das Ergebnis liegt in `dist/`: `Tempy-Setup-<Version>.exe` und eine passende `latest.json`.
Der Update-Server `https://wintool.scobecraft.pro/tempy` ist fest eingebaut; mit `TEMPY_SERVER=…` lässt er sich beim Bauen ändern.
Optional: `TEMPY_VERSION=1.2.0` setzt die Versionsnummer, `TEMPY_SIGN_PFX` / `TEMPY_SIGN_PFX_BASE64` + `TEMPY_SIGN_PASSWORD` signieren die EXE-Dateien (braucht `osslsigncode`).

### Automatisch mit GitHub Actions

Ein Tag wie `v1.2.0` (oder `v1.3.0-beta` für den Beta-Kanal) startet `.github/workflows/release.yml`: bauen, signieren, GitHub-Release anlegen und – mit dem Secret `TEMPY_DEPLOY_KEY` – direkt auf dem Tempy-Server veröffentlichen. Details in `server/README.md`.
