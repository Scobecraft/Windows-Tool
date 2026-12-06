<?php
// Automatisches Veröffentlichen (z. B. aus GitHub Actions).
// POST multipart: setup (Datei), version, notes, channel (stable|beta), publish (yes|no|auto),
//                 platform (windows|mac|linux|portable – für die anderen das Paket als „setup“ schicken)
// Header: Authorization: Bearer <Deploy-Schlüssel aus admin.php → Einstellungen>
declare(strict_types=1);
require __DIR__ . '/lib.php';
header('Content-Type: application/json; charset=utf-8');

function out(int $code, bool $ok, string $msg): void { http_response_code($code); echo json_encode(['ok' => $ok, 'message' => $msg], JSON_UNESCAPED_UNICODE); exit; }

if (($_SERVER['REQUEST_METHOD'] ?? '') !== 'POST') out(405, false, 'Nur POST.');
$hashFile = corenook_data() . '/deploy.hash';
if (!is_file($hashFile)) out(403, false, 'Kein Deploy-Schlüssel eingerichtet (admin.php → Einstellungen).');
$auth = $_SERVER['HTTP_AUTHORIZATION'] ?? $_SERVER['REDIRECT_HTTP_AUTHORIZATION'] ?? '';
if (!preg_match('/^Bearer\s+(\S+)$/', $auth, $m)) out(401, false, 'Schlüssel fehlt.');
if (!hash_equals(trim((string)file_get_contents($hashFile)), hash('sha256', $m[1]))) { usleep(500000); out(401, false, 'Falscher Schlüssel.'); }

$f = $_FILES['setup'] ?? null;
if (!$f || ($f['error'] ?? UPLOAD_ERR_NO_FILE) !== UPLOAD_ERR_OK) out(400, false, 'Setup-Datei fehlt oder ist zu groß (upload_max_filesize).');
$platform = (string)($_POST['platform'] ?? 'windows');
if (isset(CORENOOK_PLATFORMS[$platform])) { [$ok, $msg] = add_platform_release($f['tmp_name'], (string)$f['name'], $platform, trim((string)($_POST['version'] ?? '')), (string)($_POST['notes'] ?? '')); out($ok ? 200 : 409, $ok, $msg); }
$mode = (string)($_POST['publish'] ?? 'auto'); if (!in_array($mode, ['yes', 'no', 'auto'], true)) $mode = 'auto';
[$ok, $msg] = add_release($f['tmp_name'], (string)$f['name'], trim((string)($_POST['version'] ?? '')), (string)($_POST['notes'] ?? ''), (string)($_POST['channel'] ?? 'stable'), $mode);
out($ok ? 200 : 409, $ok, $msg);
