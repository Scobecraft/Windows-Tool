<?php
// Update-Prüfung für Corenook: liefert das passende Update für den Kanal und zählt anonym mit.
// Parameter: v = Corenook-Version, ch = stable|beta, id = zufällige Installations-ID (optional), os = Windows-Version (optional),
//            platform = mac|linux (optional, sonst Windows)
declare(strict_types=1);
require __DIR__ . '/lib.php';
header('Content-Type: application/json; charset=utf-8');
header('Cache-Control: no-store');
header('X-Content-Type-Options: nosniff');

$ch = ($_GET['ch'] ?? 'stable') === 'beta' ? 'beta' : 'stable';
$ver = preg_replace('/[^0-9.]/', '', (string)($_GET['v'] ?? ''));
$id = preg_match('/^[0-9a-f]{32}$/', (string)($_GET['id'] ?? '')) ? (string)$_GET['id'] : '';
$os = preg_replace('/[^0-9.]/', '', (string)($_GET['os'] ?? ''));
try { stats_record($id, substr($ver, 0, 20), $ch, substr($os, 0, 20)); } catch (Throwable $e) { /* Statistik darf die Prüfung nie verhindern */ }

$platform = (string)($_GET['platform'] ?? '');
if (isset(CORENOOK_PLATFORMS[$platform]))
{
    $l = platform_latest($platform);
    if (!$l) { http_response_code(404); echo json_encode(['error' => 'Noch keine Version für ' . CORENOOK_PLATFORMS[$platform]]); exit; }
    echo json_encode($l, JSON_UNESCAPED_UNICODE | JSON_UNESCAPED_SLASHES); exit;
}
$l = latest_for($ch);
if (!$l) { http_response_code(404); echo json_encode(['error' => 'Noch keine Version veröffentlicht']); exit; }
echo json_encode($l, JSON_UNESCAPED_UNICODE | JSON_UNESCAPED_SLASHES);
