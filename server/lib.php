<?php
// Gemeinsame Funktionen für admin.php, api.php und check.php: Versionen, Kanäle, Statistik.
declare(strict_types=1);
require_once __DIR__ . '/config.php';

const CORENOOK_CHANNELS = ['stable' => 'Stabil', 'beta' => 'Beta'];

function channel_file(string $ch): string { return __DIR__ . ($ch === 'beta' ? '/latest-beta.json' : '/latest.json'); }
function releases_file(): string { return corenook_data() . '/releases.json'; }

function releases(): array
{
    $f = releases_file();
    $r = is_file($f) ? (array)json_decode((string)file_get_contents($f), true) : [];
    foreach ($r as &$x) $x['channel'] = $x['channel'] ?? 'stable';
    return $r;
}
function save_releases(array $r): void
{
    usort($r, fn($a, $b) => version_compare($b['version'], $a['version']));
    corenook_write(releases_file(), json_encode(array_values($r), JSON_PRETTY_PRINT | JSON_UNESCAPED_UNICODE | JSON_UNESCAPED_SLASHES));
}
function latest(string $ch = 'stable'): ?array
{
    $f = channel_file($ch);
    return is_file($f) ? json_decode((string)file_get_contents($f), true) : null;
}
function publish(array $rel, string $ch): void
{
    $j = ['version' => $rel['version'], 'url' => 'files/' . $rel['file'], 'sha256' => $rel['sha256'], 'size' => $rel['size'], 'date' => $rel['date'], 'notes' => $rel['notes'], 'channel' => $ch];
    corenook_write(channel_file($ch), json_encode($j, JSON_PRETTY_PRINT | JSON_UNESCAPED_UNICODE | JSON_UNESCAPED_SLASHES));
}
/** Das passende Update für einen Kanal: Beta bekommt die neuere von Beta und Stabil. */
function latest_for(string $ch): ?array
{
    $s = latest('stable');
    if ($ch !== 'beta') return $s;
    $b = latest('beta');
    if (!$b) return $s; if (!$s) return $b;
    return version_compare((string)$b['version'], (string)$s['version'], '>') ? $b : $s;
}

/** Ist die EXE ein Corenook-Setup? (Produktname „Corenook“ in den Versionsinfos) */
function is_corenook_exe(string $path): bool
{
    $d = @file_get_contents($path);
    return $d !== false && strpos($d, implode("\0", str_split('CorenookSetup')) . "\0") !== false;
}

/** Liest die Dateiversion (FileVersion) aus einer Windows-EXE, z. B. „1.1.1“. Leer, wenn keine gefunden. */
function exe_version(string $path): string
{
    $d = @file_get_contents($path);
    if ($d === false) return '';
    $key = implode("\0", str_split('FileVersion')) . "\0";   // UTF-16LE ohne mbstring
    $pos = strrpos($d, $key);
    if ($pos === false) return '';
    $i = $pos + strlen($key);
    while ($i + 1 < strlen($d) && $d[$i] === "\0" && $d[$i + 1] === "\0") $i += 2;   // Füllbytes überspringen
    $v = '';
    for (; $i + 1 < strlen($d) && strlen($v) < 30; $i += 2)
    {
        $c = $d[$i];
        if ($d[$i + 1] !== "\0" || !preg_match('/[0-9.]/', $c)) break;
        $v .= $c;
    }
    if (!preg_match('/^\d+\.\d+(\.\d+)?(\.\d+)?$/', $v)) return '';
    $p = explode('.', $v);
    if (count($p) === 4 && $p[3] === '0') array_pop($p);   // 1.1.1.0 → 1.1.1
    return implode('.', $p);
}

/**
 * Speichert ein hochgeladenes Setup als neue Version. Gibt [ok, Meldung] zurück.
 * $publishMode: 'auto' (nur wenn neuer), 'yes', 'no'
 */
function add_release(string $tmp, string $origName, string $ver, string $notes, string $ch, string $publishMode, bool $isUpload = true): array
{
    if (!isset(CORENOOK_CHANNELS[$ch])) $ch = 'stable';
    if (filesize($tmp) > CORENOOK_MAX_SETUP_MB * 1024 * 1024) return [false, 'Die Datei ist zu groß.'];
    $fh = fopen($tmp, 'rb'); $magic = fread($fh, 2); fclose($fh);
    if ($magic !== 'MZ' || !preg_match('/\.exe$/i', $origName)) return [false, 'Das ist keine Windows-Programmdatei (.exe).'];
    if (!is_corenook_exe($tmp)) return [false, 'Das ist kein Corenook-Setup. Bitte die Datei Corenook-Setup-x.y.z.exe aus dist/ hochladen.'];
    // Versionsnummer aus der Datei lesen – verhindert Tippfehler beim Hochladen
    $fileVer = exe_version($tmp);
    if ($ver === '') $ver = $fileVer;
    if ($ver === '') return [false, 'Die Versionsnummer ließ sich nicht aus der Datei lesen – bitte von Hand eintragen (z. B. 1.2.0).'];
    if (!preg_match('/^\d+\.\d+(\.\d+)?$/', $ver)) return [false, 'Version bitte als Zahl wie 1.2.0 angeben.'];
    if ($fileVer !== '' && version_compare($ver, $fileVer, '!=')) return [false, "Die Datei ist Version $fileVer, eingetragen ist aber $ver. Lass das Feld leer – dann übernimmt der Server die richtige Nummer."];
    $rels = releases();
    foreach ($rels as $r) if ($r['version'] === $ver) return [false, "Version $ver gibt es schon. Lösche sie zuerst oder nimm eine höhere Nummer."];
    $file = 'Corenook-Setup-' . $ver . '.exe';
    if (!is_dir(CORENOOK_FILES_DIR)) mkdir(CORENOOK_FILES_DIR, 0755, true);
    $dest = CORENOOK_FILES_DIR . '/' . $file;
    $moved = $isUpload ? move_uploaded_file($tmp, $dest) : rename($tmp, $dest);
    if (!$moved) return [false, 'Speichern fehlgeschlagen – hat PHP Schreibrechte auf den Ordner files/?'];
    $notes = trim(str_replace("\r\n", "\n", $notes));
    $rel = ['version' => $ver, 'file' => $file, 'sha256' => hash_file('sha256', $dest), 'size' => filesize($dest), 'date' => date('Y-m-d'), 'notes' => $notes, 'channel' => $ch];
    $rels[] = $rel; save_releases($rels);
    $cur = latest($ch);
    $do = $publishMode === 'yes' || ($publishMode === 'auto' && (!$cur || version_compare($ver, (string)($cur['version'] ?? '0'), '>')));
    if ($do) { publish($rel, $ch); return [true, "Version $ver ist hochgeladen und im Kanal „" . CORENOOK_CHANNELS[$ch] . "“ veröffentlicht."]; }
    return [true, "Version $ver ist hochgeladen, aber nicht veröffentlicht."];
}

// ================= Statistik (anonym) =================
// Pro Tag eine Datei: Anzahl Update-Prüfungen und je Installation (gehashte Zufalls-ID) Version, Kanal, Windows.
function stats_day_file(string $day): string { return corenook_data('stats') . '/' . $day . '.json'; }

function stats_record(string $id, string $ver, string $ch, string $os): void
{
    $f = stats_day_file(date('Y-m-d'));
    $fp = fopen($f, 'c+'); if (!$fp) return;
    flock($fp, LOCK_EX);
    $d = json_decode((string)stream_get_contents($fp), true) ?: ['checks' => 0, 'ids' => [], 'downloads' => 0];
    $d['checks'] = ($d['checks'] ?? 0) + 1;
    if ($id !== '') $d['ids'][substr(hash('sha256', 'corenook|' . $id), 0, 16)] = [$ver, $ch, $os];
    ftruncate($fp, 0); rewind($fp); fwrite($fp, json_encode($d)); fflush($fp);
    flock($fp, LOCK_UN); fclose($fp);
    // Alte Tage nach einem Jahr wegräumen (selten prüfen)
    if (random_int(1, 200) === 1) foreach (glob(corenook_data('stats') . '/*.json') ?: [] as $old) if (filemtime($old) < time() - 400 * 86400) @unlink($old);
}
function stats_count_download(string $ver = ''): void
{
    $f = stats_day_file(date('Y-m-d'));
    $fp = fopen($f, 'c+'); if (!$fp) return;
    flock($fp, LOCK_EX);
    $d = json_decode((string)stream_get_contents($fp), true) ?: ['checks' => 0, 'ids' => [], 'downloads' => 0];
    $d['downloads'] = ($d['downloads'] ?? 0) + 1;
    ftruncate($fp, 0); rewind($fp); fwrite($fp, json_encode($d)); fflush($fp);
    flock($fp, LOCK_UN); fclose($fp);
    downloads_add($ver);
}
/**
 * Dauerhafter Download-Zähler (die Tagesdateien werden nach gut einem Jahr gelöscht).
 * Beim ersten Mal werden die schon vorhandenen Tagesdateien übernommen.
 */
function downloads_file(): string { return corenook_data() . '/downloads.json'; }
function downloads_initial(): array
{
    $t = 0; $first = '';
    foreach (glob(corenook_data('stats') . '/*.json') ?: [] as $f)
    {
        $n = (int)((json_decode((string)file_get_contents($f), true) ?: [])['downloads'] ?? 0);
        if ($n <= 0) continue;
        $t += $n; $day = basename($f, '.json'); if ($first === '' || $day < $first) $first = $day;
    }
    return ['total' => $t, 'versions' => $t > 0 ? ['ältere Downloads' => $t] : [], 'since' => $first ?: date('Y-m-d')];
}
function downloads_add(string $ver): void
{
    $fp = fopen(downloads_file(), 'c+'); if (!$fp) return;
    flock($fp, LOCK_EX);
    $raw = (string)stream_get_contents($fp);
    // Erster Zähler: die heute schon gezählten Downloads stecken bereits in der Tagesdatei
    $d = $raw !== '' ? (json_decode($raw, true) ?: []) : ($init = downloads_initial());
    if ($raw === '' && $d['total'] > 0) { $d['total']--; $d['versions']['ältere Downloads']--; if ($d['versions']['ältere Downloads'] <= 0) unset($d['versions']['ältere Downloads']); }
    $ver = preg_match('/^\d+\.\d+\.\d+[\w.-]*$/', $ver) ? $ver : 'unbekannt';
    $d['total'] = (int)($d['total'] ?? 0) + 1;
    $d['versions'][$ver] = (int)($d['versions'][$ver] ?? 0) + 1;
    $d['since'] = $d['since'] ?? date('Y-m-d');
    $d['last'] = date('c');
    ftruncate($fp, 0); rewind($fp); fwrite($fp, json_encode($d, JSON_UNESCAPED_UNICODE)); fflush($fp);
    flock($fp, LOCK_UN); fclose($fp);
}
function downloads_info(): array
{
    $f = downloads_file();
    if (is_file($f) && ($d = json_decode((string)file_get_contents($f), true))) return $d + ['total' => 0, 'versions' => [], 'since' => '', 'last' => ''];
    return downloads_initial() + ['last' => ''];
}
function stats_days(int $n): array
{
    $out = [];
    for ($i = $n - 1; $i >= 0; $i--)
    {
        $day = date('Y-m-d', strtotime("-$i days"));
        $f = stats_day_file($day);
        $out[$day] = is_file($f) ? (json_decode((string)file_get_contents($f), true) ?: []) : [];
    }
    return $out;
}
/** Windows-Build in Klartext: 10.0.22000+ ist Windows 11. */
function os_name(string $os): string
{
    if (!preg_match('/^(\d+)\.(\d+)\.(\d+)/', $os, $m)) return 'Unbekannt';
    if ((int)$m[1] === 10) return (int)$m[3] >= 22000 ? 'Windows 11' : 'Windows 10';
    return 'Windows ' . $m[1] . '.' . $m[2];
}

/* ---------------------------------------------------------------------------
 * Benchmark-Vergleich: hochgeladene Ergebnisse (nur nach Klick auf „Hochladen“ in Corenook).
 * data/bench.json – Liste mit name, cpu, gpu, ram, cores, os, version, scores, time, id, key (Hash).
 */
const BENCH_MAX = 5000;
const BENCH_KINDS = [
    'cpun'     => ['label' => 'Prozessor (alle Kerne)', 'short' => 'CPU Mehrkern', 'unit' => 'Punkte',   'max' => 1e8, 'dec' => 0],
    'cpu1'     => ['label' => 'Prozessor (ein Kern)',   'short' => 'CPU Einzelkern', 'unit' => 'Punkte', 'max' => 1e8, 'dec' => 0],
    'gpu_fps'  => ['label' => 'Grafik',                 'short' => 'Grafik',       'unit' => 'Bilder/s', 'max' => 1e6, 'dec' => 0],
    'mem'      => ['label' => 'Arbeitsspeicher',        'short' => 'RAM',          'unit' => 'GB/s',     'max' => 2000, 'dec' => 1],
    'combined' => ['label' => 'Kombiniert',             'short' => 'Kombiniert',   'unit' => 'Punkte',   'max' => 1e8, 'dec' => 0],
];
function bench_file(): string { return corenook_data() . '/bench.json'; }
function bench_list(): array
{
    $f = bench_file();
    $l = is_file($f) ? json_decode((string)file_get_contents($f), true) : [];
    return is_array($l) ? $l : [];
}
/** Liest, ändert und speichert die Liste unter Sperre. $fn bekommt die Liste und gibt [neueListe, geändert] zurück. */
function bench_update(callable $fn): bool
{
    $fp = fopen(bench_file(), 'c+'); if (!$fp) return false;
    flock($fp, LOCK_EX);
    $raw = (string)stream_get_contents($fp);
    $list = $raw !== '' ? (json_decode($raw, true) ?: []) : [];
    [$list, $changed] = $fn($list);
    if ($changed) { ftruncate($fp, 0); rewind($fp); fwrite($fp, json_encode(array_values($list), JSON_UNESCAPED_UNICODE | JSON_UNESCAPED_SLASHES)); fflush($fp); }
    flock($fp, LOCK_UN); fclose($fp);
    return (bool)$changed;
}
/** Sortiert nach einem Wert (absteigend); Einträge ohne diesen Wert fallen weg. */
function bench_sorted(array $list, string $k): array
{
    $l = array_values(array_filter($list, fn($e) => isset($e['scores'][$k])));
    usort($l, fn($a, $b) => $b['scores'][$k] <=> $a['scores'][$k] ?: strcmp($a['time'], $b['time']));
    return $l;
}
function bench_rank(array $list, string $k, string $id): array
{
    $l = bench_sorted($list, $k);
    foreach ($l as $i => $e) if ($e['id'] === $id) return ['place' => $i + 1, 'of' => count($l)];
    return ['place' => 0, 'of' => count($l)];
}
function bench_fmt(float $v, string $k): string { return number_format($v, BENCH_KINDS[$k]['dec'], ',', '.'); }
