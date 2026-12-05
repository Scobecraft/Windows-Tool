# Tempy-Server (Updates + Feedback)

Kleiner PHP-Server ohne Datenbank. Er braucht nur einen Webspace mit **PHP 8.0 oder neuer** und am besten **HTTPS**.

## Inhalt

| Datei | Zweck |
|---|---|
| `latest.json` | Wird automatisch erstellt. Tempy fragt hier nach neuen Versionen. |
| `files/` | Hochgeladene Setups (`Tempy-Setup-x.y.z.exe`). |
| `feedback.php` | Nimmt Feedback inklusive Bildern aus Tempy entgegen. |
| `admin.php` | Verwaltung: Updates hochladen und Feedback lesen. Passwortgeschützt. |
| `index.php` | Öffentliche Download-Seite. |
| `data/` | Feedback, Passwort-Hash und Sperrlisten. Per `.htaccess` gesperrt. |
| `config.php` | Grenzen und optionale E-Mail-Benachrichtigung. |

## 1. Hochladen

1. Lade den ganzen Ordner `server/` per FTP auf deinen Webspace, zum Beispiel nach `https://deine-domain.de/tempy/`.
   Die versteckten Dateien `.htaccess` und `.user.ini` gehören dazu.
2. Prüfe, dass PHP in die Ordner `data/` und `files/` schreiben darf. Meist geht das sofort, sonst Rechte 755 oder 775 setzen.

## 2. Passwort festlegen

1. Öffne `https://deine-domain.de/tempy/admin.php`. Beim ersten Aufruf legt der Server die Datei `data/setup-code.txt` an.
2. Öffne diese Datei per FTP oder Dateimanager und gib den Code auf der Seite ein, zusammen mit deinem neuen Passwort (mindestens 10 Zeichen).
3. Unter **Einstellungen → Server-Check** siehst du, ob alles passt: HTTPS, Schreibrechte und Upload-Grenze.

## 3. Tempy mit deiner Server-Adresse bauen

```bash
TEMPY_SERVER=https://deine-domain.de/tempy ./build.sh
```

Das Setup liegt danach in `dist/Tempy-Setup-<Version>.exe`.

Ohne Neubauen geht es auch: Lege eine Datei `server.txt` mit der Adresse neben die installierte `Tempy.exe`.

## 4. Ein Update veröffentlichen

1. Erhöhe die Version in `src/Tempy/Tempy.csproj` (`<Version>`) und schreib die Neuerungen in `src/Tempy/changelog.txt`.
2. Baue neu mit `./build.sh`.
3. Gehe in `admin.php` auf **Updates → Neue Version hochladen**. Wähle die Setup-Datei, gib die Versionsnummer an und trag „Was ist neu?“ ein.
4. Der Server berechnet die SHA-256-Prüfsumme und aktualisiert `latest.json`.

Tempy findet das Update beim nächsten Start oder über **Einstellungen → Nach Updates suchen**. Es lädt das Setup herunter, prüft die Prüfsumme, installiert still und zeigt nach dem Neustart die Neuerungen.

Ältere Versionen bleiben in der Liste. Mit **Veröffentlichen** kannst du auf eine ältere Version zurückgehen.

## Feedback

Feedback erscheint unter **Feedback** in `admin.php`. Du kannst nach Idee, Fehler, Lob oder Frage filtern. Bilder werden nur angemeldet ausgeliefert.

- **Begrenzung:** pro IP-Adresse 10 Nachrichten pro Stunde. Die IP-Adresse wird nicht im Klartext gespeichert.
- **E-Mail-Benachrichtigung:** in `config.php` bei `TEMPY_NOTIFY_EMAIL` eintragen. Das braucht PHPs `mail()`.

## Hinweise

- **nginx statt Apache:** `.htaccess` wird ignoriert. Sperre `data/` und `config.php` selbst:
  ```
  location ~ ^/tempy/(data/|config\.php) { deny all; }
  location ~ ^/tempy/files/.*\.php$ { deny all; }
  ```
- **Upload-Grenze zu klein:** Wenn der Server-Check eine zu kleine Upload-Grenze meldet, wird `.user.ini` vom Hoster nicht gelesen. Stelle `upload_max_filesize` und `post_max_size` im Kundenmenü des Hosters auf mindestens 64M.
- **Datensicherung:** Sichere regelmäßig den Ordner `data/`.
