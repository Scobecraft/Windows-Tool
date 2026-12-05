<?php
// Einfache Download-Seite für die aktuelle Tempy-Version.
declare(strict_types=1);
require __DIR__ . '/lib.php';
$cur = latest('stable');
$has = $cur && !empty($cur['version']) && is_file(__DIR__ . '/' . ($cur['url'] ?? ''));
if ($has && isset($_GET['dl'])) { try { stats_count_download(); } catch (Throwable $e) {} header('Location: ' . $cur['url']); exit; }
?><!doctype html>
<html lang="de"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>Tempy – PC-Temperaturen im Blick</title><link rel="icon" href="tempy.png">
<style>
body{margin:0;min-height:100vh;display:flex;align-items:center;justify-content:center;background:radial-gradient(circle at 30% 20%,#14305a,#0B111D 60%);color:#EAF1FB;font:16px/1.55 "Segoe UI",system-ui,sans-serif}
.c{max-width:560px;padding:40px;text-align:center}img{width:96px;height:96px}h1{font-size:40px;margin:12px 0 4px;font-weight:600}
p{color:#9DACC4}.btn{display:inline-block;margin-top:18px;padding:14px 30px;border-radius:14px;background:linear-gradient(135deg,#5CC4FF,#2B8CF0 55%,#1B6FD8);color:#fff;font-weight:600;text-decoration:none}
.s{font-size:13px;color:#6C7B95;margin-top:14px}ul{text-align:left;color:#9DACC4;display:inline-block;margin:16px 0 0}
</style></head><body><div class="c">
<img src="tempy.png" alt=""><h1>Tempy</h1>
<p>Temperaturen, Lüfter und Leistung deines Windows-PCs – live, als Langzeittest und mit Benchmark.</p>
<?php if ($has): ?>
  <a class="btn" href="?dl=1">Tempy <?= tempy_h($cur['version']) ?> herunterladen</a>
  <div class="s">Windows 10/11 · <?= number_format(((int)$cur['size']) / 1048576, 1, ',', '.') ?> MB · <?= tempy_h(date('d.m.Y', strtotime((string)$cur['date']))) ?></div>
  <?php if (!empty($cur['notes'])): ?><ul><?php foreach (preg_split('/\n+/', trim($cur['notes'])) as $l): ?><li><?= tempy_h(ltrim($l, "-*• ")) ?></li><?php endforeach; ?></ul><?php endif; ?>
<?php else: ?>
  <p class="s">Noch keine Version veröffentlicht.</p>
<?php endif; ?>
</div></body></html>
