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
| 6 | Reparatur-Assistent | offen |
| 8 | Wiederherstellungspunkte | offen (geplant auf Seite „Reparatur“) |
| 10 | DNS-Test/-Umschalter | offen (geplant auf Seite „Netzwerk“) |
| 17 | Startzeit-Analyse | offen (geplant auf Seite „Autostart“) |
| 5 | Lüftersteuerung mit Kurven | offen (Seite „Lüfter“) |
| 11 | WLAN-Passwörter | offen (Netzwerk) |
| 15 | Arbeitsspeicher-Test | offen (Hardware-Tests) |
| 16 | Werkzeuge (Prozess-Erklärer, Datei-Sperre, Handy-Ansicht) | offen |
| 12 | Monitor-Test | offen (Hardware-Tests) |
| 13 | Tastatur-/Maustest | offen (Hardware-Tests) |
| 14 | Mikrofon/Lautsprecher/Webcam | offen (Hardware-Tests) |
| – | Seitenleiste neu gruppiert + scrollbar, neue Symbole | ✅ fertig |
| – | Webseite + README ergänzen | offen |

## B) Prüfung und Fehler
- ✅ Behoben: Bei ausgeschalteten Animationen zeichnete sich die Seitenleiste endlos neu (hohe CPU-Last).
- Ausführliche Prüfrunde: offen

## C) Ansichten Einfach/Voll/Profi
- Seitenleiste blendet je Ansicht Seiten aus (Grundgerüst fertig), Feinschliff offen

## D) Version 2.1.0, Changelog, Zip, Push, Checkliste
- offen

## Wo es weitergeht
Nächster Block: Reparatur-Assistent + Wiederherstellungspunkte (Seite „Reparatur“, Nav.Repair), DNS (Netzwerk), Startzeit (Autostart).
Technik: neue Logik liegt in `src/Corenook/Tools/`, neue Seiten in `src/Corenook/UI/Pages/` (CheckPages.cs, ProgramsPage.cs, SpacePage.cs).
Seitenleiste: `SideBar.Items` in `UI/MainForm.cs` (Gruppe + kleinste Ansicht); eine Seite erscheint erst, wenn in `MainForm` eine Factory registriert ist.
