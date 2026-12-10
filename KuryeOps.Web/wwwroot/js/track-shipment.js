// Müşteri sevkiyat takibi (/t/{token}): salt okunur harita + kilometre taşları.
// Veri yalnızca /t/{token}/data'dan (dar model); 5 sn'de bir yoklanır, sekme gizliyken durur.
(function () {
  'use strict';
  const $ = (s, r) => (r || document).querySelector(s);
  const mode = document.documentElement.dataset.mode;
  const kind = mode === 'air' ? 'plane' : mode === 'rail' ? 'train' : 'ship';
  const view = window.KoMap.create('mode-map', { mode });
  const stopsLayer = L.layerGroup().addTo(view.map);
  const accent = getComputedStyle(document.documentElement).getPropertyValue('--m-ac').trim();
  const path = location.pathname.replace(/\/+$/, '');
  let framed = false;

  const fmt = new Intl.DateTimeFormat('tr-TR', { timeZone: 'Europe/Istanbul', day: '2-digit', month: 'short', hour: '2-digit', minute: '2-digit' });
  const km = v => Math.round(v).toLocaleString('tr-TR') + ' km';

  function draw(d) {
    const bounds = view.setShipmentRoute(d.route, d.progress);
    stopsLayer.clearLayers();
    (d.stops || []).forEach(s => {
      L.circleMarker([s.lat, s.lon], { pane: 'route', radius: 6, weight: 2.5, color: accent, fillColor: '#06202f', fillOpacity: 1, interactive: false })
        .bindTooltip(s.name, { permanent: true, direction: 'right', className: 'ko-stop-label', offset: [8, 0] }).addTo(stopsLayer);
    });
    if (!framed && bounds) {
      const mobile = window.matchMedia('(max-width: 900px)').matches;
      view.map.fitBounds(bounds, mobile
        ? { paddingTopLeft: [24, 90], paddingBottomRight: [24, 130], maxZoom: 9 }
        : { paddingTopLeft: [460, 90], paddingBottomRight: [160, 60], maxZoom: 9 });
      framed = true;
    }
    const p = d.position;
    view.setEntities(p ? [{ id: 'unit', lat: p.lat, lon: p.lon, hdg: p.heading, spd: p.speedKmh, alt: p.altitudeFt, label: d.title, kind, ours: true, live: p.live }] : []);
  }

  function update(d) {
    draw(d);
    const set = (sel, v) => { const el = $(sel); if (el && v != null) el.textContent = v; };
    set('[data-track-status]', d.statusLabel);
    set('[data-track-remaining]', km(Math.max(0, d.routeKm - d.progressKm)));
    const bar = $('.track-bar i');
    if (bar) bar.style.width = (d.progress * 100).toFixed(1) + '%';
    const ms = d.milestones || [];
    const next = ms.find(m => m.status === 'Planned');
    ms.forEach(m => {
      const li = $(`[data-ms="${m.code}"]`);
      if (!li) return;
      li.dataset.status = m.status;
      li.querySelector('.dot').className = 'dot ' + (m.status === 'Actual' ? 'd' : m.status === 'Skipped' ? 'x' : next && next.code === m.code ? 'c' : '');
      if (m.status === 'Actual' && m.actualAt)
        li.querySelector('time').textContent = fmt.format(new Date(/[zZ]|[+-]\d\d:\d\d$/.test(m.actualAt) ? m.actualAt : m.actualAt + 'Z'));
    });
    set('[data-track-done]', ms.filter(m => m.status === 'Actual').length + '/' + ms.length);
  }

  const first = JSON.parse(($('#ko-track') || {}).textContent || 'null');
  if (first) draw(first);

  async function poll() {
    if (document.hidden) return;
    try {
      const r = await fetch(path + '/data', { cache: 'no-store' });
      if (r.ok) update(await r.json());
    } catch { /* ağ yoksa sonraki turda tekrar */ }
  }
  setInterval(poll, 5000);
  document.addEventListener('visibilitychange', () => { if (!document.hidden) poll(); });
})();
