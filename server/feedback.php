<?php
// Nimmt Feedback aus Corenook entgegen (multipart/form-data).
// Felder: category, subject, message, name, email, version, system, images[] (PNG/JPG)
// Antwort: 200 + JSON bei Erfolg, sonst 4xx/5xx + kurzer deutscher Text (Corenook zeigt ihn an).
declare(strict_types=1);
require __DIR__ . '/config.php';

header('X-Content-Type-Options: nosniff');

function fail(int $code, string $msg): void
{
    http_response_code($code);
    header('Content-Type: text/plain; charset=utf-8');
    echo $msg;
    exit;
}

if (($_SERVER['REQUEST_METHOD'] ?? '') !== 'POST') fail(405, 'Bitte per POST senden.');

// Zu große Anfrage: PHP leert dann $_POST komplett
if (empty($_POST) && (int)($_SERVER['CONTENT_LENGTH'] ?? 0) > 0)
    fail(413, 'Die Nachricht ist zu groß. Bitte weniger oder kleinere Bilder anhängen.');

// ---- Begrenzung pro IP (einfach, dateibasiert) ----
$ip = $_SERVER['REMOTE_ADDR'] ?? 'unbekannt';
$rateFile = corenook_data('rate') . '/' . hash('sha256', $ip) . '.json';
$now = time();
$hits = [];
if (is_file($rateFile)) $hits = array_values(array_filter((array)json_decode((string)file_get_contents($rateFile), true), fn($t) => is_int($t) && $t > $now - 3600));
if (count($hits) >= CORENOOK_FEEDBACK_PER_HOUR) fail(429, 'Du hast in der letzten Stunde schon viel Feedback geschickt. Bitte versuche es später noch einmal.');

// ---- Felder prüfen ----
function field(string $k, int $max): string
{
    $v = isset($_POST[$k]) && is_string($_POST[$k]) ? $_POST[$k] : '';
    $v = trim(str_replace("\0", '', $v));
    if (!mb_check_encoding($v, 'UTF-8')) $v = mb_convert_encoding($v, 'UTF-8', 'ISO-8859-1');
    return mb_substr($v, 0, $max);
}
$categories = ['Idee', 'Fehler', 'Lob', 'Frage', 'Absturz'];
$category = field('category', 20);
if (!in_array($category, $categories, true)) $category = 'Frage';
$subject = field('subject', 200);
$message = field('message', CORENOOK_MAX_MESSAGE);
$email   = field('email', 200);
$name    = field('name', 80);
$version = preg_replace('/[^0-9A-Za-z.\-+]/', '', field('version', 30));
$system  = field('system', 4000);

if ($subject === '' && $message === '') fail(400, 'Bitte schreib einen Betreff oder eine Nachricht.');
if ($email !== '' && !filter_var($email, FILTER_VALIDATE_EMAIL)) $email = '';

// ---- Bilder prüfen ----
$images = [];
if (isset($_FILES['images']) && is_array($_FILES['images']['name'] ?? null)) {
    $n = count($_FILES['images']['name']);
    if ($n > CORENOOK_MAX_IMAGES) fail(400, 'Höchstens ' . CORENOOK_MAX_IMAGES . ' Bilder pro Nachricht.');
    for ($i = 0; $i < $n; $i++) {
        $err = $_FILES['images']['error'][$i];
        if ($err === UPLOAD_ERR_NO_FILE) continue;
        if ($err === UPLOAD_ERR_INI_SIZE || $err === UPLOAD_ERR_FORM_SIZE) fail(413, 'Ein Bild ist zu groß (höchstens ' . CORENOOK_MAX_IMAGE_MB . ' MB).');
        if ($err !== UPLOAD_ERR_OK) fail(400, 'Ein Bild konnte nicht hochgeladen werden.');
        $tmp = $_FILES['images']['tmp_name'][$i];
        if (!is_uploaded_file($tmp)) fail(400, 'Ungültiger Upload.');
        if (filesize($tmp) > CORENOOK_MAX_IMAGE_MB * 1024 * 1024) fail(413, 'Ein Bild ist zu groß (höchstens ' . CORENOOK_MAX_IMAGE_MB . ' MB).');
        $info = @getimagesize($tmp);
        $ext = match ($info[2] ?? 0) { IMAGETYPE_PNG => 'png', IMAGETYPE_JPEG => 'jpg', default => '' };
        if ($ext === '') fail(415, 'Nur PNG- und JPG-Bilder sind erlaubt.');
        $images[] = ['tmp' => $tmp, 'ext' => $ext, 'w' => $info[0], 'h' => $info[1]];
    }
}

// ---- Speichern ----
$id = date('Ymd-His') . '-' . bin2hex(random_bytes(3));
$dir = corenook_data('feedback') . '/' . $id;
if (!mkdir($dir, 0750, true)) fail(500, 'Speichern auf dem Server fehlgeschlagen.');
$saved = [];
foreach ($images as $k => $img) {
    $name = 'bild' . ($k + 1) . '.' . $img['ext'];
    if (!move_uploaded_file($img['tmp'], $dir . '/' . $name)) fail(500, 'Ein Bild konnte nicht gespeichert werden.');
    $saved[] = ['file' => $name, 'w' => $img['w'], 'h' => $img['h']];
}
$meta = [
    'id' => $id, 'time' => date('c'), 'category' => $category, 'subject' => $subject, 'message' => $message,
    'name' => $name, 'email' => $email, 'version' => $version, 'system' => $system, 'images' => $saved, 'read' => false,
    'ip_hash' => substr(hash('sha256', $ip), 0, 12), // keine IP im Klartext speichern
];
if (!corenook_write($dir . '/meta.json', json_encode($meta, JSON_PRETTY_PRINT | JSON_UNESCAPED_UNICODE | JSON_UNESCAPED_SLASHES)))
    fail(500, 'Speichern auf dem Server fehlgeschlagen.');

$hits[] = $now;
corenook_write($rateFile, json_encode($hits));

if (CORENOOK_NOTIFY_EMAIL !== '') {
    @mail(CORENOOK_NOTIFY_EMAIL, '=?UTF-8?B?' . base64_encode('Corenook-Feedback: ' . $category . ' – ' . ($subject ?: 'ohne Betreff')) . '?=',
        $message . "\n\nVon: " . ($name ?: 'ohne Namen') . ($email ? ' <' . $email . '>' : '') . "\nVersion: " . $version . "\nBilder: " . count($saved) . "\nAnsehen: " . corenook_base_url() . '/admin.php?fb=' . $id,
        "Content-Type: text/plain; charset=utf-8");
}

header('Content-Type: application/json; charset=utf-8');
echo json_encode(['ok' => true, 'id' => $id]);
