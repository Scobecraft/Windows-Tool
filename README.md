# Corenook

Corenook ist ein All-in-one-Werkzeug für Windows-PCs (mit einer kleineren Version für macOS und Linux): PC-Check, Temperaturen, Lüftersteuerung, Benchmark, Programme, Laufwerke, Aufräumen, Reparatur, Datenschutz und mehr – mit eigenem Installer, eigener Webseite und eigenem Update-Server. Die Oberfläche ist komplett auf Deutsch.

## Funktionen

- **PC-Check:** Prüft in rund einer Minute Temperaturen, Laufwerke, Speicherplatz, Sicherheit, Windows-Updates, Autostart, Fehlerprotokoll, Treiber und veraltete Programme. Ergebnis: eine Note von 0 bis 100 und eine Liste mit Knöpfen zur Lösung.
- **Live-Übersicht:** Temperaturen, Lüfter und Auslastung. Es gibt die Ansichten Einfach (das Wichtigste und Sicherste) und Erweitert (alles).
- **Langzeittest:** Aufzeichnung im Hintergrund mit Diagrammen und einer Zeitachse. Sie zeigt Temperaturen, Lüfter, die Top-Prozesse und Warnungen.
- **Benchmark:** Belastungstest mit einer Bewertung der Kühlung, dazu ein Lüftertest (alle Lüfter 10 Sekunden auf 100 %).
- **Lüftersteuerung:** Profile Leise, Ausgewogen und Leistung, eigene Kurven in der Ansicht „Erweitert“. Beim Beenden, bei einem Fehler oder ohne Temperaturwert übernimmt wieder das BIOS.
- **Programme:** Aktualisieren über winget („Alle aktualisieren“), sauber deinstallieren mit Restesuche, Programme-Paket für neue PCs.
- **Speicherplatz:** Kachel-Ansicht der größten Ordner, größte Dateien, doppelte Dateien.
- **Laufwerke:** Gesundheit und SMART-Werte (ähnlich CrystalDiskInfo) und ein Laufwerks-Benchmark (ähnlich CrystalDiskMark).
- **Aufräumen:** Temporäre Dateien, Browser-Zwischenspeicher, Update-Reste und Papierkorb.
- **Sicherheit:** Virenschutz, Firewall, Benutzerkontensteuerung, Secure Boot, TPM, BitLocker, Remotedesktop und ausstehende Windows-Updates – mit Knopf zum Beheben.
- **Reparatur:** SFC, DISM, Windows Update und Netzwerk zurücksetzen, DNS-Cache leeren, Store reparieren, Datenträgerprüfung. Dazu Wiederherstellungspunkte anlegen, ansehen und löschen.
- **Hardware-Tests:** Monitor (Vollbild-Testbilder), Tastatur und Maus (inkl. Abfragerate), Lautsprecher und Mikrofon, Webcam, Arbeitsspeicher (Windows-Speicherdiagnose).
- **Werkzeuge (Erweitert):** Prozess-Erklärer mit Signaturprüfung, „Datei in Benutzung“ (welches Programm sperrt eine Datei), Handy-Ansicht mit QR-Code.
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

Das Ergebnis liegt in `dist/`:
- `Corenook-Setup-<Version>.exe`: das Windows-Setup, dazu eine passende `latest.json`
- `Corenook-<Version>-Windows-Portable.zip`: Windows ohne Installation (ohne Sensortreiber)
- `Corenook-<Version>-Linux.tar.gz`: Linux, mit `install.sh` und Startmenü-Eintrag
- `Corenook-<Version>-macOS.zip`: `Corenook.app` für Apple Silicon und Intel
Der Update-Server `https://wintool.scobecraft.pro/corenook` ist fest eingebaut; mit `CORENOOK_SERVER=…` lässt er sich beim Bauen ändern.
Optional: `CORENOOK_VERSION=1.2.0` setzt die Versionsnummer, `CORENOOK_SIGN_PFX` / `CORENOOK_SIGN_PFX_BASE64` + `CORENOOK_SIGN_PASSWORD` signieren die EXE-Dateien (braucht `osslsigncode`).

### Automatisch mit GitHub Actions

Ein Tag wie `v1.2.0` (oder `v1.3.0-beta` für den Beta-Kanal) startet `.github/workflows/release.yml`: bauen, signieren, GitHub-Release anlegen und – mit dem Secret `CORENOOK_DEPLOY_KEY` – direkt auf dem Corenook-Server veröffentlichen. Details in `server/README.md`.

## Prozessoren: x64, ARM64 und 32 Bit

Corenook ist als „AnyCPU“ gebaut:
- **x64-Windows:** läuft als 64-Bit-Programm, mit dem Sensortreiber PawnIO für CPU und Mainboard.
- **ARM64-Windows (z. B. Snapdragon X):** läuft nativ als ARM64, sobald .NET Framework 4.8.1 installiert ist (bei Windows 11 Standard). PawnIO gibt es dort nicht. CPU-Temperatur, CPU-Last und -Takt, Grafik-Last und SSD-Temperatur kommen aus Windows selbst (Thermalzonen, Leistungsindikatoren, Speicherverwaltung).
- **32-Bit-Windows:** läuft als x86-Programm. Sensoren kommen wie bei ARM teilweise aus Windows.

LibreHardwareMonitor gibt es je Architektur als eigene DLL. Der Build legt alle drei unter `lhm\win-x64`, `lhm\win-arm64` und `lhm\win-x86` ab, und `Program.cs` lädt beim Start die passende.

## macOS und Linux

Corenook läuft dort mit **Mono** (dieselbe `Corenook.exe`, ohne LibreHardwareMonitor). Auf dem Mac braucht die Oberfläche zusätzlich **XQuartz**.
- **Linux:** Temperaturen und Lüfter aus `/sys/class/hwmon` und den Thermalzonen, Auslastung aus `/proc`, NVIDIA über `nvidia-smi`, Laufwerke über `lsblk` (SMART mit `smartctl`, wenn installiert).
- **macOS:** Temperaturen über IOHID (Apple Silicon), Auslastung über `host_statistics`, Hardware über `system_profiler`, Akku über `ioreg`.
- Verfügbar: Übersicht, Sensoren, Langzeittest, Benchmark, Verlauf, Aufräumen, PC-Info, Akku, Laufwerke, Netzwerk (Speedtest, Scan), Hardware-Tests, Feedback, Einstellungen, Updates. Windows-Funktionen (Treiber, Datenschutz, Lüftersteuerung, Reparatur …) sind ausgeblendet.
- Die macOS-App ist nicht von Apple beglaubigt. Beim ersten Start blockiert Gatekeeper einmal: Systemeinstellungen → Datenschutz & Sicherheit → „Dennoch öffnen“ (bis macOS 14 auch Rechtsklick → Öffnen). Der Starter setzt `DYLD_FALLBACK_LIBRARY_PATH` auf XQuartz (`/opt/X11/lib`), damit Mono `libX11.dylib` findet, nutzt ein mit X11-Unterstützung gebautes libgdiplus aus `~/.corenook/gdiplus` (gebaut von `tools/unix/mac-setup.sh`, das libgdiplus aus Mono.framework und Homebrew hat keine X11-Unterstützung) über eine eigene `MONO_CONFIG`; auf Apple-Chips nimmt er das native Mono aus Homebrew (Mono.framework ist nur x86_64), und schreibt nach `~/Library/Logs/Corenook/start.log`.
- Updates: Corenook fragt `check.php?platform=mac|linux` ab und öffnet bei einer neuen Version die Download-Seite.

Testen ohne Mac/Linux-PC: `mono Corenook.exe --demo` zeigt Beispieldaten, `--page=Sensors` öffnet direkt eine Seite.

## SmartScreen-Warnung („Der Computer wurde durch Windows geschützt“)

Die Meldung kommt, weil das Setup nicht mit einem Code-Signing-Zertifikat signiert ist. Ohne Zertifikat lässt sie sich nicht abschalten. Möglichkeiten:
1. **Microsoft Trusted Signing:** günstigste Variante (Abo um 10 $/Monat). Signaturen sind sofort als vertrauenswürdig anerkannt. Verfügbarkeit und Identitätsprüfung für Einzelpersonen vorher prüfen.
2. **Klassisches Code-Signing-Zertifikat** (OV/EV) von einer Zertifizierungsstelle. Die Signatur trägt dann `build.sh` automatisch ein (`CORENOOK_SIGN_PFX` bzw. `CORENOOK_SIGN_PFX_BASE64` und `CORENOOK_SIGN_PASSWORD`). Seit 2023 liegen neue Zertifikate auf Hardware-Token oder in der Cloud. Dann statt `osslsigncode` mit .pfx das Werkzeug des Anbieters verwenden.
3. **Microsoft Store:** Apps aus dem Store zeigen keine SmartScreen-Warnung. Das Einreichen ist für Einzelpersonen kostenlos.

Ohne Signatur verschwindet die Warnung nur langsam von selbst, wenn viele Leute dieselbe Datei herunterladen.

**Blockiert Defender den Download oder meldet eine Bedrohung,** hilft ohne Signatur:
- Die Webseite liefert das Setup als ZIP aus (dazu eine Version ohne Installation), mit eindeutigem Dateityp und `nosniff`.
- Fehlalarm bei Microsoft melden: https://www.microsoft.com/en-us/wdsi/filesubmission → „Home customer“ bzw. als Entwickler „Software developer“ → „Incorrectly detected as malware/malicious“. Nach der Prüfung nimmt Microsoft die Erkennung zurück. Das bei jeder neuen Version wiederholen, solange keine Signatur da ist.
- Die dauerhafte Lösung ist eine Signatur mit **Azure Trusted Signing**: signierte Dateien bauen schnell Ruf auf und werden deutlich seltener blockiert.
