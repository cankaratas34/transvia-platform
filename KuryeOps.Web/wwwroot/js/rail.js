// Demiryolu ekranı (Hat Şeması): üstte CIM | SMGS şeridi, altta vagon tablosu, sağda taşıma senedi. Ortak davranış freight.js'te.
(function () {
  'use strict';
  window.addEventListener('DOMContentLoaded', () => {
    const pick = document.querySelector('[data-autosubmit]');
    if (pick) pick.addEventListener('change', () => pick.form.submit());
    const wide = window.matchMedia('(min-width: 901px)').matches;
    const api = window.KoFreight.init({
      mode: 'rail', kind: 'train', padTop: 200, padTopMobile: 220,
      padLeft: 40, padRight: wide ? 420 : 40, padBottom: wide ? 260 : 300,
      onData(d) {
        const pct = (Math.max(0, Math.min(1, d.progress)) * 100).toFixed(2) + '%';
        const done = document.querySelector('[data-live="progress"]');
        if (done) done.style.width = pct;
        const train = document.querySelector('[data-live="train"]');
        if (train) train.style.left = pct;
        const rem = document.querySelector('[data-live="remaining"]');
        if (rem) rem.textContent = Math.round(d.remainingKm).toLocaleString('tr-TR') + ' km kaldı';
      }
    });

    // Hat ağı (TCDD, Marmaray, BTK) ve istasyonlar: hatlar soluk, istasyon adları yakınlaştırınca
    const net = document.getElementById('ko-rail-network');
    if (net && api) {
      const map = api.view.map;
      const data = JSON.parse(net.textContent);
      const css = n => getComputedStyle(document.documentElement).getPropertyValue(n).trim();
      const lines = L.layerGroup().addTo(map);
      data.lines.forEach(l => L.polyline(l.pts, { pane: 'route', color: css('--m-entity'), weight: 2, opacity: .45 }).bindTooltip(l.name, { sticky: true }).addTo(lines));
      const names = L.layerGroup().addTo(map);
      function drawStations() {
        names.clearLayers();
        const z = map.getZoom();
        data.stations.forEach(s => {
          const m = L.circleMarker([s.lat, s.lon], { pane: 'route', radius: s.border ? 4 : 2.5, weight: s.border ? 1.5 : 0, color: css('--m-ac'), fillColor: s.border ? css('--m-ac') : css('--m-entity'), fillOpacity: 1 });
          m.bindTooltip(s.border ? s.name + ' (sınır)' : s.name, z >= 7 || s.border ? { permanent: z >= 7, direction: 'right', className: 'ko-stop-label', offset: [4, 0] } : {});
          m.addTo(names);
        });
      }
      map.on('zoomend', drawStations);
      drawStations();
      const toggle = document.querySelector('[data-rail-net]');
      if (toggle) toggle.addEventListener('change', () => {
        for (const g of [lines, names]) toggle.checked ? g.addTo(map) : g.remove();
      });
    }
  });
})();
