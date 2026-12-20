// Operasyon paneli: Leaflet haritası + /api/dashboard uçları.
// Harita kütüphanesi ya da rota servisi çalışmazsa paneller yine de dolar.
(function () {
  'use strict';

  const cfg = JSON.parse(document.getElementById('ko-config').textContent);
  const $ = id => document.getElementById(id);
  const COLORS = { Free: 'var(--ok)', Busy: 'var(--warn)', Jammed: 'var(--bad)' };
  // Renkler tokens.css'ten okunur (tek kaynak).
  const token = name => getComputedStyle(document.documentElement).getPropertyValue(name).trim();
  const HEX = { Free: token('--ok'), Busy: token('--warn'), Jammed: token('--bad') };
  const SLA = {
    OnTime: { cls: 'ok', short: 'Zamanında', text: 'Söz verilen süre içinde' },
    Risk: { cls: 'warn', short: 'Risk', text: 'Uyarı eşiği aşılıyor' },
    Late: { cls: 'bad', short: 'Gecikme', text: 'Söz verilen süre aşılıyor' }
  };
  const COURIER_STATUS = { Available: 'Müsait', Busy: 'Meşgul', Offline: 'Çevrimdışı', OnBreak: 'Molada' };
  const fmt1 = n => n.toLocaleString('tr-TR', { minimumFractionDigits: 1, maximumFractionDigits: 1 });
  const esc = s => String(s ?? '').replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
  const hhmm = h => String(Math.floor(h)).padStart(2, '0') + ':' + (h % 1 ? '30' : '00');
  const timeOf = iso => new Date(iso).toLocaleTimeString('tr-TR', { hour: '2-digit', minute: '2-digit' });

  const state = {
    hour: nowHour(),
    live: true,
    selected: null,
    overview: null,
    routes: new Map(),      // deliveryId -> RouteDto
    routeKeys: new Map(),   // deliveryId -> alım/varış noktaları (değişince rota yeniden istenir)
    routeLayers: new Map(), // deliveryId -> { glow, line }
    fitted: false
  };

  function nowHour() {
    const d = new Date();
    return d.getHours() + (d.getMinutes() >= 30 ? 0.5 : 0);
  }

  async function getJson(url) {
    const res = await fetch(url, { headers: { Accept: 'application/json' }, credentials: 'same-origin' });
    if (res.status === 401 || res.status === 403) { location.reload(); throw new Error('oturum'); }
    if (!res.ok) throw new Error(res.status + ' ' + url);
    return res.json();
  }

  // ------------------------------------------------------------------ harita
  let map = null, layers = null;
  if (window.L) {
    map = L.map('map', { zoomControl: true, preferCanvas: false, attributionControl: true })
      .setView([41.01, 29.03], cfg.mapLayer === 'sea' ? 11 : 12);
    window.KuryeOpsTiles(map);
    layers = {
      zones: L.layerGroup().addTo(map),
      routes: L.layerGroup().addTo(map),
      hubs: L.layerGroup().addTo(map),
      dests: L.layerGroup().addTo(map),
      couriers: L.layerGroup().addTo(map)
    };
  } else {
    $('map').innerHTML = '<div class="map-error">Harita yüklenemedi (internet bağlantısını kontrol edin). Paneller çalışmaya devam ediyor.</div>';
  }

  function drawMap(ov) {
    if (!map) return;
    Object.values(layers).forEach(l => { if (l !== layers.routes) l.clearLayers(); });

    ov.zones.forEach(z => {
      L.circle([z.center.lat, z.center.lng], {
        radius: 1400, stroke: true, weight: 1, color: HEX[z.trafficLevel], opacity: .35,
        fillColor: HEX[z.trafficLevel], fillOpacity: .08, interactive: true
      }).bindTooltip(`${esc(z.zoneName)} · trafik ×${fmt2(z.trafficFactor)}`, { direction: 'top' }).addTo(layers.zones);
    });

    ov.hubs.forEach(h => {
      L.marker([h.location.lat, h.location.lng], {
        icon: L.divIcon({ className: '', html: '<div class="mk-hub"></div>', iconSize: [18, 18], iconAnchor: [9, 9] }),
        keyboard: false, title: h.hubName
      }).bindTooltip(esc(h.hubName), { direction: 'top', offset: [0, -8] }).addTo(layers.hubs);
    });

    const selected = ov.deliveries.find(d => d.deliveryId === state.selected);
    ov.deliveries.forEach(d => {
      const sel = d === selected;
      L.marker([d.destination.lat, d.destination.lng], {
        icon: L.divIcon({ className: '', html: `<div class="mk-dest ${sel ? 'sel' : ''}"></div>`, iconSize: [16, 16], iconAnchor: [8, 8] }),
        keyboard: false, zIndexOffset: sel ? 500 : 0
      }).bindTooltip(`${esc(d.orderNo)} · ${esc(d.customerName)}`, { direction: 'top', offset: [0, -8] })
        .on('click', () => select(d.deliveryId, true))
        .addTo(layers.dests);
    });

    ov.couriers.forEach(c => {
      if (!c.location) return;
      const mine = ov.deliveries.filter(d => d.courierId === c.courierId);
      const sel = selected && selected.courierId === c.courierId;
      const cls = sel ? 'sel' : c.activeDeliveries > 0 ? 'busy' : 'idle';
      L.marker([c.location.lat, c.location.lng], {
        icon: L.divIcon({ className: '', html: `<div class="mk-courier ${cls}">${esc(c.initials)}</div>`, iconSize: [34, 34], iconAnchor: [17, 17] }),
        title: `${cfg.unit}: ${c.fullName}`, zIndexOffset: sel ? 1000 : 100
      }).bindTooltip(`${esc(c.fullName)} · ${esc(COURIER_STATUS[c.status] || c.status)} · ${c.activeDeliveries}/${c.maxActiveOrders}`, { direction: 'top', offset: [0, -16] })
        .on('click', () => { if (mine.length) select(mine[0].deliveryId, true); })
        .addTo(layers.couriers);
    });

    if (!state.fitted) {
      const pts = [];
      ov.couriers.forEach(c => c.location && pts.push([c.location.lat, c.location.lng]));
      ov.deliveries.forEach(d => pts.push([d.destination.lat, d.destination.lng]));
      ov.hubs.forEach(h => pts.push([h.location.lat, h.location.lng]));
      if (pts.length > 1) map.fitBounds(pts, { paddingTopLeft: [380, 110], paddingBottomRight: [400, 200], maxZoom: 14 });
      state.fitted = true;
    }
  }

  function fmt2(n) { return Number(n).toLocaleString('tr-TR', { minimumFractionDigits: 2, maximumFractionDigits: 2 }); }

  // Rotalar: her teslimat için bir kez istenir (sunucu OSRM sonucunu önbelleğe alır).
  async function ensureRoutes(deliveries) {
    if (!map) return;
    const ids = new Set(deliveries.map(d => d.deliveryId));
    for (const [id, l] of state.routeLayers) {
      if (!ids.has(id)) {
        layers.routes.removeLayer(l.glow); layers.routes.removeLayer(l.line);
        state.routeLayers.delete(id); state.routes.delete(id); state.routeKeys.delete(id);
      }
    }
    // Seçili teslimat önce, sonra diğerleri sırayla (genel OSRM sunucusunu yormamak için paralel değil).
    const ordered = [...deliveries].sort((a, b) => (b.deliveryId === state.selected) - (a.deliveryId === state.selected));
    for (const d of ordered.slice(0, 15)) {
      const key = routeKey(d);
      // Kurye ilerledikçe rota yeniden istenmez, çizgi kuryenin önündeki kısma kısaltılır.
      // Kurye rotadan çok uzaklaştıysa (ör. örnek veri yenilendi) rota yeniden alınır.
      const known = state.routes.get(d.deliveryId);
      const drifted = known && d.courier && offRouteKm(known.points, d.courier) > 0.5;
      if (state.routeKeys.get(d.deliveryId) !== key || drifted) {
        let route;
        try { route = await getJson(cfg.endpoints.delivery + d.deliveryId + '/route'); }
        catch { route = fallbackRoute(d); }
        state.routes.set(d.deliveryId, route);
        state.routeKeys.set(d.deliveryId, key);
      }
      paintRoute(d);
    }
    updateSource();
  }

  function routeKey(d) {
    return JSON.stringify([d.pickup, d.destination]);
  }

  // Kısa mesafelerde yeterli düzlem yaklaşımı (km).
  function approxKm(a, b) {
    const dLat = (a[0] - b[0]) * 111.32;
    const dLng = (a[1] - b[1]) * 111.32 * Math.cos(a[0] * Math.PI / 180);
    return Math.hypot(dLat, dLng);
  }

  function nearestIndex(points, p) {
    let best = 0, bestKm = Infinity;
    points.forEach((q, i) => { const km = approxKm(q, p); if (km < bestKm) { bestKm = km; best = i; } });
    return { index: best, km: bestKm };
  }

  function offRouteKm(points, courier) {
    return nearestIndex(points, [courier.lat, courier.lng]).km;
  }

  /// Kuryenin şu anki konumundan sonraki rota parçası.
  function remainingPoints(route, d) {
    if (!d.courier || route.points.length < 2) return route.points;
    const here = [d.courier.lat, d.courier.lng];
    const { index } = nearestIndex(route.points, here);
    const rest = route.points.slice(Math.min(index + 1, route.points.length - 1));
    return [here, ...rest];
  }

  function fallbackRoute(d) {
    const pts = [];
    if (d.courier) pts.push([d.courier.lat, d.courier.lng]);
    if (d.pickup) pts.push([d.pickup.lat, d.pickup.lng]);
    pts.push([d.destination.lat, d.destination.lng]);
    return { deliveryId: d.deliveryId, source: 'fallback', distanceKm: 0, points: pts };
  }

  function paintRoute(d) {
    const route = state.routes.get(d.deliveryId);
    if (!route || route.points.length < 2) return;
    const sel = d.deliveryId === state.selected;
    const color = sel ? token('--a') : HEX[d.eta.trafficLevel];
    const dash = route.source === 'osrm' ? null : '6 8';
    const points = remainingPoints(route, d);
    let l = state.routeLayers.get(d.deliveryId);
    if (!l) {
      l = {
        glow: L.polyline(points, { weight: 10, opacity: 0, interactive: false, lineCap: 'round' }).addTo(layers.routes),
        line: L.polyline(points, { weight: 4, lineCap: 'round', lineJoin: 'round' })
          .on('click', () => select(d.deliveryId, true)).addTo(layers.routes)
      };
      state.routeLayers.set(d.deliveryId, l);
    } else {
      l.glow.setLatLngs(points);
      l.line.setLatLngs(points);
    }
    l.line.setStyle({ color, weight: sel ? 5 : 3, opacity: sel ? .95 : .55, dashArray: dash });
    l.glow.setStyle({ color, opacity: sel ? .22 : 0 });
    if (sel) { l.glow.bringToFront(); l.line.bringToFront(); }
  }

  function updateSource() {
    const all = [...state.routes.values()];
    const fallback = all.some(r => r.source !== 'osrm');
    $('src').textContent = (cfg.trafficSource || 'Trafik: saatlik simülasyon (TrafficSnapshots)') + ' · Rota: ' +
      (all.length === 0 ? 'OSRM' : fallback ? 'OSRM yanıt vermedi, kesikli çizgiler düz hat' : 'OSRM gerçek yol geometrisi');
  }

  // ------------------------------------------------------------------ paneller
  function renderLeft(ov) {
    const s = ov.summary;
    $('cnt').textContent = s.activeDeliveries.toLocaleString('tr-TR');
    $('kpis').innerHTML =
      `<span class="chip ${s.atRisk ? 'bad' : 'ok'}">${s.atRisk} riskli</span>` +
      `<span class="chip">${s.availableCouriers} müsait ${esc(cfg.unitLower)}</span>`;

    const list = $('units');
    if (!ov.deliveries.length) {
      list.innerHTML = `<li class="empty">Şu anda aktif ${esc(cfg.itemLower)} yok.</li>`;
    } else {
      list.innerHTML = ov.deliveries.map(d => {
        const sla = SLA[d.sla.state];
        return `<li><button type="button" class="unit" data-id="${d.deliveryId}" aria-pressed="${d.deliveryId === state.selected}">
          <span class="av" aria-hidden="true">${esc(d.courierInitials)}</span>
          <span class="who-l"><b>${esc(d.courierName)}</b><small>${esc(d.orderNo)} · ${esc(d.zoneName)} · ${esc(d.statusName)}</small></span>
          <span class="eta ${d.sla.state}">${durationText(d.eta.totalMinutes)}<small>${sla.short}</small></span>
        </button></li>`;
      }).join('');
    }

    $('loads').innerHTML = ov.couriers.map(c => {
      const pct = c.maxActiveOrders ? Math.min(100, c.activeDeliveries / c.maxActiveOrders * 100) : 0;
      return `<div class="load"><span>${esc(c.fullName)}</span><span class="st">${esc(COURIER_STATUS[c.status] || c.status)} · ${c.activeDeliveries}/${c.maxActiveOrders}</span>
        <div class="bar" role="img" aria-label="${c.activeDeliveries} / ${c.maxActiveOrders}"><i style="width:${pct}%;background:${pct >= 100 ? 'var(--bad)' : 'var(--a)'}"></i></div></div>`;
    }).join('');

    if (s.onTimeRate == null) {
      $('metric').innerHTML = '–';
      $('mbar').style.width = '0';
      $('msample').textContent = 'Son 7 günde tamamlanan teslimat yok';
    } else {
      const [a, b] = fmt1(s.onTimeRate).split(',');
      $('metric').innerHTML = `${a}<em>,${b}</em><span>%</span>`;
      $('mbar').style.width = s.onTimeRate + '%';
      $('msample').textContent = `${s.onTimeSample} tamamlanan teslimat`;
    }
  }

  function durationText(min) {
    return min >= 120 ? fmt1(min / 60) + ' sa' : min + ' dk';
  }

  function renderDetail(detail) {
    const d = detail.delivery, e = d.eta, sla = SLA[d.sla.state];
    $('eta-for').textContent = '· ' + d.orderNo;
    const big = e.totalMinutes >= 120;
    if (big) {
      const [a, b] = fmt1(e.totalMinutes / 60).split(',');
      $('eta').innerHTML = `${a}<em>,${b}</em><span>sa</span>`;
    } else {
      $('eta').innerHTML = `${e.totalMinutes}<span>dk</span>`;
    }
    const total = Math.max(1, e.totalMinutes);
    $('bbase').style.width = Math.min(100, e.baseMinutes / total * 100) + '%';
    $('bdelay').style.width = Math.max(0, e.delayMinutes / total * 100) + '%';
    $('lbase').textContent = 'Normal ' + durationText(e.baseMinutes);
    $('ldelay').textContent = '+' + durationText(Math.max(0, e.delayMinutes)) + ' trafik';
    $('sla').innerHTML =
      `<span class="chip ${sla.cls}">${sla.text}</span> ` +
      `<span class="chip">Varış ${timeOf(e.arrivalAt)} · söz ${timeOf(d.sla.promisedAt)}</span>`;

    $('detail').innerHTML =
      `<div class="row-kv"><span>${esc(cfg.unit)}</span><b>${esc(d.courierName)}</b></div>` +
      `<div class="row-kv"><span>Durum</span><b>${esc(d.statusName)}</b></div>` +
      detail.rows.map(r => `<div class="row-kv"><span>${esc(r.label)}</span><b>${esc(r.value)}</b></div>`).join('') +
      `<div class="row-kv"><span>Adres</span><b>${esc(detail.addressLine)}</b></div>`;

    $('events').innerHTML = detail.events.slice(0, 4).map(ev =>
      `<li><time datetime="${esc(ev.createdAt)}">${timeOf(ev.createdAt)}</time><span>${esc(ev.statusName)}${ev.note ? `<small>${esc(ev.note)}</small>` : ''}${ev.createdBy ? `<small>${esc(ev.createdBy)}</small>` : ''}</span></li>`
    ).join('');
  }

  function clearDetail() {
    $('eta-for').textContent = '';
    $('eta').textContent = '–';
    $('bbase').style.width = $('bdelay').style.width = '0';
    $('lbase').textContent = $('ldelay').textContent = '';
    $('sla').innerHTML = '';
    $('detail').innerHTML = `<p class="empty">Listeden bir ${esc(cfg.itemLower)} seçin.</p>`;
    $('events').innerHTML = '';
  }

  // ------------------------------------------------------------------ zaman çizelgesi
  let timeline = [];

  function renderTimeline() {
    let html = '';
    for (let h = 0; h <= 24; h += 3) html += `<div class="tk" style="left:${h / 24 * 100}%"><b>${String(h).padStart(2, '0')}</b></div>`;
    // Aynı yarım saate düşen olaylar tek etikette toplanır; sorunlu olay varsa etiket kırmızı olur.
    const buckets = new Map();
    timeline.forEach(ev => {
      const key = Math.floor(ev.hour * 2) / 2;
      const b = buckets.get(key) || { hour: key, items: [] };
      b.items.push(ev);
      buckets.set(key, b);
    });
    // Etiketler üst üste binmesin: aralarında bir etiket genişliğinden az mesafe kalan gruplar birleşir.
    const minHours = 24 * 170 / Math.max($('tl').clientWidth, 1);
    const groups = [];
    [...buckets.values()].sort((x, y) => x.hour - y.hour).forEach(b => {
      const last = groups[groups.length - 1];
      if (last && b.hour - last.hour < minHours) last.items.push(...b.items);
      else groups.push({ hour: b.hour, items: [...b.items] });
    });
    // Etiket ortalanır (en fazla 170 px); kenara yakın etiket çizelgenin dışına taşmasın diye içeri itilir.
    const width = Math.max($('tl').clientWidth, 1);
    const leftOf = hour => Math.min(Math.max((hour + .25) / 24 * width, 85), width - 85);
    groups.forEach(b => {
      const bad = b.items.find(i => i.isProblem);
      const head = bad || b.items[b.items.length - 1];
      const more = b.items.length > 1 ? ` +${b.items.length - 1}` : '';
      const title = b.items.map(i => `${timeOf(i.at)} ${i.label}`).join('\n');
      html += `<button type="button" class="ev ${bad ? 'bad' : ''}" style="left:${leftOf(b.hour)}px" data-id="${head.deliveryId}" title="${esc(title)}"><span>${esc(head.label)}</span>${more ? `<b>${more}</b>` : ''}</button>`;
    });
    html += `<div class="now" id="tl-now" style="left:${state.hour / 24 * 100}%"></div>`;
    $('tl').innerHTML = html;
  }

  let resizeTimer;
  window.addEventListener('resize', () => { clearTimeout(resizeTimer); resizeTimer = setTimeout(renderTimeline, 150); });

  async function loadTimeline() {
    try { timeline = await getJson(cfg.endpoints.timeline); } catch { timeline = []; }
    renderTimeline();
  }

  // ------------------------------------------------------------------ akış
  let overviewSeq = 0;
  async function loadOverview() {
    const seq = ++overviewSeq;
    let ov;
    try { ov = await getJson(`${cfg.endpoints.overview}?hour=${state.hour}`); }
    catch (err) { console.warn('Panel verisi alınamadı', err); return; }
    if (seq !== overviewSeq) return; // daha yeni bir istek geldiyse eskisini çizme
    state.overview = ov;
    if (!ov.deliveries.some(d => d.deliveryId === state.selected)) state.selected = ov.deliveries[0]?.deliveryId ?? null;
    renderLeft(ov);
    drawMap(ov);
    ov.deliveries.forEach(paintRoute);
    if (state.selected) loadDetail(); else clearDetail();
    ensureRoutes(ov.deliveries);
  }

  let detailSeq = 0;
  async function loadDetail() {
    const seq = ++detailSeq, id = state.selected;
    try {
      const detail = await getJson(`${cfg.endpoints.delivery}${id}?hour=${state.hour}`);
      if (seq === detailSeq) renderDetail(detail);
    } catch (err) {
      if (seq === detailSeq) clearDetail();
    }
  }

  function select(id, focusMap) {
    if (!state.overview) return;
    state.selected = id;
    document.querySelectorAll('#units .unit').forEach(b => b.setAttribute('aria-pressed', String(+b.dataset.id === id)));
    drawMap(state.overview);
    state.overview.deliveries.forEach(paintRoute);
    loadDetail();
    if (focusMap && map) {
      const d = state.overview.deliveries.find(x => x.deliveryId === id);
      const route = state.routes.get(id);
      const pts = route && route.points.length > 1 ? route.points : d ? fallbackRoute(d).points : [];
      if (pts.length > 1) map.flyToBounds(pts, { paddingTopLeft: [380, 120], paddingBottomRight: [400, 210], maxZoom: 15, duration: .6 });
    }
  }

  function setHour(h, live) {
    state.hour = h;
    state.live = live;
    $('hour').value = h;
    $('clock').textContent = hhmm(h);
    $('hour').setAttribute('aria-valuetext', hhmm(h));
    $('live').setAttribute('aria-pressed', String(live));
    const now = $('tl-now');
    if (now) now.style.left = h / 24 * 100 + '%';
  }

  $('units').addEventListener('click', e => {
    const b = e.target.closest('.unit');
    if (b) select(+b.dataset.id, true);
  });
  $('tl').addEventListener('click', e => {
    const b = e.target.closest('.ev');
    if (b && state.overview && state.overview.deliveries.some(d => d.deliveryId === +b.dataset.id)) select(+b.dataset.id, true);
  });

  let debounce;
  $('hour').addEventListener('input', e => {
    setHour(+e.target.value, false);
    clearTimeout(debounce);
    debounce = setTimeout(loadOverview, 180);
  });
  $('live').addEventListener('click', () => { setHour(nowHour(), true); loadOverview(); });

  // Canlı güncelleme: SignalR bağlıysa sunucunun dürtüsüyle (sipariş, kurye konumu, SLA) hemen yenilenir ve
  // yoklama 30 sn'ye iner; bağlantı yoksa eskisi gibi sekme görünürken 5 sn'de bir.
  let lastLoad = Date.now();
  const refresh = () => { if (document.hidden) return; lastLoad = Date.now(); if (state.live) setHour(nowHour(), true); loadOverview(); };
  const live = window.KuryeOpsLive
    ? KuryeOpsLive.connect('/hubs/ops', (() => { const r = KuryeOpsLive.debounce(refresh, 400); return { orderChanged: r, courierMoved: r, slaChanged: r }; })())
    : { connected: false };
  setInterval(() => {
    if (live.connected && Date.now() - lastLoad < 30000) return;
    refresh();
  }, 5000);
  setInterval(() => { if (!document.hidden) loadTimeline(); }, 30000);

  setHour(state.hour, true);
  loadOverview();
  loadTimeline();
})();
