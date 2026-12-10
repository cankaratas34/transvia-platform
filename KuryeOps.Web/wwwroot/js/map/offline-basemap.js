// Çevrimdışı vektör altlık: karo sunucusuna ulaşılamazsa (internet yok, kota, engel) prototipteki Natural Earth
// TopoJSON verisi (/data/land.json, countries.json; demiryolunda rail.json) Leaflet GeoJSON olarak tuvale çizilir.
// Dış kütüphane gerekmez: TopoJSON çözümü (nicemlenmiş, delta kodlu yaylar) burada.
(function () {
  'use strict';

  function decodeArcs(topo) {
    const t = topo.transform;
    if (!t) return topo.arcs;
    const [kx, ky] = t.scale, [dx, dy] = t.translate;
    return topo.arcs.map(arc => {
      let x = 0, y = 0;
      return arc.map(p => { x += p[0]; y += p[1]; return [x * kx + dx, y * ky + dy]; });
    });
  }

  function lineOf(arcs, ids) {
    const out = [];
    ids.forEach((i, k) => {
      const pts = i < 0 ? arcs[~i].slice().reverse() : arcs[i];
      for (let j = k ? 1 : 0; j < pts.length; j++) out.push(pts[j]);
    });
    return out;
  }

  function geometry(arcs, g) {
    switch (g.type) {
      case 'Polygon': return { type: 'Polygon', coordinates: g.arcs.map(r => lineOf(arcs, r)) };
      case 'MultiPolygon': return { type: 'MultiPolygon', coordinates: g.arcs.map(p => p.map(r => lineOf(arcs, r))) };
      case 'LineString': return { type: 'LineString', coordinates: lineOf(arcs, g.arcs) };
      case 'MultiLineString': return { type: 'MultiLineString', coordinates: g.arcs.map(l => lineOf(arcs, l)) };
      default: return null;
    }
  }

  /** TopoJSON nesnesini GeoJSON FeatureCollection'a çevirir. */
  function toGeoJson(topo, name) {
    const arcs = decodeArcs(topo);
    const obj = topo.objects[name || Object.keys(topo.objects)[0]];
    const geoms = obj.type === 'GeometryCollection' ? obj.geometries : [obj];
    return {
      type: 'FeatureCollection',
      features: geoms.map(g => ({ type: 'Feature', properties: g.properties || {}, geometry: geometry(arcs, g) })).filter(f => f.geometry)
    };
  }

  const cache = {};
  function load(url) {
    if (!url) return Promise.resolve(null);
    cache[url] = cache[url] || fetch(url, { credentials: 'same-origin' }).then(r => r.ok ? r.json() : null).catch(() => null);
    return cache[url];
  }

  function css(el, name) { return getComputedStyle(el).getPropertyValue(name).trim(); }

  /**
   * Haritaya çevrimdışı altlığı ekler. cfg: #ko-basemap yapılandırması. Dönen nesnenin remove() yöntemi katmanları kaldırır.
   */
  function attach(map, cfg) {
    const root = document.documentElement;
    const renderer = L.canvas({ padding: 0.5 });
    if (!map.getPane('offline')) {
      map.createPane('offline');
      map.getPane('offline').style.zIndex = 150;
    }
    const layers = [];
    const add = l => { if (l) { l.addTo(map); layers.push(l); } };
    map.getContainer().style.background = css(root, '--m-water');

    Promise.all([load(cfg.offline.land), load(cfg.offline.countries), load(cfg.offline.rail)]).then(([land, countries, rail]) => {
      if (land) add(L.geoJSON(toGeoJson(land), {
        pane: 'offline', renderer, interactive: false,
        style: { fillColor: css(root, '--m-land'), fillOpacity: 1, color: css(root, '--m-coast'), weight: 1 }
      }));
      if (countries) add(L.geoJSON(toGeoJson(countries), {
        pane: 'offline', renderer, interactive: false,
        style: { fill: false, color: css(root, '--m-border'), weight: 1 }
      }));
      // rail.json: [[lon,lat],...] çizgilerinin dizisi (prototip biçimi)
      if (Array.isArray(rail)) add(L.geoJSON({ type: 'MultiLineString', coordinates: rail }, {
        pane: 'offline', renderer, interactive: false,
        style: { color: css(root, '--m-ac'), opacity: .55, weight: 1.2 }
      }));
    });

    const attr = cfg.offlineAttribution;
    if (map.attributionControl && attr) map.attributionControl.addAttribution(attr);
    return {
      remove() {
        layers.forEach(l => map.removeLayer(l));
        if (map.attributionControl && attr) map.attributionControl.removeAttribution(attr);
      }
    };
  }

  window.KoOfflineBasemap = { attach, toGeoJson };
})();
