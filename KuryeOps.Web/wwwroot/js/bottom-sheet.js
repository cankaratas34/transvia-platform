// Mobil alt çekmece (≤ 900 px): ana panel ([data-sheet-main]) ve ikincil paneller ([data-sheet-alt="Etiket"]) alttan açılan
// tek bir çekmeceye taşınır. Üç durum: kapalı (başlık + birincil düğme ≈ 96 px), yarım (%45), tam (%85).
// Tutamağa dokununca durum döner (kapalı → yarım → tam → kapalı); sürükleyince en yakın duruma oturur.
// [data-sheet-top] öğeleri (hat şeması) haritanın üstünde kalır; panel yenilense de (innerHTML) yeniden taşınır.
// Dürüstlük rozeti ([data-sheet-badge]) çekmece başlığına kopyalanır.
(function () {
  'use strict';
  const mq = window.matchMedia('(max-width: 900px)');
  const STATES = ['closed', 'half', 'full'];

  function el(tag, cls, text) { const e = document.createElement(tag); if (cls) e.className = cls; if (text != null) e.textContent = text; return e; }

  function setup() {
    const main = document.querySelector('[data-sheet-main]');
    if (!main || document.querySelector('.m-sheet')) return;
    const host = document.getElementById('mode-main') || document.body;

    const sheet = el('section', 'm-sheet m-glass');
    sheet.dataset.state = 'closed';
    sheet.dataset.tab = 'main';
    sheet.setAttribute('aria-label', 'Sevkiyat paneli');

    const handle = el('button', 'm-sheet-handle');
    handle.type = 'button';
    handle.setAttribute('aria-label', 'Paneli büyüt veya küçült');
    handle.setAttribute('aria-expanded', 'false');
    handle.append(el('i'));

    const head = el('div', 'm-sheet-head');
    const badge = document.querySelector('[data-sheet-badge]');
    if (badge) {
      const b = el('span', 'm-sheet-badge ' + (badge.classList.contains('is-live') ? 'is-live' : 'is-sim'), badge.textContent.trim());
      head.append(b);
    }
    const tabs = el('div', 'm-sheet-tabs');
    tabs.setAttribute('role', 'tablist');
    const alts = [...document.querySelectorAll('[data-sheet-alt]')];
    const altLabel = alts.length ? alts[0].dataset.sheetAlt : null;
    function tab(name, label) {
      const t = el('button', null, label);
      t.type = 'button';
      t.setAttribute('role', 'tab');
      t.dataset.tab = name;
      t.addEventListener('click', () => {
        sheet.dataset.tab = name;
        tabs.querySelectorAll('button').forEach(x => x.setAttribute('aria-selected', String(x.dataset.tab === name)));
        if (sheet.dataset.state === 'closed') setState('half');
      });
      return t;
    }
    tabs.append(tab('main', 'Sevkiyat'));
    if (altLabel) tabs.append(tab('alt', altLabel));
    // Ek paneller (ör. asistan, [data-sheet-panel="Asistan"]): kendi sekmesi; mobilde yüzen düğme yerine.
    const panel = document.querySelector('[data-sheet-panel]');
    if (panel) {
      panel.hidden = false;
      tabs.append(tab('panel', panel.dataset.sheetPanel));
    }
    tabs.firstChild.setAttribute('aria-selected', 'true');
    head.append(tabs);

    const body = el('div', 'm-sheet-body');
    body.append(main);
    alts.filter(a => !main.contains(a)).forEach(a => body.append(a));
    if (panel) body.append(panel);
    sheet.append(handle, head, body);
    host.append(sheet);

    const top = el('div', 'm-sheet-top');
    host.append(top);
    const relocate = () => main.querySelectorAll('[data-sheet-top]').forEach(n => { top.replaceChildren(n); });
    relocate();
    new MutationObserver(relocate).observe(main, { childList: true });

    function setState(s) {
      sheet.dataset.state = s;
      sheet.style.removeProperty('--drag');
      handle.setAttribute('aria-expanded', String(s !== 'closed'));
      if (s === 'closed') body.scrollTop = 0;
    }

    // Dokun / sürükle
    let startY = 0, startH = 0, moved = false, dragging = false;
    function visible() { return window.innerHeight - sheet.getBoundingClientRect().top; }
    function onDown(e) { dragging = true; moved = false; startY = e.clientY; startH = visible(); handle.setPointerCapture(e.pointerId); sheet.classList.add('is-dragging'); }
    function onMove(e) {
      if (!dragging) return;
      const dy = startY - e.clientY;
      if (Math.abs(dy) > 6) moved = true;
      const h = Math.max(60, Math.min(window.innerHeight * .85, startH + dy));
      sheet.style.setProperty('--drag', h + 'px');
    }
    function onUp() {
      if (!dragging) return;
      dragging = false;
      sheet.classList.remove('is-dragging');
      if (!moved) { setState(STATES[(STATES.indexOf(sheet.dataset.state) + 1) % 3]); return; }
      const h = visible(), H = window.innerHeight;
      const targets = { closed: 96, half: H * .45, full: H * .85 };
      const best = Object.entries(targets).sort((a, b) => Math.abs(a[1] - h) - Math.abs(b[1] - h))[0][0];
      setState(best);
    }
    handle.addEventListener('pointerdown', onDown);
    handle.addEventListener('pointermove', onMove);
    handle.addEventListener('pointerup', onUp);
    handle.addEventListener('pointercancel', onUp);
    handle.addEventListener('keydown', e => {
      if (e.key === 'ArrowUp') { e.preventDefault(); setState(STATES[Math.min(2, STATES.indexOf(sheet.dataset.state) + 1)]); }
      if (e.key === 'ArrowDown') { e.preventDefault(); setState(STATES[Math.max(0, STATES.indexOf(sheet.dataset.state) - 1)]); }
    });
    window.KoSheet = { setState, sheet };
  }

  function start() { if (mq.matches) setup(); }
  if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', start); else start();
  // Masaüstü ↔ mobil geçişinde yerleşim yeniden kurulur (paneller taşındığı için en sağlam yol yeniden yüklemek).
  mq.addEventListener('change', () => window.location.reload());
})();
