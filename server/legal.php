<?php
// Impressum, Datenschutzerklärung und Nutzungsbedingungen. Kontaktdaten kommen aus admin.php → Einstellungen → Rechtliches.
declare(strict_types=1);
require __DIR__ . '/site.php';
$s = site_settings();
$page = $_GET['p'] ?? 'impressum';
if (!in_array($page, ['impressum', 'datenschutz', 'nutzung'], true)) $page = 'impressum';
$titles = ['impressum' => 'Impressum', 'datenschutz' => 'Datenschutzerklärung', 'nutzung' => 'Nutzungsbedingungen'];
$h = fn($v) => corenook_h((string)$v);
$missing = site_missing($s);
$stand = $s['updated'] !== '' ? date('d.m.Y', strtotime($s['updated'])) : date('d.m.Y');

/** Anschrift als Block. */
$address = function () use ($s, $h): string {
    $lines = array_filter([$s['name'], $s['street'], $s['zip_city'], $s['country']], fn($x) => trim((string)$x) !== '');
    return implode('<br>', array_map($h, $lines));
};
$contact = function () use ($s, $h): string {
    $o = [];
    if ($s['email'] !== '') $o[] = 'E-Mail: <a href="mailto:' . $h($s['email']) . '">' . $h($s['email']) . '</a>';
    if ($s['phone'] !== '') $o[] = 'Telefon: ' . $h($s['phone']);
    return implode('<br>', $o);
};

site_head($titles[$page] . ' · Corenook', $titles[$page] . ' von Corenook');
?>
<main class="legal"><div class="wrap">
<h1><?= $titles[$page] ?></h1>
<div class="stand">Stand: <?= $stand ?></div>

<?php if ($missing): ?>
  <div class="box warn">Die Angaben auf dieser Seite sind noch nicht vollständig. Der Betreiber trägt sie in Kürze nach.</div>
<?php endif; ?>

<?php if ($page === 'impressum'): ?>
  <h2>Angaben gemäß § 5 DDG</h2>
  <div class="box"><p><?= $address() ?: '—' ?></p></div>

  <h2>Kontakt</h2>
  <div class="box"><p><?= $contact() ?: '—' ?></p></div>

  <?php if ($s['vat_id'] !== ''): ?>
  <h2>Umsatzsteuer-ID</h2>
  <p>Umsatzsteuer-Identifikationsnummer gemäß § 27a Umsatzsteuergesetz: <?= $h($s['vat_id']) ?></p>
  <?php endif; ?>

  <h2>Verantwortlich für den Inhalt nach § 18 Abs. 2 MStV</h2>
  <p><?= $h($s['responsible'] !== '' ? $s['responsible'] : $s['name']) ?: '—' ?><?= $s['street'] !== '' ? ', ' . $h($s['street']) . ', ' . $h($s['zip_city']) : '' ?></p>

  <h2>Verbraucherstreitbeilegung</h2>
  <p>Wir sind nicht bereit und nicht verpflichtet, an Streitbeilegungsverfahren vor einer Verbraucherschlichtungsstelle teilzunehmen.</p>

  <h2>Haftung für Inhalte und Links</h2>
  <p>Die Inhalte dieser Seiten wurden mit Sorgfalt erstellt. Für die Richtigkeit, Vollständigkeit und Aktualität können wir jedoch keine Gewähr übernehmen. Für Inhalte verlinkter externer Seiten sind ausschließlich deren Betreiber verantwortlich. Zum Zeitpunkt der Verlinkung waren keine Rechtsverstöße erkennbar; bei Bekanntwerden entfernen wir solche Links umgehend.</p>

  <h2>Urheberrecht</h2>
  <p>Die Inhalte dieser Seiten und das Programm Corenook unterliegen dem deutschen Urheberrecht. Bestandteile von Drittanbietern sind in den <a href="legal.php?p=nutzung">Nutzungsbedingungen</a> aufgeführt.</p>

  <?= $s['imprint_extra'] !== '' ? '<h2>Weitere Angaben</h2>' . site_paras($s['imprint_extra']) : '' ?>

<?php elseif ($page === 'datenschutz'): ?>
  <p>Diese Erklärung beschreibt, welche personenbezogenen Daten beim Besuch dieser Webseite und bei der Nutzung des Programms Corenook verarbeitet werden. Kurz gesagt: so wenige wie möglich. Es gibt keine Cookies auf den öffentlichen Seiten, kein Tracking, keine Werbung und keine eingebundenen Inhalte von Dritten (keine externen Schriften, Videos oder Analysedienste).</p>

  <h2>1. Verantwortlicher</h2>
  <div class="box"><p><?= $address() ?: '—' ?><?= $contact() !== '' ? '<br><br>' . $contact() : '' ?></p></div>

  <h2>2. Aufruf dieser Webseite</h2>
  <p>Beim Aufruf übermittelt dein Browser technisch notwendige Daten (IP-Adresse, Datum und Uhrzeit, aufgerufene Seite, Browser und Betriebssystem). Der Webserver kann diese Angaben kurzzeitig in Protokolldateien speichern, um den Betrieb und die Sicherheit zu gewährleisten. Rechtsgrundlage ist Art. 6 Abs. 1 lit. f DSGVO (berechtigtes Interesse an einem sicheren und stabilen Betrieb).</p>
  <p>Downloads des Setups werden nur als Gesamtzahl pro Tag gezählt, ohne Bezug zu einer Person.</p>
  <?php if ($s['cloudflare']): ?>
  <h3>Cloudflare</h3>
  <p>Diese Webseite und der Update-Dienst werden über das Netzwerk von Cloudflare, Inc. (101 Townsend St., San Francisco, CA 94107, USA) ausgeliefert. Dabei werden Verbindungsdaten wie die IP-Adresse über Server von Cloudflare geleitet, um die Seite schnell, verschlüsselt und geschützt vor Angriffen bereitzustellen. Rechtsgrundlage ist Art. 6 Abs. 1 lit. f DSGVO. Cloudflare ist unter dem EU-US Data Privacy Framework zertifiziert; zusätzlich gelten Standardvertragsklauseln. Weitere Informationen: <a href="https://www.cloudflare.com/de-de/privacypolicy/" target="_blank" rel="noopener noreferrer">Datenschutzerklärung von Cloudflare</a>.</p>
  <?php endif; ?>

  <h2>3. Das Programm Corenook</h2>
  <p>Corenook arbeitet lokal auf deinem PC. Messwerte, Langzeittests, Benchmarks, Berichte und Einstellungen werden nur auf deinem Gerät gespeichert. Daten werden nur in den folgenden Fällen übertragen:</p>

  <h3>Update-Prüfung und Nutzungsstatistik</h3>
  <p>Corenook fragt beim Start und regelmäßig, ob eine neue Version verfügbar ist. Dabei werden übermittelt: die installierte Version, der Update-Kanal (Stabil oder Beta), die Windows-Version und – sofern die Option „Anonyme Nutzungsstatistik senden“ eingeschaltet ist – eine zufällig erzeugte Installations-ID. Diese ID enthält keine Angaben über dich oder deine Hardware und wird auf dem Server zusätzlich unumkehrbar gehasht. Daraus entsteht eine Statistik über aktive Installationen nach Version und Windows-Version; die Tagesdaten werden nach spätestens 400 Tagen gelöscht. Die Statistik lässt sich in Corenook unter Einstellungen jederzeit abschalten, die automatische Update-Prüfung ebenso. Rechtsgrundlage ist Art. 6 Abs. 1 lit. f DSGVO (Bereitstellung von Sicherheits- und Fehlerkorrekturen, Weiterentwicklung).</p>

  <h3>Benchmark-Vergleich</h3>
  <p>Nach einem Benchmark kannst du dein Ergebnis freiwillig hochladen, um es in der <a href="benchmarks.php">öffentlichen Rangliste</a> mit anderen zu vergleichen. Übertragen werden nur, wenn du auf „Ergebnis hochladen“ klickst: die Punkte der einzelnen Tests, die Modelle von Prozessor und Grafikkarte, die Größe des Arbeitsspeichers, die Anzahl der Prozessorkerne, die Windows- und Corenook-Version sowie – falls du ihn einträgst – ein frei gewählter Name. Diese Angaben sind in der Rangliste öffentlich sichtbar. Deine IP-Adresse wird dabei nicht gespeichert, nur ein daraus berechneter Hashwert mit den Zeitpunkten der letzten Stunde, um Missbrauch zu begrenzen. Du kannst dein Ergebnis in Corenook jederzeit mit „Wieder entfernen“ löschen. Rechtsgrundlage ist deine Einwilligung (Art. 6 Abs. 1 lit. a DSGVO).</p>
  <h3>Feedback</h3>
  <p>Wenn du über die Feedback-Seite eine Nachricht schickst, werden die Angaben übertragen, die du dort selbst einträgst: Kategorie, Betreff, Nachricht, optional dein Name, optional deine E-Mail-Adresse für Rückfragen und optional Bilder. Ist „Systeminfos mitsenden“ angehakt, kommen die Corenook-Version, die Windows-Version sowie die Modelle von Prozessor, Grafikkarte und Mainboard hinzu. Die Daten werden ausschließlich zur Bearbeitung deines Anliegens und zur Verbesserung von Corenook verwendet und gelöscht, sobald sie dafür nicht mehr benötigt werden. Rechtsgrundlage ist Art. 6 Abs. 1 lit. a und lit. f DSGVO.</p>
  <p>Zum Schutz vor Missbrauch wird die Zahl der Nachrichten pro Absender begrenzt. Dafür wird ausschließlich ein unumkehrbarer Hash der IP-Adresse verwendet; die IP-Adresse selbst wird nicht gespeichert.</p>

  <h3>Absturzberichte</h3>
  <p>Nach einem Absturz fragt Corenook beim nächsten Start, ob ein Fehlerbericht gesendet werden darf. Nur wenn du zustimmst, werden die technische Fehlermeldung, die Corenook- und Windows-Version und die Hardware-Modelle übertragen. Es gelten die Angaben zum Feedback. Rechtsgrundlage ist deine Einwilligung (Art. 6 Abs. 1 lit. a DSGVO).</p>

  <h3>Funktionen mit Verbindung zu Dritten</h3>
  <p>Einige Funktionen verbinden sich nur auf deinen ausdrücklichen Klick mit Diensten Dritter: Die Treibersuche nutzt Windows Update (Microsoft), der Speedtest misst über Server von Cloudflare, und Preislinks öffnen Geizhals bzw. eBay in deinem Browser. Dabei gelten die Datenschutzbestimmungen der jeweiligen Anbieter. Der Netzwerk-Scanner arbeitet ausschließlich in deinem lokalen Netz.</p>

  <h2>4. Speicherdauer</h2>
  <p>Wir speichern personenbezogene Daten nur so lange, wie es für den jeweiligen Zweck nötig ist oder gesetzliche Aufbewahrungspflichten bestehen.</p>

  <h2>5. Deine Rechte</h2>
  <p>Du hast das Recht auf Auskunft (Art. 15 DSGVO), Berichtigung (Art. 16), Löschung (Art. 17), Einschränkung der Verarbeitung (Art. 18), Datenübertragbarkeit (Art. 20) und Widerspruch gegen Verarbeitungen auf Grundlage berechtigter Interessen (Art. 21). Eine erteilte Einwilligung kannst du jederzeit für die Zukunft widerrufen. Wende dich dazu an die oben genannte Kontaktadresse.</p>
  <p>Außerdem kannst du dich bei einer Datenschutz-Aufsichtsbehörde beschweren<?= $s['authority'] !== '' ? ', zum Beispiel bei: ' . $h($s['authority']) : '' ?>.</p>

  <?= $s['privacy_extra'] !== '' ? '<h2>6. Weitere Hinweise</h2>' . site_paras($s['privacy_extra']) : '' ?>

<?php else: ?>
  <h2>1. Geltungsbereich</h2>
  <p>Diese Bedingungen gelten für das Herunterladen und die Nutzung des Programms Corenook. Mit der Installation erklärst du dich mit ihnen einverstanden.</p>

  <h2>2. Nutzung</h2>
  <p>Corenook ist kostenlos. Du darfst es für private und berufliche Zwecke auf beliebig vielen eigenen Geräten verwenden. Nicht erlaubt ist es, das Programm verändert oder unter anderem Namen weiterzugeben oder es zu verkaufen.</p>

  <h2>3. Eingriffe in das System</h2>
  <p>Einige Funktionen verändern Windows oder belasten die Hardware bewusst stark – insbesondere Benchmark und Langzeittest, Lüftertest, Aufräumen, Treiber-Installation, Autostart- und Datenschutz-Einstellungen. Corenook erklärt vor solchen Aktionen, was passiert, fragt bei riskanten Schritten nach und legt vor Änderungen an Datenschutz-Einstellungen und Treibern nach Möglichkeit einen Wiederherstellungspunkt an. Du entscheidest selbst, welche Funktionen du nutzt; die Nutzung erfolgt auf eigene Verantwortung. Bist du dir bei einer Einstellung nicht sicher, lies zuerst die Erklärung in Corenook und lege vorher einen Wiederherstellungspunkt an. Sichere wichtige Daten regelmäßig.</p>

  <h2>4. Gewährleistung und Haftung</h2>
  <p>Corenook wird unentgeltlich und ohne Zusicherung bestimmter Eigenschaften bereitgestellt. Messwerte stammen von den Sensoren deiner Hardware und können ungenau sein; Bewertungen und Empfehlungen sind Hinweise, keine Garantie. Wir haften unbeschränkt bei Vorsatz und grober Fahrlässigkeit sowie nach dem Produkthaftungsgesetz und bei Verletzung von Leben, Körper oder Gesundheit. Im Übrigen ist die Haftung – da die Software verschenkt wird – entsprechend § 521 BGB auf Vorsatz und grobe Fahrlässigkeit beschränkt.</p>
  <p>Insbesondere wird – außer in den genannten Fällen – keine Haftung übernommen für Schäden an Hardware, Software oder Daten, für Datenverlust, Ausfälle oder Folgeschäden, die durch die Nutzung von Corenook oder durch die damit vorgenommenen Änderungen an Windows entstehen.</p>

  <h2>5. Updates</h2>
  <p>Corenook kann automatisch nach neuen Versionen suchen. Installiert wird ein Update erst, wenn du es bestätigst. Es besteht kein Anspruch auf Updates oder auf den dauerhaften Betrieb des Update-Dienstes.</p>

  <h2>6. Bestandteile von Drittanbietern</h2>
  <p>Corenook nutzt Open-Source-Bibliotheken, die unter ihren eigenen Lizenzen stehen. Dazu gehören insbesondere:</p>
  <ul>
    <li><a href="https://github.com/LibreHardwareMonitor/LibreHardwareMonitor" target="_blank" rel="noopener noreferrer">LibreHardwareMonitor</a> – Auslesen der Hardware-Sensoren (Mozilla Public License 2.0)</li>
    <li><a href="https://pawnio.eu/" target="_blank" rel="noopener noreferrer">PawnIO</a> – signierter Treiber für den Zugriff auf Prozessor- und Mainboard-Sensoren</li>
    <li>HidSharp, DiskInfoToolkit, RAMSPDToolkit und BlackSharp – Hilfsbibliotheken von LibreHardwareMonitor</li>
  </ul>
  <p>Die Lizenztexte liegen den jeweiligen Projekten bei.</p>

  <h2>7. Schlussbestimmungen</h2>
  <p>Es gilt das Recht der Bundesrepublik Deutschland. Sollte eine Bestimmung unwirksam sein, bleibt der Rest davon unberührt.</p>

  <?= $s['terms_extra'] !== '' ? '<h2>8. Weitere Bedingungen</h2>' . site_paras($s['terms_extra']) : '' ?>
<?php endif; ?>
</div></main>
<?php site_foot();
