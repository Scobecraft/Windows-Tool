<?php
// Gemeinsame Funktionen für admin.php, api.php und check.php: Versionen, Kanäle, Statistik.
declare(strict_types=1);
require_once __DIR__ . '/config.php';

const CORENOOK_CHANNELS = ['stable' => 'Stabil', 'beta' => 'Beta'];
/** Weitere Plattformen (eigene Pakete, ohne Setup): Kennung => Name */
const CORENOOK_PLATFORMS = ['mac' => 'macOS', 'linux' => 'Linux', 'portable' => 'Windows ohne Installation'];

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
    if (!empty($rel['zip']) && is_file(CORENOOK_FILES_DIR . '/' . $rel['zip'])) $j['zip'] = 'files/' . $rel['zip'];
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
    // Für den Download auf der Webseite zusätzlich als ZIP: Browser blockieren unbekannte .exe-Dateien deutlich öfter
    $zip = setup_zip($dest, $ver); if ($zip !== '') $rel['zip'] = $zip;
    $rels[] = $rel; save_releases($rels);
    $cur = latest($ch);
    $do = $publishMode === 'yes' || ($publishMode === 'auto' && (!$cur || version_compare($ver, (string)($cur['version'] ?? '0'), '>')));
    if ($do) { publish($rel, $ch); return [true, "Version $ver ist hochgeladen und im Kanal „" . CORENOOK_CHANNELS[$ch] . "“ veröffentlicht."]; }
    return [true, "Version $ver ist hochgeladen, aber nicht veröffentlicht."];
}

/** Packt das Setup in ein ZIP (gleicher Name, .zip). Gibt den Dateinamen zurück oder '' ohne ZIP-Erweiterung in PHP. */
function setup_zip(string $exe, string $ver): string
{
    if (!class_exists('ZipArchive')) return '';
    $name = 'Corenook-Setup-' . $ver . '.zip';
    $z = new ZipArchive();
    if ($z->open(CORENOOK_FILES_DIR . '/' . $name, ZipArchive::CREATE | ZipArchive::OVERWRITE) !== true) return '';
    $z->addFile($exe, basename($exe));
    $z->addFromString('LIESMICH.txt', "Corenook $ver für Windows 10 und 11\r\n\r\n1. Die ZIP-Datei entpacken (Rechtsklick → Alle extrahieren).\r\n2. " . basename($exe) . " starten.\r\n3. Erscheint „Der Computer wurde durch Windows geschützt“: Weitere Informationen → Trotzdem ausführen.\r\n\r\nPrüfsumme (SHA-256) und Hilfe: " . corenook_base_url() . "/#download\r\n");
    return $z->close() ? $name : '';
}

// ================= Weitere Plattformen (macOS, Linux) =================
function platform_file(string $p): string { return __DIR__ . '/latest-' . $p . '.json'; }
function platform_latest(string $p): ?array
{
    if (!isset(CORENOOK_PLATFORMS[$p])) return null;
    $f = platform_file($p);
    $j = is_file($f) ? json_decode((string)file_get_contents($f), true) : null;
    return $j && is_file(__DIR__ . '/' . ($j['url'] ?? '')) ? $j : null;
}
/** Speichert ein macOS- oder Linux-Paket und veröffentlicht es sofort. Gibt [ok, Meldung] zurück. */
function add_platform_release(string $tmp, string $origName, string $p, string $ver, string $notes, bool $isUpload = true): array
{
    if (!isset(CORENOOK_PLATFORMS[$p])) return [false, 'Unbekannte Plattform.'];
    if (filesize($tmp) > CORENOOK_MAX_SETUP_MB * 1024 * 1024) return [false, 'Die Datei ist zu groß.'];
    $head = (string)file_get_contents($tmp, false, null, 0, 4);
    if ($p === 'portable')
    {
        if (!preg_match('/\.zip$/i', $origName) || substr($head, 0, 2) !== 'PK') return [false, 'Für „Windows ohne Installation“ bitte die Datei Corenook-x.y.z-Windows-Portable.zip hochladen.'];
        if (strpos((string)file_get_contents($tmp), 'Corenook.exe') === false) return [false, 'Das ZIP enthält kein Corenook.exe.'];
        $ext = 'Windows-Portable.zip';
    }
    elseif ($p === 'mac')
    {
        if (!preg_match('/\.zip$/i', $origName) || substr($head, 0, 2) !== 'PK') return [false, 'Für macOS bitte die Datei Corenook-x.y.z-macOS.zip hochladen.'];
        if (strpos((string)file_get_contents($tmp), 'Corenook.app/Contents/Info.plist') === false) return [false, 'Das ZIP enthält keine Corenook.app.'];
        $ext = 'macOS.zip';
    }
    else
    {
        if (!preg_match('/\.tar\.gz$/i', $origName) || substr($head, 0, 2) !== "\x1f\x8b") return [false, 'Für Linux bitte die Datei Corenook-x.y.z-Linux.tar.gz hochladen.'];
        $raw = @gzdecode((string)file_get_contents($tmp));
        if ($raw === false || strpos($raw, '/app/Corenook.exe') === false) return [false, 'Das Archiv enthält kein Corenook für Linux.'];
        $ext = 'Linux.tar.gz';
    }
    if ($ver === '' && preg_match('/Corenook-(\d+\.\d+(?:\.\d+)?)-/i', $origName, $m)) $ver = $m[1];
    if (!preg_match('/^\d+\.\d+(\.\d+)?$/', $ver)) return [false, 'Version bitte als Zahl wie 2.4.0 angeben (oder den Originaldateinamen behalten).'];
    $file = 'Corenook-' . $ver . '-' . $ext;
    if (!is_dir(CORENOOK_FILES_DIR)) mkdir(CORENOOK_FILES_DIR, 0755, true);
    $dest = CORENOOK_FILES_DIR . '/' . $file;
    $old = platform_latest($p);
    $moved = $isUpload ? move_uploaded_file($tmp, $dest) : rename($tmp, $dest);
    if (!$moved) return [false, 'Speichern fehlgeschlagen – hat PHP Schreibrechte auf den Ordner files/?'];
    $j = ['version' => $ver, 'url' => 'files/' . $file, 'sha256' => hash_file('sha256', $dest), 'size' => filesize($dest), 'date' => date('Y-m-d'), 'notes' => trim(str_replace("\r\n", "\n", $notes)), 'platform' => $p];
    corenook_write(platform_file($p), json_encode($j, JSON_PRETTY_PRINT | JSON_UNESCAPED_UNICODE | JSON_UNESCAPED_SLASHES));
    if ($old && $old['url'] !== $j['url']) @unlink(__DIR__ . '/' . $old['url']);   // ältere Paketversion aufräumen
    return [true, CORENOOK_PLATFORMS[$p] . "-Version $ver ist hochgeladen und veröffentlicht."];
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

/* ---------------------------------------------------------------------------
 * Server-Auslastung für admin.php (Tab „Server“). Liest bevorzugt die Grenzen des Containers (cgroup v2/v1),
 * sonst die Werte des ganzen Rechners. Alles ohne Zusatzprogramme, nur /proc und /sys.
 */
function sys_read(string $f): ?string { $v = @file_get_contents($f); return $v === false ? null : trim($v); }

/** CPU-Zähler in Mikrosekunden (Container) bzw. Jiffies-Paar (Rechner). */
function sys_cpu_sample(): array
{
    if (($s = sys_read('/sys/fs/cgroup/cpu.stat')) !== null && preg_match('/usage_usec (\d+)/', $s, $m)) return ['cg', (float)$m[1], microtime(true)];
    if (($s = sys_read('/sys/fs/cgroup/cpuacct/cpuacct.usage')) !== null && is_numeric($s)) return ['cg', (float)$s / 1000, microtime(true)];
    if (($s = sys_read('/proc/stat')) !== null && preg_match('/^cpu\s+(.+)$/m', $s, $m)) {
        $p = array_map('floatval', preg_split('/\s+/', trim($m[1])));
        $idle = ($p[3] ?? 0) + ($p[4] ?? 0);
        return ['host', array_sum(array_slice($p, 0, 8)), $idle];
    }
    return ['none', 0, 0];
}
function sys_cores(): float
{
    $n = 0;
    if (($s = sys_read('/proc/cpuinfo')) !== null) $n = preg_match_all('/^processor\s*:/m', $s);
    if ($n <= 0) $n = (int)(@shell_exec('nproc 2>/dev/null') ?: 1);
    $n = max(1, $n);
    // Begrenzung des Containers (z. B. „--cpus 2“)
    if (($s = sys_read('/sys/fs/cgroup/cpu.max')) !== null && preg_match('/^(\d+)\s+(\d+)/', $s, $m) && $m[2] > 0) return min($n, $m[1] / $m[2]);
    $q = sys_read('/sys/fs/cgroup/cpu/cpu.cfs_quota_us'); $p = sys_read('/sys/fs/cgroup/cpu/cpu.cfs_period_us');
    if ($q !== null && $p !== null && (int)$q > 0 && (int)$p > 0) return min($n, (int)$q / (int)$p);
    return $n;
}
function sys_meminfo(): array
{
    $mi = [];
    if (($s = sys_read('/proc/meminfo')) !== null)
        foreach (explode("\n", $s) as $l) if (preg_match('/^(\w+):\s+(\d+)/', $l, $m)) $mi[$m[1]] = (float)$m[2] * 1024;
    $hostTotal = $mi['MemTotal'] ?? 0; $hostUsed = $hostTotal - ($mi['MemAvailable'] ?? 0);
    $unlimited = fn($v) => $v === null || $v === 'max' || !is_numeric($v) || (float)$v <= 0 || (float)$v >= 1e17 || ($hostTotal > 0 && (float)$v > $hostTotal * 1.5);
    // cgroup v2
    if (($cur = sys_read('/sys/fs/cgroup/memory.current')) !== null && is_numeric($cur)) {
        $max = sys_read('/sys/fs/cgroup/memory.max'); $stat = (string)sys_read('/sys/fs/cgroup/memory.stat');
        $inact = preg_match('/^inactive_file (\d+)/m', $stat, $m) ? (float)$m[1] : 0;
        $used = max(0, (float)$cur - $inact);
        return ['used' => $used, 'total' => $unlimited($max) ? $hostTotal : (float)$max, 'scope' => 'Container'];
    }
    // cgroup v1
    if (($cur = sys_read('/sys/fs/cgroup/memory/memory.usage_in_bytes')) !== null && is_numeric($cur)) {
        $max = sys_read('/sys/fs/cgroup/memory/memory.limit_in_bytes'); $stat = (string)sys_read('/sys/fs/cgroup/memory/memory.stat');
        $inact = preg_match('/^total_inactive_file (\d+)/m', $stat, $m) ? (float)$m[1] : 0;
        $used = max(0, (float)$cur - $inact);
        return ['used' => $used, 'total' => $unlimited($max) ? $hostTotal : (float)$max, 'scope' => 'Container'];
    }
    return ['used' => $hostUsed, 'total' => $hostTotal, 'scope' => 'Server'];
}

/** Momentaufnahme: misst die CPU über ~0,4 Sekunden. */
function sys_status(): array
{
    $a = sys_cpu_sample(); usleep(400000); $b = sys_cpu_sample();
    $cores = sys_cores(); $cpu = null;
    if ($a[0] === 'cg' && $b[0] === 'cg' && $b[2] > $a[2]) $cpu = ($b[1] - $a[1]) / (($b[2] - $a[2]) * 1e6) / $cores * 100;
    elseif ($a[0] === 'host' && $b[1] > $a[1]) $cpu = (1 - ($b[2] - $a[2]) / ($b[1] - $a[1])) * 100;
    $mem = sys_meminfo();
    $dir = __DIR__;
    $dt = @disk_total_space($dir) ?: 0; $df = @disk_free_space($dir) ?: 0;
    $load = function_exists('sys_getloadavg') ? (sys_getloadavg() ?: [0, 0, 0]) : [0, 0, 0];
    $up = (float)explode(' ', (string)sys_read('/proc/uptime'))[0];
    $dataSize = 0;
    foreach (['data', 'files'] as $sub) {
        $p = __DIR__ . '/' . $sub; if (!is_dir($p)) continue;
        try { foreach (new RecursiveIteratorIterator(new RecursiveDirectoryIterator($p, FilesystemIterator::SKIP_DOTS)) as $f) $dataSize += $f->getSize(); } catch (Throwable $e) {}
    }
    return [
        'time' => date('H:i:s'),
        'cpu' => $cpu === null ? null : round(max(0, min(100, $cpu)), 1),
        'cores' => round($cores, 2), 'cpuScope' => $a[0] === 'cg' ? 'Container' : 'Server',
        'mem' => round($mem['used']), 'memTotal' => round($mem['total']), 'memScope' => $mem['scope'],
        'disk' => $dt - $df, 'diskTotal' => $dt,
        'load' => array_map(fn($x) => round((float)$x, 2), array_slice($load, 0, 3)),
        'uptime' => $up, 'php' => PHP_VERSION, 'data' => $dataSize,
        'host' => php_uname('n'),
    ];
}
