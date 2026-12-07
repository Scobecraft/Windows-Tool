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
        'disk'   => '<rect x="3" y="4" width="18" height="16" rx="3"/><path d="M3 14h18"/><circle cx="17" cy="17" r=".8" fill="currentColor"/>',
        'broom'  => '<path d="M14 3 9.5 10"/><path d="M6 11h8l3 9H3l3-9Z"/><path d="M8 15v5M12 15v5"/>',
        'shield' => '<path d="M12 3 5 6v5c0 4.5 3 8.4 7 10 4-1.6 7-5.5 7-10V6l-7-3Z"/><path d="m9 12 2 2 4-4"/>',
        'wifi'   => '<path d="M2 9a15 15 0 0 1 20 0"/><path d="M5 12.5a10 10 0 0 1 14 0"/><path d="M8.5 16a5 5 0 0 1 7 0"/><circle cx="12" cy="19.5" r=".9" fill="currentColor"/>',
        'chip'   => '<rect x="6" y="6" width="12" height="12" rx="2"/><rect x="9.5" y="9.5" width="5" height="5" rx="1"/><path d="M9 2v4M15 2v4M9 18v4M15 18v4M2 9h4M2 15h4M18 9h4M18 15h4"/>',
        'refresh'=> '<path d="M20 11a8 8 0 0 0-14.6-4.5L4 8"/><path d="M4 3v5h5"/><path d="M4 13a8 8 0 0 0 14.6 4.5L20 16"/><path d="M20 21v-5h-5"/>',
        'power'  => '<path d="M12 3v8"/><path d="M6.3 6.8a8 8 0 1 0 11.4 0"/>',
        'alert'  => '<path d="M12 3 2 20h20L12 3Z"/><path d="M12 10v4"/><circle cx="12" cy="17" r=".8" fill="currentColor"/>',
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
    return '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">' . ($p[$n] ?? '') . '</svg>';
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
    ['package', 'Werkzeuge', 'Prozesse erklärt bekommen und herausfinden, welches Programm eine Datei sperrt.'],
    ['chip', 'PC-Info & Upgrade-Berater', 'Alle Komponenten, ihr heutiger Wert und welches Upgrade sich wirklich lohnt.'],
    ['refresh', 'Treiber-Updates', 'Neuere Treiber über Windows Update finden und gezielt installieren.'],
    ['alert', 'Fehlerprotokoll', 'Windows-Fehler in einfachen Worten erklärt, mit Tipps zur Lösung.'],
    ['palette', 'Acht Designs', 'Hell oder dunkel, Eisblau bis Graphit – passend zu deinem Setup.'],
];
$sizeMb = $has ? number_format(((int)$cur['size']) / 1048576, 1, ',', '.') : '';
$multi = isset($plat['mac']) || isset($plat['linux']);
$icons = ['check' => 'check', 'overview' => 'temp', 'benchmark' => 'bolt', 'programs' => 'package', 'disks' => 'disk', 'space' => 'pie', 'cleanup' => 'broom', 'fans' => 'fan', 'privacy' => 'shield', 'network' => 'wifi'];
site_head('Corenook – Dein PC. Alles im Blick.', 'Corenook bündelt PC-Check, Temperaturen, Lüftersteuerung, Programme, Speicherplatz, Aufräumen, Reparatur und Datenschutz in einem Programm. Kostenlos, ohne Konto, ohne Cloud.', true);
?>
<style>
/* ---------- Hero ---------- */
.hero{padding:76px 0 0;position:relative}
.hero::before{content:"";position:absolute;inset:0;background-image:linear-gradient(var(--line) 1px,transparent 1px),linear-gradient(90deg,var(--line) 1px,transparent 1px);background-size:44px 44px;mask-image:linear-gradient(to bottom,#000 0,#000 40%,transparent 85%);-webkit-mask-image:linear-gradient(to bottom,#000 0,#000 40%,transparent 85%);opacity:.55;pointer-events:none}
.hero .wrap{position:relative;display:grid;grid-template-columns:1.25fr .9fr;gap:56px;align-items:center}
.hero h1{margin-top:4px}
.lead{max-width:560px;margin:26px 0 34px;font-size:clamp(17px,2vw,19.5px);color:var(--text2)}
.cta{display:flex;gap:10px;flex-wrap:wrap}
.meta{margin-top:18px;color:var(--muted);font:13px var(--mono)}
.meta b{color:var(--text);font-weight:600}
/* Messwert-Anzeige */
.readout{background:var(--ink);color:#e9edf3;border-radius:18px;padding:22px 22px 18px;box-shadow:0 30px 60px -30px rgba(18,20,24,.55),0 0 0 1px rgba(0,0,0,.4);font-family:var(--mono)}
.readout{position:relative;transform-style:preserve-3d;will-change:transform}
.readout::after{content:"";position:absolute;inset:0;border-radius:inherit;pointer-events:none;opacity:0;transition:opacity .3s;background:radial-gradient(420px circle at var(--gx,50%) var(--gy,50%),rgba(255,255,255,.07),transparent 60%)}
.readout.tilt::after{opacity:1}
.readout .rh{display:flex;justify-content:space-between;align-items:center;font-size:11.5px;letter-spacing:.08em;text-transform:uppercase;color:#8a93a3;margin-bottom:14px}
.readout .rh i{display:inline-block;width:7px;height:7px;border-radius:50%;background:#3ddc84;margin-right:7px;box-shadow:0 0 0 3px rgba(61,220,132,.18);animation:blink 1.6s infinite}
@keyframes blink{50%{opacity:.35}}
.rrow{display:grid;grid-template-columns:96px 1fr 74px;gap:14px;align-items:center;padding:11px 0;border-top:1px solid rgba(255,255,255,.08)}
.rrow .n{font-size:13px;color:#aab3c2}
.rrow .v{font-size:22px;font-weight:700;text-align:right;letter-spacing:-.02em;color:#fff}
.rrow .v small{font-size:12px;color:#8a93a3;margin-left:2px}
.rbar{height:8px;border-radius:3px;background:rgba(255,255,255,.07);overflow:hidden}
.rbar b{display:block;height:100%;border-radius:3px;background:linear-gradient(90deg,#3aa0ff,#3ddc84 55%,#ffc04d 80%,var(--heat));background-size:220px 100%;transition:width 1s cubic-bezier(.2,.7,.2,1)}
.readout .spark{margin-top:10px;height:54px;width:100%}
.readout .foot{display:flex;flex-wrap:wrap;gap:4px 12px;justify-content:space-between;font-size:11px;color:#6f7888;margin-top:6px}
/* Screenshot */
.hero .wrap.stage{display:block;margin-top:70px}
.frame{background:var(--ink);border-radius:16px;padding:10px;box-shadow:0 40px 80px -40px rgba(18,20,24,.6)}
.frame .bar3{display:flex;gap:6px;padding:4px 6px 10px}
.frame .bar3 i{width:10px;height:10px;border-radius:50%;background:#3a404b}
.frame img{border-radius:8px;width:100%;height:auto}
.caption{display:flex;justify-content:space-between;gap:20px;flex-wrap:wrap;margin-top:12px;color:var(--muted);font:12.5px var(--mono)}
@media(max-width:940px){.hero .wrap{grid-template-columns:1fr;gap:40px}}

/* ---------- Kennzahlen als Tabelle ---------- */
.spec{display:grid;grid-template-columns:repeat(4,1fr);border-block:1px solid var(--line2);margin-top:80px}
.spec div{padding:26px 22px;border-left:1px solid var(--line)}
.spec div:first-child{border-left:0}
.spec b{display:block;font:700 clamp(28px,3.4vw,40px)/1 var(--mono);letter-spacing:-.04em}
.spec span{display:block;color:var(--muted);font-size:14px;margin-top:10px}
@media(max-width:760px){.spec{grid-template-columns:1fr 1fr}.spec div:nth-child(3){border-left:0}.spec div:nth-child(n+3){border-top:1px solid var(--line)}}

/* ---------- Funktionen: Liste links, Ansicht rechts ---------- */
.fx{display:grid;grid-template-columns:320px 1fr;gap:40px;margin-top:56px;align-items:start}
.fx-nav{display:grid;gap:2px;position:sticky;top:86px}
.fx-nav button{all:unset;cursor:pointer;display:grid;grid-template-columns:34px 1fr;align-items:center;gap:6px;padding:12px 14px;border-radius:10px;color:var(--muted);font-weight:600;font-size:15.5px;transition:background .2s,color .2s}
.fx-nav button span{font:12px var(--mono);color:var(--muted);opacity:.8}
.fx-nav button:hover{background:var(--card);color:var(--text)}
.fx-nav button.on{background:var(--ink);color:#fff}
.fx-nav button.on span{color:#8a93a3}
.fx-nav button:focus-visible{outline:2px solid var(--blue);outline-offset:2px}
.fx-p{display:grid;gap:26px}
.js .fx-p{display:none}.js .fx-p.on{display:grid;animation:fxin .45s cubic-bezier(.2,.7,.2,1)}
@keyframes fxin{from{opacity:0;transform:translateY(10px)}}
.fx-p + .fx-p{margin-top:60px}.js .fx-p + .fx-p{margin-top:0}
.fx-text{display:grid;grid-template-columns:1fr 1fr;gap:10px 40px;align-items:start}
.fx-text .k{grid-column:1/-1;display:flex;align-items:center;gap:10px;font:600 12.5px var(--mono);letter-spacing:.06em;text-transform:uppercase;color:var(--blue)}
.fx-text .k svg{width:20px;height:20px}
.fx-text h3{font-size:clamp(26px,3vw,36px);letter-spacing:-.03em;line-height:1.1}
.fx-text p{color:var(--text2);font-size:16.5px}
.fx-text ul{grid-column:1/-1;list-style:none;display:grid;grid-template-columns:repeat(3,1fr);gap:10px;margin-top:6px}
.fx-text li{background:var(--card);border:1px solid var(--line);border-radius:10px;padding:12px 14px;font-size:14.5px;color:var(--text2);position:relative;padding-left:36px}
.fx-text li::before{content:"";position:absolute;left:13px;top:17px;width:12px;height:7px;border-left:2px solid var(--green);border-bottom:2px solid var(--green);transform:rotate(-45deg)}
@media(max-width:940px){.fx{grid-template-columns:1fr}.fx-nav{position:static;display:flex;overflow-x:auto;gap:6px;padding-bottom:6px}.fx-nav button{white-space:nowrap;grid-template-columns:auto auto}.fx-text{grid-template-columns:1fr}.fx-text ul{grid-template-columns:1fr}}

/* ---------- Mehr: kompakte Tabelle ---------- */
.more{margin-top:120px}
.mgrid{display:grid;grid-template-columns:repeat(3,1fr);margin-top:40px;border-top:1px solid var(--line2)}
.mitem{display:grid;grid-template-columns:40px 1fr;gap:4px 14px;padding:22px 20px 22px 0;border-bottom:1px solid var(--line)}
.mitem:not(:nth-child(3n+1)){padding-left:20px;border-left:1px solid var(--line)}
.mitem i{grid-row:span 2;width:40px;height:40px;border-radius:10px;border:1px solid var(--line2);display:grid;place-items:center;color:var(--text);background:var(--card)}
.mitem i svg{width:20px;height:20px}
.mitem h4{font-size:16px;letter-spacing:-.01em}
.mitem p{color:var(--muted);font-size:14.5px}
@media(max-width:880px){.mgrid{grid-template-columns:1fr}.mitem:not(:nth-child(3n+1)){padding-left:0;border-left:0}}

/* ---------- Privatsphäre: dunkles Band ---------- */
.dark{background:var(--ink);color:#eef1f5;border-block:1px solid var(--line)}
/* Dunkler Modus: dunkle Flächen brauchen eine feine Kante */
html:not([data-theme=light]) .readout,html:not([data-theme=light]) .win,html:not([data-theme=light]) .frame{box-shadow:0 0 0 1px rgba(255,255,255,.08),0 30px 70px -30px rgba(0,0,0,.9)}
html:not([data-theme=light]) .fx-nav button.on{background:var(--ink2);box-shadow:inset 0 0 0 1px var(--line2)}
html:not([data-theme=light]) .hero::before{opacity:.8}
.dark .eyebrow{color:#8a93a3}
.dark .sub{color:#a3acba}
.dark h2 span{color:#6fb4ff}
.pcols{display:grid;grid-template-columns:repeat(3,1fr);gap:0;margin-top:50px;border-top:1px solid rgba(255,255,255,.12)}
.pcols div{padding:28px 28px 6px 0}
.pcols div + div{padding-left:28px;border-left:1px solid rgba(255,255,255,.1)}
.pcols b{display:block;font:600 12px var(--mono);color:#6fb4ff;letter-spacing:.08em;margin-bottom:12px}
.pcols h4{font-size:20px;letter-spacing:-.02em;margin-bottom:8px}
.pcols p{color:#a3acba;font-size:15.5px}
@media(max-width:880px){.pcols{grid-template-columns:1fr}.pcols div + div{padding-left:0;border-left:0;border-top:1px solid rgba(255,255,255,.1)}}

/* ---------- Schritte ---------- */
.steps{display:grid;grid-template-columns:repeat(4,1fr);gap:14px;margin-top:50px;counter-reset:s}
.step{background:var(--card);border:1px solid var(--line);border-radius:var(--radius);padding:24px 22px;counter-increment:s;position:relative}
.step::before{content:"0" counter(s);font:700 13px var(--mono);color:var(--blue);display:block;margin-bottom:22px}
.step h4{font-size:17px;letter-spacing:-.01em;margin-bottom:6px}
.step p{color:var(--muted);font-size:14.5px}
@media(max-width:880px){.steps{grid-template-columns:1fr 1fr}}
@media(max-width:520px){.steps{grid-template-columns:1fr}}

/* ---------- Download ---------- */
.dlgrid{display:grid;grid-template-columns:1.25fr 1fr;gap:16px;margin-top:50px;align-items:stretch}
.win{background:var(--ink);color:#eef1f5;border-radius:20px;padding:34px;display:flex;flex-direction:column}
.win .os svg{width:18px;height:18px;flex:none}
.win .os{display:flex;align-items:center;gap:12px;font:600 12.5px var(--mono);letter-spacing:.08em;text-transform:uppercase;color:#8a93a3}
.win h3{font-size:clamp(30px,3.6vw,42px);letter-spacing:-.035em;margin:14px 0 4px}
.win .m{color:#a3acba;font:13.5px var(--mono)}
.win .btn{margin-top:28px;background:#fff;color:var(--ink);border-color:#fff;font-size:16px;padding:15px 22px}
.win .btn:hover{background:#e9edf3}
.win .alt{display:flex;flex-wrap:wrap;gap:6px 18px;margin-top:14px;font-size:14px}
.win .alt a{color:#9cc9ff}
.win .new{margin-top:26px;border-top:1px solid rgba(255,255,255,.12);padding-top:18px}
.win .new h4{font:600 12px var(--mono);letter-spacing:.08em;text-transform:uppercase;color:#8a93a3;margin-bottom:10px}
.win .new ul{list-style:none;display:grid;gap:7px}
.win .new li{color:#c9d0da;font-size:14.5px;padding-left:18px;position:relative}
.win .new li::before{content:"+";position:absolute;left:0;color:#6fb4ff;font-family:var(--mono)}
.side{display:grid;gap:16px;align-content:start}
.pcard{background:var(--card);border:1px solid var(--line);border-radius:20px;padding:24px}
.pcard .os{font:600 12.5px var(--mono);letter-spacing:.08em;text-transform:uppercase;color:var(--muted);display:flex;justify-content:space-between}
.pcard h4{font-size:22px;letter-spacing:-.02em;margin:8px 0 2px}
.pcard p.s{color:var(--muted);font-size:14px}
.pcard .btn{width:100%;margin-top:16px}
.pcard ul{margin-top:14px;padding-left:18px;color:var(--text2);font-size:13.5px;display:grid;gap:6px}
.pcard a{color:var(--link)}
.pcard code,.help code{font:12.5px var(--mono);background:var(--bg2);padding:1px 6px;border-radius:5px;color:var(--text)}
.soon{border-style:dashed;color:var(--muted)}
.pnote{color:var(--muted);font-size:13.5px}
@media(max-width:880px){.dlgrid{grid-template-columns:1fr}}
/* Hilfe zum Aufklappen */
.help{margin-top:30px;display:grid;gap:10px}
.help details{background:var(--card);border:1px solid var(--line);border-radius:var(--radius);padding:0 22px}
.help summary{cursor:pointer;list-style:none;display:flex;justify-content:space-between;align-items:center;gap:20px;padding:18px 0;font-weight:650;font-size:16px}
.help summary::-webkit-details-marker{display:none}
.help summary::after{content:"+";font:400 22px var(--mono);color:var(--muted);transition:transform .2s}
.help details[open] summary::after{transform:rotate(45deg)}
.help .body{padding:0 0 20px;color:var(--text2);font-size:15px}
.help .body p + p,.help .body ol + p,.help .body p + ol{margin-top:10px}
.help ol{margin-left:20px;display:grid;gap:4px}
.help a{color:var(--link)}
.hash{display:flex;gap:10px;align-items:center;margin:12px 0 4px;background:var(--bg);border:1px solid var(--line);border-radius:10px;padding:10px 12px}
.hash code{flex:1;min-width:0;font:13px/1.4 var(--mono)!important;background:none!important;word-break:break-all}
.hash button{flex:none;border:1px solid var(--line2);border-radius:8px;background:var(--card);color:var(--text);font:600 13px/1 inherit;padding:8px 12px;cursor:pointer}
.hash button:hover{background:var(--bg2)}
.disclaimer{margin-top:30px;border:1px solid var(--warn-line);background:var(--warn-bg);border-radius:var(--radius);padding:22px 24px;color:var(--warn-fg);font-size:14.5px}
.disclaimer h4{font-size:15px;margin-bottom:6px;color:var(--warn-h)}
.disclaimer p + p{margin-top:8px}
.disclaimer a{color:var(--warn-a)}
</style>

<header class="hero" id="top"><div class="wrap">
  <div>
    <div class="eyebrow reveal">Kostenlos · Windows 10 &amp; 11<?= $multi ? ' · macOS · Linux' : '' ?></div>
    <h1 class="reveal d1">Dein PC.<br>Gemessen.<br><span>Verstanden.</span></h1>
    <p class="lead reveal d2">Corenook zeigt dir, was in deinem Rechner passiert – Temperaturen, Laufwerke, Programme, Speicherplatz – und erklärt in klaren Worten, was zu tun ist. Ohne Konto, ohne Cloud, ohne Werbung.</p>
    <div class="cta reveal d3">
      <a class="btn blue" href="#download"><?= ico('down') ?> Herunterladen</a>
      <a class="btn ghost" href="#funktionen">Funktionen ansehen</a>
    </div>
    <div class="meta reveal d3"><?= $has ? 'Version <b>' . corenook_h($cur['version']) . '</b> · ' . $sizeMb . ' MB · ' : '' ?>Deutsch · ohne Anmeldung</div>
  </div>
  <div class="readout reveal d2" aria-label="Beispiel der Live-Anzeige">
    <div class="rh"><span><i></i>Live-Anzeige</span><span>Beispielwerte</span></div>
    <?php foreach ([['cpu', 'Prozessor', 58], ['gpu', 'Grafik', 47], ['board', 'Mainboard', 39], ['ssd', 'SSD', 42]] as [$rid, $rn, $rv]): ?>
    <div class="rrow"><span class="n"><?= $rn ?></span><div class="rbar"><b data-bar="<?= $rid ?>" style="width:<?= $rv ?>%"></b></div><span class="v"><span data-val="<?= $rid ?>"><?= $rv ?></span><small>°C</small></span></div>
    <?php endforeach; ?>
    <svg class="spark" viewBox="0 0 300 54" preserveAspectRatio="none" aria-hidden="true"><polyline id="spark" fill="none" stroke="#3aa0ff" stroke-width="2" stroke-linejoin="round" points=""/></svg>
    <div class="foot"><span>Prozessor · letzte 60 s</span><span>alles im grünen Bereich</span></div>
  </div>
</div>
<div class="wrap stage reveal">
  <div class="frame"><div class="bar3"><i></i><i></i><i></i></div><img src="img/overview.jpg" alt="Corenook – Übersicht mit Temperaturen" width="1400" height="912"></div>
  <div class="caption"><span>Abb. 1 — Übersicht: Temperaturen, Auslastung und größte Verbraucher</span><span>Dunkles Design</span></div>
</div></header>

<div class="wrap spec">
  <div class="reveal"><b>21</b><span>Bereiche in einem Programm</span></div>
  <div class="reveal d1"><b>0</b><span>Konten, Abos oder Werbung</span></div>
  <div class="reveal d2"><b>100 %</b><span>lokal auf deinem PC</span></div>
  <div class="reveal d3"><b>1 Klick</b><span>zurück zum Originalzustand</span></div>
</div>

<section id="funktionen"><div class="wrap">
  <div class="reveal">
    <div class="eyebrow">Funktionen</div>
    <h2>Ein Programm statt zehn. <em>Ohne Fachchinesisch.</em></h2>
    <p class="sub">Kein Tool für Temperaturen, eins für Updates und ein drittes zum Aufräumen. Corenook macht alles – und erklärt bei jedem Schritt, was passiert.</p>
  </div>
  <div class="fx">
    <div class="fx-nav" role="tablist">
      <?php foreach ($features as $i => [$img, $tag]): ?><button type="button" role="tab" data-fx="<?= $i ?>" class="<?= $i === 0 ? 'on' : '' ?>" aria-selected="<?= $i === 0 ? 'true' : 'false' ?>"><span><?= sprintf('%02d', $i + 1) ?></span><?= corenook_h($tag) ?></button><?php endforeach; ?>
    </div>
    <div>
      <?php foreach ($features as $i => [$img, $tag, $title, $text, $bullets]): ?>
      <div class="fx-p<?= $i === 0 ? ' on' : '' ?>" data-fxp="<?= $i ?>" role="tabpanel">
        <div class="fx-text">
          <div class="k"><?= ico($icons[$img]) ?><?= sprintf('%02d', $i + 1) ?> — <?= corenook_h($tag) ?></div>
          <h3><?= corenook_h($title) ?></h3>
          <p><?= corenook_h($text) ?></p>
          <ul><?php foreach ($bullets as $b): ?><li><?= corenook_h($b) ?></li><?php endforeach; ?></ul>
        </div>
        <div class="frame"><img src="img/<?= $img ?>.jpg" alt="Corenook – <?= corenook_h($tag) ?>" loading="lazy" width="1400" height="912"></div>
      </div>
      <?php endforeach; ?>
    </div>
  </div>

  <div class="more reveal">
    <div class="eyebrow">Und außerdem</div>
    <h2>Die kleinen Dinge, <em>die sonst fehlen.</em></h2>
  </div>
  <div class="mgrid">
    <?php foreach ($more as [$i, $t, $d]): ?>
    <div class="mitem reveal"><i><?= ico($i) ?></i><h4><?= corenook_h($t) ?></h4><p><?= corenook_h($d) ?></p></div>
    <?php endforeach; ?>
  </div>
</div></section>

<section id="privat" class="dark"><div class="wrap">
  <div class="reveal">
    <div class="eyebrow">Privatsphäre</div>
    <h2>Deine Daten bleiben <span>bei dir.</span></h2>
    <p class="sub">Messwerte, Berichte und Einstellungen liegen nur auf deinem PC. Corenook spricht nur mit dem Internet, wenn du es willst.</p>
  </div>
  <div class="pcols">
    <div class="reveal"><b>01 / LOKAL</b><h4>Läuft auf deinem PC</h4><p>Keine Cloud, kein Konto. Messwerte und Langzeittests verlassen deinen Rechner nicht.</p></div>
    <div class="reveal d1"><b>02 / KEIN TRACKING</b><h4>Nur das Nötigste</h4><p>Die Update-Prüfung sendet nur Version und eine zufällige ID – und lässt sich ganz abschalten.</p></div>
    <div class="reveal d2"><b>03 / UMKEHRBAR</b><h4>Alles rückgängig</h4><p>Vor Änderungen an Windows legt Corenook einen Wiederherstellungspunkt an. Ein Klick stellt alles zurück.</p></div>
  </div>
</div></section>

<section id="start"><div class="wrap">
  <div class="reveal">
    <div class="eyebrow">So geht's</div>
    <h2>In zwei Minuten startklar.</h2>
    <p class="sub">Keine Anmeldung, kein Schnickschnack.</p>
  </div>
  <div class="steps">
    <div class="step reveal"><h4>Herunterladen</h4><p>Das Setup ist rund <?= $sizeMb !== '' ? $sizeMb : '6' ?> MB groß.</p></div>
    <div class="step reveal d1"><h4>Installieren &amp; Design wählen</h4><p>Hell oder dunkel, viele Farbschemas – das Setup zeigt sie dir live.</p></div>
    <div class="step reveal d2"><h4>Sensortreiber bestätigen</h4><p>Windows fragt einmal nach – nötig für Prozessor- und Mainboard-Werte.</p></div>
    <div class="step reveal d3"><h4>Loslegen</h4><p>Corenook erklärt dir beim ersten Start das Wichtigste.</p></div>
  </div>
</div></section>

<section id="download" style="padding-top:20px"><div class="wrap">
  <div class="reveal">
    <div class="eyebrow">Herunterladen</div>
    <h2>Hol dir Corenook. <em>Kostenlos.</em></h2>
    <p class="sub">Updates kommen automatisch – du musst nichts weiter tun.</p>
  </div>
  <div class="dlgrid">
    <div class="win reveal">
      <div class="os"><?= ico('monitor') ?> Windows 10 &amp; 11 · x64, ARM64, 32 Bit</div>
      <?php if ($has): ?>
        <h3>Corenook <?= corenook_h($cur['version']) ?></h3>
        <div class="m"><?= $sizeMb ?> MB · <?= corenook_h(date('d.m.Y', strtotime((string)$cur['date']))) ?></div>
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
        <div class="m">Die erste Version wird gerade vorbereitet.</div>
      <?php endif; ?>
    </div>
    <div class="side">
      <?php if (isset($plat['mac'])): $m = $plat['mac']; ?>
      <div class="pcard reveal d1">
        <div class="os"><span>macOS</span><span>v<?= corenook_h($m['version']) ?></span></div>
        <h4>Für Mac</h4>
        <p class="s">Apple Silicon (M1–M4) und Intel · <?= $mb($m['size']) ?> MB</p>
        <a class="btn ghost" href="?dl=mac"><?= ico('down') ?> Für Mac herunterladen</a>
        <ul>
          <li>Vorher installieren (kostenlos): <a href="https://brew.sh/de/" target="_blank" rel="noopener noreferrer">Homebrew</a>, <a href="https://www.xquartz.org" target="_blank" rel="noopener noreferrer">XQuartz</a> (danach einmal <b>ab- und wieder anmelden</b>) und – nur bei Intel-Macs – <a href="https://www.mono-project.com/download/stable/" target="_blank" rel="noopener noreferrer">Mono</a>.</li>
          <li>Corenook.app in „Programme“ ziehen und öffnen. Blockiert macOS den Start, weil die App nicht von Apple beglaubigt ist: Systemeinstellungen → Datenschutz &amp; Sicherheit → ganz unten <b>Dennoch öffnen</b> (bis macOS 14 geht auch <b>Rechtsklick → Öffnen</b>).</li>
          <li>Beim ersten Start auf <b>„Jetzt einrichten“</b> klicken: Im Terminal wird einmalig die Grafikbibliothek gebaut (einige Minuten). Steht dort „Fertig!“, Corenook erneut öffnen.</li>
          <li>Startet es trotzdem nicht, zeigt Corenook den Grund an. Das Protokoll liegt unter <code>~/Library/Logs/Corenook/start.log</code>.</li>
        </ul>
      </div>
      <?php endif; ?>
      <?php if (isset($plat['linux'])): $l = $plat['linux']; ?>
      <div class="pcard reveal d2">
        <div class="os"><span>Linux</span><span>v<?= corenook_h($l['version']) ?></span></div>
        <h4>Für Linux</h4>
        <p class="s">Ubuntu, Debian, Fedora, Arch u. a. · <?= $mb($l['size']) ?> MB</p>
        <a class="btn ghost" href="?dl=linux"><?= ico('down') ?> Für Linux herunterladen</a>
        <ul>
          <li>Mono installieren: <code>sudo apt install mono-complete</code></li>
          <li>Entpacken, dann <code>./install.sh</code> – danach steht Corenook im Startmenü.</li>
          <li>SSD-Gesundheit: <code>sudo apt install smartmontools</code></li>
        </ul>
      </div>
      <?php endif; ?>
      <?php if (!$multi): ?><div class="pcard soon reveal d1"><div class="os"><span>macOS · Linux</span></div><h4>In Vorbereitung</h4><p class="s">Versionen für Mac und Linux folgen.</p></div><?php endif; ?>
      <?php if ($multi): ?><p class="pnote reveal">Auf macOS und Linux gibt es Sensoren, Auslastung, Akku, PC-Info, Laufwerke, Aufräumen, Netzwerk, Speedtest und Benchmark. Windows-Funktionen wie Treiber, Datenschutz oder Lüftersteuerung fehlen dort.</p><?php endif; ?>
    </div>
  </div>

  <?php if ($has): ?>
  <div class="help">
    <?php if (!empty($cur['sha256'])): ?>
    <details class="reveal">
      <summary>Datei prüfen (SHA-256-Prüfsumme)</summary>
      <div class="body">
        <p>Unter Windows in der PowerShell: <code>Get-FileHash .\<?= corenook_h(basename((string)$cur['url'])) ?></code> – das Ergebnis muss mit diesem Wert übereinstimmen:</p>
        <div class="hash"><code id="sha"><?= corenook_h($cur['sha256']) ?></code><button type="button" onclick="navigator.clipboard&&navigator.clipboard.writeText(document.getElementById('sha').textContent).then(()=>{this.textContent='Kopiert ✓';setTimeout(()=>this.textContent='Kopieren',1600)})">Kopieren</button></div>
        <p><a href="https://www.virustotal.com/gui/file/<?= corenook_h($cur['sha256']) ?>" target="_blank" rel="noopener noreferrer">Bei VirusTotal prüfen ↗</a></p>
      </div>
    </details>
    <?php endif; ?>
    <details class="reveal">
      <summary>„Der Computer wurde durch Windows geschützt“</summary>
      <div class="body">
        <p>Diese Meldung von Microsoft Defender SmartScreen erscheint bei Programmen, die Windows noch nicht oft gesehen hat oder die (noch) kein kostenpflichtiges Code-Signing-Zertifikat haben. Sie bedeutet <b>nicht</b>, dass ein Virus gefunden wurde.</p>
        <ol>
          <li>Klicke auf <b>Weitere Informationen</b>.</li>
          <li>Prüfe, dass als App <b>Corenook-Setup-<?= corenook_h($cur['version']) ?>.exe</b> angezeigt wird.</li>
          <li>Klicke auf <b>Trotzdem ausführen</b>.</li>
        </ol>
      </div>
    </details>
    <details class="reveal" id="blockiert">
      <summary>Der Download wird blockiert</summary>
      <div class="body">
        <p>Neue Programme ohne kostenpflichtige Signatur stuft der Browser oder Microsoft Defender manchmal vorsichtshalber als „ungewöhnlich“ ein. Das ist kein Virenfund. Prüfe im Zweifel zuerst die Prüfsumme oder VirusTotal.</p>
        <p><b>Microsoft Edge</b> („wird nicht häufig heruntergeladen“):</p>
        <ol><li>Downloads öffnen (<b>Strg + J</b>).</li><li>Bei Corenook auf <b>…</b> → <b>Beibehalten</b>.</li><li>Falls gefragt: <b>Weitere anzeigen</b> → <b>Trotzdem beibehalten</b>.</li></ol>
        <p><b>Google Chrome</b> („Verdächtige Datei“):</p>
        <ol><li>Downloads öffnen (<b>Strg + J</b>).</li><li>Bei Corenook auf <b>Trotzdem herunterladen</b> bzw. <b>Beibehalten</b>.</li></ol>
        <p><b>Microsoft Defender</b> hat die Datei entfernt:</p>
        <ol><li>Windows-Sicherheit → <b>Viren- &amp; Bedrohungsschutz</b> → <b>Schutzverlauf</b>.</li><li>Eintrag öffnen und prüfen. Nur wenn es eindeutig die Corenook-Datei von dieser Seite ist: <b>Aktionen → Zulassen</b> bzw. <b>Wiederherstellen</b>.</li><li>Alternativ die ZIP-Datei<?= isset($plat['portable']) ? ' oder die Version ohne Installation' : '' ?> probieren.</li></ol>
        <p><b>Fehlalarm melden:</b> Lade die Datei bei <a href="https://www.microsoft.com/en-us/wdsi/filesubmission" target="_blank" rel="noopener noreferrer">Microsoft Security Intelligence ↗</a> hoch, wähle „Home customer“ und als Grund <b>„Incorrectly detected as malware/malicious“</b>. Microsoft nimmt die Erkennung nach der Prüfung meist innerhalb weniger Tage zurück.</p>
        <p>Bitte schalte für Corenook nicht den Virenschutz ab – das ist nicht nötig.</p>
      </div>
    </details>
  </div>
  <?php endif; ?>

  <div class="disclaimer reveal">
    <h4>Haftungsausschluss</h4>
    <p>Corenook wird kostenlos und ohne Gewähr bereitgestellt. Die Nutzung erfolgt auf eigene Verantwortung. Viele Funktionen ändern Windows-Einstellungen, Treiber, Programme oder Dateien. Lies bei allem, wo du dir nicht sicher bist, zuerst die Erklärung in Corenook und lege vor Änderungen einen <b>Wiederherstellungspunkt</b> und eine Sicherung deiner wichtigen Dateien an.</p>
    <p>Für Schäden an Hardware, Software oder Daten, für Datenverlust oder Ausfälle, die durch die Nutzung von Corenook entstehen, wird keine Haftung übernommen. Das gilt nicht bei Vorsatz oder grober Fahrlässigkeit, bei Verletzung von Leben, Körper oder Gesundheit und in anderen Fällen, in denen die Haftung gesetzlich nicht ausgeschlossen werden kann (z. B. nach dem Produkthaftungsgesetz). Mehr in den <a href="legal.php?p=nutzung">Nutzungsbedingungen</a>.</p>
  </div>
</div></section>

<script>
(function(){
  // Funktionen umschalten
  var tabs=[].slice.call(document.querySelectorAll('[data-fx]')), panels=[].slice.call(document.querySelectorAll('[data-fxp]'));
  tabs.forEach(function(t){t.addEventListener('click',function(){
    var i=t.getAttribute('data-fx');
    tabs.forEach(function(x){var on=x===t;x.classList.toggle('on',on);x.setAttribute('aria-selected',on?'true':'false')});
    panels.forEach(function(p){p.classList.toggle('on',p.getAttribute('data-fxp')===i)});
  })});
  // „Download blockiert?“ klappt die Hilfe auf
  function openHash(){var d=document.getElementById(location.hash.slice(1));if(d&&d.tagName==='DETAILS'){d.open=true}}
  window.addEventListener('hashchange',openHash);openHash();
  // Beispielwerte der Live-Anzeige leicht bewegen
  var base={cpu:58,gpu:47,board:39,ssd:42},cur={},hist=[];
  for(var k in base)cur[k]=base[k];
  for(var i=0;i<40;i++)hist.push(base.cpu+Math.sin(i/3)*3);
  function draw(){var pts=hist.map(function(v,i){return (i/(hist.length-1)*300).toFixed(1)+','+(54-(v-35)/40*54).toFixed(1)}).join(' ');var s=document.getElementById('spark');if(s)s.setAttribute('points',pts);}
  function tick(){
    for(var k in base){cur[k]+= (base[k]-cur[k])*.25+(Math.random()-.5)*(k==='cpu'?5:2.4);
      var v=Math.round(cur[k]),e=document.querySelector('[data-val="'+k+'"]'),b=document.querySelector('[data-bar="'+k+'"]');
      if(e)e.textContent=v; if(b)b.style.width=Math.max(8,Math.min(100,v))+'%';}
    hist.push(cur.cpu);hist.shift();draw();
  }
  draw();
  // Anzeige neigt sich zur Seite des Mauszeigers
  var ro=document.querySelector('.readout'),fine=window.matchMedia&&window.matchMedia('(hover: hover) and (pointer: fine)').matches,calm=window.matchMedia&&window.matchMedia('(prefers-reduced-motion: reduce)').matches;
  if(ro&&fine&&!calm){
    var raf=0;
    ro.addEventListener('mousemove',function(e){
      var r=ro.getBoundingClientRect(),x=(e.clientX-r.left)/r.width,y=(e.clientY-r.top)/r.height;
      cancelAnimationFrame(raf);raf=requestAnimationFrame(function(){
        ro.classList.add('tilt');
        ro.style.transition='transform .12s ease-out';
        ro.style.transform='perspective(900px) rotateX('+((.5-y)*10).toFixed(2)+'deg) rotateY('+((x-.5)*12).toFixed(2)+'deg) scale(1.015)';
        ro.style.setProperty('--gx',(x*100).toFixed(1)+'%');ro.style.setProperty('--gy',(y*100).toFixed(1)+'%');
      });
    });
    ro.addEventListener('mouseleave',function(){
      cancelAnimationFrame(raf);ro.classList.remove('tilt');
      ro.style.transition='transform .5s cubic-bezier(.2,.7,.2,1)';ro.style.transform='perspective(900px) rotateX(0) rotateY(0)';
    });
  }
  if(!window.matchMedia||!window.matchMedia('(prefers-reduced-motion: reduce)').matches)setInterval(tick,1400);
})();
</script>
<?php site_foot();
