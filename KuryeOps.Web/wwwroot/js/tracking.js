// Takip sayfası: 5 sn'de bir /t/{token}/data çekilir; kart ve harita güncellenir.
// Rota yalnızca ilk açılışta ve kurye rotadan saptığında istenir, arada kuryenin önündeki kısma kısaltılır.
(function () {
  'use strict';
  const cfg = JSON.parse(document.getElementById('ko-track').textContent);
  const $ = id => document.getElementById(id);
  const esc = s => String(s ?? '').replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
  const hm = t => t ? new Date(t).toLocaleTimeString('tr-TR', { hour: '2-digit', minute: '2-digit' }) : '';
  const hms = t => new Date(t).toLocaleTimeString('tr-TR');

  let map = null, dest = null, rest = null, courier = null, line = null, route = null, fitted = false, timer = null;
  const label = () => ({ permanent: true, direction: 'top', offset: [0, -10], className: 'tk-label', opacity: 1 });

  function initMap(m) {
    if (!window.L) { $('map').classList.add('no-map'); return; }
    map = L.map('map', { zoomControl: false, attributionControl: true }).setView(m.destination, 14);
    L.control.zoom({ position: 'topright' }).addTo(map);
    window.KuryeOpsTiles(map);
    if (m.isFood) {
      // Yemek: restoran ve teslimat adresi sipariş verilir verilmez, kalıcı etiketle (kurye "Kurye atandı"dan itibaren).
      const t = m.texts || {};
      dest = L.marker(m.destination, {
        icon: L.divIcon({ className: '', html: '<div class="tk-dest"></div>', iconSize: [18, 18], iconAnchor: [9, 9] }),
        keyboard: false, title: t['map.address']
      }).addTo(map);
      dest.bindTooltip(esc(t['map.address']), label());
      if (m.restaurant) {
        rest = L.marker(m.restaurant, {
          icon: L.divIcon({ className: '', html: '<div class="tk-rest"></div>', iconSize: [18, 18], iconAnchor: [9, 9] }),
          keyboard: false, title: t['map.restaurant']
        }).addTo(map);
        rest.bindTooltip(esc(m.restaurantName ? t['map.restaurant'] + ' · ' + m.restaurantName : t['map.restaurant']), label());
        const pad = window.innerWidth > 760 ? { paddingTopLeft: [440, 100], paddingBottomRight: [60, 60] } : { padding: [50, 50] };
        map.fitBounds(L.latLngBounds([m.restaurant, m.destination]), pad);
        fitted = true;
      }
      return;
    }
    dest = L.marker(m.destination, {
      icon: L.divIcon({ className: '', html: '<div class="tk-dest"></div>', iconSize: [18, 18], iconAnchor: [9, 9] }),
      keyboard: false, title: 'Teslimat adresi'
    }).addTo(map).bindTooltip('Teslimat adresi · ' + esc(m.zoneName));
    // Kart solda olduğu için harita merkezi sağa kaydırılır.
    if (window.innerWidth > 760) map.panBy([-200, 0], { animate: false });
  }

  function approxKm(a, b) {
    const dLat = (a[0] - b[0]) * 111.32, dLng = (a[1] - b[1]) * 111.32 * Math.cos(a[0] * Math.PI / 180);
    return Math.hypot(dLat, dLng);
  }
  function nearest(points, p) {
    let best = 0, km = Infinity;
    points.forEach((q, i) => { const d = approxKm(q, p); if (d < km) { km = d; best = i; } });
    return { index: best, km };
  }

  function paintFood(m) {
    const pos = m.courier && m.courier.position;
    if (pos) {
      const icon = L.divIcon({ className: '', html: `<div class="tk-courier">${esc(m.courier.name[0])}</div>`, iconSize: [38, 38], iconAnchor: [19, 19] });
      if (!courier) courier = L.marker(pos, { icon, keyboard: false, title: m.courier.name }).addTo(map);
      else courier.setLatLng(pos);
    } else if (courier) { map.removeLayer(courier); courier = null; }
    // Yalnızca geçerli bacak: alınmadan önce kurye → restoran, alındıktan sonra restoran/kurye → müşteri (düz çizgi).
    if (m.leg && m.leg.length > 1) {
      const style = { color: getComputedStyle($('map')).getPropertyValue('--a').trim(), weight: 4, opacity: .9, lineCap: 'round', dashArray: '6 8' };
      if (!line) line = L.polyline(m.leg, style).addTo(map); else line.setLatLngs(m.leg);
    } else if (line) { map.removeLayer(line); line = null; }
  }

  function paintMap(m) {
    if (!map) return;
    if (m.isFood) { paintFood(m); return; }
    const pos = m.courier && m.courier.position;
    if (!pos) {
      if (courier) { map.removeLayer(courier); courier = null; }
      if (line) { map.removeLayer(line); line = null; }
      return;
    }
    if (m.route && m.route.length > 1) route = m.route;
    const icon = L.divIcon({ className: '', html: `<div class="tk-courier">${esc(m.courier.name[0])}</div>`, iconSize: [38, 38], iconAnchor: [19, 19] });
    if (!courier) courier = L.marker(pos, { icon, keyboard: false, title: m.courier.name }).addTo(map);
    else courier.setLatLng(pos);

    if (route) {
      const n = nearest(route, pos);
      const rest = [pos, ...route.slice(Math.min(n.index + 1, route.length - 1))];
      const style = { color: getComputedStyle($('map')).getPropertyValue('--a').trim(), weight: 5, opacity: .9, lineCap: 'round', dashArray: m.routeSource === 'osrm' ? null : '6 8' };
      if (!line) line = L.polyline(rest, style).addTo(map); else line.setLatLngs(rest);
    }
    if (!fitted) {
      fitted = true;
      const pad = window.innerWidth > 760 ? { paddingTopLeft: [440, 100], paddingBottomRight: [60, 60] } : { padding: [40, 40] };
      map.fitBounds(L.latLngBounds([pos, m.destination]), pad);
    }
  }

  function needsRoute(m) {
    if (m.isFood) return false;
    const pos = m.courier && m.courier.position;
    if (!pos) return false;
    return !route || nearest(route, pos).km > 0.5;
  }

  function headline(m) {
    if (m.headline) return m.headline;
    if (m.status === 'Delivered') return 'Teslim edildi';
    if (m.isProblem) return m.statusLabel;
    if (m.etaMinutes != null) return `${m.etaMinutes} dk içinde kapında`;
    if (m.expectedAt) return `Tahmini teslim ${hm(m.expectedAt)}`;
    return m.statusLabel;
  }

  function paintCard(m) {
    const h = $('headline');
    h.textContent = headline(m);
    h.classList.toggle('problem', m.isProblem);
    $('sub').textContent = m.sub != null ? m.sub : m.isProblem ? 'Mağaza sizinle iletişime geçecek.' : m.statusLabel +
      (m.status === 'Delivered' && m.deliveredAt ? ' · ' + hm(m.deliveredAt)
        : m.etaMinutes != null && m.expectedAt ? ' · varış ' + hm(m.expectedAt) : '');

    const steps = $('steps');
    steps.classList.toggle('problem', m.isProblem);
    steps.innerHTML = m.steps.map((s, i) => {
      const st = i < m.stepIndex || (i === m.stepIndex && m.status === 'Delivered') ? 'done' : i === m.stepIndex ? 'now' : 'todo';
      return `<li class="${st}"${st === 'now' ? ' aria-current="step"' : ''}><i aria-hidden="true"></i><span>${esc(s.label)}</span><time>${hm(s.at)}</time></li>`;
    }).join('');

    const c = $('courier');
    c.hidden = !m.courier;
    if (m.courier) c.innerHTML = `<div class="av" aria-hidden="true">${esc(m.courier.name[0])}</div><div><b>${esc(m.courier.name)}</b><small>${esc(m.courier.vehicleType || (m.texts && m.texts['trk.courier']) || 'Kurye')}</small></div>`;

    $('events').innerHTML = [...m.events].reverse().map(e => `<li><time>${hm(e.at)}</time><span>${esc(e.label)}</span></li>`).join('');
    $('upd').textContent = m.texts
      ? m.texts['trk.updated'].replace('{0}', hms(m.updatedAt)) + (m.isFinal ? '' : ' · ' + m.texts['trk.auto'])
      : 'Son güncelleme ' + hms(m.updatedAt) + (m.isFinal ? '' : ' · otomatik yenilenir');
  }

  async function refresh(m) {
    const url = cfg.data + (needsRoute(m || last) ? '?route=true' : '');
    const res = await fetch(url, { headers: { Accept: 'application/json' }, cache: 'no-store' });
    if (!res.ok) throw new Error(res.status);
    return res.json();
  }

  let last = cfg.model;

  async function tick() {
    if (document.hidden) return;
    try {
      last = await refresh(last);
      paintCard(last);
      paintMap(last);
      if (last.isFinal && timer) { clearInterval(timer); timer = null; }
    } catch { /* bağlantı geçici olarak yoksa bir sonraki turda denenir */ }
  }

  initMap(last);
  paintMap(last);
  if (needsRoute(last)) tick();
  // SignalR bağlıysa durum ya da kurye konumu değişince hemen; yoklama yine de sürer (bağlıyken 30 sn, değilken 5 sn).
  let lastTick = Date.now();
  const tickNow = () => { lastTick = Date.now(); tick(); };
  const live = (!last.isFinal && cfg.hub && window.KuryeOpsLive)
    ? KuryeOpsLive.connect(cfg.hub, (() => { const r = KuryeOpsLive.debounce(tickNow, 300); return { trackingChanged: r, courierMoved: r }; })())
    : { connected: false };
  if (!last.isFinal) timer = setInterval(() => {
    if (live.connected && Date.now() - lastTick < 30000) return;
    tickNow();
  }, 5000);
  document.addEventListener('visibilitychange', () => { if (!document.hidden && timer) tick(); });
})();
