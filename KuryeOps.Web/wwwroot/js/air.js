// Hava ekranı (Uçuş Tahtası): solda uçuş kartı, sağda kargo uçuşları, üstte arama.
// Haritada bir uçağa tıklanınca o uçağın kartı (/yuk/air/ucak/{id}) gösterilir; bizim uçuşumuz seçilirse AWB kartına dönülür.
// Havalimanı etiketleri yakınlaştırmaya göre: uzakta yalnızca seçili uçuşun kalkış/varışı, yakında hepsi.
(function () {
  'use strict';
  const $ = s => document.querySelector(s);
  const fmt = n => Math.round(n).toLocaleString('tr-TR');

  function el(tag, cls, text) { const e = document.createElement(tag); if (cls) e.className = cls; if (text != null) e.textContent = text; return e; }

  window.addEventListener('DOMContentLoaded', () => {
    const airports = JSON.parse($('#ko-airports').textContent);
    const card = $('[data-plane-card]');
    const sel = $('#sel');
    const q = (($('input[name="q"]') || {}).value || '').trim().toUpperCase();
    let routeCodes = [], searched = false;

    function showShipmentCard() { card.hidden = true; sel.hidden = false; }

    async function showPlane(e) {
      if (!e) return;
      if (e.ours) { showShipmentCard(); return; }
      const r = await fetch('/yuk/air/ucak/' + encodeURIComponent(e.id), { credentials: 'same-origin' });
      if (!r.ok) return;
      const p = await r.json();
      card.replaceChildren();
      const head = el('div', 'sel-head');
      head.append(el('span', 'm-tag', p.badge), el('span', 'm-mono m-sm', p.trackId));
      card.append(head, el('h2', 'm-head m-mono', p.flight));
      if (p.from && p.to) {
        const route = el('div', 'air-route');
        const a = el('div'); a.append(el('b', 'm-mono', p.from));
        const b = el('div', 'to'); b.append(el('b', 'm-mono', p.to));
        route.append(a, el('span', 'air-arrow', '✈'), b);
        card.append(route);
      }
      if (p.progress != null) {
        const bar = el('div', 'm-pbar'); const fill = el('i'); fill.style.width = (p.progress * 100).toFixed(1) + '%'; bar.append(fill);
        card.append(bar);
      }
      const stats = el('div', 'm-stats');
      [[fmt(p.altitudeFt), 'irtifa (ft)'], [fmt(p.speedKmh), 'hız (km/sa)'], [fmt(p.heading) + '°', 'yön']].forEach(([v, l]) => {
        const s = el('div', 'm-stat'); s.append(el('b', 'm-mono', v), el('span', null, l)); stats.append(s);
      });
      card.append(stats);
      const back = el('button', 'm-btn2 m-wide', 'Kargo uçuşuna dön');
      back.type = 'button';
      back.addEventListener('click', showShipmentCard);
      if (sel.querySelector('[data-ref]')) card.append(back);
      sel.hidden = true; card.hidden = false;
    }

    const freight = window.KoFreight.init({
      mode: 'air', kind: 'plane', drawStops: false,
      padLeft: 400, padRight: 380, padBottom: 60, padTopMobile: 120,
      onEntity: showPlane,
      onData(d) {
        routeCodes = (d.stops || []).map(s => s.code);
        drawAirports();
        const set = (k, v) => { const x = document.querySelector(`[data-live="${k}"]`); if (x) x.textContent = v; };
        set('remaining', fmt(d.remainingKm));
        if (d.position) { set('alt', fmt(d.position.altitudeFt || 0)); set('speed', fmt(d.position.speedKmh)); }
        const bar = document.querySelector('[data-live="progress"]');
        if (bar) bar.style.width = (d.progress * 100).toFixed(1) + '%';
      },
      onPositions(list) {
        // Arama bir uçuş numarasıysa (listede AWB yoksa) haritadaki uçağı seç
        if (searched || !q || document.querySelector('[data-list] a')) return;
        const hit = list.find(e => (e.label || '').toUpperCase().startsWith(q) || e.id.toUpperCase() === q);
        if (!hit) return;
        searched = true;
        freight.view.select(hit.id);
        freight.view.flyTo({ lat: hit.lat, lon: hit.lon, zoom: 6 });
        showPlane(hit);
      }
    });

    const labels = L.layerGroup().addTo(freight.view.map);
    function drawAirports() {
      labels.clearLayers();
      const z = freight.view.map.getZoom();
      airports.forEach(a => {
        const key = routeCodes.includes(a.code);
        if (z < 4.5 && !key) return;
        L.circleMarker([a.lat, a.lon], { pane: 'route', radius: key ? 4 : 3, weight: 0, fillColor: key ? '#fff' : '#7b7f8c', fillOpacity: 1, interactive: false })
          .bindTooltip(a.code, { permanent: true, direction: 'right', className: 'ko-stop-label ko-apt', offset: [5, -6] }).addTo(labels);
      });
    }
    freight.view.map.on('zoomend', drawAirports);
    drawAirports();
  });
})();
