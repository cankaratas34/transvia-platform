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

// Açılır menü / çekmece düğmeleri (aria-controls) ve silme onayı (form[data-confirm]).
(function () {
  'use strict';
  const toggles = Array.from(document.querySelectorAll('.menu-btn[aria-controls], .navbtn[aria-controls]'));
  function close(btn) {
    const panel = document.getElementById(btn.getAttribute('aria-controls'));
    btn.setAttribute('aria-expanded', 'false');
    if (panel) panel.hidden = true;
  }
  toggles.forEach(btn => btn.addEventListener('click', e => {
    e.stopPropagation();
    const panel = document.getElementById(btn.getAttribute('aria-controls'));
    const open = btn.getAttribute('aria-expanded') !== 'true';
    toggles.filter(b => b !== btn).forEach(close);
    btn.setAttribute('aria-expanded', String(open));
    if (panel) {
      panel.hidden = !open;
      if (open) { const first = panel.querySelector('a, button'); if (first) first.focus(); }
    }
  }));
  document.addEventListener('click', e => {
    toggles.forEach(btn => {
      const panel = document.getElementById(btn.getAttribute('aria-controls'));
      if (panel && !panel.hidden && !panel.contains(e.target)) close(btn);
    });
  });
  document.addEventListener('keydown', e => {
    if (e.key !== 'Escape') return;
    toggles.forEach(btn => { if (btn.getAttribute('aria-expanded') === 'true') { close(btn); btn.focus(); } });
  });

  // Onay iptal edilirse sayfa geçiş katmanı açılmasın: yakalama aşamasında durdurulur.
  document.addEventListener('submit', e => {
    const msg = e.target.dataset && e.target.dataset.confirm;
    if (msg && !window.confirm(msg)) { e.preventDefault(); e.stopImmediatePropagation(); }
  }, true);
})();

// SLA rozeti (Admin/Dispatcher): açık SLA olayı sayısı, sekme görünürken 5 sn'de bir.
(() => {
  const badges = document.querySelectorAll('[data-sla-badge]');
  if (!badges.length) return;
  async function tick() {
    if (document.hidden) return;
    try {
      const r = await fetch('/api/sla/open-count', { headers: { Accept: 'application/json' }, credentials: 'same-origin' });
      if (!r.ok) return;
      const { count } = await r.json();
      badges.forEach(b => {
        b.hidden = count === 0;
        b.querySelector('.sla-count').textContent = count;
        b.title = count + ' açık SLA olayı';
      });
    } catch { /* ağ geçici olarak yoksa sonraki turda */ }
  }
  tick();
  setInterval(tick, 5000);
  document.addEventListener('visibilitychange', tick);
})();
