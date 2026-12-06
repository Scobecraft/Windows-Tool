<?php
// Holt neue Server-Dateien und neue Corenook-Versionen selbst von GitHub – ohne Hochladen.
//   Automatisch: Cron ruft  php sync.php  alle 10 Minuten auf (siehe README, „Automatisch von GitHub“).
//   Von Hand:    admin.php → Updates → „Jetzt von GitHub holen“.
// Das Repository ist öffentlich, ein Schlüssel ist nicht nötig. Nur lesend: es wird nichts zu GitHub geschickt.
// Was übernommen wird:
//   1. Dateien aus dem Ordner server/ des Branches main (außer config.php, data/, files/, latest*.json)
//   2. Das neueste GitHub-Release: Corenook-Setup-x.y.z.exe (Kanal Stabil, bei „Pre-release“ Beta)
//      und – nur stabil – die Pakete für macOS, Linux und Windows ohne Installation.
declare(strict_types=1);
require_once __DIR__ . '/lib.php';

const SYNC_REPO_DEFAULT = 'Scobecraft/Windows-Tool';
const SYNC_BRANCH = 'main';
const SYNC_ASSETS = ['mac' => 'macOS.zip', 'linux' => 'Linux.tar.gz', 'portable' => 'Windows-Portable.zip'];

function sync_repo(): string { return defined('CORENOOK_GITHUB_REPO') ? (string)constant('CORENOOK_GITHUB_REPO') : SYNC_REPO_DEFAULT; }
function sync_state_file(): string { return corenook_data() . '/sync.json'; }
function sync_state(): array
{
    $f = sync_state_file();
    $s = is_file($f) ? json_decode((string)file_get_contents($f), true) : null;
    return is_array($s) ? $s : ['commit' => '', 'blobs' => [], 'log' => []];
}

/** HTTP-GET mit User-Agent; folgt Weiterleitungen. Gibt [Statuscode, Inhalt] zurück. */
function sync_get(string $url, ?string $saveTo = null): array
{
    $hdr = ['User-Agent: Corenook-Server', 'Accept: application/vnd.github+json'];
    if (defined('CORENOOK_GITHUB_TOKEN') && constant('CORENOOK_GITHUB_TOKEN') !== '') $hdr[] = 'Authorization: Bearer ' . constant('CORENOOK_GITHUB_TOKEN');
    if (strpos($url, 'api.github.com') === false) $hdr = ['User-Agent: Corenook-Server', 'Accept: application/octet-stream'];
    if (function_exists('curl_init'))
    {
        $c = curl_init($url);
        $fh = $saveTo !== null ? fopen($saveTo, 'wb') : null;
        curl_setopt_array($c, [CURLOPT_FOLLOWLOCATION => true, CURLOPT_MAXREDIRS => 5, CURLOPT_HTTPHEADER => $hdr, CURLOPT_CONNECTTIMEOUT => 15, CURLOPT_TIMEOUT => 300, CURLOPT_FAILONERROR => false]);
        if ($fh) curl_setopt($c, CURLOPT_FILE, $fh); else curl_setopt($c, CURLOPT_RETURNTRANSFER, true);
        $body = curl_exec($c); $code = (int)curl_getinfo($c, CURLINFO_RESPONSE_CODE); $err = curl_error($c);
        curl_close($c); if ($fh) fclose($fh);
        if ($body === false) return [0, $err];
        return [$code, $fh ? '' : (string)$body];
    }
    $ctx = stream_context_create(['http' => ['header' => implode("\r\n", $hdr), 'timeout' => 300, 'ignore_errors' => true, 'follow_location' => 1, 'max_redirects' => 5]]);
    $body = @file_get_contents($url, false, $ctx);
    $code = 0;
    foreach ($http_response_header ?? [] as $h) if (preg_match('#^HTTP/\S+\s+(\d+)#', $h, $m)) $code = (int)$m[1];   // letzter Status nach Weiterleitungen
    if ($body === false) return [0, 'Verbindung fehlgeschlagen (allow_url_fopen aus? dann php-curl installieren)'];
    if ($saveTo !== null) { file_put_contents($saveTo, $body); return [$code, '']; }
    return [$code, $body];
}
function sync_json(string $url): array
{
    [$code, $body] = sync_get($url);
    if ($code !== 200) throw new RuntimeException("GitHub antwortet mit $code für $url" . ($code === 403 ? ' (Abruf-Limit erreicht – später erneut)' : ''));
    $j = json_decode($body, true);
    if (!is_array($j)) throw new RuntimeException('Ungültige Antwort von GitHub.');
    return $j;
}

/** Dateien, die der Server selbst verwaltet, werden nie überschrieben. */
function sync_skip(string $rel): bool
{
    return $rel === 'config.php' || preg_match('#^(data|files)/#', $rel) === 1 || preg_match('#^latest[^/]*\.json$#', $rel) === 1
        || strpos($rel, '..') !== false || $rel === '' || $rel[0] === '/';
}

/** 1. Server-Dateien abgleichen. Gibt eine Liste der geänderten Dateien zurück. */
function sync_code(array &$st, bool $lint): array
{
    $repo = sync_repo();
    $commit = sync_json("https://api.github.com/repos/$repo/commits/" . SYNC_BRANCH);
    $sha = (string)($commit['sha'] ?? '');
    if (!preg_match('/^[0-9a-f]{40}$/', $sha)) throw new RuntimeException('Commit nicht lesbar.');
    if ($sha === ($st['commit'] ?? '') && !empty($st['blobs'])) return [];
    $tree = sync_json("https://api.github.com/repos/$repo/git/trees/$sha?recursive=1");
    $todo = [];
    foreach ($tree['tree'] ?? [] as $e)
    {
        if (($e['type'] ?? '') !== 'blob' || strpos((string)$e['path'], 'server/') !== 0) continue;
        $rel = substr((string)$e['path'], 7);
        if (sync_skip($rel)) continue;
        $dest = __DIR__ . '/' . $rel;
        // gleiche Datei schon da? (Git-Prüfsumme vergleichen – klappt auch beim ersten Lauf)
        if (is_file($dest)) { $c = (string)file_get_contents($dest); if (sha1('blob ' . strlen($c) . "\0" . $c) === $e['sha']) { $st['blobs'][$rel] = $e['sha']; continue; } }
        $todo[$rel] = (string)$e['sha'];
    }
    // erst alles laden und prüfen, dann alles auf einmal austauschen – nie eine halb aktualisierte Seite
    $tmp = [];
    try
    {
        foreach ($todo as $rel => $blob)
        {
            [$code, $body] = sync_get("https://raw.githubusercontent.com/$repo/$sha/server/" . str_replace('%2F', '/', rawurlencode($rel)));
            if ($code !== 200) throw new RuntimeException("Datei server/$rel nicht ladbar ($code).");
            if (sha1('blob ' . strlen($body) . "\0" . $body) !== $blob) throw new RuntimeException("Prüfsumme von server/$rel stimmt nicht.");
            $dest = __DIR__ . '/' . $rel;
            if (!is_dir(dirname($dest)) && !mkdir(dirname($dest), 0755, true)) throw new RuntimeException("Ordner für $rel nicht anlegbar – Schreibrechte?");
            $t = $dest . '.sync' . bin2hex(random_bytes(4));
            if (file_put_contents($t, $body) === false) throw new RuntimeException("$rel nicht schreibbar – gehört der Ordner www-data?");
            $tmp[$rel] = $t;
            if ($lint && substr($rel, -4) === '.php')
            {
                $out = []; $rc = 1;
                @exec(escapeshellarg(PHP_BINARY) . ' -l ' . escapeshellarg($t) . ' 2>&1', $out, $rc);
                if ($rc !== 0) throw new RuntimeException("server/$rel hat einen Syntaxfehler – nichts übernommen.");
            }
        }
        foreach ($tmp as $rel => $t) { if (!rename($t, __DIR__ . '/' . $rel)) throw new RuntimeException("$rel nicht ersetzbar."); unset($tmp[$rel]); $st['blobs'][$rel] = $todo[$rel]; }
    }
    finally { foreach ($tmp as $t) @unlink($t); }
    $st['commit'] = $sha;
    return array_keys($todo);
}

/** 2. Neueste Releases übernehmen. Gibt Meldungen zurück. */
function sync_releases(): array
{
    $repo = sync_repo(); $msgs = [];
    $list = sync_json("https://api.github.com/repos/$repo/releases?per_page=15");
    $best = ['stable' => null, 'beta' => null];
    foreach ($list as $r)
    {
        if (!empty($r['draft']) || !preg_match('/^v?(\d+\.\d+(?:\.\d+)?)/', (string)($r['tag_name'] ?? ''), $m)) continue;
        $r['_v'] = $m[1]; $ch = !empty($r['prerelease']) ? 'beta' : 'stable';
        if (!$best[$ch] || version_compare($m[1], $best[$ch]['_v'], '>')) $best[$ch] = $r;
    }
    $known = array_column(releases(), 'version');
    foreach ($best as $ch => $r)
    {
        if (!$r) continue;
        $v = $r['_v'];
        $assets = [];
        foreach ($r['assets'] ?? [] as $a) $assets[(string)$a['name']] = $a;
        $notes = trim(str_replace("\r\n", "\n", (string)($r['body'] ?? '')));
        // Windows-Setup
        $setup = "Corenook-Setup-$v.exe";
        if (!in_array($v, $known, true) && isset($assets[$setup]))
        {
            $cur = latest($ch);
            if (!$cur || version_compare($v, (string)($cur['version'] ?? '0'), '>'))
                $msgs[] = sync_asset($assets[$setup], fn($tmp) => add_release($tmp, $setup, $v, $notes, $ch, 'auto', false));
        }
        if ($ch !== 'stable') continue;
        // weitere Plattformen
        foreach (SYNC_ASSETS as $p => $suffix)
        {
            $name = "Corenook-$v-$suffix";
            if (!isset($assets[$name])) continue;
            $have = platform_latest($p);
            if ($have && version_compare((string)$have['version'], $v, '>=')) continue;
            $msgs[] = sync_asset($assets[$name], fn($tmp) => add_platform_release($tmp, $name, $p, $v, $notes, false));
        }
    }
    return $msgs;
}
function sync_asset(array $a, callable $add): string
{
    $tmp = tempnam(sys_get_temp_dir(), 'cnk');
    try
    {
        [$code, $err] = sync_get((string)$a['browser_download_url'], $tmp);
        if ($code !== 200) return "{$a['name']}: Download fehlgeschlagen ($code $err)";
        if (isset($a['size']) && filesize($tmp) !== (int)$a['size']) return "{$a['name']}: unvollständig geladen";
        if (!empty($a['digest']) && preg_match('/^sha256:([0-9a-f]{64})$/', (string)$a['digest'], $m) && !hash_equals($m[1], hash_file('sha256', $tmp)))
            return "{$a['name']}: Prüfsumme stimmt nicht – nicht übernommen";
        [$ok, $msg] = $add($tmp);
        return ($ok ? '' : "{$a['name']}: ") . $msg;
    }
    finally { if (is_file($tmp)) @unlink($tmp); }
}

/** Fehlt bei einer veröffentlichten Version das Setup-ZIP (z. B. ohne php-zip hochgeladen), wird es nachgeholt. */
function sync_ensure_zip(): array
{
    if (!class_exists('ZipArchive') || !function_exists('setup_zip')) return [];
    $msgs = []; $rels = releases(); $changed = false;
    foreach (array_keys(CORENOOK_CHANNELS) as $ch)
    {
        $cur = latest($ch);
        if (!$cur || !empty($cur['zip'])) continue;
        $i = array_search($cur['version'], array_column($rels, 'version'), true);
        if ($i === false || !is_file(CORENOOK_FILES_DIR . '/' . $rels[$i]['file'])) continue;
        $zip = setup_zip(CORENOOK_FILES_DIR . '/' . $rels[$i]['file'], (string)$rels[$i]['version']);
        if ($zip === '') continue;
        $rels[$i]['zip'] = $zip; $changed = true;
        publish($rels[$i], $ch);
        $msgs[] = "ZIP für Version {$cur['version']} erstellt";
    }
    if ($changed) save_releases($rels);
    return $msgs;
}

/** Führt den Abgleich aus (mit Sperre gegen doppelte Läufe). Gibt [ok, Meldungen] zurück. */
function sync_run(bool $lint = false): array
{
    $lock = fopen(corenook_data() . '/sync.lock', 'c');
    if (!$lock || !flock($lock, LOCK_EX | LOCK_NB)) return [false, ['Ein Abgleich läuft gerade schon.']];
    $st = sync_state(); $msgs = []; $ok = true;
    try
    {
        try { $ch = sync_code($st, $lint); if ($ch) $msgs[] = 'Server-Dateien aktualisiert: ' . implode(', ', $ch); }
        catch (Throwable $e) { $ok = false; $msgs[] = 'Server-Dateien: ' . $e->getMessage(); }
        try { $msgs = array_merge($msgs, sync_releases(), sync_ensure_zip()); }
        catch (Throwable $e) { $ok = false; $msgs[] = 'Versionen: ' . $e->getMessage(); }
    }
    finally
    {
        $st['last'] = date('c'); $st['ok'] = $ok;
        if ($msgs) { array_unshift($st['log'], ['t' => date('c'), 'm' => implode(' · ', $msgs)]); $st['log'] = array_slice($st['log'], 0, 20); }
        corenook_write(sync_state_file(), json_encode($st, JSON_PRETTY_PRINT | JSON_UNESCAPED_UNICODE | JSON_UNESCAPED_SLASHES));
        flock($lock, LOCK_UN); fclose($lock);
    }
    return [$ok, $msgs];
}

// Direkt aufgerufen: nur über die Kommandozeile (Cron)
if (realpath($_SERVER['SCRIPT_FILENAME'] ?? '') === __FILE__)
{
    if (PHP_SAPI !== 'cli') { http_response_code(403); exit; }
    [$ok, $msgs] = sync_run(true);
    $quiet = in_array('-q', $argv ?? [], true);
    if (!$quiet || !$ok) echo ($msgs ? implode("\n", $msgs) : 'Alles aktuell.') . "\n";
    exit($ok ? 0 : 1);
}
