// Kargo haritası: /Kargo/harita'dan şube, aktarma merkezi, depo (tıklayınca bilgi kartı) ve kargo konumları.
// Kargocu ekranında [data-route] sıralı teslimat rotasını çizer. 30 sn'de bir yenilenir.
(function () {
  'use strict';
  const page = document.querySelector('[data-cargo-page]');
  const el = document.getElementById('kg-map');
  if (!page || !el || !window.L) return;

  const map = L.map(el, { zoomControl: true, attributionControl: true }).setView([40.99, 29.06], 11);
  if (window.KuryeOpsTiles) window.KuryeOpsTiles(map);
  const css = getComputedStyle(document.documentElement);
  const color = (name, fallback) => (css.getPropertyValue(name) || fallback).trim();
  const kinds = {
    Branch: { color: color('--mode-cargo', '#6366F1'), r: 9 },
    Transfer: { color: color('--warn', '#fbbf24'), r: 12 },
    Depot: { color: color('--info', '#3b9cff'), r: 8 }
  };
  const hubLayer = L.layerGroup().addTo(map);
  const cargoLayer = L.layerGroup().addTo(map);
  const focus = Number(page.dataset.focus || 0);
  let fitted = false;

  function text(s) { const d = document.createElement('div'); d.textContent = s == null ? '' : String(s); return d.innerHTML; }

  function hubCard(h) {
    return '<b>' + text(h.name) + '</b><br>' + text(h.kindLabel) + ' · ' + text(h.district) + '<br>' + text(h.address) +
      (h.phone ? '<br>Tel: ' + text(h.phone) : '') + (h.hours ? '<br>' + text(h.hours) : '') +
      (h.capacity ? '<br>Günlük kapasite: ' + text(h.capacity) : '') + (h.openShipments ? '<br>Buradaki açık kargo: ' + text(h.openShipments) : '');
  }

  async function load() {
    try {
      const res = await fetch(page.dataset.mapUrl, { headers: { Accept: 'application/json' }, credentials: 'same-origin' });
      if (!res.ok) return;
      const data = await res.json();
      hubLayer.clearLayers(); cargoLayer.clearLayers();
      const bounds = [];
      (data.hubs || []).forEach(h => {
        const k = kinds[h.kind] || kinds.Branch;
        L.circleMarker([h.lat, h.lon], { radius: k.r, color: '#fff', weight: 2, fillColor: k.color, fillOpacity: 1 })
          .bindPopup(hubCard(h)).bindTooltip(h.name).addTo(hubLayer);
        bounds.push([h.lat, h.lon]);
      });
      (data.shipments || []).forEach(s => {
        const on = s.id === focus;
        L.circleMarker([s.lat, s.lon], { radius: on ? 8 : 5, color: on ? '#fff' : color('--ok', '#4ade80'), weight: on ? 3 : 1,
          fillColor: color('--ok', '#4ade80'), fillOpacity: .9 })
          .bindPopup('<b>' + text(s.trackingNo) + '</b><br>' + text(s.statusLabel) + (s.zoneName ? '<br>' + text(s.zoneName) : ''))
          .addTo(cargoLayer);
        if (on) map.setView([s.lat, s.lon], 13);
      });
      if (!fitted && !focus && bounds.length) { map.fitBounds(bounds, { padding: [30, 30] }); fitted = true; }
    } catch (e) { /* ağ hatası: bir sonraki turda yeniden denenir */ }
  }

  if (page.dataset.route) {
    try {
      const stops = JSON.parse(page.dataset.route);
      if (stops.length) {
        const line = stops.map(s => [s.lat, s.lon]);
        L.polyline(line, { color: color('--mode-cargo', '#6366F1'), weight: 4, opacity: .85, dashArray: '6 6' }).addTo(map);
        stops.forEach(s => L.marker([s.lat, s.lon], {
          icon: L.divIcon({ className: '', html: '<span class="kg-seq">' + s.seq + '</span>', iconSize: [24, 24], iconAnchor: [12, 12] })
        }).bindTooltip(s.trackingNo).addTo(map));
        map.fitBounds(line, { padding: [30, 30] });
        fitted = true;
      }
    } catch (e) { /* bozuk rota verisi: harita yine açılır */ }
  }

  load();
  setInterval(load, 30000);
})();
