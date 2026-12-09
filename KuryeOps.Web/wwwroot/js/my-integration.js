// Entegrasyonum: kopyala düğmesi ve onay soruları.
(function () {
  'use strict';
  document.querySelectorAll('[data-copy]').forEach(b => b.addEventListener('click', async () => {
    const input = document.querySelector(b.dataset.copy);
    try { await navigator.clipboard.writeText(input.value); } catch { input.select(); document.execCommand('copy'); }
    b.textContent = 'Kopyalandı';
  }));
  document.querySelectorAll('[data-confirm]').forEach(b => b.addEventListener('click', e => {
    if (!window.confirm(b.dataset.confirm)) e.preventDefault();
  }));
})();
