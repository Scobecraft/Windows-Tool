<?php
// Nimmt Benchmark-Ergebnisse aus Corenook entgegen (nur wenn man selbst auf „Hochladen“ klickt).
// POST-Felder: key (32 Hex-Zeichen, geheim, vom Programm pro Lauf erzeugt), name (optional), cpu, gpu, ram, cores, os, version,
//              cpu1, cpun, mem, gpu_fps, combined (Zahlen, fehlend = Test nicht gelaufen)
// Mit action=delete und key wird ein hochgeladenes Ergebnis wieder entfernt.
// Antwort: JSON {id, ranks:{cpun:{place,of},...}, url} bzw. 4xx + kurzer deutscher Text.
declare(strict_types=1);
require __DIR__ . '/lib.php';

header('X-Content-Type-Options: nosniff');

function bfail(int $code, string $msg): void
{
    http_response_code($code);
    header('Content-Type: text/plain; charset=utf-8');
    echo $msg;
    exit;
}

if (($_SERVER['REQUEST_METHOD'] ?? '') !== 'POST') bfail(405, 'Bitte per POST senden.');

$key = (string)($_POST['key'] ?? '');
if (!preg_match('/^[0-9a-f]{32}$/', $key)) bfail(400, 'Ungültige Anfrage.');
$keyHash = hash('sha256', $key);

$action = (string)($_POST['action'] ?? 'upload');

if ($action === 'delete') {
    $removed = bench_update(function (array $list) use ($keyHash) {
        $n = count($list);
        $list = array_values(array_filter($list, fn($e) => ($e['key'] ?? '') !== $keyHash));
        return [$list, $n !== count($list)];
    });
    header('Content-Type: application/json; charset=utf-8');
    echo json_encode(['removed' => $removed]);
    exit;
}
if ($action !== 'upload') bfail(400, 'Ungültige Anfrage.');

// ---- Begrenzung pro IP (Entfernen ist immer erlaubt) ----
$ip = $_SERVER['REMOTE_ADDR'] ?? 'unbekannt';
$rateFile = corenook_data('rate') . '/bench-' . hash('sha256', $ip) . '.json';
$now = time();
$hits = [];
if (is_file($rateFile)) $hits = array_values(array_filter((array)json_decode((string)file_get_contents($rateFile), true), fn($t) => is_int($t) && $t > $now - 3600));
if (count($hits) >= 20) bfail(429, 'Von deinem Anschluss kamen in der letzten Stunde schon viele Ergebnisse. Bitte versuche es später noch einmal.');
$hits[] = $now;
corenook_write($rateFile, json_encode($hits));


// ---- Felder prüfen ----
function bfield(string $k, int $max): string
{
    $v = isset($_POST[$k]) && is_string($_POST[$k]) ? $_POST[$k] : '';
    if (!mb_check_encoding($v, 'UTF-8')) $v = mb_convert_encoding($v, 'UTF-8', 'ISO-8859-1');
    $v = preg_replace('/[\p{C}]+/u', ' ', $v) ?? '';        // Steuerzeichen raus
    $v = trim(preg_replace('/\s+/u', ' ', $v) ?? '');
    return mb_substr($v, 0, $max);
}
function bnum(string $k, float $max): ?float
{
    $v = $_POST[$k] ?? '';
    if (!is_string($v) || $v === '' || !is_numeric($v)) return null;
    $f = (float)$v;
    return ($f > 0 && $f <= $max && is_finite($f)) ? round($f, 2) : null;
}

$entry = [
    'name'    => bfield('name', 30),
    'cpu'     => bfield('cpu', 90),
    'gpu'     => bfield('gpu', 90),
    'ram'     => (int)min(4096, max(0, (int)($_POST['ram'] ?? 0))),
    'cores'   => (int)min(1024, max(0, (int)($_POST['cores'] ?? 0))),
    'os'      => bfield('os', 40),
    'version' => preg_replace('/[^0-9A-Za-z.\-+]/', '', bfield('version', 20)),
];
$scores = [];
foreach (BENCH_KINDS as $k => $def) { $v = bnum($k, $def['max']); if ($v !== null) $scores[$k] = $v; }
if (!$scores) bfail(400, 'Das Ergebnis enthält keine Werte.');
if ($entry['cpu'] === '') bfail(400, 'Der Prozessor fehlt.');

$entry['scores'] = $scores;
// Höchstwerte während des Laufs (optional, für die Detailansicht)
$extra = [];
foreach (['t_cpu' => 150, 't_gpu' => 150, 'clk_cpu' => 10000, 'p_cpu' => 2000, 'p_gpu' => 2000] as $xk => $xmax) { $v = bnum($xk, $xmax); if ($v !== null) $extra[$xk] = round($v, 1); }
if ($extra) $entry['extra'] = $extra;
$entry['time'] = date('c');
$entry['key'] = $keyHash;

$id = '';
bench_update(function (array $list) use (&$entry, &$id, $keyHash) {
    // Gleicher Lauf erneut hochgeladen (z. B. mit anderem Namen) -> ersetzen, ID behalten
    foreach ($list as $i => $e) {
        if (($e['key'] ?? '') === $keyHash) { $entry['id'] = $e['id']; $list[$i] = $entry; $id = $e['id']; return [$list, true]; }
    }
    $entry['id'] = bin2hex(random_bytes(5));
    $id = $entry['id'];
    $list[] = $entry;
    if (count($list) > BENCH_MAX) $list = array_slice($list, -BENCH_MAX);
    return [$list, true];
});

$ranks = [];
$list = bench_list();
foreach ($scores as $k => $v) $ranks[$k] = bench_rank($list, $k, $id);

header('Content-Type: application/json; charset=utf-8');
echo json_encode(['id' => $id, 'ranks' => $ranks, 'url' => corenook_base_url() . '/benchmarks.php?id=' . $id], JSON_UNESCAPED_SLASHES);
