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
      const facts = el('dl', 'air-facts m-sm');
      const eta = p.etaUtc ? new Date(p.etaUtc).toLocaleString('tr-TR', { day: '2-digit', month: 'short', hour: '2-digit', minute: '2-digit' }) : '—';
      [['Tahmini varış', eta], ['Uçak tipi', (p.aircraftType || '—') + ' (tahmini)'], ['Uçuş türü', p.cargo ? 'Kargo' : 'Yolcu']].forEach(([k, v]) => {
        const d = el('div'); d.append(el('dt', null, k), el('dd', null, v)); facts.append(d);
      });
      card.append(facts);
      const back = el('button', 'm-btn2 m-wide', 'Kargo uçuşuna dön');
      back.type = 'button';
      back.addEventListener('click', showShipmentCard);
      if (sel.querySelector('[data-ref]')) card.append(back);
      sel.hidden = true; card.hidden = false;
    }

    const cargoOnly = $('[data-cargo-only]');
    const freight = window.KoFreight.init({
      mode: 'air', kind: 'plane', drawStops: false,
      filter: e => !cargoOnly || !cargoOnly.checked || e.vk === 'cargo',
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
    // Madde 10: seçili havalimanı işaretçisi büyür ve mod rengini alır.
    let selectedApt = '';
    const accent = (getComputedStyle(document.documentElement).getPropertyValue('--m-ac') || '#ffb000').trim();
    function drawAirports() {
      labels.clearLayers();
      const z = freight.view.map.getZoom();
      airports.forEach(a => {
        const key = routeCodes.includes(a.code);
        const picked = a.code === selectedApt;
        if (z < 4.5 && !key && !picked) return;
        L.circleMarker([a.lat, a.lon], { pane: 'route', radius: picked ? 8 : key ? 4 : 3, weight: picked ? 3 : 0, color: accent, fillColor: picked ? accent : key ? '#fff' : '#7b7f8c', fillOpacity: 1, interactive: false })
          .bindTooltip(a.code, { permanent: true, direction: 'right', className: 'ko-stop-label ko-apt', offset: [5, -6] }).addTo(labels);
      });
    }
    if (cargoOnly) cargoOnly.addEventListener('change', () => freight.refilter());

    // Havalimanı paneli
    const aptSel = $('[data-airport-select]');
    const box = $('[data-airport-panel]');
    const hint = $('[data-airport-hint]');
    // Madde 10: havalimanı seçilince harita oraya uçar; seçim kalkınca önceki görünüme döner.
    let before = null;
    function focusAirport(code) {
      const map = freight.view.map;
      const a = airports.find(x => x.code === code);
      if (a) {
        if (!before) before = { center: map.getCenter(), zoom: map.getZoom() };
        // Havalimanı noktası panelin altında kalmasın: hedef, panelle sol kart arasındaki boşluğa denk gelecek kadar kaydırılır.
        const zoom = 9, pt = map.project([a.lat, a.lon], zoom);
        const shift = innerWidth > 900 ? Math.min(200, innerWidth / 7) : 0;
        map.flyTo(map.unproject(pt.add([shift, 0]), zoom), zoom, { duration: .8 });
      } else if (before) {
        map.flyTo(before.center, before.zoom, { duration: .8 });
        before = null;
      }
    }
    async function loadAirport(code) {
      if (hint) hint.hidden = !!code;
      selectedApt = code || '';
      drawAirports();
      focusAirport(code);
      if (!code) { box.hidden = true; box.innerHTML = ''; return; }
      const r = await fetch('/yuk/air/havalimani/' + encodeURIComponent(code), { credentials: 'same-origin' });
      if (!r.ok) { box.hidden = false; box.textContent = 'Havalimanı bilgisi alınamadı.'; return; }
      box.innerHTML = await r.text();
      box.hidden = false;
      const close = box.querySelector('[data-port-close]');
      if (close) close.addEventListener('click', () => { aptSel.value = ''; loadAirport(''); });
    }
    if (aptSel && box) aptSel.addEventListener('change', () => loadAirport(aptSel.value));
    freight.view.map.on('zoomend', drawAirports);
    drawAirports();
  });
})();
