# Fortschritt Corenook 2.1.0

Stand der geplanten Aufgabe (neue Funktionen, Prüfung, Ansichten, Version 2.1.0).
Wird nach jedem Block aktualisiert – die nächste geplante Fortsetzung macht hier weiter.

## A) Neue Funktionen
| # | Funktion | Stand |
|---|---|---|
| 1 | PC-Check in 60 Sekunden | ✅ fertig (Seite „PC-Check“) |
| 2 | Alle Programme aktualisieren (winget) | ✅ fertig (Programme → Aktualisieren) |
| 3 | Speicherplatz-Analyse | ✅ fertig (Seite „Speicherplatz“, Kacheln, große + doppelte Dateien) |
| 4 | Programme sauber deinstallieren | ✅ fertig (Programme → Deinstallieren, mit Restesuche) |
| 7 | Sicherheits-Check | ✅ fertig (Seite „Sicherheit“) |
| 9 | Programme-Paket für neue PCs | ✅ fertig (Programme → Neuer PC) |
| 6 | Reparatur-Assistent | ✅ fertig (Seite „Reparatur“: SFC, DISM, Update-/Netzwerk-Reset, Store, Datenträgerprüfung) |
| 8 | Wiederherstellungspunkte | ✅ fertig (Reparatur: erstellen, auflisten, löschen, Systemwiederherstellung öffnen) |
| 10 | DNS-Test/-Umschalter | ✅ fertig (Netzwerk: messen, umstellen, zurück auf automatisch) |
| 17 | Startzeit-Analyse | ✅ fertig (Autostart: Kennzahlen, Verlauf, Bremser) |
| 5 | Lüftersteuerung mit Kurven | ✅ fertig (Seite „Lüfter“: Leise/Ausgewogen/Leistung, eigene Kurve in Profi, BIOS-Rückfall) |
| 11 | WLAN-Passwörter | ✅ fertig (Netzwerk: erst auf Wunsch anzeigen, kopieren) |
| 15 | Arbeitsspeicher-Test | ✅ fertig (Hardware-Tests: mdsched + Ergebnis aus dem Ereignisprotokoll) |
| 16 | Werkzeuge (Prozess-Erklärer, Datei-Sperre, Handy-Ansicht) | ✅ fertig (Seite „Werkzeuge“, ab Voll; Handy-Ansicht mit QR-Code, geheimem Schlüssel und Firewall-Regel nur fürs Heimnetz) |
| 12 | Monitor-Test | ✅ fertig (12 Vollbild-Testbilder) |
| 13 | Tastatur-/Maustest | ✅ fertig (deutsche Tastatur, Maustasten, Rad, Abfragerate per Raw Input) |
| 14 | Mikrofon/Lautsprecher/Webcam | ✅ fertig (Testton L/R, Mikrofonpegel; Webcam: Erkennung, Sperre, Kamera-App – Live-Bild in .NET 4.8 nicht zuverlässig) |
| – | Seitenleiste neu gruppiert + scrollbar, neue Symbole | ✅ fertig |
| – | Webseite + README ergänzen | ✅ fertig (neue Bereiche, neue Screenshots, Willkommensdialog) |

## B) Prüfung und Fehler
- ✅ Behoben: Bei ausgeschalteten Animationen zeichnete sich die Seitenleiste endlos neu (hohe CPU-Last).
- ✅ Behoben: Startzeit-Abschnitt blieb in der Demo leer (Eventlog-Code jetzt nur auf Windows geladen, Fehler werden angezeigt).
- ✅ Behoben: Knöpfe in schmalen Karten liefen über den Rand (brechen jetzt um).
- ✅ Behoben: Lange Texte in den Temperaturringen wurden abgeschnitten.
- ✅ Behoben: Übersicht-Diagramm war in der Demo direkt nach dem Start leer.
- ✅ Behoben: Tastaturtest unter Mono falsch zugeordnet, Tasten blieben „gedrückt“.
- ✅ Prüfrunde: alle 23 Seiten in Einfach und Profi aufgenommen und angesehen – keine Ausnahmen im Log, keine Layoutfehler.

## C) Ansichten Einfach/Voll/Profi
- ✅ Einfach: Übersicht, Langzeittest, PC-Check, Aufräumen, Programme, Treiber, Sicherheit, Datenschutz, PC-Info, Laufwerke
- ✅ Voll: zusätzlich Sensoren, Lüfter, Benchmark, Verlauf, Speicherplatz, Autostart, Reparatur, Fehlerprotokoll, Netzwerk, Hardware-Tests, Werkzeuge
- ✅ Profi: zusätzlich Rohdaten in den Seiten (SMART-Werte, TPM/Remotedesktop, Datenträgerprüfung, eigene Lüfterkurve, mehr Prozesse)

## D) Version 2.1.0, Changelog, Zip, Push, Checkliste
- ✅ Version 2.1.0 gebaut, Changelog eingetragen, deliver/Corenook-Setup-2.1.0.zip erstellt

## Wo es weitergeht
Alles erledigt. Technik: neue Logik in `src/Corenook/Tools/`, neue Seiten in `src/Corenook/UI/Pages/`, Seitenleiste in `SideBar.Items` (`UI/MainForm.cs`).
