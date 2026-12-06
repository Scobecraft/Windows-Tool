# Corenook-Server (Webseite, Updates, Feedback, Statistik)

Kleiner PHP-Server ohne Datenbank. Er braucht nur **PHP 8.0 oder neuer** (getestet mit 8.4) und Apache oder nginx.
Corenook ist fest mit **https://wintool.scobecraft.pro/corenook** verbunden – Nutzer müssen nichts einstellen.

## Inhalt

| Datei | Zweck |
|---|---|
| `check.php` | Corenook fragt hier nach Updates (Kanal Stabil/Beta) und zählt anonym mit. |
| `latest.json` / `latest-beta.json` | Werden automatisch erstellt: aktuelle Version je Kanal. Ältere Corenook-Versionen lesen direkt `latest.json`. |
| `latest-mac.json` / `latest-linux.json` / `latest-portable.json` | Werden automatisch erstellt: aktuelles Paket für macOS, Linux und Windows ohne Installation. |
| `files/` | Hochgeladene Setups (`Corenook-Setup-x.y.z.exe`). |
| `feedback.php` | Nimmt Feedback und Absturzberichte inklusive Bildern aus Corenook entgegen. |
| `bench.php` | Nimmt Benchmark-Ergebnisse entgegen, wenn jemand in Corenook auf „Ergebnis hochladen“ klickt (und entfernt sie wieder). |
| `benchmarks.php` | Öffentliche Rangliste der hochgeladenen Benchmarks (Link „Rangliste“ oben auf der Webseite). |
| `api.php` | Automatisches Hochladen neuer Versionen (z. B. aus GitHub Actions) mit Deploy-Schlüssel. |
| `sync.php` | Holt Server-Dateien und neue Versionen selbst von GitHub (per Cron oder Knopf im Admin). |
| `admin.php` | Verwaltung: Updates, Statistik, Benchmarks, Feedback, Server-Auslastung live (CPU, RAM, Festplatte), Einstellungen. Passwortgeschützt. |
| `index.php` | Öffentliche Webseite mit Funktionen, Screenshots und Download (`index.php?dl=1` lädt das aktuelle Setup und zählt mit). |
| `legal.php` | Impressum, Datenschutzerklärung und Nutzungsbedingungen. Die Kontaktdaten trägst du in `admin.php` ein. |
| `site.php` | Gemeinsames Layout der öffentlichen Seiten und die rechtlichen Angaben. Per `.htaccess` gesperrt. |
| `img/` | Screenshots für die Webseite. |
| `lib.php` | Gemeinsame Funktionen. Per `.htaccess` gesperrt. |
| `data/` | Feedback, Statistik, Download-Zähler (`downloads.json`), Benchmark-Rangliste (`bench.json`), Passwort- und Schlüssel-Hash. Per `.htaccess` gesperrt. |
| `config.php` | Grenzen und optionale E-Mail-Benachrichtigung. |

## 1. Installieren (z. B. Proxmox-Container mit Debian/Ubuntu)

```bash
apt install apache2 php libapache2-mod-php
a2enmod rewrite headers
```

Den Ordner `server/` nach `/var/www/html/corenook/` kopieren und Schreibrechte geben:

```bash
chown -R www-data:www-data /var/www/html/corenook
```

In `/etc/apache2/apache2.conf` beim Block `<Directory /var/www/>` **`AllowOverride All`** setzen, damit `.htaccess` wirkt. Dann:

```bash
systemctl restart apache2
```

**Upload-Grenze** (Server-Check zeigt sonst „2M ⚠“): Apache mit mod_php liest `.user.ini` nicht. Lege eine eigene Datei an:

```bash
printf 'upload_max_filesize = 64M\npost_max_size = 64M\n' > /etc/php/8.4/apache2/conf.d/99-corenook.ini
systemctl restart apache2
```

(Bei PHP-FPM statt mod_php: `/etc/php/8.4/fpm/conf.d/99-corenook.ini` und `systemctl restart php8.4-fpm`.)

### Umzug von der früheren Adresse

Bis Version 1.2 hieß das Programm anders und der Server lag unter `/tempy`. Installierte Altversionen fragen weiterhin dort nach.
Einmalig umziehen (das Repository ist öffentlich und wird direkt von GitHub geladen):

```bash
apt install -y curl
cd /root && rm -rf Windows-Tool-main && curl -sL https://github.com/Scobecraft/Windows-Tool/archive/refs/heads/main.tar.gz | tar xz
mv /var/www/html/tempy /var/www/html/corenook
cp -r /root/Windows-Tool-main/server/. /var/www/html/corenook/
rm -f /var/www/html/corenook/tempy.png
mkdir /var/www/html/tempy
cp /root/Windows-Tool-main/tools/alte-adresse.htaccess /var/www/html/tempy/.htaccess
chown -R www-data:www-data /var/www/html/corenook /var/www/html/tempy
systemctl restart apache2
```

Prüfen: `curl -s "http://localhost/tempy/check.php?v=1.0.0"` muss die aktuelle Version als JSON liefern.

**Spätere Server-Updates:** Mit `sync.php` (Abschnitt 5, „Automatisch von GitHub“) passiert das von selbst. Ohne: die Zeile mit `curl … | tar xz` und dann `cp -r /root/Windows-Tool-main/server/. /var/www/html/corenook/` ausführen. `data/` und `files/` bleiben dabei erhalten.

Die Datei `tools/alte-adresse.htaccess` reicht Update-Prüfung, Feedback und Downloads der alten Adresse intern an `/corenook` weiter und leitet Browser dorthin um. Feedback, Statistik, Passwort und hochgeladene Versionen ziehen mit `data/` und `files/` einfach mit um.
Alte Installationen bekommen so das Update auf Corenook; das Setup übernimmt dabei Einstellungen und Langzeittests und entfernt die alte Installation.

### Download-Seite unter der Hauptadresse
Die Dateien bleiben in `/var/www/html/corenook`. Damit `https://wintool.scobecraft.pro/` die Download-Seite
und `https://wintool.scobecraft.pro/admin` den Admin zeigt (Update-Prüfung und Downloads laufen weiter über `/corenook`):

```bash
curl -sL https://raw.githubusercontent.com/Scobecraft/Windows-Tool/main/tools/startseite.htaccess -o /var/www/html/.htaccess
mv /var/www/html/index.html /var/www/html/index.html.bak
```

## 2. Cloudflare-Tunnel

Im Cloudflare-Dashboard beim Tunnel → **Veröffentlichte Anwendung hinzufügen** (ältere Oberfläche: Public Hostname → Add):

| Feld | Wert |
|---|---|
| Subdomain | `wintool` |
| Domain | `scobecraft.pro` |
| Pfad | *(leer lassen)* |
| Service-URL | `http://192.168.178.69:80` *(oder `http://localhost:80`, wenn cloudflared im selben Container läuft)* |

Wichtig: Die Service-URL beginnt mit **`http://`** (nicht https – die Verschlüsselung macht Cloudflare) und enthält **keinen Pfad** wie `/corenook/admin.php`.
Der Pfad kommt automatisch aus der Adresse: `https://wintool.scobecraft.pro/admin` → `http://192.168.178.69/admin`.

HTTPS übernimmt Cloudflare. Der Server erkennt das über `X-Forwarded-Proto`; der Server-Check zeigt dann HTTPS ✓.
Optional: `admin.php` mit **Cloudflare Access** (E-Mail-Code) zusätzlich schützen. Nicht `check.php`, `feedback.php`, `bench.php`, `benchmarks.php`, `api.php` oder `files/` schützen – die braucht Corenook bzw. GitHub.

## 3. Passwort festlegen

1. Öffne `https://wintool.scobecraft.pro/admin`. Beim ersten Aufruf entsteht die Datei `data/setup-code.txt`.
2. Code aus der Datei abschreiben (`cat /var/www/html/corenook/data/setup-code.txt`) und zusammen mit einem neuen Passwort (mindestens 10 Zeichen) eingeben.
3. Unter **Einstellungen → Server-Check** prüfen: HTTPS, Schreibrechte, Upload-Grenze.

## 4. Rechtliche Angaben

Unter **Einstellungen → Rechtliches & Kontakt** trägst du Name, Anschrift und E-Mail ein. Sie erscheinen im Impressum, in der Datenschutzerklärung und in den Nutzungsbedingungen (Links in der Fußzeile der Webseite). Solange Pflichtangaben fehlen, zeigt die Verwaltung oben einen Hinweis.
Die Texte beschreiben genau, was Server und Programm verarbeiten. Sie sind eine sorgfältige Vorlage, aber keine Rechtsberatung – lies sie einmal durch. Eigene Ergänzungen kannst du dort je Seite als zusätzlichen Text eintragen.

## 5. Ein Update veröffentlichen

### Automatisch von GitHub (empfohlen – kein Hochladen mehr)

Der Server holt sich alle 10 Minuten selbst von GitHub:
- **Server-Dateien** aus `server/` (Branch `main`). Nie angefasst werden `config.php`, `data/`, `files/` und `latest*.json`. Jede Datei wird über ihre Git-Prüfsumme geprüft, und PHP-Dateien werden vorher auf Syntaxfehler getestet. Erst wenn alles passt, wird alles auf einmal ausgetauscht.
- **Neue Versionen** aus dem neuesten GitHub-Release: `Corenook-Setup-x.y.z.exe` (Pre-release → Beta), dazu macOS, Linux und Windows ohne Installation.

Einmalig einrichten (als root auf dem Server):
```bash
apt install -y php-curl php-zip cron && systemctl restart apache2
cd /var/www/html/corenook && curl -sfLO https://raw.githubusercontent.com/Scobecraft/Windows-Tool/main/server/sync.php && chown www-data:www-data sync.php
chown -R www-data:www-data /var/www/html/corenook
runuser -u www-data -- php /var/www/html/corenook/sync.php
echo '*/10 * * * * www-data php /var/www/html/corenook/sync.php -q' > /etc/cron.d/corenook
```
Der erste Aufruf holt sofort alles Neue. Danach läuft es von selbst. Status, Protokoll und den Knopf **Jetzt von GitHub holen** gibt es in `admin.php` unter Updates.
Abschalten: `rm /etc/cron.d/corenook`. Bei einem eigenen Fork in `config.php` `const CORENOOK_GITHUB_REPO = 'name/repo';` eintragen.

### Von Hand

**Von Hand:** Version in `src/Corenook/Corenook.csproj` erhöhen, Neuerungen in `src/Corenook/changelog.txt` eintragen, `./build.sh` ausführen und in `admin.php` unter **Updates → Neue Version hochladen** die Datei aus `dist/` hochladen. Kanal wählen (Stabil oder Beta).

**Automatisch mit GitHub Actions:**
1. In `admin.php` → **Einstellungen → Deploy-Schlüssel** einen Schlüssel erzeugen (wird nur einmal angezeigt).
2. Im GitHub-Repository unter **Settings → Secrets and variables → Actions** das Secret `CORENOOK_DEPLOY_KEY` anlegen.
3. Neuerungen in `changelog.txt` unter `## 1.2.0 (Datum)` eintragen, committen, dann:
   ```bash
   git tag v1.2.0 && git push origin v1.2.0
   ```
   Für eine Beta: Tag `v1.3.0-beta`. GitHub baut, signiert (falls Zertifikat hinterlegt), legt ein Release an und lädt das Setup auf den Server.

**macOS, Linux und Windows ohne Installation:** `./build.sh` legt die Pakete mit in `dist/` ab. In `admin.php` unter **macOS, Linux und Windows ohne Installation** Plattform wählen und `Corenook-x.y.z-macOS.zip`, `Corenook-x.y.z-Linux.tar.gz` bzw. `Corenook-x.y.z-Windows-Portable.zip` hochladen. Die Version kommt aus dem Dateinamen, das alte Paket wird gelöscht. Per API: Feld `platform=mac|linux|portable`.

**Download als ZIP:** Beim Hochladen eines Setups packt der Server es zusätzlich in `Corenook-Setup-x.y.z.zip` (braucht die PHP-Erweiterung `zip`: `apt install php-zip`). Die Webseite bietet dann das ZIP an (`?dl=1`), das Setup direkt unter `?dl=exe`. Ohne `php-zip` gibt es nur die EXE.

**Kanäle:** Nutzer wählen in Corenook unter Einstellungen „Stabil“ oder „Beta“. Beta-Nutzer bekommen jeweils die neueste Version aus beiden Kanälen.

## Statistik

Unter **Statistik** in `admin.php`: aktive Installationen, Update-Prüfungen und Downloads der letzten 30 Tage, verteilt nach Version, Windows und Kanal.
Corenook sendet nur eine zufällige Installations-ID (auf dem Server zusätzlich gehasht), die Version, den Kanal und die Windows-Version. Nutzer können das in den Einstellungen abschalten.

## Feedback und Absturzberichte

Feedback erscheint unter **Feedback** in `admin.php`, filterbar nach Idee, Fehler, Lob, Frage und Absturz.
Stürzt Corenook ab, fragt es beim nächsten Start, ob der technische Fehlerbericht gesendet werden darf.

- **Begrenzung:** pro IP-Adresse 10 Nachrichten pro Stunde. Die IP-Adresse wird nicht im Klartext gespeichert.
- **E-Mail-Benachrichtigung:** in `config.php` bei `CORENOOK_NOTIFY_EMAIL` eintragen. Das braucht PHPs `mail()`.

## Signieren (SmartScreen)

Unsignierte Setups lösen die blaue Windows-Warnung „Der Computer wurde durch Windows geschützt“ aus. Abhilfe bringt nur ein Code-Signing-Zertifikat:

- **Azure Trusted Signing** (ca. 10 $/Monat, für Einzelpersonen mit Identitätsprüfung) oder
- **SignPath.io** (kostenlos für Open-Source-Projekte) oder
- ein klassisches OV/EV-Zertifikat (Certum, Sectigo …).

Mit einer `.pfx`-Datei: Secrets `CORENOOK_SIGN_PFX_BASE64` (`base64 -w0 zert.pfx`) und `CORENOOK_SIGN_PASSWORD` anlegen – GitHub Actions und `build.sh` signieren dann automatisch `Corenook.exe` und das Setup.

## Hinweise

- **nginx statt Apache:** `.htaccess` wird ignoriert. Selbst sperren:
  ```
  location ~ ^/corenook/(data/|config\.php|lib\.php) { deny all; }
  location ~ ^/corenook/files/.*\.php$ { deny all; }
  ```
  und für `api.php` den `Authorization`-Header an PHP durchreichen (`fastcgi_param HTTP_AUTHORIZATION $http_authorization;`).
- **Cloudflare blockiert GitHub-Uploads:** Unter **Security → Bots** den Bot Fight Mode abschalten oder eine Regel anlegen, die `/corenook/api.php` erlaubt.
- **Datensicherung:** Sichere regelmäßig den Ordner `data/` und `files/`.
