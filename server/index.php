<?php
// Öffentliche Startseite mit Download der aktuellen Corenook-Version.
declare(strict_types=1);
require __DIR__ . '/site.php';
$cur = latest('stable');
$has = $cur && !empty($cur['version']) && is_file(__DIR__ . '/' . ($cur['url'] ?? ''));
$zipOk = $has && !empty($cur['zip']) && is_file(__DIR__ . '/' . $cur['zip']);
$plat = [];
foreach (array_keys(CORENOOK_PLATFORMS) as $p) { $j = platform_latest($p); if ($j) $plat[$p] = $j; }
if (isset($_GET['dl']))
{
    // ?dl=1 → ZIP mit dem Setup (wenn vorhanden), ?dl=exe → Setup direkt, ?dl=mac / linux / portable → Paket
    $d = (string)$_GET['dl']; $to = null; $v = '';
    if (isset($plat[$d])) { $to = $plat[$d]['url']; $v = $d . '-' . $plat[$d]['version']; }
    elseif ($has) { $to = ($d !== 'exe' && $zipOk) ? $cur['zip'] : $cur['url']; $v = (string)$cur['version']; }
    if ($to !== null) { try { stats_count_download($v); } catch (Throwable $e) {} header('Location: ' . $to); exit; }
}
$mb = fn($b) => number_format(((int)$b) / 1048576, 1, ',', '.');

/** Kleine Linien-Icons (24×24, Strich in Weiß). */
function ico(string $n): string
{
    $p = [
        'temp'   => '<path d="M14 14.8V5a2 2 0 1 0-4 0v9.8a4 4 0 1 0 4 0Z"/><path d="M12 9v7"/>',
        'bolt'   => '<path d="M13 3 4 14h7l-1 7 9-11h-7l1-7Z"/>',
        'disk'   => '<rect x="3" y="4" width="18" height="16" rx="3"/><path d="M3 14h18"/><circle cx="17" cy="17" r=".8" fill="#fff"/>',
        'broom'  => '<path d="M14 3 9.5 10"/><path d="M6 11h8l3 9H3l3-9Z"/><path d="M8 15v5M12 15v5"/>',
        'shield' => '<path d="M12 3 5 6v5c0 4.5 3 8.4 7 10 4-1.6 7-5.5 7-10V6l-7-3Z"/><path d="m9 12 2 2 4-4"/>',
        'wifi'   => '<path d="M2 9a15 15 0 0 1 20 0"/><path d="M5 12.5a10 10 0 0 1 14 0"/><path d="M8.5 16a5 5 0 0 1 7 0"/><circle cx="12" cy="19.5" r=".9" fill="#fff"/>',
        'chip'   => '<rect x="6" y="6" width="12" height="12" rx="2"/><rect x="9.5" y="9.5" width="5" height="5" rx="1"/><path d="M9 2v4M15 2v4M9 18v4M15 18v4M2 9h4M2 15h4M18 9h4M18 15h4"/>',
        'refresh'=> '<path d="M20 11a8 8 0 0 0-14.6-4.5L4 8"/><path d="M4 3v5h5"/><path d="M4 13a8 8 0 0 0 14.6 4.5L20 16"/><path d="M20 21v-5h-5"/>',
        'power'  => '<path d="M12 3v8"/><path d="M6.3 6.8a8 8 0 1 0 11.4 0"/>',
        'alert'  => '<path d="M12 3 2 20h20L12 3Z"/><path d="M12 10v4"/><circle cx="12" cy="17" r=".8" fill="#fff"/>',
        'fan'    => '<circle cx="12" cy="12" r="2"/><path d="M12 10c0-4 1-7 4-7 2 0 3 2 2 4l-4 3"/><path d="M14 12c4 0 7 1 7 4 0 2-2 3-4 2l-3-4"/><path d="M12 14c0 4-1 7-4 7-2 0-3-2-2-4l4-3"/><path d="M10 12c-4 0-7-1-7-4 0-2 2-3 4-2l3 4"/>',
        'palette'=> '<path d="M12 3a9 9 0 1 0 0 18c1.3 0 2-.8 2-1.8 0-1.4-1.2-1.7-1.2-3 0-1 .8-1.7 1.8-1.7H17a4 4 0 0 0 4-4C21 6.4 17 3 12 3Z"/><circle cx="7.5" cy="11" r="1"/><circle cx="10" cy="7" r="1"/><circle cx="15" cy="7" r="1"/>',
        'home'   => '<path d="M4 10.5 12 4l8 6.5V20H4v-9.5Z"/><path d="M10 20v-5h4v5"/>',
        'user'   => '<circle cx="12" cy="8" r="4"/><path d="M4 21a8 8 0 0 1 16 0"/><path d="m4 4 16 16"/>',
        'undo'   => '<path d="M9 14 4 9l5-5"/><path d="M4 9h11a5 5 0 0 1 0 10h-3"/>',
        'down'   => '<path d="M12 4v11"/><path d="m7 10 5 5 5-5"/><path d="M5 20h14"/>',
        'check'  => '<circle cx="12" cy="12" r="9"/><path d="m8 12.5 3 3 5-6"/>',
        'package'=> '<path d="m12 3 8 4.5v9L12 21l-8-4.5v-9L12 3Z"/><path d="m4 7.5 8 4.5 8-4.5"/><path d="M12 12v9"/>',
        'pie'    => '<path d="M12 3a9 9 0 1 0 9 9h-9V3Z"/><path d="M15 3.5A9 9 0 0 1 20.5 9H15V3.5Z"/>',
        'lock'   => '<rect x="5" y="11" width="14" height="10" rx="2"/><path d="M8 11V8a4 4 0 0 1 8 0v3"/>',
        'wrench' => '<path d="M14.5 6.5a4 4 0 0 0 5 5L12 19a2.1 2.1 0 0 1-3-3l7.5-7.5a4 4 0 0 1-2-2Z"/>',
        'monitor'=> '<rect x="3" y="4" width="18" height="12" rx="2"/><path d="M12 16v4"/><path d="M8 20h8"/>',
        'phone'  => '<rect x="7" y="2.5" width="10" height="19" rx="2.5"/><path d="M11 18h2"/>',
        'globe'  => '<circle cx="12" cy="12" r="9"/><path d="M3 12h18"/><path d="M12 3a14 14 0 0 1 0 18a14 14 0 0 1 0-18Z"/>',
        'rocket' => '<path d="M5 15c-1.5 1.5-2 4-2 6 2 0 4.5-.5 6-2"/><path d="M9 15 6 12c2-5 6-9 13-9 0 7-4 11-9 13l-1-1Z"/><circle cx="14.5" cy="9.5" r="1.5"/>',
    ];
    return '<svg viewBox="0 0 24 24" fill="none" stroke="#fff" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">' . ($p[$n] ?? '') . '</svg>';
}

$features = [
    ['check', 'PC-Check', 'Ein Klick. Alles geprüft.', 'Corenook prüft in rund einer Minute Temperaturen, Laufwerke, Speicherplatz, Sicherheit, Updates, Autostart und Fehlerprotokoll – und sagt dir mit einer klaren Note, was zu tun ist.',
        ['Note von 0 bis 100 mit verständlicher Bewertung', 'Das Wichtigste steht oben – mit direktem Knopf zur Lösung', 'Alles, was in Ordnung ist, siehst du ebenfalls']],
    ['overview', 'Live-Übersicht', 'Temperaturen, die du verstehst.', 'Prozessor, Grafikkarte, Mainboard und SSD auf einen Blick – mit klarer Bewertung statt kryptischer Sensornamen. Corenook warnt dich, bevor es zu heiß wird.',
        ['Echtzeit-Werte für alle wichtigen Bauteile', 'Warnung im Infobereich bei Überhitzung', 'In-Game-Overlay mit Temperaturen und Bildrate']],
    ['benchmark', 'Benchmark & Langzeittest', 'Weiß, ob deine Kühlung mithält.', 'Lastet Prozessor, Arbeitsspeicher und Grafikkarte gezielt aus oder zeichnet im Hintergrund auf, während du ganz normal spielst und arbeitest.',
        ['Punkte für jede Komponente und eine ehrliche Kühlungs-Bewertung', 'Bricht automatisch ab, wenn es zu heiß wird', 'Bericht mit Zeitachse – auch als PDF']],
    ['programs', 'Programme', 'Aktuell halten, sauber entfernen.', 'Corenook findet veraltete Programme und aktualisiert sie mit einem Klick über den Windows-Paketmanager. Beim Deinstallieren sucht es zurückgebliebene Ordner und Registry-Einträge.',
        ['„Alle aktualisieren“ ohne Webseiten-Suche', 'Restesuche nach dem Deinstallieren', 'Programme-Paket: neuen PC in einem Rutsch einrichten']],
    ['disks', 'Laufwerke', 'Bevor die SSD stirbt, weißt du es.', 'Gesundheit, Lebensdauer und SMART-Werte aller SSDs und Festplatten – verständlich erklärt. Dazu ein Geschwindigkeitstest für sequenzielles und zufälliges Lesen und Schreiben.',
        ['Zustand in Prozent und in Worten', 'Warnung bei ersetzten oder unsicheren Sektoren', 'Lese- und Schreibtest direkt eingebaut']],
    ['space', 'Speicherplatz', 'Wo ist mein Speicher hin?', 'Die Speicherplatz-Analyse zeigt die größten Ordner als Kacheln – klicke dich hinein, bis du den Platzfresser gefunden hast. Dazu: die größten Dateien und doppelte Dateien.',
        ['Kachel-Ansicht zum Hineinklicken', 'Größte Dateien mit Erklärung (z. B. Ruhezustand)', 'Doppelte Dateien finden']],
    ['cleanup', 'Aufräumen', 'Platz schaffen, ohne Risiko.', 'Temporäre Dateien, Browser-Zwischenspeicher und Update-Reste finden und löschen. Bei jedem Bereich erklärt Corenook, was genau passiert – und fragt nach, wenn es heikel wird.',
        ['Gefahrlose Bereiche sind vorausgewählt', 'Hinweise und Warnungen bei Spiel-Shadern, Papierkorb & Co.', 'Ein Klick auf „i“ erklärt jede Option']],
    ['fans', 'Lüftersteuerung', 'Leise, wenn es geht. Kühl, wenn es muss.', 'Wähle Leise, Ausgewogen oder Leistung – oder zieh dir deine eigene Lüfterkurve. Beim Beenden oder bei einem Fehler übernimmt sofort wieder das BIOS.',
        ['Profile für CPU-, Gehäuse- und Grafikkarten-Lüfter', 'Eigene Kurve per Maus (Ansicht „Erweitert“)', 'Sicherheitsnetz: kurz vor der Warnschwelle immer 100 %']],
    ['privacy', 'Datenschutz', 'Windows, aber leiser.', 'KI-Funktionen, Telemetrie und Werbung mit offiziellen Windows-Richtlinien abschalten. Grün heißt empfohlen und ohne Nachteile.',
        ['Copilot, Recall und Werbung abschaltbar', 'Automatischer Wiederherstellungspunkt vor jeder Änderung', '„Alles zurücksetzen“ stellt den Originalzustand her']],
    ['network', 'Netzwerk', 'Was hängt eigentlich in deinem WLAN?', 'Ein Speedtest misst deine echte Internet-Geschwindigkeit. Der Netzwerk-Scanner zeigt jedes Gerät im Heimnetz mit Name, Hersteller und Diensten.',
        ['Download, Upload und Ping', 'Alle Geräte im Netz auf einen Blick', 'Freigaben, Drucker und Fernzugriff erkennen']],
];
$more = [
    ['lock', 'Sicherheits-Check', 'Virenschutz, Firewall, Updates, BitLocker und Fernzugriff – mit Knopf zum Beheben.'],
    ['wrench', 'Reparatur-Assistent', 'Systemdateien prüfen, Windows Update und Netzwerk zurücksetzen – verständlich erklärt.'],
    ['undo', 'Wiederherstellungspunkte', 'Punkte anlegen, ansehen und alte löschen – mit einem Klick zurück zum guten Stand.'],
    ['monitor', 'Hardware-Tests', 'Monitor, Tastatur, Maus, Lautsprecher, Mikrofon, Webcam und Arbeitsspeicher prüfen.'],
    ['rocket', 'Startzeit-Analyse', 'Wie schnell startet dein PC – und welche Programme bremsen ihn aus?'],
    ['globe', 'DNS-Test & WLAN', 'Schnellsten DNS-Server finden und gespeicherte WLAN-Passwörter anzeigen.'],
    ['phone', 'Handy-Ansicht', 'Temperaturen live aufs Handy – QR-Code scannen, fertig. Ideal beim Spielen.'],
    ['wrench', 'Werkzeuge', 'Prozesse erklärt bekommen und herausfinden, welches Programm eine Datei sperrt.'],
    ['chip', 'PC-Info & Upgrade-Berater', 'Alle Komponenten, ihr heutiger Wert und welches Upgrade sich wirklich lohnt.'],
    ['refresh', 'Treiber-Updates', 'Neuere Treiber über Windows Update finden und gezielt installieren.'],
    ['alert', 'Fehlerprotokoll', 'Windows-Fehler in einfachen Worten erklärt, mit Tipps zur Lösung.'],
    ['palette', 'Acht Designs', 'Hell oder dunkel, Eisblau bis Graphit – passend zu deinem Setup.'],
];
$sizeMb = $has ? number_format(((int)$cur['size']) / 1048576, 1, ',', '.') : '';
site_head('Corenook – Dein PC. Alles im Blick.', 'Corenook bündelt PC-Check, Temperaturen, Lüftersteuerung, Programme, Speicherplatz, Aufräumen, Reparatur und Datenschutz für Windows in einem Programm. Kostenlos, ohne Konto, ohne Cloud.', true);
?>
<style>
.hero{position:relative;padding:160px 0 40px;text-align:center;overflow-x:clip}
.hero::before,.hero::after{content:"";position:absolute;border-radius:50%;filter:blur(120px);opacity:.5;z-index:0;animation:float 18s ease-in-out infinite}
.hero::before{width:600px;height:600px;background:#1a5bff;left:-160px;top:-120px}
.hero::after{width:520px;height:520px;background:#14b8e6;right:-140px;top:60px;animation-delay:-9s;opacity:.38}
@keyframes float{50%{transform:translate(50px,40px) scale(1.08)}}
.hero .wrap{position:relative;z-index:1}
.pill{display:inline-flex;gap:9px;align-items:center;font-size:13px;color:#bfe6ff;background:rgba(63,195,255,.1);border:1px solid rgba(63,195,255,.3);padding:6px 15px;border-radius:999px;margin-bottom:28px}
.pill i{width:7px;height:7px;border-radius:50%;background:var(--green);box-shadow:0 0 10px var(--green)}
.lead{max-width:660px;margin:24px auto 36px;font-size:clamp(17px,2.2vw,20px);color:var(--muted)}
.cta{display:flex;gap:12px;justify-content:center;flex-wrap:wrap}
.meta{margin-top:16px;color:var(--muted);font-size:13.5px}
.shot-hero{margin:70px auto 0;max-width:1020px;transform:perspective(1600px) rotateX(8deg) scale(.97);transform-origin:top;transition:transform 1.2s cubic-bezier(.2,.7,.2,1),opacity 1s;opacity:.2}
.shot-hero.in{transform:perspective(1600px) rotateX(0) scale(1);opacity:1}
.window{position:relative;border-radius:14px;overflow:hidden;border:1px solid var(--line);background:#000;box-shadow:0 -10px 120px -30px rgba(43,140,240,.55),0 0 0 1px rgba(255,255,255,.04)}
.window img{width:100%;height:auto}
.hero .window::after{content:"";position:absolute;inset:auto 0 0 0;height:34%;background:linear-gradient(to bottom,transparent,var(--bg) 94%);pointer-events:none}
.facts{display:grid;grid-template-columns:repeat(4,1fr);gap:18px;margin-top:-10px}
.fact{text-align:center;padding:10px}
.fact b{display:block;font-size:clamp(26px,3.4vw,38px);letter-spacing:-1px;background:var(--grad);-webkit-background-clip:text;background-clip:text;color:transparent}
.fact span{color:var(--muted);font-size:14.5px}
@media(max-width:700px){.facts{grid-template-columns:1fr 1fr}}

.feature{display:grid;grid-template-columns:1fr 1.3fr;gap:60px;align-items:center;margin-top:110px}
.feature.flip{grid-template-columns:1.3fr 1fr}.feature.flip .text{order:2}
.feature .tag{display:inline-flex;align-items:center;gap:10px;color:var(--cyan);font-weight:600;font-size:14px;margin-bottom:14px}
.feature .tag i{width:34px;height:34px;border-radius:10px;background:var(--grad);display:grid;place-items:center;box-shadow:0 6px 20px rgba(43,140,240,.35)}
.feature .tag svg{width:19px;height:19px}
.feature h3{font-size:clamp(25px,3vw,34px);letter-spacing:-.9px;line-height:1.15;margin-bottom:14px}
.feature p{color:var(--muted);font-size:17px}
.feature ul{list-style:none;margin-top:20px;display:grid;gap:11px}
.feature li{display:flex;gap:11px;color:#cdd6e4;font-size:15.5px}
.feature li::before{content:"";flex:none;width:19px;height:19px;margin-top:3px;border-radius:50%;background:url("data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 24 24' fill='none' stroke='%23fff' stroke-width='3.2' stroke-linecap='round' stroke-linejoin='round'%3E%3Cpath d='m6 12.5 4 4 8-9'/%3E%3C/svg%3E") center/11px no-repeat,var(--grad)}
.feature .window{box-shadow:0 30px 80px -30px rgba(0,0,0,.8),0 0 0 1px rgba(255,255,255,.03);transition:transform .5s cubic-bezier(.2,.7,.2,1)}
.feature .window:hover{transform:translateY(-4px)}
@media(max-width:880px){.feature,.feature.flip{grid-template-columns:1fr;gap:28px;margin-top:70px}.feature.flip .text{order:0}}

.grid3{display:grid;grid-template-columns:repeat(3,1fr);gap:18px;margin-top:54px}
.card{background:linear-gradient(180deg,var(--card2),var(--card));border:1px solid var(--line);border-radius:20px;padding:28px;transition:transform .3s,border-color .3s,box-shadow .3s}
.card:hover{transform:translateY(-4px);border-color:rgba(63,195,255,.45);box-shadow:0 20px 50px -25px rgba(43,140,240,.5)}
.card .ico{width:46px;height:46px;border-radius:13px;background:var(--grad);display:grid;place-items:center;margin-bottom:18px}
.card .ico svg{width:23px;height:23px}
.card h4{font-size:19px;letter-spacing:-.3px;margin-bottom:8px}
.card p{color:var(--muted);font-size:15.5px}
@media(max-width:880px){.grid3{grid-template-columns:1fr}}
.more{margin-top:120px}

.privacy{background:radial-gradient(900px 420px at 50% 0,rgba(43,140,240,.16),transparent),var(--bg2);border-block:1px solid var(--line)}

.steps{display:grid;grid-template-columns:repeat(4,1fr);gap:18px;margin-top:54px;counter-reset:s}
.step{position:relative;background:var(--card);border:1px solid var(--line);border-radius:20px;padding:26px 24px}
.step::before{counter-increment:s;content:counter(s);display:grid;place-items:center;width:36px;height:36px;border-radius:50%;background:var(--grad);font-weight:700;margin-bottom:16px;box-shadow:0 6px 20px rgba(43,140,240,.35)}
.step h4{font-size:17.5px;margin-bottom:6px}
.step p{color:var(--muted);font-size:15px}
@media(max-width:960px){.steps{grid-template-columns:1fr 1fr}}@media(max-width:560px){.steps{grid-template-columns:1fr}}

.dl{position:relative;margin:54px auto 0;max-width:660px;background:linear-gradient(180deg,#121c30,#0c1220);border:1px solid rgba(63,195,255,.35);border-radius:28px;padding:42px;text-align:center;box-shadow:0 30px 100px -30px rgba(43,140,240,.55)}
.dl .logo{width:84px;height:84px;margin:0 auto 18px;filter:drop-shadow(0 10px 30px rgba(43,140,240,.5));animation:bob 5s ease-in-out infinite}
@keyframes bob{50%{transform:translateY(-6px)}}
.dl h3{font-size:27px;letter-spacing:-.6px}
.dl .m{color:var(--muted);margin:6px 0 24px;font-size:15px}
.dl .btn{width:100%;padding:16px;font-size:16px}
.dl .new{text-align:left;margin-top:26px;border-top:1px solid var(--line);padding-top:20px}
.dl .new h4{font-size:15px;margin-bottom:8px}
.dl .new ul{list-style:none;display:grid;gap:6px}
.dl .new li{color:var(--muted);font-size:14.5px;padding-left:16px;position:relative}
.dl .new li::before{content:"";position:absolute;left:2px;top:9px;width:6px;height:6px;border-radius:50%;background:var(--cyan)}
.verify{max-width:660px;margin:22px auto 0;text-align:left;background:var(--card);border:1px solid var(--line);border-radius:18px;padding:22px 24px}
.verify h4{font-size:16px;margin-bottom:4px}
.verify p{color:var(--muted);font-size:14.5px}
.verify .hash{display:flex;gap:10px;align-items:center;margin:14px 0 4px;background:#060910;border:1px solid var(--line);border-radius:12px;padding:10px 12px}
.verify code{flex:1;min-width:0;font:13px/1.4 Consolas,"SF Mono",monospace;color:#d4ddea;word-break:break-all}
.verify button{flex:none;border:0;border-radius:8px;background:rgba(255,255,255,.09);color:var(--text);font:600 13px/1 inherit;padding:8px 12px;cursor:pointer}
.verify button:hover{background:rgba(255,255,255,.16)}
.verify a{color:#8fd3ff}
.verify + .verify{margin-top:14px}
.dl .alt{display:flex;flex-wrap:wrap;justify-content:center;gap:6px 18px;margin-top:12px;font-size:14px}
.dl .alt a{color:#8fd3ff}
.plat{max-width:660px;margin:22px auto 0;display:grid;grid-template-columns:repeat(auto-fit,minmax(280px,1fr));gap:14px}
.pcard{background:var(--card);border:1px solid var(--line);border-radius:18px;padding:22px 24px;text-align:left}
.pcard h4{font-size:18px;display:flex;justify-content:space-between;align-items:baseline;gap:10px}
.pcard h4 span{font-size:13px;font-weight:500;color:var(--muted)}
.pcard p{color:var(--muted);font-size:14px;margin:2px 0 14px}
.pcard .btn{width:100%;justify-content:center}
.pcard ul{margin-top:14px;padding-left:18px;color:var(--muted);font-size:13.5px;display:grid;gap:6px}
.pcard a{color:#8fd3ff}
.pcard code{font:12.5px Consolas,"SF Mono",monospace;color:#d4ddea;background:#060910;padding:1px 5px;border-radius:5px}
.plat .pnote{grid-column:1/-1;color:var(--muted);font-size:13.5px;text-align:center}
.verify p + p{margin-top:8px}
.verify .steps2{margin:10px 0 8px 20px;color:var(--muted);font-size:14.5px;display:grid;gap:4px}
.verify.disclaimer{border-color:rgba(255,196,0,.35);background:linear-gradient(180deg,rgba(255,196,0,.07),var(--card))}
</style>

<header class="hero" id="top"><div class="wrap">
  <div class="pill reveal"><i></i> Kostenlos · für Windows 10 &amp; 11<?= isset($plat['mac']) || isset($plat['linux']) ? ', macOS &amp; Linux' : '' ?><?= $has ? ' · Version ' . corenook_h($cur['version']) : '' ?></div>
  <h1 class="reveal d1">Dein PC.<br><span>Alles im Blick.</span></h1>
  <p class="lead reveal d2">PC-Check, Temperaturen, Lüfter, Programme, Speicherplatz, Reparatur und Datenschutz – in einem ruhigen, schnellen Programm. Ohne Konto, ohne Cloud, ohne Werbung.</p>
  <div class="cta reveal d3">
    <a class="btn" href="#download"><?= ico('down') ?> Corenook herunterladen</a>
    <a class="btn ghost" href="#funktionen">Was kann es?</a>
  </div>
  <div class="shot-hero"><div class="window"><img src="img/overview.jpg" alt="Corenook – Übersicht mit Temperaturen" width="1400" height="912"></div></div>
</div></header>

<div class="wrap facts">
  <div class="fact reveal"><b>21</b><span>Bereiche in einem Programm</span></div>
  <div class="fact reveal d1"><b>0</b><span>Konten, Abos oder Werbung</span></div>
  <div class="fact reveal d2"><b>100 %</b><span>lokal auf deinem PC</span></div>
  <div class="fact reveal d3"><b>1 Klick</b><span>zurück zum Originalzustand</span></div>
</div>

<section id="funktionen"><div class="wrap">
  <div class="center reveal">
    <div class="eyebrow">Funktionen</div>
    <h2>Ein Programm statt <span>zehn</span>.</h2>
    <p class="sub">Schluss mit einem Tool für Temperaturen, einem für Updates und einem dritten zum Aufräumen. Corenook macht alles – verständlich erklärt und ohne Fachchinesisch.</p>
  </div>
  <?php foreach ($features as $i => [$img, $tag, $title, $text, $bullets]): $icons = ['check' => 'check', 'overview' => 'temp', 'benchmark' => 'bolt', 'programs' => 'package', 'disks' => 'disk', 'space' => 'pie', 'cleanup' => 'broom', 'fans' => 'fan', 'privacy' => 'shield', 'network' => 'wifi']; ?>
  <div class="feature<?= $i % 2 ? ' flip' : '' ?>">
    <div class="text reveal">
      <div class="tag"><i><?= ico($icons[$img]) ?></i><?= corenook_h($tag) ?></div>
      <h3><?= corenook_h($title) ?></h3>
      <p><?= corenook_h($text) ?></p>
      <ul><?php foreach ($bullets as $b): ?><li><?= corenook_h($b) ?></li><?php endforeach; ?></ul>
    </div>
    <div class="window reveal d1"><img src="img/<?= $img ?>.jpg" alt="Corenook – <?= corenook_h($tag) ?>" loading="lazy" width="1400" height="912"></div>
  </div>
  <?php endforeach; ?>

  <div class="more center reveal">
    <div class="eyebrow">Und noch mehr</div>
    <h2>Die kleinen Dinge, die fehlen.</h2>
  </div>
  <div class="grid3">
    <?php foreach ($more as $k => [$i, $t, $d]): ?>
    <div class="card reveal d<?= $k % 3 ?>"><div class="ico"><?= ico($i) ?></div><h4><?= corenook_h($t) ?></h4><p><?= corenook_h($d) ?></p></div>
    <?php endforeach; ?>
  </div>
</div></section>

<section id="privat" class="privacy"><div class="wrap">
  <div class="center reveal">
    <div class="eyebrow">Privatsphäre</div>
    <h2>Deine Daten bleiben <span>bei dir</span>.</h2>
    <p class="sub">Alle Messwerte, Berichte und Einstellungen liegen ausschließlich auf deinem PC. Corenook spricht nur mit dem Internet, wenn du es willst.</p>
  </div>
  <div class="grid3">
    <div class="card reveal"><div class="ico"><?= ico('home') ?></div><h4>Läuft auf deinem PC</h4><p>Keine Cloud, kein Konto. Messwerte und Langzeittests verlassen deinen Rechner nicht.</p></div>
    <div class="card reveal d1"><div class="ico"><?= ico('user') ?></div><h4>Kein Tracking</h4><p>Die Update-Prüfung sendet nur Version und eine zufällige ID – und lässt sich ganz abschalten.</p></div>
    <div class="card reveal d2"><div class="ico"><?= ico('undo') ?></div><h4>Alles umkehrbar</h4><p>Vor Änderungen an Windows legt Corenook einen Wiederherstellungspunkt an. Ein Klick stellt alles zurück.</p></div>
  </div>
</div></section>

<section id="start"><div class="wrap">
  <div class="center reveal">
    <div class="eyebrow">Erste Schritte</div>
    <h2>In zwei Minuten startklar.</h2>
    <p class="sub">Keine Anmeldung, keine Adminrechte für die Installation, kein Schnickschnack.</p>
  </div>
  <div class="steps">
    <div class="step reveal"><h4>Herunterladen</h4><p>Das Setup ist rund <?= $sizeMb !== '' ? $sizeMb : '5' ?> MB groß.</p></div>
    <div class="step reveal d1"><h4>Installieren &amp; Design wählen</h4><p>Hell oder dunkel, acht Farbschemas – das Setup zeigt sie dir live.</p></div>
    <div class="step reveal d2"><h4>Sensortreiber bestätigen</h4><p>Windows fragt einmal nach – nötig für Prozessor- und Mainboard-Werte.</p></div>
    <div class="step reveal d3"><h4>Loslegen</h4><p>Corenook erklärt dir beim ersten Start in drei Schritten das Wichtigste.</p></div>
  </div>
</div></section>

<section id="download" class="privacy"><div class="wrap">
  <div class="center reveal">
    <div class="eyebrow">Herunterladen</div>
    <h2>Hol dir <span>Corenook</span>.</h2>
    <p class="sub">Kostenlos für Windows 10 und 11<?= isset($plat['mac']) || isset($plat['linux']) ? ' – und jetzt auch für macOS und Linux' : '' ?>. Updates kommen automatisch.</p>
  </div>
  <div class="dl reveal">
    <img class="logo" src="corenook.png" alt="">
    <?php if ($has): ?>
      <h3>Corenook <?= corenook_h($cur['version']) ?></h3>
      <div class="m">Windows 10/11 · x64, ARM64 und 32 Bit · <?= $sizeMb ?> MB · <?= corenook_h(date('d.m.Y', strtotime((string)$cur['date']))) ?></div>
      <a class="btn" href="?dl=1"><?= ico('down') ?> <?= $zipOk ? 'Setup herunterladen (ZIP)' : 'Setup herunterladen' ?></a>
      <div class="alt">
        <?php if ($zipOk): ?><a href="?dl=exe">Setup direkt als .exe</a><?php endif; ?>
        <?php if (isset($plat['portable'])): ?><a href="?dl=portable">Ohne Installation (ZIP, <?= $mb($plat['portable']['size']) ?> MB)</a><?php endif; ?>
        <a href="#blockiert">Download blockiert?</a>
      </div>
      <?php if (!empty($cur['notes'])): ?>
      <div class="new"><h4>Neu in dieser Version</h4><ul>
        <?php foreach (preg_split('/\n+/', trim($cur['notes'])) as $l): if (trim($l) === '') continue; ?><li><?= corenook_h(ltrim($l, "-*• ")) ?></li><?php endforeach; ?>
      </ul></div>
      <?php endif; ?>
    <?php else: ?>
      <h3>Bald verfügbar</h3>
      <div class="m">Die erste Version wird gerade vorbereitet. Schau bald wieder vorbei.</div>
    <?php endif; ?>
  </div>
  <?php if (isset($plat['mac']) || isset($plat['linux'])): ?>
  <div class="plat reveal">
    <?php if (isset($plat['mac'])): $m = $plat['mac']; ?>
    <div class="pcard">
      <h4>macOS <span>Version <?= corenook_h($m['version']) ?></span></h4>
      <p>Apple Silicon (M1–M4) und Intel · <?= $mb($m['size']) ?> MB</p>
      <a class="btn ghost" href="?dl=mac"><?= ico('down') ?> Für Mac herunterladen</a>
      <ul>
        <li>Braucht <a href="https://www.mono-project.com/download/stable/" target="_blank" rel="noopener noreferrer">Mono</a> und <a href="https://www.xquartz.org" target="_blank" rel="noopener noreferrer">XQuartz</a> (beide kostenlos).</li>
        <li>Corenook.app in „Programme“ ziehen. Beim ersten Start: <b>Rechtsklick → Öffnen → Öffnen</b>. macOS fragt einmal nach, weil die App nicht von Apple beglaubigt ist (Gatekeeper).</li>
        <li>Steht da „beschädigt“: Systemeinstellungen → Datenschutz &amp; Sicherheit → <b>Dennoch öffnen</b>.</li>
      </ul>
    </div>
    <?php endif; ?>
    <?php if (isset($plat['linux'])): $l = $plat['linux']; ?>
    <div class="pcard">
      <h4>Linux <span>Version <?= corenook_h($l['version']) ?></span></h4>
      <p>Ubuntu, Debian, Fedora, Arch u. a. · <?= $mb($l['size']) ?> MB</p>
      <a class="btn ghost" href="?dl=linux"><?= ico('down') ?> Für Linux herunterladen</a>
      <ul>
        <li>Mono installieren: <code>sudo apt install mono-complete</code></li>
        <li>Entpacken, dann <code>./install.sh</code> – Corenook steht danach im Startmenü.</li>
        <li>SSD-Gesundheit: <code>sudo apt install smartmontools</code></li>
      </ul>
    </div>
    <?php endif; ?>
    <p class="pnote">Auf macOS und Linux gibt es Sensoren, Auslastung, Akku, PC-Info, Laufwerke, Aufräumen, Netzwerk, Speedtest und Benchmark. Windows-Funktionen wie Treiber, Datenschutz oder Lüftersteuerung fehlen dort.</p>
  </div>
  <?php endif; ?>
  <?php if ($has && !empty($cur['sha256'])): ?>
  <div class="verify reveal">
    <h4>Datei prüfen</h4>
    <p>Die SHA-256-Prüfsumme des Setups. Unter Windows: <code style="font-size:12.5px">Get-FileHash .\<?= corenook_h(basename((string)$cur['url'])) ?></code> in der PowerShell.</p>
    <div class="hash"><code id="sha"><?= corenook_h($cur['sha256']) ?></code><button type="button" onclick="navigator.clipboard&&navigator.clipboard.writeText(document.getElementById('sha').textContent).then(()=>{this.textContent='Kopiert ✓';setTimeout(()=>this.textContent='Kopieren',1600)})">Kopieren</button></div>
    <p><a href="https://www.virustotal.com/gui/file/<?= corenook_h($cur['sha256']) ?>" target="_blank" rel="noopener noreferrer">Bei VirusTotal prüfen ↗</a></p>
  </div>
  <div class="verify reveal">
    <h4>Hilfe beim Start: „Der Computer wurde durch Windows geschützt“</h4>
    <p>Diese blaue bzw. rote Meldung von Microsoft Defender SmartScreen erscheint bei Programmen, die Windows noch nicht oft gesehen hat oder die (noch) kein kostenpflichtiges Code-Signing-Zertifikat haben. Sie bedeutet <b>nicht</b>, dass ein Virus gefunden wurde.</p>
    <ol class="steps2">
      <li>Klicke in der Meldung auf <b>Weitere Informationen</b> (bei neueren Windows-Versionen steht <b>Trotzdem ausführen</b> direkt da).</li>
      <li>Prüfe, dass als App <b>Corenook-Setup-<?= corenook_h($cur['version']) ?>.exe</b> angezeigt wird.</li>
      <li>Klicke auf <b>Trotzdem ausführen</b>.</li>
    </ol>
    <p>Wer sichergehen will: Prüfsumme oben vergleichen oder die Datei bei VirusTotal prüfen lassen.</p>
  </div>
  <div class="verify reveal" id="blockiert">
    <h4>Hilfe: Der Download wird blockiert</h4>
    <p>Neue Programme ohne kostenpflichtige Signatur stuft der Browser oder Microsoft Defender manchmal vorsichtshalber als „ungewöhnlich“ ein. Das ist kein Virenfund. Prüfe im Zweifel zuerst die Prüfsumme oder VirusTotal (oben).</p>
    <p><b>Microsoft Edge</b> („wird nicht häufig heruntergeladen“ / „wurde blockiert“):</p>
    <ol class="steps2">
      <li>Downloads öffnen (<b>Strg + J</b>).</li>
      <li>Bei Corenook auf <b>…</b> (Weitere Aktionen) → <b>Beibehalten</b>.</li>
      <li>Falls gefragt: <b>Weitere anzeigen</b> → <b>Trotzdem beibehalten</b>.</li>
    </ol>
    <p><b>Google Chrome</b> („Verdächtige Datei“ / „Gefährliche Datei blockiert“):</p>
    <ol class="steps2">
      <li>Downloads öffnen (<b>Strg + J</b>).</li>
      <li>Bei Corenook auf <b>Trotzdem herunterladen</b> bzw. <b>Beibehalten</b> klicken.</li>
    </ol>
    <p><b>Microsoft Defender</b> hat die Datei entfernt („Bedrohung gefunden“):</p>
    <ol class="steps2">
      <li>Windows-Sicherheit öffnen → <b>Viren- &amp; Bedrohungsschutz</b> → <b>Schutzverlauf</b>.</li>
      <li>Den Eintrag zu Corenook öffnen und den Namen der Erkennung prüfen. Nur wenn es eindeutig die Corenook-Datei von dieser Seite ist: <b>Aktionen → Zulassen</b> bzw. <b>Wiederherstellen</b>.</li>
      <li>Alternativ die ZIP-Datei <?= isset($plat['portable']) ? 'oder die Version ohne Installation ' : '' ?>probieren – manche Filter prüfen .exe-Downloads strenger.</li>
    </ol>
    <p><b>Fehlalarm melden:</b> Hilf mit, dass Defender Corenook künftig richtig erkennt. Lade die Datei auf <a href="https://www.microsoft.com/en-us/wdsi/filesubmission" target="_blank" rel="noopener noreferrer">Microsoft Security Intelligence (Datei einreichen) ↗</a> hoch, wähle „Home customer“ und als Grund <b>„Incorrectly detected as malware/malicious“</b>. Microsoft prüft die Datei und nimmt die Erkennung meist innerhalb weniger Tage zurück.</p>
    <p>Bitte schalte für Corenook nicht den Virenschutz ab – das ist nicht nötig.</p>
  </div>
  <?php endif; ?>
  <div class="verify disclaimer reveal">
    <h4>Haftungsausschluss</h4>
    <p>Corenook wird kostenlos und ohne Gewähr bereitgestellt. Die Nutzung erfolgt auf eigene Verantwortung. Viele Funktionen ändern Windows-Einstellungen, Treiber, Programme oder Dateien.</p>
    <p>Lies bei allem, wo du dir nicht sicher bist, zuerst die Erklärung in Corenook (das „i“ bzw. die Beschreibung) und lege vor Änderungen einen <b>Wiederherstellungspunkt</b> und eine Sicherung deiner wichtigen Dateien an.</p>
    <p>Für Schäden an Hardware, Software oder Daten, für Datenverlust oder Ausfälle, die durch die Nutzung von Corenook entstehen, wird keine Haftung übernommen. Das gilt nicht bei Vorsatz oder grober Fahrlässigkeit, bei Verletzung von Leben, Körper oder Gesundheit und in anderen Fällen, in denen die Haftung gesetzlich nicht ausgeschlossen werden kann (z. B. nach dem Produkthaftungsgesetz). Mehr in den <a href="legal.php?p=nutzung">Nutzungsbedingungen</a>.</p>
  </div>
</div></section>

<script>
// Hero-Bild kippt beim Laden sanft nach vorn
window.addEventListener('load',function(){var h=document.querySelector('.shot-hero');setTimeout(function(){h&&h.classList.add('in')},150);});
</script>
<?php site_foot();
