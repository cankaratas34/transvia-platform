// Ortak karo katmanı: kaynak sunucu yapılandırmasından (#ko-tiles) gelir.
window.KuryeOpsTiles = function (map, opts) {
  'use strict';
  const cfg = JSON.parse(document.getElementById('ko-tiles').textContent);
  opts = opts || {};
  if (cfg.filter) {
    // Filtre yalnızca karo bölmesine uygulanır; işaretler ve rotalar etkilenmez.
    map.getContainer().style.setProperty('--tile-filter', cfg.filter);
    map.getContainer().classList.add('tiles-filtered');
  }
  const base = L.tileLayer(cfg.url, {
    subdomains: cfg.subdomains || 'abc',
    maxZoom: cfg.maxZoom || 19,
    maxNativeZoom: cfg.maxNativeZoom || cfg.maxZoom || 19,
    attribution: opts.attribution === false ? '' : cfg.attribution,
    detectRetina: false
  }).addTo(map);
  // Karolar yüklenemezse (internet yok, sunucu kapalı) Türkçe uyarı; işaretler ve rotalar çalışmaya devam eder.
  // Sayfada [data-tile-status] varsa (tam ekran panel) uyarı oraya yazılır, yoksa haritanın üstünde gösterilir.
  const msg = 'Harita altlığı yüklenemedi (internet bağlantısı yok olabilir). Konumlar ve rotalar güncellenmeye devam ediyor.';
  const slot = document.querySelector('[data-tile-status]');
  let failed = 0, loaded = 0, notice = null;
  base.on('tileerror', () => {
    failed++;
    if (notice || loaded > 0 || failed < 3) return;
    if (slot) { slot.textContent = '· ' + msg; slot.hidden = false; notice = slot; return; }
    notice = document.createElement('div');
    notice.className = 'tile-notice';
    notice.setAttribute('role', 'status');
    notice.textContent = msg;
    map.getContainer().appendChild(notice);
  });
  base.on('tileload', () => {
    loaded++;
    if (!notice) return;
    if (notice === slot) slot.hidden = true; else notice.remove();
    notice = null; failed = 0;
  });
  if (cfg.labelsUrl) {
    map.createPane('labels');
    map.getPane('labels').style.zIndex = 450;
    map.getPane('labels').style.pointerEvents = 'none';
    L.tileLayer(cfg.labelsUrl, { pane: 'labels', maxZoom: cfg.maxZoom || 19, maxNativeZoom: cfg.maxNativeZoom || 19 }).addTo(map);
  }
  return base;
};
