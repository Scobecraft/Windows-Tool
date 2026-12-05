# Tempy-Server (Updates, Feedback, Statistik)

Kleiner PHP-Server ohne Datenbank. Er braucht nur **PHP 8.0 oder neuer** (getestet mit 8.4) und Apache oder nginx.
Tempy ist fest mit **https://wintool.scobecraft.pro/tempy** verbunden – Nutzer müssen nichts einstellen.

## Inhalt

| Datei | Zweck |
|---|---|
| `check.php` | Tempy fragt hier nach Updates (Kanal Stabil/Beta) und zählt anonym mit. |
| `latest.json` / `latest-beta.json` | Werden automatisch erstellt: aktuelle Version je Kanal. Ältere Tempy-Versionen lesen direkt `latest.json`. |
| `files/` | Hochgeladene Setups (`Tempy-Setup-x.y.z.exe`). |
| `feedback.php` | Nimmt Feedback und Absturzberichte inklusive Bildern aus Tempy entgegen. |
| `api.php` | Automatisches Hochladen neuer Versionen (z. B. aus GitHub Actions) mit Deploy-Schlüssel. |
| `admin.php` | Verwaltung: Updates, Statistik, Feedback, Einstellungen. Passwortgeschützt. |
| `index.php` | Öffentliche Download-Seite (`index.php?dl=1` lädt das aktuelle Setup und zählt mit). |
| `lib.php` | Gemeinsame Funktionen. Per `.htaccess` gesperrt. |
| `data/` | Feedback, Statistik, Passwort- und Schlüssel-Hash. Per `.htaccess` gesperrt. |
| `config.php` | Grenzen und optionale E-Mail-Benachrichtigung. |

## 1. Installieren (z. B. Proxmox-Container mit Debian/Ubuntu)

```bash
apt install apache2 php libapache2-mod-php
a2enmod rewrite headers
```

Den Ordner `server/` nach `/var/www/html/tempy/` kopieren und Schreibrechte geben:

```bash
chown -R www-data:www-data /var/www/html/tempy
```

In `/etc/apache2/apache2.conf` beim Block `<Directory /var/www/>` **`AllowOverride All`** setzen, damit `.htaccess` wirkt. Dann:

```bash
systemctl restart apache2
```

**Upload-Grenze** (Server-Check zeigt sonst „2M ⚠“): Apache mit mod_php liest `.user.ini` nicht. Lege eine eigene Datei an:

```bash
printf 'upload_max_filesize = 64M\npost_max_size = 64M\n' > /etc/php/8.4/apache2/conf.d/99-tempy.ini
systemctl restart apache2
```

(Bei PHP-FPM statt mod_php: `/etc/php/8.4/fpm/conf.d/99-tempy.ini` und `systemctl restart php8.4-fpm`.)

## 2. Cloudflare-Tunnel

Im Cloudflare-Dashboard beim Tunnel → **Veröffentlichte Anwendung hinzufügen** (ältere Oberfläche: Public Hostname → Add):

| Feld | Wert |
|---|---|
| Subdomain | `wintool` |
| Domain | `scobecraft.pro` |
| Pfad | *(leer lassen)* |
| Service-URL | `http://192.168.178.69:80` *(oder `http://localhost:80`, wenn cloudflared im selben Container läuft)* |

Wichtig: Die Service-URL beginnt mit **`http://`** (nicht https – die Verschlüsselung macht Cloudflare) und enthält **keinen Pfad** wie `/tempy/admin.php`.
Der Pfad kommt automatisch aus der Adresse: `https://wintool.scobecraft.pro/tempy/admin.php` → `http://192.168.178.69/tempy/admin.php`.

HTTPS übernimmt Cloudflare. Der Server erkennt das über `X-Forwarded-Proto`; der Server-Check zeigt dann HTTPS ✓.
Optional: `admin.php` mit **Cloudflare Access** (E-Mail-Code) zusätzlich schützen. Nicht `check.php`, `feedback.php`, `api.php` oder `files/` schützen – die braucht Tempy bzw. GitHub.

## 3. Passwort festlegen

1. Öffne `https://wintool.scobecraft.pro/tempy/admin.php`. Beim ersten Aufruf entsteht die Datei `data/setup-code.txt`.
2. Code aus der Datei abschreiben (`cat /var/www/html/tempy/data/setup-code.txt`) und zusammen mit einem neuen Passwort (mindestens 10 Zeichen) eingeben.
3. Unter **Einstellungen → Server-Check** prüfen: HTTPS, Schreibrechte, Upload-Grenze.

## 4. Ein Update veröffentlichen

**Von Hand:** Version in `src/Tempy/Tempy.csproj` erhöhen, Neuerungen in `src/Tempy/changelog.txt` eintragen, `./build.sh` ausführen und in `admin.php` unter **Updates → Neue Version hochladen** die Datei aus `dist/` hochladen. Kanal wählen (Stabil oder Beta).

**Automatisch mit GitHub Actions:**
1. In `admin.php` → **Einstellungen → Deploy-Schlüssel** einen Schlüssel erzeugen (wird nur einmal angezeigt).
2. Im GitHub-Repository unter **Settings → Secrets and variables → Actions** das Secret `TEMPY_DEPLOY_KEY` anlegen.
3. Neuerungen in `changelog.txt` unter `## 1.2.0 (Datum)` eintragen, committen, dann:
   ```bash
   git tag v1.2.0 && git push origin v1.2.0
   ```
   Für eine Beta: Tag `v1.3.0-beta`. GitHub baut, signiert (falls Zertifikat hinterlegt), legt ein Release an und lädt das Setup auf den Server.

**Kanäle:** Nutzer wählen in Tempy unter Einstellungen „Stabil“ oder „Beta“. Beta-Nutzer bekommen jeweils die neueste Version aus beiden Kanälen.

## Statistik

Unter **Statistik** in `admin.php`: aktive Installationen, Update-Prüfungen und Downloads der letzten 30 Tage, verteilt nach Version, Windows und Kanal.
Tempy sendet nur eine zufällige Installations-ID (auf dem Server zusätzlich gehasht), die Version, den Kanal und die Windows-Version. Nutzer können das in den Einstellungen abschalten.

## Feedback und Absturzberichte

Feedback erscheint unter **Feedback** in `admin.php`, filterbar nach Idee, Fehler, Lob, Frage und Absturz.
Stürzt Tempy ab, fragt es beim nächsten Start, ob der technische Fehlerbericht gesendet werden darf.

- **Begrenzung:** pro IP-Adresse 10 Nachrichten pro Stunde. Die IP-Adresse wird nicht im Klartext gespeichert.
- **E-Mail-Benachrichtigung:** in `config.php` bei `TEMPY_NOTIFY_EMAIL` eintragen. Das braucht PHPs `mail()`.

## Signieren (SmartScreen)

Unsignierte Setups lösen die blaue Windows-Warnung „Der Computer wurde durch Windows geschützt“ aus. Abhilfe bringt nur ein Code-Signing-Zertifikat:

- **Azure Trusted Signing** (ca. 10 $/Monat, für Einzelpersonen mit Identitätsprüfung) oder
- **SignPath.io** (kostenlos für Open-Source-Projekte) oder
- ein klassisches OV/EV-Zertifikat (Certum, Sectigo …).

Mit einer `.pfx`-Datei: Secrets `TEMPY_SIGN_PFX_BASE64` (`base64 -w0 zert.pfx`) und `TEMPY_SIGN_PASSWORD` anlegen – GitHub Actions und `build.sh` signieren dann automatisch `Tempy.exe` und das Setup.

## Hinweise

- **nginx statt Apache:** `.htaccess` wird ignoriert. Selbst sperren:
  ```
  location ~ ^/tempy/(data/|config\.php|lib\.php) { deny all; }
  location ~ ^/tempy/files/.*\.php$ { deny all; }
  ```
  und für `api.php` den `Authorization`-Header an PHP durchreichen (`fastcgi_param HTTP_AUTHORIZATION $http_authorization;`).
- **Cloudflare blockiert GitHub-Uploads:** Unter **Security → Bots** den Bot Fight Mode abschalten oder eine Regel anlegen, die `/tempy/api.php` erlaubt.
- **Datensicherung:** Sichere regelmäßig den Ordner `data/` und `files/`.
