// Deniz ekranı (Sefer Köprüsü): sağda çekmece, altta liman-liman şeridi. Ortak davranış freight.js'te.
(function () {
  'use strict';
  window.addEventListener('DOMContentLoaded', () => {
    const wide = window.matchMedia('(min-width: 901px)').matches;
    window.KoFreight.init({
      mode: 'sea', kind: 'ship',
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
  });
})();
