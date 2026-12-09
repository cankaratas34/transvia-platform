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
  if (cfg.labelsUrl) {
    map.createPane('labels');
    map.getPane('labels').style.zIndex = 450;
    map.getPane('labels').style.pointerEvents = 'none';
    L.tileLayer(cfg.labelsUrl, { pane: 'labels', maxZoom: cfg.maxZoom || 19, maxNativeZoom: cfg.maxNativeZoom || 19 }).addTo(map);
  }
  return base;
};
