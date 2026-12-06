<?php
// Öffentliche Rangliste der Benchmark-Ergebnisse, die Nutzer freiwillig aus Corenook hochgeladen haben.
// ?k=cpun|cpu1|gpu_fps|mem|combined wählt die Wertung, ?id=… hebt ein eigenes Ergebnis hervor.
declare(strict_types=1);
require __DIR__ . '/site.php';

$k = (string)($_GET['k'] ?? 'cpun');
if (!isset(BENCH_KINDS[$k])) $k = 'cpun';
$id = (string)($_GET['id'] ?? '');
if (!preg_match('/^[0-9a-f]{10}$/', $id)) $id = '';

$all = bench_list();
$list = bench_sorted($all, $k);
$total = count($list);
$top = $list[0]['scores'][$k] ?? 0;
$mine = null; $minePlace = 0;
foreach ($list as $i => $e) if ($e['id'] === $id) { $mine = $e; $minePlace = $i + 1; break; }
// Wenn das eigene Ergebnis in dieser Wertung fehlt (Test übersprungen), die erste Wertung nehmen, in der es vorkommt
if ($id !== '' && !$mine) {
    foreach ($all as $e) if ($e['id'] === $id) {
        foreach (array_keys(BENCH_KINDS) as $kk) if (isset($e['scores'][$kk]) && $kk !== $k) { header('Location: benchmarks.php?k=' . $kk . '&id=' . $id); exit; }
    }
}
$show = array_slice($list, 0, 100);
$h = fn($v) => corenook_h((string)$v);
$link = fn(string $kk) => 'benchmarks.php?k=' . $kk . ($id !== '' ? '&id=' . $id : '');
$unit = BENCH_KINDS[$k]['unit'];
$ago = function (string $t): string {
    $d = time() - strtotime($t);
    if ($d < 3600) return 'gerade eben';
    if ($d < 86400) return 'vor ' . intdiv($d, 3600) . ' Std.';
    if ($d < 86400 * 30) { $n = intdiv($d, 86400); return 'vor ' . $n . ($n === 1 ? ' Tag' : ' Tagen'); }
    return date('d.m.Y', strtotime($t));
};
$row = function (array $e, int $place) use ($k, $top, $id, $h, $ago, $unit): string {
    $v = $e['scores'][$k]; $pct = $top > 0 ? max(2, min(100, $v / $top * 100)) : 0;
    $name = $e['name'] !== '' ? $h($e['name']) : '<span class="anon">Anonym</span>';
    $medal = $place <= 3 ? ' m' . $place : '';
    $spec = $h($e['cpu']) . ($e['gpu'] !== '' ? '<span class="dot">·</span>' . $h($e['gpu']) : '') . ($e['ram'] ? '<span class="dot">·</span>' . (int)$e['ram'] . ' GB RAM' : '');
    return '<div class="br' . ($e['id'] === $id ? ' me' : '') . '"' . ($e['id'] === $id ? ' id="meins"' : '') . '>'
        . '<div class="pl' . $medal . '">' . $place . '</div>'
        . '<div class="who"><div class="nm">' . $name . ($e['id'] === $id ? ' <span class="tag">Dein Ergebnis</span>' : '') . '</div><div class="spec">' . $spec . '</div>'
        . '<div class="bar"><i style="width:' . round($pct, 1) . '%"></i></div></div>'
        . '<div class="val"><b>' . bench_fmt((float)$v, $k) . '</b><span>' . $unit . '</span><small>' . $ago($e['time']) . '</small></div></div>';
};

site_head('Benchmark-Rangliste · Corenook', 'Vergleiche dein Corenook-Benchmark-Ergebnis mit anderen PCs: Prozessor, Grafik und Arbeitsspeicher.');
?>
<style>
.bench{padding:120px 0 80px}
.bench h1{font-size:clamp(34px,5.4vw,58px);letter-spacing:-1.6px;line-height:1.08}
.bench .sub{margin-top:14px}
.tabs{display:flex;flex-wrap:wrap;gap:8px;margin:34px 0 18px}
.tabs a{padding:9px 18px;border-radius:999px;border:1px solid var(--line);background:rgba(255,255,255,.04);color:var(--muted);text-decoration:none;font-size:14.5px;font-weight:600;transition:all .2s}
.tabs a:hover{color:var(--text);border-color:rgba(255,255,255,.2)}
.tabs a.on{background:var(--grad);color:#fff;border-color:transparent;box-shadow:0 6px 22px rgba(43,140,240,.35)}
.mine{display:flex;flex-wrap:wrap;align-items:center;gap:14px 26px;background:linear-gradient(135deg,rgba(31,111,229,.22),rgba(63,195,255,.12));border:1px solid rgba(63,195,255,.35);border-radius:18px;padding:18px 24px;margin-bottom:18px}
.mine .big{font-size:34px;font-weight:800;letter-spacing:-1px}
.mine .big small{font-size:16px;color:var(--muted);font-weight:600;margin-left:6px}
.mine p{color:#c6cfdc;font-size:15px}
.tools{display:flex;gap:12px;align-items:center;margin-bottom:14px;flex-wrap:wrap}
.tools input{flex:1;min-width:220px;background:var(--card);border:1px solid var(--line);border-radius:12px;color:var(--text);font:inherit;font-size:15px;padding:11px 16px;outline:none}
.tools input:focus{border-color:rgba(63,195,255,.6)}
.tools .cnt{color:var(--muted);font-size:14px}
.blist{display:grid;gap:8px}
.br{display:grid;grid-template-columns:54px 1fr auto;gap:16px;align-items:center;background:linear-gradient(180deg,var(--card2),var(--card));border:1px solid var(--line);border-radius:16px;padding:14px 20px}
.br.me{border-color:rgba(63,195,255,.7);box-shadow:0 0 0 1px rgba(63,195,255,.4),0 10px 30px rgba(43,140,240,.2)}
.pl{width:40px;height:40px;border-radius:12px;background:rgba(255,255,255,.06);display:grid;place-items:center;font-weight:800;font-size:15px;color:var(--muted)}
.pl.m1{background:linear-gradient(135deg,#f7c948,#e8a417);color:#2a1b00}
.pl.m2{background:linear-gradient(135deg,#dfe6ef,#a9b4c2);color:#1b222c}
.pl.m3{background:linear-gradient(135deg,#e7a46b,#b86b32);color:#2b1404}
.who{min-width:0}
.nm{font-weight:700;font-size:16px;white-space:nowrap;overflow:hidden;text-overflow:ellipsis}
.anon{color:var(--muted);font-weight:600}
.tag{display:inline-block;margin-left:8px;padding:2px 9px;border-radius:999px;background:rgba(63,195,255,.18);color:#8fd3ff;font-size:12px;font-weight:700;vertical-align:2px}
.spec{color:var(--muted);font-size:13.5px;white-space:nowrap;overflow:hidden;text-overflow:ellipsis}
.dot{margin:0 7px;opacity:.5}
.bar{height:6px;border-radius:99px;background:rgba(255,255,255,.06);margin-top:9px;overflow:hidden}
.bar i{display:block;height:100%;border-radius:99px;background:var(--grad)}
.val{text-align:right;white-space:nowrap;min-width:150px}
.val b{font-size:21px;font-weight:800;letter-spacing:-.4px}
.val span{color:var(--muted);font-size:13px;margin-left:6px}
.val small{display:block;color:var(--muted);font-size:12.5px;opacity:.8}
.empty{background:var(--card);border:1px dashed var(--line);border-radius:18px;padding:40px;text-align:center;color:var(--muted)}
.note{color:var(--muted);font-size:14px;margin-top:22px;max-width:760px}
.gap{color:var(--muted);text-align:center;font-size:14px;padding:2px 0}
@media(max-width:640px){.val{min-width:0}.br{grid-template-columns:40px 1fr;padding:12px 14px}.pl{width:34px;height:34px}.val{grid-column:2;text-align:left}.val small{display:inline;margin-left:8px}}
</style>
<main class="bench"><div class="wrap">
  <div class="eyebrow">Benchmark-Vergleich</div>
  <h1>Wie schnell ist dein PC?</h1>
  <p class="sub">Ergebnisse aus dem Corenook-Benchmark, freiwillig hochgeladen von Nutzern. Starte in Corenook unter <b>Benchmark</b> einen Lauf und klicke danach auf <b>„Ergebnis hochladen“</b>.</p>

  <div class="tabs">
    <?php foreach (BENCH_KINDS as $kk => $d): ?><a href="<?= $h($link($kk)) ?>" class="<?= $kk === $k ? 'on' : '' ?>"><?= $h($d['label']) ?></a><?php endforeach; ?>
  </div>

  <?php if ($mine): ?>
  <div class="mine">
    <div class="big">Platz <?= $minePlace ?><small>von <?= $total ?></small></div>
    <p>Dein Ergebnis: <b><?= bench_fmt((float)$mine['scores'][$k], $k) ?> <?= $h($unit) ?></b><?php if ($total > 1): ?> – schneller als <?= (int)round(($total - $minePlace) / ($total - 1) * 100) ?> % der anderen PCs.<?php endif; ?>
      <?php if ($minePlace > 1): ?><br>Abstand zu Platz 1: <?= (int)round((1 - $mine['scores'][$k] / $top) * 100) ?> %.<?php endif; ?></p>
  </div>
  <?php endif; ?>

  <?php if (!$list): ?>
    <div class="empty">Für „<?= $h(BENCH_KINDS[$k]['label']) ?>“ wurde noch nichts hochgeladen. Sei der Erste!</div>
  <?php else: ?>
    <div class="tools"><input id="q" type="search" placeholder="Nach Prozessor, Grafikkarte oder Name filtern …" autocomplete="off"><span class="cnt" id="cnt"><?= $total ?> Ergebnis<?= $total === 1 ? '' : 'se' ?><?= $total > 100 ? ' · die besten 100' : '' ?></span></div>
    <div class="blist" id="list">
      <?php foreach ($show as $i => $e) echo $row($e, $i + 1); ?>
      <?php if ($mine && $minePlace > 100): ?><div class="gap">…</div><?= $row($mine, $minePlace) ?><?php endif; ?>
    </div>
  <?php endif; ?>
  <p class="note">Höher ist besser. Die Werte hängen auch von Kühlung, Energiesparplan und laufenden Programmen ab. Hochgeladen werden nur die Modelle von Prozessor und Grafikkarte, die Größe des Arbeitsspeichers, die Windows-Version und die Punkte – sowie ein Name, falls du einen angibst.</p>
</div></main>
<script>
(function(){
  var q=document.getElementById('q'); if(!q) return;
  var rows=[].slice.call(document.querySelectorAll('#list .br')), cnt=document.getElementById('cnt'), base=cnt.textContent;
  q.addEventListener('input',function(){
    var t=q.value.trim().toLowerCase(), n=0;
    rows.forEach(function(r){var ok=!t||r.textContent.toLowerCase().indexOf(t)>=0;r.style.display=ok?'':'none';if(ok)n++;});
    cnt.textContent=t?n+' Treffer':base;
  });
  var me=document.getElementById('meins'); if(me&&me.getBoundingClientRect().bottom>window.innerHeight-20) me.scrollIntoView({block:'center'});
})();
</script>
<?php site_foot();
