// Kurye ekranı: konum paylaşımı (10 sn'de bir /api/courier/location), detay haritası, liste yenileme, çift dokunuş koruması.
(function () {
  'use strict';
  const $ = id => document.getElementById(id);
  const KEY = 'ko-share-loc';
  const SEND_MS = 10000;

  // ---------------------------------------------------------------- konum paylaşımı
  const toggle = $('share-loc'), state = $('loc-state'), live = $('loc-live');
  let watchId = null, timer = null, last = null, sentAt = null;

  function show(text, isError) {
    if (state) state.textContent = text;
    if (toggle) toggle.classList.toggle('err', !!isError);
  }

  async function send() {
    if (!last) return;
    try {
      const res = await fetch('/api/courier/location', {
        method: 'POST',
        credentials: 'same-origin',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ lat: last.latitude, lng: last.longitude })
      });
      if (res.status === 401) { show('Oturum kapandı', true); stop(false); return; }
      if (!res.ok) { show('Gönderilemedi', true); return; }
      sentAt = new Date();
      show('Açık · ' + sentAt.toLocaleTimeString('tr-TR', { hour: '2-digit', minute: '2-digit', second: '2-digit' }));
    } catch { show('Bağlantı yok', true); }
  }

  function start() {
    if (!('geolocation' in navigator)) return;
    toggle.setAttribute('aria-checked', 'true');
    show('Konum bekleniyor');
    watchId = navigator.geolocation.watchPosition(p => {
      const first = !last;
      last = p.coords;
      if (first) send();
    }, err => {
      show(err.code === err.PERMISSION_DENIED ? 'İzin verilmedi' : 'Konum alınamadı', true);
      if (err.code === err.PERMISSION_DENIED) stop(true);
    }, { enableHighAccuracy: true, maximumAge: 5000, timeout: 20000 });
    timer = setInterval(send, SEND_MS);
    live.textContent = 'Konum paylaşımı açıldı.';
  }

  function stop(remember) {
    if (watchId !== null) navigator.geolocation.clearWatch(watchId);
    clearInterval(timer);
    watchId = timer = null; last = null;
    toggle.setAttribute('aria-checked', 'false');
    if (remember) localStorage.setItem(KEY, '0');
    if (!toggle.classList.contains('err')) show('Kapalı');
    live.textContent = 'Konum paylaşımı kapandı.';
  }

  if (toggle) {
    if (!('geolocation' in navigator) || !window.isSecureContext && location.hostname !== 'localhost') {
      show('Desteklenmiyor', true);
    } else {
      toggle.disabled = false;
      toggle.addEventListener('click', () => {
        if (toggle.getAttribute('aria-checked') === 'true') stop(true);
        else { localStorage.setItem(KEY, '1'); toggle.classList.remove('err'); start(); }
      });
      if (localStorage.getItem(KEY) === '1') start();
    }
  }

  // ---------------------------------------------------------------- çift dokunuşta ikinci gönderim olmasın
  document.querySelectorAll('form[data-once]').forEach(f => f.addEventListener('submit', () => {
    f.querySelectorAll('button[type=submit]').forEach(b => { b.disabled = true; });
  }));

  // ---------------------------------------------------------------- liste kendini yeniler (görünürken)
  const auto = document.querySelector('[data-autorefresh]');
  if (auto) {
    const sec = Number(auto.dataset.autorefresh) || 20;
    setInterval(() => { if (document.visibilityState === 'visible') location.reload(); }, sec * 1000);
  }

  // ---------------------------------------------------------------- detay haritası
  const cfgEl = $('ko-courier'), mapEl = $('cr-map');
  if (cfgEl && mapEl) {
    if (!window.L) { mapEl.classList.add('no-map'); mapEl.textContent = 'Harita yüklenemedi'; return; }
    const cfg = JSON.parse(cfgEl.textContent);
    const map = L.map(mapEl, { zoomControl: false }).setView(cfg.destination, 14);
    window.KuryeOpsTiles(map);
    const accent = getComputedStyle(document.documentElement).getPropertyValue('--a').trim();
    if (cfg.food) {
      // Yemek: takip sayfasıyla aynı işaretler ve etiketler; çizgi yalnızca geçerli bacak (düz).
      const lb = cfg.labels || {};
      const tip = { permanent: true, direction: 'top', offset: [0, -10], className: 'cr-label', opacity: 1 };
      const all = [cfg.destination, cfg.pickup];
      L.marker(cfg.destination, { icon: L.divIcon({ className: '', html: '<div class="cr-pin"></div>', iconSize: [18, 18], iconAnchor: [9, 9] }), title: lb.address }).addTo(map).bindTooltip(lb.address, tip);
      L.marker(cfg.pickup, { icon: L.divIcon({ className: '', html: '<div class="cr-hub"></div>', iconSize: [16, 16], iconAnchor: [8, 8] }), title: lb.restaurant }).addTo(map)
        .bindTooltip(cfg.pickupName ? lb.restaurant + ' · ' + cfg.pickupName : lb.restaurant, tip);
      if (cfg.position) {
        all.push(cfg.position);
        L.marker(cfg.position, { icon: L.divIcon({ className: '', html: '<div class="cr-me"></div>', iconSize: [20, 20], iconAnchor: [10, 10] }), title: lb.courier }).addTo(map);
      }
      if (cfg.route && cfg.route.length > 1)
        L.polyline(cfg.route, { color: accent, weight: 4, opacity: .9, lineCap: 'round', dashArray: '6 8' }).addTo(map);
      map.fitBounds(L.latLngBounds(all), { padding: [36, 36], maxZoom: 16 });
      return;
    }
    const pts = [cfg.destination];
    L.marker(cfg.destination, { icon: L.divIcon({ className: '', html: '<div class="cr-pin"></div>', iconSize: [18, 18], iconAnchor: [9, 9] }), title: 'Teslimat adresi' }).addTo(map);
    if (cfg.pickup) {
      pts.push(cfg.pickup);
      L.marker(cfg.pickup, { icon: L.divIcon({ className: '', html: '<div class="cr-hub"></div>', iconSize: [16, 16], iconAnchor: [8, 8] }), title: cfg.pickupName || 'Depo' }).addTo(map);
    }
    if (cfg.position) {
      pts.push(cfg.position);
      L.marker(cfg.position, { icon: L.divIcon({ className: '', html: '<div class="cr-me"></div>', iconSize: [20, 20], iconAnchor: [10, 10] }), title: 'Konumun' }).addTo(map);
    }
    if (cfg.route && cfg.route.length > 1) {
      L.polyline(cfg.route, { color: accent, weight: 5, opacity: .9, lineCap: 'round' }).addTo(map);
      cfg.route.forEach(p => pts.push(p));
    }
    if (pts.length > 1) map.fitBounds(L.latLngBounds(pts), { padding: [28, 28], maxZoom: 16 });
  }
})();
