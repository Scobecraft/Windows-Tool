<?php
// Corenook-Verwaltung: Updates veröffentlichen und Feedback lesen.
declare(strict_types=1);
require __DIR__ . '/site.php';

ini_set('session.use_strict_mode', '1');
session_name('corenookadmin');
session_set_cookie_params(['httponly' => true, 'samesite' => 'Strict', 'secure' => (!empty($_SERVER['HTTPS']) && $_SERVER['HTTPS'] !== 'off') || (($_SERVER['HTTP_X_FORWARDED_PROTO'] ?? '') === 'https')]);
session_start();
header('X-Frame-Options: DENY');
header('X-Content-Type-Options: nosniff');
header("Content-Security-Policy: default-src 'self'; img-src 'self' data:; style-src 'self' 'unsafe-inline'; script-src 'self' 'unsafe-inline'");

$hashFile = corenook_data() . '/admin.hash';
$setupCodeFile = corenook_data() . '/setup-code.txt';
$msg = ''; $err = '';

function csrf(): string { if (empty($_SESSION['csrf'])) $_SESSION['csrf'] = bin2hex(random_bytes(16)); return $_SESSION['csrf']; }
function csrf_ok(): bool { return isset($_POST['csrf']) && is_string($_POST['csrf']) && hash_equals($_SESSION['csrf'] ?? '', $_POST['csrf']); }
function logged_in(): bool { return !empty($_SESSION['admin']) && ($_SESSION['ua'] ?? '') === ($_SERVER['HTTP_USER_AGENT'] ?? ''); }
// Zurück zur gerade benutzten Adresse (/admin oder /corenook/admin.php)
function redirect(string $q = ''): void { $self = strtok((string)($_SERVER['REQUEST_URI'] ?? ''), '?'); if ($self === false || $self === '' || str_ends_with($self, '/')) $self = 'admin.php'; header('Location: ' . $self . ($q !== '' ? '?' . $q : '')); exit; }
function flash(string $m, bool $error = false): void { $_SESSION['flash'] = [$m, $error]; }

// ---- Fehlversuche begrenzen ----
function fails_file(): string { return corenook_data('rate') . '/login-' . hash('sha256', $_SERVER['REMOTE_ADDR'] ?? '') . '.json'; }
function recent_fails(): array { $f = fails_file(); if (!is_file($f)) return []; return array_values(array_filter((array)json_decode((string)file_get_contents($f), true), fn($t) => is_int($t) && $t > time() - 900)); }
function add_fail(): void { $a = recent_fails(); $a[] = time(); corenook_write(fails_file(), json_encode($a)); }

// ---- Erster Start: Passwort festlegen (nur mit Einmal-Code aus data/setup-code.txt) ----
if (!is_file($hashFile)) {
    if (!is_file($setupCodeFile)) corenook_write($setupCodeFile, strtoupper(bin2hex(random_bytes(4))) . "\n");
    if (($_SERVER['REQUEST_METHOD'] ?? '') === 'POST' && csrf_ok()) {
        $code = strtoupper(trim((string)($_POST['code'] ?? '')));
        $p1 = (string)($_POST['pw1'] ?? ''); $p2 = (string)($_POST['pw2'] ?? '');
        if (count(recent_fails()) >= 5) $err = 'Zu viele Fehlversuche. Bitte 15 Minuten warten.';
        elseif (!hash_equals(trim((string)file_get_contents($setupCodeFile)), $code)) { add_fail(); $err = 'Der Einrichtungscode stimmt nicht.'; }
        elseif (mb_strlen($p1) < 10) $err = 'Das Passwort muss mindestens 10 Zeichen lang sein.';
        elseif ($p1 !== $p2) $err = 'Die beiden Passwörter sind nicht gleich.';
        else {
            corenook_write($hashFile, password_hash($p1, PASSWORD_DEFAULT));
            @unlink($setupCodeFile);
            session_regenerate_id(true);
            $_SESSION['admin'] = true; $_SESSION['ua'] = $_SERVER['HTTP_USER_AGENT'] ?? '';
            flash('Passwort gespeichert – willkommen!');
            redirect();
        }
    }
    page_head('Einrichten');
    ?>
    <div class="login card">
      <h1>Corenook-Server einrichten</h1>
      <p class="muted">Lege das Passwort für die Verwaltung fest. Zur Sicherheit brauchst du dafür den Einrichtungscode aus der Datei <code>data/setup-code.txt</code> auf deinem Webspace (per FTP oder Dateimanager öffnen).</p>
      <?php if ($err): ?><div class="alert err"><?= corenook_h($err) ?></div><?php endif; ?>
      <form method="post" autocomplete="off">
        <input type="hidden" name="csrf" value="<?= csrf() ?>">
        <label>Einrichtungscode<input name="code" required maxlength="20" autofocus></label>
        <label>Neues Passwort (mind. 10 Zeichen)<input type="password" name="pw1" required minlength="10" autocomplete="new-password"></label>
        <label>Passwort wiederholen<input type="password" name="pw2" required minlength="10" autocomplete="new-password"></label>
        <button class="btn primary">Passwort festlegen</button>
      </form>
    </div>
    <?php
    page_foot(); exit;
}

// ---- Anmelden / Abmelden ----
if (isset($_GET['logout'])) { $_SESSION = []; session_destroy(); redirect(); }
if (!logged_in()) {
    if (($_SERVER['REQUEST_METHOD'] ?? '') === 'POST' && csrf_ok()) {
        if (count(recent_fails()) >= 5) $err = 'Zu viele Fehlversuche. Bitte 15 Minuten warten.';
        elseif (password_verify((string)($_POST['pw'] ?? ''), trim((string)file_get_contents($hashFile)))) {
            session_regenerate_id(true);
            $_SESSION['admin'] = true; $_SESSION['ua'] = $_SERVER['HTTP_USER_AGENT'] ?? '';
            @unlink(fails_file());
            redirect($_SERVER['QUERY_STRING'] ?? '');
        } else { add_fail(); usleep(700000); $err = 'Falsches Passwort.'; }
    }
    page_head('Anmelden');
    ?>
    <div class="login card">
      <h1>Corenook-Verwaltung</h1>
      <?php if ($err): ?><div class="alert err"><?= corenook_h($err) ?></div><?php endif; ?>
      <form method="post">
        <input type="hidden" name="csrf" value="<?= csrf() ?>">
        <label>Passwort<input type="password" name="pw" required autofocus autocomplete="current-password"></label>
        <button class="btn primary">Anmelden</button>
      </form>
    </div>
    <?php
    page_foot(); exit;
}

// ================= Ab hier angemeldet =================
function feedback_list(): array
{
    $out = [];
    foreach (glob(corenook_data('feedback') . '/*/meta.json') ?: [] as $f) { $m = json_decode((string)file_get_contents($f), true); if (is_array($m)) $out[] = $m; }
    usort($out, fn($a, $b) => strcmp($b['id'], $a['id']));
    return $out;
}
function fb_dir(string $id): ?string { return preg_match('/^\d{8}-\d{6}-[0-9a-f]{6}$/', $id) ? corenook_data('feedback') . '/' . $id : null; }

// ---- Server-Auslastung live (für den Tab „Server“) ----
if (isset($_GET['sys'])) {
    header('Content-Type: application/json; charset=utf-8');
    header('Cache-Control: no-store');
    echo json_encode(sys_status());
    exit;
}

// ---- Bild aus dem Feedback ausliefern ----
if (isset($_GET['img'], $_GET['fb'])) {
    $d = fb_dir((string)$_GET['fb']); $name = (string)$_GET['img'];
    if (!$d || !preg_match('/^bild[1-9]\.(png|jpg)$/', $name) || !is_file("$d/$name")) { http_response_code(404); exit; }
    header('Content-Type: ' . (str_ends_with($name, '.png') ? 'image/png' : 'image/jpeg'));
    header('Cache-Control: private, max-age=3600');
    readfile("$d/$name"); exit;
}

// ---- Aktionen ----
if (($_SERVER['REQUEST_METHOD'] ?? '') === 'POST') {
    if (!csrf_ok()) { flash('Sitzung abgelaufen – bitte erneut versuchen.', true); redirect(); }
    $a = (string)($_POST['action'] ?? '');

    if ($a === 'upload') {
        $f = $_FILES['setup'] ?? null;
        if (!$f || ($f['error'] ?? UPLOAD_ERR_NO_FILE) !== UPLOAD_ERR_OK) {
            $e = $f['error'] ?? UPLOAD_ERR_NO_FILE;
            flash($e === UPLOAD_ERR_INI_SIZE || $e === UPLOAD_ERR_FORM_SIZE ? 'Die Datei ist größer, als PHP erlaubt (upload_max_filesize / post_max_size – siehe README).' : 'Bitte eine Setup-Datei auswählen.', true);
            redirect('tab=updates');
        }
        [$ok, $m] = add_release($f['tmp_name'], (string)$f['name'], trim((string)($_POST['version'] ?? '')), (string)($_POST['notes'] ?? ''), (string)($_POST['channel'] ?? 'stable'), !empty($_POST['publish']) ? 'yes' : 'no');
        flash($m, !$ok); redirect('tab=updates');
    }
    if ($a === 'sync') {
        require_once __DIR__ . '/sync.php';
        @set_time_limit(600);
        [$ok, $ms] = sync_run(false);
        flash($ms ? implode(' · ', $ms) : 'Alles aktuell – auf GitHub gibt es nichts Neues.', !$ok); redirect('tab=updates');
    }
    if ($a === 'upload-platform') {
        $f = $_FILES['package'] ?? null; $pl = (string)($_POST['platform'] ?? '');
        if (!$f || ($f['error'] ?? UPLOAD_ERR_NO_FILE) !== UPLOAD_ERR_OK) { flash('Bitte eine Paket-Datei auswählen (oder sie ist größer, als PHP erlaubt).', true); redirect('tab=updates'); }
        [$ok, $m] = add_platform_release($f['tmp_name'], (string)$f['name'], $pl, trim((string)($_POST['version'] ?? '')), (string)($_POST['notes'] ?? ''));
        flash($m, !$ok); redirect('tab=updates');
    }
    if ($a === 'publish-stable' || $a === 'publish-beta' || $a === 'delete-release') {
        $ver = (string)($_POST['version'] ?? ''); $rels = releases();
        $idx = array_search($ver, array_column($rels, 'version'), true);
        if ($idx === false) { flash('Version nicht gefunden.', true); redirect('tab=updates'); }
        if ($a !== 'delete-release') {
            $ch = $a === 'publish-beta' ? 'beta' : 'stable';
            $rels[$idx]['channel'] = $ch === 'stable' ? 'stable' : $rels[$idx]['channel'];
            save_releases($rels); publish($rels[$idx], $ch);
            flash("Version $ver ist jetzt die aktuelle im Kanal „" . CORENOOK_CHANNELS[$ch] . "“.");
        } else {
            foreach (array_keys(CORENOOK_CHANNELS) as $ch) { $cur = latest($ch); if ($cur && $cur['version'] === $ver) { flash('Diese Version ist im Kanal „' . CORENOOK_CHANNELS[$ch] . '“ veröffentlicht und kann nicht gelöscht werden. Veröffentliche dort zuerst eine andere.', true); redirect('tab=updates'); } }
            @unlink(CORENOOK_FILES_DIR . '/' . basename($rels[$idx]['file']));
            array_splice($rels, $idx, 1); save_releases($rels); flash("Version $ver wurde gelöscht.");
        }
        redirect('tab=updates');
    }
    if ($a === 'beta-off') { @unlink(channel_file('beta')); flash('Beta-Kanal geleert – Beta-Nutzer bekommen jetzt wieder die stabile Version.'); redirect('tab=updates'); }
    if ($a === 'deploy-key') {
        $key = 'cnk_' . bin2hex(random_bytes(24));
        corenook_write(corenook_data() . '/deploy.hash', hash('sha256', $key));
        $_SESSION['newkey'] = $key; redirect('tab=settings');
    }
    if ($a === 'deploy-off') { @unlink(corenook_data() . '/deploy.hash'); flash('Deploy-Schlüssel gelöscht – automatisches Hochladen ist aus.'); redirect('tab=settings'); }
    if ($a === 'fb-delete' || $a === 'fb-unread') {
        $d = fb_dir((string)($_POST['id'] ?? ''));
        if ($d && is_dir($d)) {
            if ($a === 'fb-delete') { foreach (glob("$d/*") ?: [] as $x) @unlink($x); @rmdir($d); flash('Feedback gelöscht.'); redirect('tab=feedback'); }
            $m = json_decode((string)file_get_contents("$d/meta.json"), true); $m['read'] = false; corenook_write("$d/meta.json", json_encode($m, JSON_PRETTY_PRINT | JSON_UNESCAPED_UNICODE | JSON_UNESCAPED_SLASHES));
            redirect('tab=feedback');
        }
        redirect('tab=feedback');
    }
    if ($a === 'bench-delete') {
        $bid = (string)($_POST['id'] ?? '');
        $ok = preg_match('/^[0-9a-f]{10}$/', $bid) && bench_update(function (array $l) use ($bid) { $n = count($l); $l = array_values(array_filter($l, fn($e) => ($e['id'] ?? '') !== $bid)); return [$l, $n !== count($l)]; });
        flash($ok ? 'Ergebnis gelöscht.' : 'Ergebnis nicht gefunden.', !$ok); redirect('tab=bench');
    }
    if ($a === 'bench-clearname') {
        $bid = (string)($_POST['id'] ?? '');
        $ok = preg_match('/^[0-9a-f]{10}$/', $bid) && bench_update(function (array $l) use ($bid) { $c = false; foreach ($l as &$e) if (($e['id'] ?? '') === $bid) { $e['name'] = ''; $c = true; } return [$l, $c]; });
        flash($ok ? 'Name entfernt – das Ergebnis steht jetzt als „Anonym“ in der Rangliste.' : 'Ergebnis nicht gefunden.', !$ok); redirect('tab=bench');
    }
    if ($a === 'site-save') {
        $s = site_settings();
        foreach (['name' => 120, 'street' => 120, 'zip_city' => 120, 'country' => 60, 'email' => 160, 'phone' => 60, 'vat_id' => 40, 'responsible' => 200, 'authority' => 300] as $k => $max)
            $s[$k] = mb_substr(trim((string)($_POST[$k] ?? '')), 0, $max);
        foreach (['imprint_extra', 'privacy_extra', 'terms_extra'] as $k) $s[$k] = mb_substr(trim(str_replace("\r", '', (string)($_POST[$k] ?? ''))), 0, 8000);
        $s['cloudflare'] = !empty($_POST['cloudflare']);
        if ($s['email'] !== '' && !filter_var($s['email'], FILTER_VALIDATE_EMAIL)) { flash('Die E-Mail-Adresse sieht nicht richtig aus.', true); redirect('tab=settings#legal'); }
        if (save_site_settings($s)) flash('Rechtliche Angaben gespeichert. Impressum, Datenschutzerklärung und Nutzungsbedingungen sind aktualisiert.');
        else flash('Speichern fehlgeschlagen – ist der Ordner data/ beschreibbar?', true);
        redirect('tab=settings#legal');
    }
    if ($a === 'password') {
        $old = (string)($_POST['old'] ?? ''); $p1 = (string)($_POST['pw1'] ?? ''); $p2 = (string)($_POST['pw2'] ?? '');
        if (!password_verify($old, trim((string)file_get_contents($hashFile)))) flash('Das bisherige Passwort stimmt nicht.', true);
        elseif (mb_strlen($p1) < 10 || $p1 !== $p2) flash('Neues Passwort: mindestens 10 Zeichen und zweimal gleich eingeben.', true);
        else { corenook_write($hashFile, password_hash($p1, PASSWORD_DEFAULT)); flash('Passwort geändert.'); }
        redirect('tab=settings');
    }
    redirect();
}

// ---- Seite ----
$tab = (string)($_GET['tab'] ?? (isset($_GET['fb']) ? 'feedback' : 'updates'));
$fbAll = feedback_list();
$unread = count(array_filter($fbAll, fn($m) => empty($m['read'])));
if (!empty($_SESSION['flash'])) { [$m, $e] = $_SESSION['flash']; unset($_SESSION['flash']); if ($e) $err = $m; else $msg = $m; }

page_head('Verwaltung');
?>
<header class="top">
  <div class="brand"><img src="corenook.png" alt=""> Corenook-Verwaltung</div>
  <nav>
    <a href="?tab=updates" class="<?= $tab === 'updates' ? 'on' : '' ?>">Updates</a>
    <a href="?tab=stats" class="<?= $tab === 'stats' ? 'on' : '' ?>">Statistik</a>
    <a href="?tab=bench" class="<?= $tab === 'bench' ? 'on' : '' ?>">Benchmarks</a>
    <a href="?tab=feedback" class="<?= $tab === 'feedback' ? 'on' : '' ?>">Feedback<?php if ($unread): ?> <span class="pill"><?= $unread ?></span><?php endif; ?></a>
    <a href="?tab=server" class="<?= $tab === 'server' ? 'on' : '' ?>">Server</a>
    <a href="?tab=settings" class="<?= $tab === 'settings' ? 'on' : '' ?>">Einstellungen</a>
    <a href="?logout=1" class="muted">Abmelden</a>
  </nav>
</header>
<main>
<?php if ($tab !== 'settings' && site_missing(site_settings())): ?><div class="alert err">Impressum unvollständig – bitte unter <a href="?tab=settings#legal">Einstellungen → Rechtliches &amp; Kontakt</a> deine Kontaktdaten eintragen.</div><?php endif; ?>
<?php if ($msg): ?><div class="alert ok"><?= corenook_h($msg) ?></div><?php endif; ?>
<?php if ($err): ?><div class="alert err"><?= corenook_h($err) ?></div><?php endif; ?>

<?php if ($tab === 'updates'):
    $cur = latest('stable'); $beta = latest('beta'); $rels = releases();
    $newest = $rels[0]['version'] ?? ($cur['version'] ?? '1.0.0'); ?>
  <section class="card">
    <h2>Aktuell veröffentlicht</h2>
    <div class="chan">
    <?php foreach (['stable' => $cur, 'beta' => $beta] as $ch => $l): ?>
      <div class="chanbox">
        <span class="pill <?= $ch === 'beta' ? 'beta' : 'ok' ?>"><?= CORENOOK_CHANNELS[$ch] ?></span>
        <?php if ($l): ?>
          <div class="kpis">
            <div><span>Version</span><b><?= corenook_h($l['version']) ?></b></div>
            <div><span>Datum</span><b><?= corenook_h(date('d.m.Y', strtotime((string)$l['date']))) ?></b></div>
            <div><span>Größe</span><b><?= number_format(((int)$l['size']) / 1048576, 1, ',', '.') ?> MB</b></div>
          </div>
          <?php if ($ch === 'beta'): ?>
          <form method="post"><input type="hidden" name="csrf" value="<?= csrf() ?>"><button class="btn small" name="action" value="beta-off" onclick="return confirm('Beta-Kanal leeren?')">Beta beenden</button></form>
          <?php endif; ?>
        <?php else: ?>
          <p class="muted"><?= $ch === 'beta' ? 'Keine Beta – Beta-Nutzer bekommen die stabile Version.' : 'Noch keine Version veröffentlicht. Lade unten dein erstes Setup hoch.' ?></p>
        <?php endif; ?>
      </div>
    <?php endforeach; ?>
    </div>
    <p class="muted small">Corenook fragt <code><?= corenook_h(corenook_base_url()) ?>/check.php</code> ab. Wer in Corenook unter Einstellungen → Updates den Kanal „Beta“ wählt, bekommt die neuere von Beta und Stabil.</p>
  </section>

  <?php $sy = is_file(corenook_data() . '/sync.json') ? (json_decode((string)file_get_contents(corenook_data() . '/sync.json'), true) ?: []) : []; ?>
  <section class="card">
    <h2>Automatisch von GitHub <span class="muted small">Server-Dateien und neue Versionen</span></h2>
    <p class="muted">Der Server holt sich neue Server-Dateien und das neueste GitHub-Release selbst – Hochladen ist dann nicht mehr nötig.
      Letzter Abgleich: <b><?= !empty($sy['last']) ? corenook_h(date('d.m.Y H:i', strtotime((string)$sy['last']))) . (empty($sy['ok']) ? ' ⚠️' : ' ✅') : 'noch nie' ?></b><?= !empty($sy['commit']) ? ' · Stand <code>' . corenook_h(substr((string)$sy['commit'], 0, 7)) . '</code>' : '' ?></p>
    <?php if (empty($sy['last']) || strtotime((string)$sy['last']) < time() - 3600): ?><p class="muted small">Für den automatischen Abgleich alle 10 Minuten einmal auf dem Server ausführen (siehe README):<br><code>echo '*/10 * * * * www-data php <?= corenook_h(__DIR__) ?>/sync.php -q' > /etc/cron.d/corenook  (als root)</code></p><?php endif; ?>
    <form method="post" class="row"><input type="hidden" name="csrf" value="<?= csrf() ?>"><button class="btn small" name="action" value="sync">Jetzt von GitHub holen</button></form>
    <?php if (!empty($sy['log'])): ?><table><?php foreach (array_slice($sy['log'], 0, 5) as $l): ?><tr><td class="muted small" style="white-space:nowrap"><?= corenook_h(date('d.m. H:i', strtotime((string)$l['t']))) ?></td><td class="small"><?= corenook_h((string)$l['m']) ?></td></tr><?php endforeach; ?></table><?php endif; ?>
  </section>
  <section class="card">
    <h2>Neue Version hochladen</h2>
    <form method="post" enctype="multipart/form-data" class="grid">
      <input type="hidden" name="csrf" value="<?= csrf() ?>"><input type="hidden" name="action" value="upload">
      <label>Versionsnummer <span class="muted small">(optional – wird aus der Datei gelesen)</span><input name="version" pattern="\d+\.\d+(\.\d+)?" placeholder="automatisch"></label>
      <label>Setup-Datei (Corenook-Setup-x.y.z.exe aus dist/)<input type="file" name="setup" accept=".exe" required></label>
      <label>Kanal<select name="channel"><option value="stable">Stabil – für alle</option><option value="beta">Beta – nur für Tester</option></select></label>
      <label class="check" style="margin-top:28px"><input type="checkbox" name="publish" value="1" checked> Sofort veröffentlichen</label>
      <label class="wide">Was ist neu? <span class="muted">(eine Zeile pro Punkt – Corenook zeigt das vor dem Update und nach dem Neustart)</span>
        <textarea name="notes" rows="6" placeholder="- Neue Funktion …&#10;- Fehler behoben …"></textarea></label>
      <div class="wide"><button class="btn primary">Hochladen</button> <span class="muted small">Max. <?= CORENOOK_MAX_SETUP_MB ?> MB · PHP erlaubt <?= corenook_h(ini_get('upload_max_filesize')) ?></span></div>
    </form>
  </section>

  <section class="card">
    <h2>macOS, Linux und Windows ohne Installation</h2>
    <p class="muted">Eigene Pakete ohne Setup. Corenook auf dem Mac bzw. unter Linux fragt mit <code>check.php?platform=…</code> nach Updates und öffnet dann die Download-Seite.</p>
    <table>
      <tr><th>Plattform</th><th>Version</th><th>Datum</th><th>Größe</th></tr>
      <?php foreach (CORENOOK_PLATFORMS as $pk => $pn): $pl = platform_latest($pk); ?>
      <tr><td><b><?= corenook_h($pn) ?></b></td><td><?= $pl ? corenook_h($pl['version']) : '<span class="muted">noch keine</span>' ?></td>
        <td><?= $pl ? corenook_h(date('d.m.Y', strtotime($pl['date']))) : '' ?></td><td><?= $pl ? number_format($pl['size'] / 1048576, 1, ',', '.') . ' MB' : '' ?></td></tr>
      <?php endforeach; ?>
    </table>
    <form method="post" enctype="multipart/form-data" class="grid" style="margin-top:14px">
      <input type="hidden" name="csrf" value="<?= csrf() ?>"><input type="hidden" name="action" value="upload-platform">
      <label>Plattform<select name="platform"><option value="mac">macOS (Corenook-x.y.z-macOS.zip)</option><option value="linux">Linux (Corenook-x.y.z-Linux.tar.gz)</option><option value="portable">Windows ohne Installation (Corenook-x.y.z-Windows-Portable.zip)</option></select></label>
      <label>Paket aus dist/<input type="file" name="package" accept=".zip,.gz,.tar.gz" required></label>
      <label>Versionsnummer <span class="muted small">(optional – aus dem Dateinamen)</span><input name="version" pattern="\d+\.\d+(\.\d+)?" placeholder="automatisch"></label>
      <label class="wide">Was ist neu? <span class="muted">(optional)</span><textarea name="notes" rows="3"></textarea></label>
      <div class="wide"><button class="btn primary">Hochladen und veröffentlichen</button></div>
    </form>
  </section>

  <section class="card">
    <h2>Alle Versionen</h2>
    <?php if (!$rels): ?><p class="muted">Noch keine.</p><?php else: ?>
    <table>
      <tr><th>Version</th><th>Datum</th><th>Größe</th><th>Änderungen</th><th></th></tr>
      <?php foreach ($rels as $r): $isS = $cur && $cur['version'] === $r['version']; $isB = $beta && $beta['version'] === $r['version']; ?>
      <tr>
        <td><b><?= corenook_h($r['version']) ?></b><br>
          <?php if ($isS): ?><span class="pill ok">aktuell stabil</span> <?php endif; ?><?php if ($isB): ?><span class="pill beta">aktuell Beta</span><?php endif; ?>
          <?php if (!$isS && !$isB): ?><span class="muted small"><?= CORENOOK_CHANNELS[$r['channel']] ?? 'Stabil' ?></span><?php endif; ?></td>
        <td><?= corenook_h(date('d.m.Y', strtotime($r['date']))) ?></td>
        <td><?= number_format($r['size'] / 1048576, 1, ',', '.') ?> MB</td>
        <td class="notes"><?= nl2br(corenook_h($r['notes'])) ?></td>
        <td class="actions">
          <a class="btn small" href="files/<?= rawurlencode($r['file']) ?>">Download</a>
          <form method="post"><input type="hidden" name="csrf" value="<?= csrf() ?>"><input type="hidden" name="version" value="<?= corenook_h($r['version']) ?>">
            <?php if (!$isS): ?><button class="btn small" name="action" value="publish-stable"><?= $isB ? 'Für alle freigeben' : 'Als stabil veröffentlichen' ?></button><?php endif; ?>
            <?php if (!$isB && !$isS): ?><button class="btn small" name="action" value="publish-beta">Als Beta</button><?php endif; ?>
            <?php if (!$isS && !$isB): ?><button class="btn small danger" name="action" value="delete-release" onclick="return confirm('Version <?= corenook_h($r['version']) ?> löschen?')">Löschen</button><?php endif; ?>
          </form>
        </td>
      </tr>
      <?php endforeach; ?>
    </table>
    <?php endif; ?>
  </section>

<?php elseif ($tab === 'stats'):
    $days = stats_days(30);
    $ids7 = []; $ids30 = []; $today = date('Y-m-d'); $checksToday = $days[$today]['checks'] ?? 0;
    $i = 0; foreach ($days as $day => $d) { $i++; foreach (($d['ids'] ?? []) as $h => $v) { $ids30[$h] = $v; if ($i > 23) $ids7[$h] = $v; } }
    $activeToday = count($days[$today]['ids'] ?? []);
    $dl30 = array_sum(array_map(fn($d) => (int)($d['downloads'] ?? 0), $days));
    $dl7 = array_sum(array_map(fn($d) => (int)($d['downloads'] ?? 0), array_slice($days, -7)));
    $dlToday = (int)($days[$today]['downloads'] ?? 0);
    $dlInfo = downloads_info();
    $dlVers = array_filter(array_map('intval', (array)$dlInfo['versions']), fn($n) => $n > 0);
    uksort($dlVers, fn($a, $b) => version_compare((string)$b, (string)$a));
    $maxDl = max(1, ...array_map(fn($d) => (int)($d['downloads'] ?? 0), array_values($days)));
    $group = function (array $ids, int $k, ?callable $fmt = null) { $o = []; foreach ($ids as $v) { $key = $fmt ? $fmt((string)($v[$k] ?? '')) : (string)($v[$k] ?? ''); if ($key === '') $key = 'Unbekannt'; $o[$key] = ($o[$key] ?? 0) + 1; } arsort($o); return $o; };
    $versions = $group($ids7, 0); uksort($versions, fn($a, $b) => version_compare($b, $a));
    $channels = $group($ids7, 1, fn($c) => CORENOOK_CHANNELS[$c] ?? 'Stabil');
    $oses = $group($ids7, 2, 'os_name');
    $maxDay = max(1, ...array_map(fn($d) => count($d['ids'] ?? []), array_values($days)));
    $fbAllCats = []; foreach ($fbAll as $x) $fbAllCats[$x['category']] = ($fbAllCats[$x['category']] ?? 0) + 1;
    $bars = function (array $rows, int $total) { if (!$rows) { echo '<p class="muted">Noch keine Daten.</p>'; return; }
        foreach ($rows as $k => $n) { $p = $total ? round($n * 100 / $total) : 0;
            echo '<div class="hbar"><span class="l">' . corenook_h((string)$k) . '</span><span class="t"><i style="width:' . max(2, $p) . '%"></i></span><span class="n">' . $n . ' · ' . $p . ' %</span></div>'; } }; ?>
  <section class="card">
    <h2>Statistik <span class="muted small">anonym – nur zufällige Installations-IDs, keine IP-Adressen</span></h2>
    <div class="kpis">
      <div><span>Aktiv heute</span><b><?= $activeToday ?></b></div>
      <div><span>Aktiv 7 Tage</span><b><?= count($ids7) ?></b></div>
      <div><span>Aktiv 30 Tage</span><b><?= count($ids30) ?></b></div>
      <div><span>Update-Prüfungen heute</span><b><?= $checksToday ?></b></div>
    </div>
  </section>
  <section class="card">
    <h2>Downloads <span class="muted small">Klicks auf „Setup herunterladen“ auf der Webseite<?= $dlInfo['since'] ? ' · gezählt seit ' . corenook_h(date('d.m.Y', strtotime((string)$dlInfo['since']))) : '' ?></span></h2>
    <div class="kpis">
      <div><span>Insgesamt</span><b><?= number_format((int)$dlInfo['total'], 0, ',', '.') ?></b></div>
      <div><span>Heute</span><b><?= $dlToday ?></b></div>
      <div><span>7 Tage</span><b><?= $dl7 ?></b></div>
      <div><span>30 Tage</span><b><?= $dl30 ?></b></div>
      <?php if (!empty($dlInfo['last'])): ?><div><span>Letzter Download</span><b class="small-b"><?= corenook_h(date('d.m.Y H:i', strtotime((string)$dlInfo['last']))) ?></b></div><?php endif; ?>
    </div>
    <div class="days dl">
      <?php foreach ($days as $day => $d): $n = (int)($d['downloads'] ?? 0); ?>
        <div class="day" title="<?= corenook_h(date('d.m.', strtotime($day))) ?>: <?= $n ?> Downloads"><i style="height:<?= $n ? max(2, round($n * 100 / $maxDl)) : 1 ?>%"></i><span><?= date('j', strtotime($day)) ?></span></div>
      <?php endforeach; ?>
    </div>
    <h3 class="sub">Nach Version</h3>
    <?php $bars($dlVers, array_sum($dlVers)); ?>
  </section>
  <section class="card">
    <h2>Aktive Installationen pro Tag <span class="muted small">letzte 30 Tage</span></h2>
    <div class="days">
      <?php foreach ($days as $day => $d): $n = count($d['ids'] ?? []); ?>
        <div class="day" title="<?= corenook_h(date('d.m.', strtotime($day))) ?>: <?= $n ?> aktiv, <?= (int)($d['checks'] ?? 0) ?> Prüfungen"><i style="height:<?= max(1, round($n * 100 / $maxDay)) ?>%"></i><span><?= date('j', strtotime($day)) ?></span></div>
      <?php endforeach; ?>
    </div>
  </section>
  <div class="two">
    <section class="card"><h2>Versionen in Benutzung <span class="muted small">7 Tage</span></h2><?php $bars($versions, count($ids7)); ?></section>
    <section class="card"><h2>Windows <span class="muted small">7 Tage</span></h2><?php $bars($oses, count($ids7)); ?></section>
  </div>
  <div class="two">
    <section class="card"><h2>Update-Kanal <span class="muted small">7 Tage</span></h2><?php $bars($channels, count($ids7)); ?></section>
    <section class="card"><h2>Feedback <span class="muted small">insgesamt</span></h2><?php arsort($fbAllCats); $bars($fbAllCats, count($fbAll)); ?></section>
  </div>

<?php elseif ($tab === 'server'): ?>
  <section class="card">
    <h2>Server live <span class="muted small" id="sysScope">wird gemessen …</span></h2>
    <p class="muted small">Aktualisiert sich alle 2 Sekunden, solange diese Seite offen ist. Gemessen wird der Container, in dem die Webseite läuft – falls er keine eigenen Grenzen hat, der ganze Server.</p>
    <div class="sysgrid">
      <div class="sysbox" id="g-cpu"><div class="h"><span>Prozessor</span><em></em></div><b>–</b><div class="sub"></div><div class="mbar"><i></i></div><svg viewBox="0 0 300 60" preserveAspectRatio="none"><path class="area"/><path class="line"/></svg><div class="cap">letzte 2 Minuten</div></div>
      <div class="sysbox" id="g-mem"><div class="h"><span>Arbeitsspeicher</span><em></em></div><b>–</b><div class="sub"></div><div class="mbar"><i></i></div><svg viewBox="0 0 300 60" preserveAspectRatio="none"><path class="area"/><path class="line"/></svg><div class="cap">letzte 2 Minuten</div></div>
      <div class="sysbox" id="g-disk"><div class="h"><span>Festplatte</span><em></em></div><b>–</b><div class="sub"></div><div class="mbar"><i></i></div><svg viewBox="0 0 300 60" preserveAspectRatio="none"><path class="area"/><path class="line"/></svg><div class="cap">letzte 2 Minuten</div></div>
    </div>
    <div class="kpis sysinfo"><div><span>Last (1 / 5 / 15 Min.)</span><b id="i-load">–</b></div><div><span>Läuft seit</span><b id="i-up">–</b></div><div><span>Corenook-Daten</span><b id="i-data">–</b></div><div><span>PHP</span><b id="i-php">–</b></div></div>
    <p class="muted small" id="sysErr"></p>
  </section>
  <script>
  (function(){
    var hist={cpu:[],mem:[],disk:[]}, N=60, timer=null, busy=false;
    function size(b){if(b>=1e12)return (b/1e12).toFixed(2).replace('.',',')+' TB';if(b>=1e9)return (b/1e9).toFixed(1).replace('.',',')+' GB';if(b>=1e6)return Math.round(b/1e6)+' MB';return Math.round(b/1e3)+' KB';}
    function dur(s){var d=Math.floor(s/86400),h=Math.floor(s%86400/3600),m=Math.floor(s%3600/60);return d>0?d+' T. '+h+' Std.':h>0?h+' Std. '+m+' Min.':m+' Min.';}
    function draw(id,pct,big,sub){
      var el=document.getElementById(id), h=hist[id.slice(2)];
      h.push(pct==null?0:pct); if(h.length>N)h.shift();
      el.querySelector('b').textContent=big; el.querySelector('.sub').textContent=sub;
      el.querySelector('.mbar i').style.width=(pct||0)+'%';
      var st=pct>=90?['krit','sehr hoch']:pct>=75?['warn','hoch']:['ok','normal'];
      el.className='sysbox '+st[0]; el.querySelector('em').textContent=pct==null?'':st[1];
      var w=300/(N-1), pts=h.map(function(v,i){return [(N-h.length+i)*w, 58-v/100*56];});
      var line=pts.map(function(p,i){return (i?'L':'M')+p[0].toFixed(1)+' '+p[1].toFixed(1);}).join(' ');
      el.querySelector('.line').setAttribute('d',line);
      el.querySelector('.area').setAttribute('d',pts.length?line+' L'+pts[pts.length-1][0].toFixed(1)+' 60 L'+pts[0][0].toFixed(1)+' 60 Z':'');
    }
    function tick(){
      if(busy||document.hidden)return; busy=true;
      fetch('?sys=1',{credentials:'same-origin',cache:'no-store'}).then(function(r){if(!r.ok)throw new Error(r.status);return r.json();}).then(function(d){
        document.getElementById('sysErr').textContent='';
        document.getElementById('sysScope').textContent=d.host+' · Stand '+d.time;
        draw('g-cpu',d.cpu,d.cpu==null?'nicht lesbar':d.cpu.toFixed(1).replace('.',',')+' %',(d.cores%1?d.cores.toFixed(1).replace('.',','):d.cores)+' Kerne · '+d.cpuScope);
        var mp=d.memTotal>0?d.mem/d.memTotal*100:null;
        draw('g-mem',mp,mp==null?'nicht lesbar':Math.round(mp)+' %',size(d.mem)+' von '+size(d.memTotal)+' · '+d.memScope);
        var dp=d.diskTotal>0?d.disk/d.diskTotal*100:null;
        draw('g-disk',dp,dp==null?'nicht lesbar':Math.round(dp)+' %',size(d.disk)+' von '+size(d.diskTotal)+' belegt · '+size(d.diskTotal-d.disk)+' frei');
        document.getElementById('i-load').textContent=d.load.map(function(x){return x.toFixed(2).replace('.',',');}).join(' / ');
        document.getElementById('i-up').textContent=d.uptime>0?dur(d.uptime):'–';
        document.getElementById('i-data').textContent=size(d.data);
        document.getElementById('i-php').textContent=d.php;
      }).catch(function(e){document.getElementById('sysErr').textContent='Verbindung unterbrochen ('+e.message+') – neuer Versuch in 2 Sekunden.';}).then(function(){busy=false;});
    }
    tick(); timer=setInterval(tick,2000);
    document.addEventListener('visibilitychange',function(){if(!document.hidden)tick();});
  })();
  </script>

<?php elseif ($tab === 'bench'):
    $bl = bench_list(); usort($bl, fn($a, $b) => strcmp($b['time'], $a['time']));
    $bq = trim((string)($_GET['q'] ?? ''));
    if ($bq !== '') $bl = array_values(array_filter($bl, fn($e) => mb_stripos($e['name'] . ' ' . $e['cpu'] . ' ' . $e['gpu'], $bq) !== false));
    $bAll = bench_list(); $bNamed = count(array_filter($bAll, fn($e) => $e['name'] !== ''));
    $b7 = count(array_filter($bAll, fn($e) => strtotime($e['time']) > time() - 7 * 86400)); ?>
  <section class="card">
    <h2>Benchmark-Ergebnisse <span class="muted small">öffentlich unter <a href="benchmarks.php" target="_blank">benchmarks.php</a></span></h2>
    <div class="kpis"><div><span>Insgesamt</span><b><?= count($bAll) ?></b></div><div><span>Letzte 7 Tage</span><b><?= $b7 ?></b></div><div><span>Mit Namen</span><b><?= $bNamed ?></b></div></div>
    <form method="get" class="row"><input type="hidden" name="tab" value="bench"><input name="q" value="<?= corenook_h($bq) ?>" placeholder="Name, Prozessor oder Grafikkarte suchen" style="flex:1"><button class="btn">Suchen</button></form>
    <p class="muted small">Unpassende Namen kannst du entfernen (das Ergebnis bleibt anonym stehen) oder den ganzen Eintrag löschen.</p>
    <?php if (!$bl): ?><p class="muted">Noch keine Ergebnisse.</p><?php endif; ?>
    <?php foreach (array_slice($bl, 0, 300) as $e): ?>
      <div class="fbrow">
        <span class="t"><b><?= $e['name'] !== '' ? corenook_h($e['name']) : '<span class="muted">Anonym</span>' ?></b>
          <span class="muted"><?= corenook_h($e['cpu']) ?><?= $e['gpu'] !== '' ? ' · ' . corenook_h($e['gpu']) : '' ?><?= $e['ram'] ? ' · ' . (int)$e['ram'] . ' GB' : '' ?> · <?= corenook_h($e['os']) ?> · Corenook <?= corenook_h($e['version']) ?></span>
          <span class="muted"><?php $parts = []; foreach (BENCH_KINDS as $k => $d) if (isset($e['scores'][$k])) $parts[] = $d['short'] . ' ' . bench_fmt((float)$e['scores'][$k], $k); echo corenook_h(implode(' · ', $parts)); ?></span></span>
        <span class="meta muted small"><?= corenook_h(date('d.m. H:i', strtotime($e['time']))) ?></span>
        <form method="post" class="row" style="margin:0"><input type="hidden" name="csrf" value="<?= csrf() ?>"><input type="hidden" name="id" value="<?= corenook_h($e['id']) ?>">
          <a class="btn small" href="benchmarks.php?id=<?= rawurlencode($e['id']) ?>" target="_blank">Ansehen</a>
          <?php if ($e['name'] !== ''): ?><button class="btn small" name="action" value="bench-clearname">Name entfernen</button><?php endif; ?>
          <button class="btn small danger" name="action" value="bench-delete" onclick="return confirm('Dieses Ergebnis löschen?')">Löschen</button></form>
      </div>
    <?php endforeach; ?>
  </section>

<?php elseif ($tab === 'feedback'):
    $open = isset($_GET['fb']) ? fb_dir((string)$_GET['fb']) : null;
    $cat = (string)($_GET['cat'] ?? '');
    if ($open && is_file("$open/meta.json")):
        $m = json_decode((string)file_get_contents("$open/meta.json"), true);
        if (empty($m['read'])) { $m['read'] = true; corenook_write("$open/meta.json", json_encode($m, JSON_PRETTY_PRINT | JSON_UNESCAPED_UNICODE | JSON_UNESCAPED_SLASHES)); } ?>
    <p><a href="?tab=feedback">‹ Zurück zur Liste</a></p>
    <section class="card">
      <div class="fbhead"><span class="pill cat-<?= corenook_h(strtolower($m['category'])) ?>"><?= corenook_h($m['category']) ?></span>
        <h2><?= corenook_h($m['subject'] ?: '(ohne Betreff)') ?></h2></div>
      <p class="muted small"><?= corenook_h(date('d.m.Y H:i', strtotime($m['time']))) ?> · Corenook <?= corenook_h($m['version'] ?: '?') ?>
        <?php if (!empty($m['name'])): ?> · <b><?= corenook_h($m['name']) ?></b><?php endif; ?>
        <?php if ($m['email']): ?> · <a href="mailto:<?= corenook_h($m['email']) ?>?subject=<?= rawurlencode('Re: ' . ($m['subject'] ?: 'Dein Corenook-Feedback')) ?>"><?= corenook_h($m['email']) ?></a><?php endif; ?></p>
      <div class="message"><?= nl2br(corenook_h($m['message'])) ?></div>
      <?php if ($m['images']): ?><div class="shots"><?php foreach ($m['images'] as $im): $u = '?fb=' . rawurlencode($m['id']) . '&img=' . rawurlencode($im['file']); ?>
        <a href="<?= corenook_h($u) ?>" target="_blank" rel="noopener"><img src="<?= corenook_h($u) ?>" alt="Bild"></a><?php endforeach; ?></div><?php endif; ?>
      <?php if ($m['system']): ?><details><summary>Systeminfos</summary><pre><?= corenook_h($m['system']) ?></pre></details><?php endif; ?>
      <form method="post" class="row"><input type="hidden" name="csrf" value="<?= csrf() ?>"><input type="hidden" name="id" value="<?= corenook_h($m['id']) ?>">
        <button class="btn small" name="action" value="fb-unread">Als ungelesen markieren</button>
        <button class="btn small danger" name="action" value="fb-delete" onclick="return confirm('Dieses Feedback löschen?')">Löschen</button></form>
    </section>
  <?php else:
      $list = $cat !== '' ? array_values(array_filter($fbAll, fn($x) => $x['category'] === $cat)) : $fbAll; ?>
    <section class="card">
      <h2>Feedback <span class="muted small"><?= count($fbAll) ?> insgesamt · <?= $unread ?> neu</span></h2>
      <div class="chips"><a href="?tab=feedback" class="<?= $cat === '' ? 'on' : '' ?>">Alle</a><?php foreach (['Idee', 'Fehler', 'Lob', 'Frage', 'Absturz'] as $c): ?><a href="?tab=feedback&amp;cat=<?= rawurlencode($c) ?>" class="<?= $cat === $c ? 'on' : '' ?>"><?= $c ?></a><?php endforeach; ?></div>
      <?php if (!$list): ?><p class="muted">Noch kein Feedback.</p><?php endif; ?>
      <?php foreach ($list as $x): ?>
        <a class="fbrow <?= empty($x['read']) ? 'unread' : '' ?>" href="?tab=feedback&amp;fb=<?= rawurlencode($x['id']) ?>">
          <span class="pill cat-<?= corenook_h(strtolower($x['category'])) ?>"><?= corenook_h($x['category']) ?></span>
          <span class="t"><b><?= corenook_h($x['subject'] ?: '(ohne Betreff)') ?></b><span class="muted"><?= corenook_h(mb_substr($x['message'], 0, 140)) ?></span></span>
          <span class="meta muted small"><?= !empty($x['name']) ? corenook_h($x['name']) . ' · ' : '' ?><?= count($x['images']) ? count($x['images']) . ' Bild' . (count($x['images']) > 1 ? 'er' : '') . ' · ' : '' ?><?= corenook_h(date('d.m. H:i', strtotime($x['time']))) ?></span>
        </a>
      <?php endforeach; ?>
    </section>
  <?php endif; ?>

<?php else: $site = site_settings(); $miss = site_missing($site); $v = fn($k) => corenook_h((string)$site[$k]); ?>
  <section class="card" id="legal">
    <h2>Rechtliches &amp; Kontakt</h2>
    <p class="muted">Diese Angaben erscheinen im <a href="legal.php?p=impressum" target="_blank">Impressum</a>, in der <a href="legal.php?p=datenschutz" target="_blank">Datenschutzerklärung</a> und in den <a href="legal.php?p=nutzung" target="_blank">Nutzungsbedingungen</a> der <a href="index.php" target="_blank">Download-Seite</a>.
      Die Texte sind eine sorgfältige Vorlage, ersetzen aber keine Rechtsberatung – lies sie einmal durch.</p>
    <?php if ($miss): ?><div class="alert err">Für ein gültiges Impressum fehlt noch: <?= corenook_h(implode(', ', $miss)) ?>.</div><?php endif; ?>
    <form method="post" class="grid">
      <input type="hidden" name="csrf" value="<?= csrf() ?>"><input type="hidden" name="action" value="site-save">
      <label>Name oder Firma<input name="name" value="<?= $v('name') ?>" placeholder="Max Mustermann" maxlength="120"></label>
      <label>E-Mail<input type="email" name="email" value="<?= $v('email') ?>" placeholder="kontakt@beispiel.de" maxlength="160"></label>
      <label>Straße und Hausnummer<input name="street" value="<?= $v('street') ?>" placeholder="Musterstraße 1" maxlength="120"></label>
      <label>PLZ und Ort<input name="zip_city" value="<?= $v('zip_city') ?>" placeholder="12345 Musterstadt" maxlength="120"></label>
      <label>Land<input name="country" value="<?= $v('country') ?>" maxlength="60"></label>
      <label>Telefon <span class="muted small">(optional)</span><input name="phone" value="<?= $v('phone') ?>" maxlength="60"></label>
      <label>Umsatzsteuer-ID <span class="muted small">(nur falls vorhanden)</span><input name="vat_id" value="<?= $v('vat_id') ?>" maxlength="40"></label>
      <label>Inhaltlich verantwortlich <span class="muted small">(leer = Name oben)</span><input name="responsible" value="<?= $v('responsible') ?>" maxlength="200"></label>
      <label class="wide">Zuständige Datenschutz-Aufsichtsbehörde <span class="muted small">(optional, z. B. die deines Bundeslandes)</span><input name="authority" value="<?= $v('authority') ?>" maxlength="300"></label>
      <label class="check wide"><input type="checkbox" name="cloudflare" value="1" <?= $site['cloudflare'] ? 'checked' : '' ?>> Die Seite läuft über Cloudflare (Abschnitt in der Datenschutzerklärung anzeigen)</label>
      <label class="wide">Zusätzlicher Text im Impressum <span class="muted small">(optional, Leerzeile = neuer Absatz)</span><textarea name="imprint_extra" rows="3"><?= $v('imprint_extra') ?></textarea></label>
      <label class="wide">Zusätzlicher Text in der Datenschutzerklärung <span class="muted small">(optional)</span><textarea name="privacy_extra" rows="3"><?= $v('privacy_extra') ?></textarea></label>
      <label class="wide">Zusätzliche Nutzungsbedingungen <span class="muted small">(optional)</span><textarea name="terms_extra" rows="3"><?= $v('terms_extra') ?></textarea></label>
      <div class="wide"><button class="btn primary">Speichern</button> <?php if ($site['updated']): ?><span class="muted small">Zuletzt geändert am <?= corenook_h(date('d.m.Y', strtotime($site['updated']))) ?></span><?php endif; ?></div>
    </form>
  </section>
  <section class="card">
    <h2>Passwort ändern</h2>
    <form method="post" class="grid">
      <input type="hidden" name="csrf" value="<?= csrf() ?>"><input type="hidden" name="action" value="password">
      <label class="wide">Bisheriges Passwort<input type="password" name="old" required autocomplete="current-password"></label>
      <label>Neues Passwort<input type="password" name="pw1" required minlength="10" autocomplete="new-password"></label>
      <label>Wiederholen<input type="password" name="pw2" required minlength="10" autocomplete="new-password"></label>
      <div class="wide"><button class="btn primary">Speichern</button></div>
    </form>
  </section>
  <section class="card">
    <h2>Automatisch veröffentlichen (GitHub Actions)</h2>
    <?php $newKey = $_SESSION['newkey'] ?? null; unset($_SESSION['newkey']); $hasKey = is_file(corenook_data() . '/deploy.hash'); ?>
    <?php if ($newKey): ?>
      <div class="alert ok">Neuer Deploy-Schlüssel – <b>jetzt kopieren</b>, er wird nur einmal angezeigt:<br><code style="font-size:14px"><?= corenook_h($newKey) ?></code></div>
      <p class="muted small">Trage ihn in GitHub unter <b>Settings → Secrets and variables → Actions</b> als Secret <code>CORENOOK_DEPLOY_KEY</code> ein.</p>
    <?php endif; ?>
    <p class="muted">Mit einem Deploy-Schlüssel lädt GitHub Actions neue Versionen selbst hoch (<code>api.php</code>). Status: <b><?= $hasKey ? 'eingerichtet' : 'aus' ?></b></p>
    <form method="post" class="row"><input type="hidden" name="csrf" value="<?= csrf() ?>">
      <button class="btn small" name="action" value="deploy-key"><?= $hasKey ? 'Neuen Schlüssel erzeugen (alter wird ungültig)' : 'Schlüssel erzeugen' ?></button>
      <?php if ($hasKey): ?><button class="btn small danger" name="action" value="deploy-off">Ausschalten</button><?php endif; ?></form>
  </section>
  <section class="card">
    <h2>Server-Check</h2>
    <table>
      <?php foreach (server_checks() as [$name, $ok, $hint]): ?>
      <tr><td><?= $ok ? '✅' : '⚠️' ?> <?= corenook_h($name) ?></td><td class="muted"><?= corenook_h($hint) ?></td></tr>
      <?php endforeach; ?>
    </table>
    <p class="muted small">In Corenook fest eingebaute Server-Adresse: <code>https://wintool.scobecraft.pro/corenook</code> · diese Seite gerade über: <code><?= corenook_h(corenook_base_url()) ?></code></p>
  </section>
<?php endif; ?>
</main>
<?php
page_foot();

// ================= Hilfsfunktionen =================
function next_version(string $v): string { $p = array_map('intval', explode('.', $v)) + [0, 0, 0]; $p[2] = ($p[2] ?? 0) + 1; return $p[0] . '.' . $p[1] . '.' . $p[2]; }
function bytes(string $v): int { $n = (int)$v; return match (strtolower(substr(trim($v), -1))) { 'g' => $n << 30, 'm' => $n << 20, 'k' => $n << 10, default => $n }; }
function server_checks(): array
{
    $up = bytes((string)ini_get('upload_max_filesize')); $post = bytes((string)ini_get('post_max_size'));
    return [
        ['PHP ' . PHP_VERSION, version_compare(PHP_VERSION, '8.0', '>='), 'Mindestens PHP 8.0'],
        ['HTTPS', (!empty($_SERVER['HTTPS']) && $_SERVER['HTTPS'] !== 'off') || (($_SERVER['HTTP_X_FORWARDED_PROTO'] ?? '') === 'https'),
            preg_match('/^(\d+\.\d+\.\d+\.\d+|localhost)(:\d+)?$/', (string)($_SERVER['HTTP_HOST'] ?? ''))
                ? 'Du hast den Admin über die lokale Adresse geöffnet – das ist ok. Über https://wintool.scobecraft.pro/admin steht hier ein Haken.'
                : 'Corenook lädt Updates nur verschlüsselt sicher – bitte HTTPS aktivieren'],
        ['Ordner data/ beschreibbar', is_writable(CORENOOK_DATA_DIR), 'Für Feedback und Einstellungen'],
        ['Ordner files/ beschreibbar', is_dir(CORENOOK_FILES_DIR) && is_writable(CORENOOK_FILES_DIR), 'Für hochgeladene Setups'],
        ['Upload-Grenze ' . ini_get('upload_max_filesize'), $up >= 20 << 20, 'Mindestens 20M für das Setup (siehe .user.ini)'],
        ['POST-Grenze ' . ini_get('post_max_size'), $post >= 45 << 20, 'Mindestens 45M (Feedback mit 5 Bildern)'],
        ['Erweiterung fileinfo/gd', function_exists('getimagesize'), 'Zum Prüfen der Feedback-Bilder'],
    ];
}

function page_head(string $title): void
{ ?><!doctype html>
<html lang="de"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<meta name="robots" content="noindex,nofollow"><title><?= corenook_h($title) ?> · Corenook</title>
<link rel="icon" href="corenook.png">
<style>
:root{--bg:#0B111D;--s1:#131B2C;--s2:#182236;--s3:#1F2B43;--b:#212D45;--b2:#30405F;--t:#EAF1FB;--t2:#9DACC4;--t3:#6C7B95;--a:#2B8CF0;--al:#5CC4FF;--ad:#1B6FD8;--good:#0AAC23;--crit:#DC3C3D}
@media (prefers-color-scheme:light){:root{--bg:#EEF4FB;--s1:#fff;--s2:#F4F8FD;--s3:#E5EEF9;--b:#DCE6F2;--b2:#C7D5E6;--t:#0F1B2D;--t2:#51627A;--t3:#8392A7}}
*{box-sizing:border-box}body{margin:0;background:var(--bg);color:var(--t);font:15px/1.5 "Segoe UI Variable Text","Segoe UI",Inter,system-ui,sans-serif}
a{color:var(--al);text-decoration:none}a:hover{text-decoration:underline}
.top{display:flex;align-items:center;justify-content:space-between;gap:16px;padding:14px 28px;border-bottom:1px solid var(--b);background:var(--s1);flex-wrap:wrap}
.brand{display:flex;align-items:center;gap:10px;font-weight:600;font-size:17px}.brand img{width:28px;height:28px}
nav{display:flex;gap:6px;flex-wrap:wrap}nav a{padding:7px 14px;border-radius:10px;color:var(--t2)}nav a.on{background:var(--s3);color:var(--al)}nav a:hover{text-decoration:none;background:var(--s2)}
main{max-width:1060px;margin:0 auto;padding:24px 20px 60px}
.card{background:var(--s1);border:1px solid var(--b);border-radius:18px;padding:22px 24px;margin-bottom:18px;box-shadow:0 2px 10px rgba(0,0,0,.18)}
h1{font-size:24px;margin:0 0 8px;font-weight:600}h2{font-size:18px;margin:0 0 14px;font-weight:600}
.muted{color:var(--t2)}.small{font-size:13px}code{background:var(--s3);padding:1px 6px;border-radius:6px;font-size:12.5px;word-break:break-all}
label{display:block;color:var(--t2);font-size:13.5px;margin-bottom:12px}
input:not([type=checkbox]):not([type=file]),textarea{display:block;width:100%;margin-top:6px;padding:10px 12px;background:var(--s2);color:var(--t);border:1px solid var(--b2);border-radius:10px;font:inherit}
input[type=file]{display:block;margin-top:8px;color:var(--t2)}input:focus,textarea:focus{outline:2px solid var(--a);border-color:transparent}
.check{display:flex;align-items:center;gap:8px;color:var(--t)}
.grid{display:grid;grid-template-columns:1fr 1fr;gap:4px 18px}.grid .wide{grid-column:1/-1}@media(max-width:700px){.grid{grid-template-columns:1fr}}
.btn{display:inline-block;border:1px solid var(--b2);background:var(--s2);color:var(--t);padding:9px 18px;border-radius:10px;font:inherit;cursor:pointer}
.btn:hover{background:var(--s3);text-decoration:none}.btn.primary{background:linear-gradient(135deg,var(--al),var(--a) 55%,var(--ad));border:0;color:#fff;font-weight:600}
.btn.small{padding:5px 11px;font-size:13px}.btn.danger{color:#FF8A8A;border-color:#5a2730}
.alert{padding:12px 16px;border-radius:12px;margin-bottom:16px}.alert.ok{background:rgba(10,172,35,.14);border:1px solid rgba(10,172,35,.4)}.alert.err{background:rgba(220,60,61,.14);border:1px solid rgba(220,60,61,.45)}
.login{max-width:420px;margin:10vh auto}
.kpis{display:flex;gap:28px;flex-wrap:wrap;margin-bottom:8px}.kpis span{display:block;font-size:12px;letter-spacing:.06em;text-transform:uppercase;color:var(--t3)}.kpis b{font-size:24px;font-weight:600}
table{width:100%;border-collapse:collapse}th{text-align:left;font-weight:500;color:var(--t3);font-size:12.5px;text-transform:uppercase;letter-spacing:.05em;padding:6px 8px}
td{padding:10px 8px;border-top:1px solid var(--b);vertical-align:top}td.notes{color:var(--t2);font-size:13.5px}td.actions{white-space:nowrap;text-align:right}td.actions form{display:inline}
.pill{display:inline-block;padding:1px 9px;border-radius:99px;font-size:12px;background:var(--a);color:#fff;vertical-align:1px}.pill.ok{background:rgba(10,172,35,.2);color:#5fe07a}
.cat-idee{background:rgba(43,140,240,.2);color:var(--al)}.cat-fehler{background:rgba(220,60,61,.2);color:#FF8A8A}.cat-lob{background:rgba(10,172,35,.2);color:#5fe07a}.cat-frage{background:rgba(152,135,239,.22);color:#b9acff}.cat-absturz{background:rgba(245,140,30,.22);color:#ffb366}
.chips{display:flex;gap:6px;margin-bottom:12px;flex-wrap:wrap}.chips a{padding:5px 12px;border-radius:99px;background:var(--s2);color:var(--t2);font-size:13.5px}.chips a.on{background:var(--s3);color:var(--al)}
.fbrow{display:flex;align-items:center;gap:14px;padding:12px 10px;border-top:1px solid var(--b);color:var(--t);border-radius:10px}.fbrow:hover{background:var(--s2);text-decoration:none}
.fbrow .t{flex:1;min-width:0;display:flex;flex-direction:column}.fbrow .t span{white-space:nowrap;overflow:hidden;text-overflow:ellipsis;font-size:13.5px}
.fbrow.unread b::before{content:"";display:inline-block;width:8px;height:8px;border-radius:50%;background:var(--a);margin-right:8px;vertical-align:1px}.fbrow .meta{white-space:nowrap}
.fbhead{display:flex;align-items:center;gap:12px}.fbhead h2{margin:0}
.message{white-space:normal;background:var(--s2);border-radius:12px;padding:14px 16px;margin:12px 0}
.shots{display:flex;gap:10px;flex-wrap:wrap;margin:12px 0}.shots img{max-height:180px;max-width:100%;border-radius:10px;border:1px solid var(--b2)}
pre{white-space:pre-wrap;background:var(--s2);padding:12px;border-radius:10px;font-size:13px}details{margin:10px 0}summary{cursor:pointer;color:var(--t2)}
.row{display:flex;gap:8px;margin-top:14px}
select{display:block;width:100%;margin-top:6px;padding:10px 12px;background:var(--s2);color:var(--t);border:1px solid var(--b2);border-radius:10px;font:inherit}
.pill.beta{background:rgba(152,135,239,.22);color:#b9acff}
.chan{display:grid;grid-template-columns:1fr 1fr;gap:18px}.chanbox{background:var(--s2);border-radius:14px;padding:14px 16px}.chanbox .kpis{margin:10px 0}@media(max-width:700px){.chan{grid-template-columns:1fr}}
.two{display:grid;grid-template-columns:1fr 1fr;gap:18px}.two .card{margin-bottom:18px}@media(max-width:800px){.two{grid-template-columns:1fr}}
.hbar{display:grid;grid-template-columns:120px 1fr 90px;align-items:center;gap:10px;margin:8px 0;font-size:14px}.hbar .l{overflow:hidden;text-overflow:ellipsis;white-space:nowrap}
.hbar .t{background:var(--s3);height:10px;border-radius:5px;overflow:hidden}.hbar i{display:block;height:100%;background:linear-gradient(90deg,var(--al),var(--a));border-radius:5px}.hbar .n{color:var(--t2);text-align:right;font-size:13px}
.days{display:flex;align-items:flex-end;gap:4px;height:170px;padding-top:6px}.day{flex:1;display:flex;flex-direction:column;justify-content:flex-end;height:100%;align-items:center}
.days.dl{height:110px;margin:14px 0 6px}.small-b{font-size:17px!important}h3.sub{font-size:14px;margin:16px 0 8px;color:var(--t2)}
.sysgrid{display:grid;grid-template-columns:repeat(3,1fr);gap:14px;margin:14px 0 18px}@media(max-width:900px){.sysgrid{grid-template-columns:1fr}}
.sysbox{background:var(--s2);border-radius:14px;padding:14px 16px 10px;--c:var(--a)}.sysbox.warn{--c:#F5A524}.sysbox.krit{--c:#E5484D}
.sysbox .h{display:flex;justify-content:space-between;font-size:13px;color:var(--t2)}.sysbox em{font-style:normal;font-size:12px;color:var(--c)}
.sysbox b{display:block;font-size:28px;font-weight:600;margin-top:2px}.sysbox .sub{font-size:12.5px;color:var(--t2);min-height:18px}
.mbar{height:6px;background:var(--s3);border-radius:3px;overflow:hidden;margin:8px 0 8px}.mbar i{display:block;height:100%;width:0;background:var(--c);border-radius:3px;transition:width .5s}
.sysbox svg{display:block;width:100%;height:56px}.sysbox .line{fill:none;stroke:var(--c);stroke-width:2;vector-effect:non-scaling-stroke}.sysbox .area{fill:var(--c);opacity:.14}
.sysbox .cap{font-size:11px;color:var(--t3);text-align:right}.sysinfo{margin-top:4px}.sysinfo b{font-size:18px}
.day i{display:block;width:100%;background:linear-gradient(180deg,var(--al),var(--a));border-radius:4px 4px 0 0;min-height:2px}.day span{font-size:10.5px;color:var(--t3);margin-top:4px}
</style></head><body>
<?php }
function page_foot(): void { echo "</body></html>"; }
