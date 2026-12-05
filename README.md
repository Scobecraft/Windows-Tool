# Tempy

Tempy ist ein Windows-Programm für PC-Temperaturen und Systempflege, mit eigenem Installer und eigenem Update-Server. Die Oberfläche ist komplett auf Deutsch.

## Funktionen

- **Live-Übersicht:** Temperaturen, Lüfter und Auslastung. Es gibt die Ansichten Einfach, Voll und Profi.
- **Langzeittest:** Aufzeichnung im Hintergrund mit Diagrammen und einer Zeitachse. Sie zeigt Temperaturen, Lüfter, die Top-Prozesse und Warnungen.
- **Benchmark:** Belastungstest mit einer Bewertung der Kühlung.
- **In-Game-Overlay**
- **PC-Info:**
  - Komponenten mit Preisen und geschätztem PC-Wert
  - Akku
  - Windows-Key
  - Upgrade-Berater, optional mit KI über Ollama
- **System:**
  - Treiber-Updates
  - Autostart
  - Datenschutz-Einstellungen (76 Anpassungen)
  - IP-Scanner
  - Speedtest
  - Fehlerprotokoll mit Erklärungen
- **Darstellung:** Dunkler und heller Modus, 8 Themes und 8 Akzentfarben.
- **Updates und Feedback:** Updates über den eigenen Server, Feedback mit Bildern, Änderungsprotokoll nach jedem Update.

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
TEMPY_SERVER=https://deine-domain.de/tempy ./build.sh
```

Das Ergebnis liegt in `dist/`: `Tempy-Setup-<Version>.exe` und eine passende `latest.json`.
