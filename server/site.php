<?php
// Gemeinsames Layout der öffentlichen Seiten (Startseite, Impressum, Datenschutz, Nutzungsbedingungen)
// und die im Admin einstellbaren Kontaktdaten. Wird nur eingebunden, nie direkt aufgerufen.
declare(strict_types=1);
require_once __DIR__ . '/lib.php';

/** Kontaktdaten und Texte für die rechtlichen Seiten (admin.php → Einstellungen → Rechtliches). */
function site_settings(): array
{
    $defaults = [
        'name' => '', 'street' => '', 'zip_city' => '', 'country' => 'Deutschland',
        'email' => '', 'phone' => '', 'vat_id' => '', 'responsible' => '',
        'authority' => '', 'cloudflare' => true,
        'imprint_extra' => '', 'privacy_extra' => '', 'terms_extra' => '',
        'updated' => '',
    ];
    $f = corenook_data() . '/site.json';
    $s = is_file($f) ? (array)json_decode((string)file_get_contents($f), true) : [];
    return array_merge($defaults, array_intersect_key($s, $defaults));
}
function save_site_settings(array $s): bool
{
    $s['updated'] = date('Y-m-d');
    return corenook_write(corenook_data() . '/site.json', json_encode($s, JSON_PRETTY_PRINT | JSON_UNESCAPED_UNICODE | JSON_UNESCAPED_SLASHES));
}
/** Fehlen Pflichtangaben fürs Impressum? Liefert die fehlenden Felder. */
function site_missing(array $s): array
{
    $m = [];
    foreach (['name' => 'Name', 'street' => 'Straße und Hausnummer', 'zip_city' => 'PLZ und Ort', 'email' => 'E-Mail-Adresse'] as $k => $label)
        if (trim((string)$s[$k]) === '') $m[] = $label;
    return $m;
}
/** Absätze aus freiem Text (Leerzeile trennt Absätze). */
function site_paras(string $t): string
{
    $out = '';
    foreach (preg_split('/\R{2,}/', trim($t)) as $p) if (trim($p) !== '') $out .= '<p>' . nl2br(corenook_h(trim($p))) . '</p>';
    return $out;
}

function site_head(string $title, string $desc, bool $home = false): void
{
    $base = $home ? '' : 'index.php'; ?>
<!doctype html>
<html lang="de"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title><?= corenook_h($title) ?></title>
<meta name="description" content="<?= corenook_h($desc) ?>">
<meta name="theme-color" content="#0e1013">
<link rel="icon" href="corenook.png">
<script>(function(d){d.className='js';var t=null;try{t=localStorage.getItem('cn-theme')}catch(e){}d.setAttribute('data-theme',t==='light'?'light':'dark');})(document.documentElement)</script>
<style>
/* Corenook – helles „Datenblatt“-Design: Papier, Tinte, Messwerte in Monospace, Blau als Signalfarbe */
:root{
  /* Dunkel (Standard) */
  --bg:#0e1013; --bg2:#1c2128; --card:#15191e; --card2:#181c22; --line:rgba(255,255,255,.08); --line2:rgba(255,255,255,.17);
  --text:#eef1f5; --text2:#c7ced8; --muted:#8c94a2; --ink:#1a1f26; --ink2:#222831;
  --blue:#3d8bff; --link:#7db4ff; --cyan:#3d8bff; --green:#3ddc84; --red:#ff6b5b; --heat:#ff6a3d;
  --grad:linear-gradient(90deg,#2f7bf0,#4fb0ff);
  --btn:#eef1f5; --btn-fg:#0e1013; --btn-hover:#ffffff; --nav:rgba(14,16,19,.82); --panel-line:rgba(255,255,255,.09);
  --warn-bg:rgba(255,184,77,.08); --warn-line:rgba(255,184,77,.35); --warn-fg:#f0d9a8; --warn-h:#ffe2a8; --warn-a:#ffc56b;
  --mono:ui-monospace,"JetBrains Mono","Cascadia Mono","SF Mono",Consolas,monospace;
  --radius:14px; color-scheme:dark;
}
html[data-theme=light]{
  /* Hell: Papier, Tinte, Blau als Signalfarbe */
  --bg:#f4f2ee; --bg2:#ebe8e2; --card:#ffffff; --card2:#fbfaf7; --line:rgba(18,20,24,.11); --line2:rgba(18,20,24,.2);
  --text:#121418; --text2:#2e333b; --muted:#646a75; --ink:#121418; --ink2:#1c2027;
  --blue:#1f63d6; --link:#1a5cc8; --cyan:#1f63d6; --green:#13915a; --red:#d6452f;
  --grad:linear-gradient(90deg,#1f63d6,#3aa0ff);
  --btn:#121418; --btn-fg:#ffffff; --btn-hover:#000000; --nav:rgba(244,242,238,.86); --panel-line:rgba(0,0,0,.4);
  --warn-bg:#fff8ea; --warn-line:rgba(214,138,0,.4); --warn-fg:#5c4100; --warn-h:#3d2b00; --warn-a:#8a5a00;
  color-scheme:light;
}
*{box-sizing:border-box;margin:0;padding:0}
html{scroll-behavior:smooth}
body{background:var(--bg);color:var(--text);transition:background-color .25s,color .25s;font:16px/1.6 "Segoe UI Variable Text","Segoe UI",system-ui,-apple-system,"Helvetica Neue",sans-serif;-webkit-font-smoothing:antialiased;overflow-x:hidden}
a{color:inherit}img{display:block;max-width:100%}
.wrap{width:min(1180px,100% - 40px);margin:0 auto}
@media(prefers-reduced-motion:reduce){html{scroll-behavior:auto}*{animation:none!important;transition:none!important}}

nav{position:sticky;top:0;z-index:30;background:var(--nav);backdrop-filter:blur(14px);-webkit-backdrop-filter:blur(14px);border-bottom:1px solid var(--line)}
nav .wrap{display:flex;align-items:center;height:62px;gap:28px}
.brand{display:flex;align-items:center;gap:10px;font-weight:750;font-size:17px;letter-spacing:-.2px;text-decoration:none}
.brand img{width:28px;height:28px;border-radius:7px}
.brand small{font:500 11.5px var(--mono);color:var(--muted);border:1px solid var(--line2);border-radius:6px;padding:1px 6px;margin-left:2px}
nav .links{display:flex;align-items:center;gap:24px;margin-left:auto;font-size:14.5px;color:var(--muted)}
nav .links a{text-decoration:none;transition:color .2s}nav .links a:hover{color:var(--text)}
.btn{display:inline-flex;align-items:center;justify-content:center;gap:9px;border:1px solid var(--btn);cursor:pointer;font:inherit;font-weight:650;font-size:15px;color:var(--btn-fg);background:var(--btn);padding:12px 22px;border-radius:10px;text-decoration:none;transition:transform .15s,background .2s,box-shadow .2s}
.btn:hover{background:var(--btn-hover);box-shadow:0 8px 24px -10px rgba(0,0,0,.6);transform:translateY(-1px)}
.btn:active{transform:scale(.98)}
.btn.blue{background:var(--blue);border-color:var(--blue);color:#fff}.btn.blue:hover{background:#174fb0;border-color:#174fb0}
.btn.ghost{background:transparent;color:var(--text);border-color:var(--line2)}
.btn.ghost:hover{background:var(--card);box-shadow:none}
.btn.small{padding:8px 16px;font-size:14px;border-radius:9px}
nav .links a.btn{color:var(--btn-fg)}
.theme{flex:none;width:38px;height:38px;border-radius:10px;border:1px solid var(--line2);background:transparent;color:var(--text);display:grid;place-items:center;cursor:pointer;transition:background .2s}
.theme:hover{background:var(--card)}
html:not(.js) .theme{display:none}
.theme:focus-visible{outline:2px solid var(--blue);outline-offset:2px}
.theme svg{width:18px;height:18px;fill:none;stroke:currentColor;stroke-width:1.8;stroke-linecap:round;stroke-linejoin:round}
.theme .sun{display:none}html[data-theme=light] .theme .sun{display:block}html[data-theme=light] .theme .moon{display:none}
.btn svg{width:18px;height:18px}
@media(max-width:760px){nav .links a:not(.btn){display:none}nav .wrap{gap:12px}nav .links{gap:8px}}
@media(max-width:380px){.brand small{display:none}}

section{padding:110px 0}
.eyebrow{display:inline-flex;align-items:center;gap:10px;font:600 12.5px var(--mono);letter-spacing:.08em;text-transform:uppercase;color:var(--muted);margin-bottom:16px}
.eyebrow::before{content:"";width:8px;height:8px;border-radius:2px;background:var(--blue)}
h1{font-size:clamp(44px,7vw,86px);line-height:.98;letter-spacing:-.045em;font-weight:800}
h2{font-size:clamp(32px,4.4vw,54px);line-height:1.04;letter-spacing:-.035em;font-weight:800}
h1 span,h2 span{color:var(--blue)}
h1 em,h2 em{font-style:normal;color:var(--muted)}
.sub{color:var(--muted);max-width:620px;margin-top:18px;font-size:18px}
.center{text-align:center}.center .sub{margin-inline:auto}.center .eyebrow{justify-content:center}
.mono{font-family:var(--mono)}

/* Einblenden beim Scrollen */
.js .reveal{opacity:0;transform:translateY(18px);transition:opacity .7s cubic-bezier(.2,.7,.2,1),transform .7s cubic-bezier(.2,.7,.2,1)}
.js .reveal.in{opacity:1;transform:none}
.reveal.d1{transition-delay:.07s}.reveal.d2{transition-delay:.14s}.reveal.d3{transition-delay:.21s}

footer{border-top:1px solid var(--line);padding:36px 0 46px;color:var(--muted);font-size:14px}
footer .wrap{display:flex;flex-wrap:wrap;gap:18px 30px;align-items:center}
footer .links{display:flex;flex-wrap:wrap;gap:8px 22px;margin-left:auto}
footer a{text-decoration:none}footer a:hover{color:var(--text)}
footer .fb{display:flex;align-items:center;gap:10px;font-weight:650;color:var(--text)}
footer .fb img{width:22px;height:22px;border-radius:6px}

/* Rechtliche Seiten */
.legal{padding:80px 0 80px}
.legal .wrap{max-width:820px}
.legal h1{font-size:clamp(34px,5vw,52px);margin-bottom:10px}
.legal .stand{color:var(--muted);font:13.5px var(--mono);margin-bottom:34px}
.legal h2{font-size:22px;letter-spacing:-.4px;margin:36px 0 10px;font-weight:750}
.legal h3{font-size:17px;margin:22px 0 6px}
.legal p,.legal li{color:var(--text2);font-size:16px}
.legal p+p{margin-top:10px}
.legal ul{margin:8px 0 0 22px;display:grid;gap:6px}
.legal .box{background:var(--card);border:1px solid var(--line);border-radius:var(--radius);padding:22px 26px;margin-top:12px}
.legal .warn{border-color:var(--warn-line);background:var(--warn-bg);color:var(--warn-fg)}
.legal a{color:var(--link)}
</style></head><body>
<nav><div class="wrap">
  <a class="brand" href="<?= $home ? '#top' : 'index.php' ?>"><img src="corenook.png" alt="">Corenook<?php $lv = latest('stable'); if ($lv && !empty($lv['version'])): ?><small><?= corenook_h($lv['version']) ?></small><?php endif; ?></a>
  <div class="links">
    <a href="<?= $base ?>#funktionen">Funktionen</a>
    <a href="<?= $base ?>#privat">Privatsphäre</a>
    <a href="<?= $base ?>#start">So geht's</a>
    <a href="benchmarks.php">Rangliste</a>
    <a class="btn small" href="<?= $base ?>#download">Herunterladen</a>
    <button type="button" class="theme" id="themeBtn" aria-label="Hell/Dunkel umschalten" title="Hell/Dunkel umschalten"><svg class="moon" viewBox="0 0 24 24"><path d="M20 14.5A8 8 0 0 1 9.5 4a8 8 0 1 0 10.5 10.5Z"/></svg><svg class="sun" viewBox="0 0 24 24"><circle cx="12" cy="12" r="4"/><path d="M12 2v2M12 20v2M4.9 4.9l1.4 1.4M17.7 17.7l1.4 1.4M2 12h2M20 12h2M4.9 19.1l1.4-1.4M17.7 6.3l1.4-1.4"/></svg></button>
  </div>
</div></nav>
<?php }

function site_foot(): void
{ ?>
<footer><div class="wrap">
  <span class="fb"><img src="corenook.png" alt="">Corenook</span>
  <span>Windows, macOS und Linux · kostenlos · Nutzung auf eigene Verantwortung</span>
  <div class="links">
    <a href="legal.php?p=impressum">Impressum</a>
    <a href="legal.php?p=datenschutz">Datenschutz</a>
    <a href="legal.php?p=nutzung">Nutzungsbedingungen</a>
    <a href="legal.php?p=lizenzen">Open-Source-Lizenzen</a>
    <?php $s = site_settings(); if ($s['email'] !== ''): ?><a href="mailto:<?= corenook_h($s['email']) ?>">Kontakt</a><?php endif; ?>
  </div>
</div></footer>
<script>
// Hell/Dunkel umschalten und merken
(function(){
  var d=document.documentElement,b=document.getElementById('themeBtn'),m=document.querySelector('meta[name=theme-color]');
  function set(t){d.setAttribute('data-theme',t);if(m)m.setAttribute('content',t==='light'?'#f4f2ee':'#0e1013');if(b)b.setAttribute('aria-pressed',t==='light'?'true':'false');}
  set(d.getAttribute('data-theme')||'dark');
  if(b)b.addEventListener('click',function(){var t=d.getAttribute('data-theme')==='light'?'dark':'light';set(t);try{localStorage.setItem('cn-theme',t)}catch(e){}});
})();
// Elemente weich einblenden, sobald sie ins Bild scrollen
(function(){
  var els=document.querySelectorAll('.reveal');
  if(!('IntersectionObserver' in window)){els.forEach(function(e){e.classList.add('in')});return;}
  var io=new IntersectionObserver(function(es){es.forEach(function(e){if(e.isIntersecting){e.target.classList.add('in');io.unobserve(e.target);}})},{threshold:.12,rootMargin:'0px 0px -40px 0px'});
  els.forEach(function(e){io.observe(e)});
})();
</script>
</body></html>
<?php }
