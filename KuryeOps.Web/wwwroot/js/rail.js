// Demiryolu ekranı (Hat Şeması): üstte CIM | SMGS şeridi, altta vagon tablosu, sağda taşıma senedi. Ortak davranış freight.js'te.
(function () {
  'use strict';
  window.addEventListener('DOMContentLoaded', () => {
    const pick = document.querySelector('[data-autosubmit]');
    if (pick) pick.addEventListener('change', () => pick.form.submit());
    const wide = window.matchMedia('(min-width: 901px)').matches;
    window.KoFreight.init({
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
  });
})();
