<?php
// Corenook-Server – Einstellungen. Normalerweise musst du hier nichts ändern.
// Das Admin-Passwort legst du beim ersten Aufruf von admin.php fest (es wird nur als Hash gespeichert).

const CORENOOK_DATA_DIR      = __DIR__ . '/data';          // geschützt per .htaccess
const CORENOOK_FILES_DIR     = __DIR__ . '/files';         // öffentliche Downloads (Setups)
const CORENOOK_MAX_SETUP_MB  = 200;                        // größtes erlaubtes Setup
const CORENOOK_MAX_IMAGES    = 5;                          // Bilder pro Feedback
const CORENOOK_MAX_IMAGE_MB  = 8;                          // je Bild
const CORENOOK_FEEDBACK_PER_HOUR = 10;                     // je IP-Adresse
const CORENOOK_MAX_MESSAGE   = 10000;                      // Zeichen

// Optional: E-Mail-Benachrichtigung bei neuem Feedback (leer = aus). Nutzt PHPs mail().
const CORENOOK_NOTIFY_EMAIL  = '';

// ---------------------------------------------------------------------------
function corenook_data(string $sub = ''): string
{
    $d = CORENOOK_DATA_DIR . ($sub !== '' ? '/' . $sub : '');
    if (!is_dir($d)) mkdir($d, 0750, true);
    return $d;
}

/** Schreibt eine Datei atomar (erst temporär, dann umbenennen). */
function corenook_write(string $file, string $content): bool
{
    $tmp = $file . '.tmp' . bin2hex(random_bytes(4));
    if (file_put_contents($tmp, $content, LOCK_EX) === false) return false;
    return rename($tmp, $file);
}

function corenook_h(?string $s): string { return htmlspecialchars((string)$s, ENT_QUOTES, 'UTF-8'); }

function corenook_base_url(): string
{
    $https = (!empty($_SERVER['HTTPS']) && $_SERVER['HTTPS'] !== 'off') || (($_SERVER['HTTP_X_FORWARDED_PROTO'] ?? '') === 'https');
    $dir = rtrim(str_replace('\\', '/', dirname($_SERVER['SCRIPT_NAME'] ?? '/')), '/');
    return ($https ? 'https' : 'http') . '://' . ($_SERVER['HTTP_HOST'] ?? 'localhost') . $dir;
}
