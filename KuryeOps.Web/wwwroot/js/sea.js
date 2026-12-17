// Deniz ekranı (Sefer Köprüsü): sağda çekmece, altta liman-liman şeridi. Ortak davranış freight.js'te.
(function () {
  'use strict';
  window.addEventListener('DOMContentLoaded', () => {
    const wide = window.matchMedia('(min-width: 901px)').matches;
    const api = window.KoFreight.init({
      mode: 'sea', kind: 'ship', trails: true, vectors: true,
      padLeft: wide ? 360 : 40, padRight: wide ? 420 : 40, padBottom: wide ? 140 : 300,
      onData(d) {
        const rem = document.querySelector('[data-live="remaining"]');
        if (rem) rem.textContent = Math.round(d.remainingKm).toLocaleString('tr-TR') + ' km';
        const spd = document.querySelector('[data-live="speed"]');
        if (spd && d.position) spd.textContent = d.position.speedKmh > 0 ? (d.position.speedKmh / 1.852).toLocaleString('tr-TR', { maximumFractionDigits: 1 }) + ' kn' : '0 kn';
        const fill = document.querySelector('.strip-fill');
        if (fill) fill.style.width = (d.progress * 100).toFixed(1) + '%';
      }
    });

    // Koridorlar: soluk kesikli çizgi + ad (Boğazlar, Süveyş, Cebelitarık, Akdeniz)
    const tools = document.querySelector('[data-corridors]');
    const map = api && api.view && api.view.map;
    if (tools && map) {
      const color = getComputedStyle(document.documentElement).getPropertyValue('--m-corridor').trim();
      for (const c of JSON.parse(tools.dataset.corridors || '[]'))
        L.polyline(c.pts, { color, weight: 6, opacity: 1, interactive: true, lineCap: 'round' }).bindTooltip(c.name, { sticky: true }).addTo(map);
    }

    // Liman paneli
    const sel = document.querySelector('[data-port-select]');
    const box = document.querySelector('[data-port-panel]');
    async function loadPort(code) {
      if (!code) { box.hidden = true; box.innerHTML = ''; return; }
      const r = await fetch('/yuk/sea/liman/' + encodeURIComponent(code), { credentials: 'same-origin' });
      if (!r.ok) { box.hidden = false; box.textContent = 'Liman bilgisi alınamadı.'; return; }
      box.innerHTML = await r.text();
      box.hidden = false;
      const close = box.querySelector('[data-port-close]');
      if (close) close.addEventListener('click', () => { sel.value = ''; loadPort(''); });
    }
    if (sel && box) sel.addEventListener('change', () => loadPort(sel.value));
  });
})();
