// Yük ekranlarının karo altlığı: Esri koyu gri + etiketler, denizde OpenSeaMap, demiryolunda OpenRailwayMap.
// Karo hatası 8'i aşar ve hiç karo yüklenmemişse (ya da tarayıcı çevrimdışıysa) çevrimdışı vektör altlığa geçilir;
// kullanıcıya kısa bir not gösterilir. Atıf metinleri Leaflet'in atıf denetiminde (harita köşesi).
(function () {
  'use strict';
  const MAX_ERRORS = 8;

  function attach(map, cfg) {
    cfg = cfg || JSON.parse(document.getElementById('ko-basemap').textContent);
    let errors = 0, loaded = 0, offline = null;
    const tiles = [];

    const base = L.tileLayer(cfg.base, { maxNativeZoom: cfg.maxNativeZoom, maxZoom: 19, attribution: cfg.baseAttribution });
    tiles.push(base);
    if (cfg.labels) {
      if (!map.getPane('labels')) {
        map.createPane('labels');
        map.getPane('labels').style.zIndex = 450;
        map.getPane('labels').style.pointerEvents = 'none';
      }
      tiles.push(L.tileLayer(cfg.labels, { pane: 'labels', maxNativeZoom: cfg.maxNativeZoom, maxZoom: 19 }));
    }
    if (cfg.overlay) {
      tiles.push(L.tileLayer(cfg.overlay, {
        subdomains: cfg.overlaySubdomains || 'abc', maxZoom: 19, maxNativeZoom: 18, attribution: cfg.overlayAttribution,
        opacity: cfg.mode === 'rail' ? .45 : 1
      }));
    }

    function goOffline(reason) {
      if (offline) return;
      tiles.forEach(t => map.removeLayer(t));
      offline = window.KoOfflineBasemap.attach(map, cfg);
      const note = document.createElement('div');
      note.className = 'ko-map-note';
      note.setAttribute('role', 'status');
      note.textContent = reason;
      map.getContainer().appendChild(note);
      setTimeout(() => note.remove(), 8000);
    }

    base.on('tileload', () => { loaded++; });
    base.on('tileerror', () => {
      errors++;
      if (errors > MAX_ERRORS && loaded === 0) goOffline('Harita karoları yüklenemedi; çevrimdışı altlık kullanılıyor.');
    });

    if (navigator.onLine === false) goOffline('Çevrimdışısınız; çevrimdışı altlık kullanılıyor.');
    else tiles.forEach(t => t.addTo(map));
    window.addEventListener('offline', () => { if (loaded === 0) goOffline('Bağlantı kesildi; çevrimdışı altlık kullanılıyor.'); });

    return { get offline() { return !!offline; }, goOffline };
  }

  window.KoBasemaps = { attach, MAX_ERRORS };
})();
