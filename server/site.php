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
<meta name="theme-color" content="#05070d">
<link rel="icon" href="corenook.png">
<script>document.documentElement.className='js'</script>
<style>
:root{
  --bg:#05070d; --bg2:#0a0e18; --card:#0f1522; --card2:#151d2e; --line:rgba(255,255,255,.08);
  --text:#f2f5fa; --muted:#93a0b5; --blue:#2b8cf0; --cyan:#3fd0ff; --green:#31d17c; --red:#ff5a4e;
  --grad:linear-gradient(135deg,#1f6fe5 0%,#3fc3ff 100%);
}
*{box-sizing:border-box;margin:0;padding:0}
html{scroll-behavior:smooth}
body{background:var(--bg);color:var(--text);font:16px/1.6 "Segoe UI Variable Text","Segoe UI",system-ui,-apple-system,sans-serif;-webkit-font-smoothing:antialiased;overflow-x:hidden}
a{color:inherit}img{display:block;max-width:100%}
.wrap{width:min(1140px,100% - 40px);margin:0 auto}
@media(prefers-reduced-motion:reduce){html{scroll-behavior:auto}*{animation:none!important;transition:none!important}}

nav{position:fixed;inset:0 0 auto 0;z-index:30;backdrop-filter:blur(18px) saturate(1.4);-webkit-backdrop-filter:blur(18px) saturate(1.4);background:rgba(5,7,13,.68);border-bottom:1px solid var(--line)}
nav .wrap{display:flex;align-items:center;height:64px;gap:28px}
.brand{display:flex;align-items:center;gap:10px;font-weight:700;font-size:18px;letter-spacing:-.3px;text-decoration:none}
.brand img{width:30px;height:30px;border-radius:8px}
nav .links{display:flex;align-items:center;gap:26px;margin-left:auto;font-size:14.5px;color:var(--muted)}
nav .links a{text-decoration:none;transition:color .2s}nav .links a:hover{color:var(--text)}
.btn{display:inline-flex;align-items:center;justify-content:center;gap:9px;border:0;cursor:pointer;font:inherit;font-weight:600;font-size:15px;color:#fff;background:var(--grad);padding:12px 26px;border-radius:999px;text-decoration:none;transition:transform .15s,box-shadow .25s,filter .2s;box-shadow:0 8px 30px rgba(43,140,240,.35)}
.btn:hover{transform:translateY(-1px);filter:brightness(1.08);box-shadow:0 12px 36px rgba(43,140,240,.5)}
.btn:active{transform:scale(.98)}
.btn.ghost{background:rgba(255,255,255,.07);box-shadow:none;border:1px solid var(--line)}
.btn.small{padding:8px 18px;font-size:14px}
nav .links a.btn{color:#fff}
.btn svg{width:18px;height:18px}
@media(max-width:760px){nav .links a:not(.btn){display:none}}

section{padding:100px 0}
.eyebrow{font-size:13px;font-weight:600;letter-spacing:.14em;text-transform:uppercase;color:var(--cyan);margin-bottom:12px}
h1{font-size:clamp(42px,7.2vw,80px);line-height:1.03;letter-spacing:-2.4px;font-weight:800}
h1 span,h2 span{background:var(--grad);-webkit-background-clip:text;background-clip:text;color:transparent}
h2{font-size:clamp(30px,4.6vw,48px);line-height:1.1;letter-spacing:-1.4px;font-weight:800}
.sub{color:var(--muted);max-width:640px;margin-top:16px;font-size:17.5px}
.center{text-align:center}.center .sub{margin-inline:auto}

/* Einblenden beim Scrollen */
.js .reveal{opacity:0;transform:translateY(26px);transition:opacity .8s cubic-bezier(.2,.7,.2,1),transform .8s cubic-bezier(.2,.7,.2,1)}
.js .reveal.in{opacity:1;transform:none}
.reveal.d1{transition-delay:.08s}.reveal.d2{transition-delay:.16s}.reveal.d3{transition-delay:.24s}

footer{border-top:1px solid var(--line);padding:40px 0 50px;color:var(--muted);font-size:14px}
footer .wrap{display:flex;flex-wrap:wrap;gap:18px 30px;align-items:center}
footer .links{display:flex;flex-wrap:wrap;gap:8px 22px;margin-left:auto}
footer a{text-decoration:none}footer a:hover{color:var(--text)}

/* Rechtliche Seiten */
.legal{padding:130px 0 80px}
.legal .wrap{max-width:820px}
.legal h1{font-size:clamp(34px,5vw,52px);letter-spacing:-1.5px;margin-bottom:10px}
.legal .stand{color:var(--muted);font-size:14px;margin-bottom:34px}
.legal h2{font-size:22px;letter-spacing:-.4px;margin:36px 0 10px;font-weight:700}
.legal h3{font-size:17px;margin:22px 0 6px}
.legal p,.legal li{color:#c6cfdc;font-size:16px}
.legal p+p{margin-top:10px}
.legal ul{margin:8px 0 0 22px;display:grid;gap:6px}
.legal .box{background:linear-gradient(180deg,var(--card2),var(--card));border:1px solid var(--line);border-radius:18px;padding:22px 26px;margin-top:12px}
.legal .warn{border-color:rgba(255,179,64,.45);color:#ffd59a}
.legal a{color:#8fd3ff}
</style></head><body>
<nav><div class="wrap">
  <a class="brand" href="<?= $home ? '#top' : 'index.php' ?>"><img src="corenook.png" alt="">Corenook</a>
  <div class="links">
    <a href="<?= $base ?>#funktionen">Funktionen</a>
    <a href="<?= $base ?>#privat">Privatsphäre</a>
    <a href="<?= $base ?>#start">Erste Schritte</a>
    <a href="benchmarks.php">Rangliste</a>
    <a class="btn small" href="<?= $base ?>#download">Herunterladen</a>
  </div>
</div></nav>
<?php }

function site_foot(): void
{ ?>
<footer><div class="wrap">
  <span>Windows 10 oder 11 · x64, ARM64 und 32 Bit · kostenlos · Nutzung auf eigene Verantwortung</span>
  <span>© <?= date('Y') ?> Corenook</span>
  <div class="links">
    <a href="legal.php?p=impressum">Impressum</a>
    <a href="legal.php?p=datenschutz">Datenschutz</a>
    <a href="legal.php?p=nutzung">Nutzungsbedingungen</a>
    <?php $s = site_settings(); if ($s['email'] !== ''): ?><a href="mailto:<?= corenook_h($s['email']) ?>">Kontakt</a><?php endif; ?>
  </div>
</div></footer>
<script>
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
