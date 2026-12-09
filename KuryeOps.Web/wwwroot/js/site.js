// Sayfa geçişi: link tıklanınca / form gönderilince bulanık katman açılır, yeni sayfa yüklenince kapanır.
(function () {
  'use strict';
  const veil = document.getElementById('veil');
  if (!veil) return;
  const text = document.getElementById('veil-text');
  const defaultText = text ? text.textContent : '';
  let safety;

  function show(message) {
    if (text) text.textContent = message || defaultText;
    veil.classList.add('on');
    veil.setAttribute('aria-hidden', 'false');
    document.body.setAttribute('aria-busy', 'true');
    // Gezinme iptal olursa (ör. indirme, ağ hatası) katman sonsuza kadar kalmasın.
    clearTimeout(safety);
    safety = setTimeout(hide, 12000);
  }

  function hide() {
    clearTimeout(safety);
    veil.classList.remove('on');
    veil.setAttribute('aria-hidden', 'true');
    document.body.removeAttribute('aria-busy');
  }

  window.KuryeOpsVeil = { show, hide };

  // Sayfa hazır olunca kapan. Geri/ileri önbelleğinden gelen sayfada (pageshow.persisted) da kapanmalı.
  if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', () => requestAnimationFrame(hide));
  else requestAnimationFrame(hide);
  window.addEventListener('pageshow', e => { if (e.persisted) hide(); });

  document.addEventListener('click', e => {
    if (e.defaultPrevented || e.button !== 0 || e.metaKey || e.ctrlKey || e.shiftKey || e.altKey) return;
    const a = e.target.closest('a[href]');
    if (!a || a.target && a.target !== '_self' || a.hasAttribute('download') || a.dataset.noVeil !== undefined) return;
    const url = new URL(a.href, location.href);
    if (url.origin !== location.origin) return;
    if (url.pathname === location.pathname && url.search === location.search && url.hash) return; // sayfa içi bağlantı
    show(a.dataset.veil);
  });

  document.addEventListener('submit', e => {
    const form = e.target;
    if (e.defaultPrevented || form.dataset.noVeil !== undefined) return;
    // İstemci doğrulaması formu durdurduysa katman açılmasın.
    if (window.jQuery && jQuery(form).data('validator') && !jQuery(form).valid()) return;
    show((e.submitter && e.submitter.dataset.veil) || form.dataset.veil);
  });
})();
