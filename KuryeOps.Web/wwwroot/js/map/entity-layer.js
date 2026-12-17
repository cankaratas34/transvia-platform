// KoMap: yük ekranlarının harita motoru. Leaflet + tek <canvas> varlık katmanı.
// - Gemi ve tren prototipteki ok ucu (tri), uçak PLANE Path2D ile çizilir; dönüş = hareket yönü (heading, kuzeyden saat yönü).
// - devicePixelRatio ölçekleme; ekran dışı varlıklar çizilmez; 180° boylamı yakınında dünya kopyası denenir.
// - Konum güncellemesi (saniyede en çok bir) 900 ms içinde yumuşak geçişle uygulanır; varlık başına tek kayıt.
// API: KoMap.create(elId, { mode, onSelect, interactive }) → { map, setEntities(list), select(id), flyTo(view), setShipmentRoute(path, progress) }
// Varlık: { id, lat, lon, hdg, spd, kind: 'ship'|'plane'|'train', vk: 'container'|'tanker'|'bulk', label, ours, alt }
// Seçenekler: trails (son konumlardan iz çizgisi), vectors (hız ve yön vektörü: 30 dakikada gidilecek yol).
(function () {
  'use strict';
  const PLANE = new Path2D('M0,-10 L1.8,-3.5 L10,2 L10,4 L1.8,2 L1.4,7 L4,9 L4,10 L0,9 L-4,10 L-4,9 L-1.4,7 L-1.8,2 L-10,4 L-10,2 L-1.8,-3.5 Z');
  const VIEWS = { sea: { lat: 41, lon: 16, zoom: 4 }, air: { lat: 45, lon: 22, zoom: 4 }, rail: { lat: 38.8, lon: 39.5, zoom: 5 } };
  const KIND = { sea: 'ship', air: 'plane', rail: 'train' };
  const EASE_MS = 900;

  const valid = (lat, lon) => Number.isFinite(lat) && Number.isFinite(lon) && Math.abs(lat) <= 90 && Math.abs(lon) <= 180;
  const wrapLon = x => ((x + 180) % 360 + 360) % 360 - 180;
  const css = name => getComputedStyle(document.documentElement).getPropertyValue(name).trim();

  const EntityLayer = L.Layer.extend({
    initialize(opts) {
      this.opts = opts || {};
      this.items = new Map();       // id → { cur, from, to, t0, e }
      this.selected = null;
      this.hits = [];
      this.raf = 0;
    },
    onAdd(map) {
      this.map = map;
      this.canvas = L.DomUtil.create('canvas', 'entity-canvas', map.getContainer());
      Object.assign(this.canvas.style, { position: 'absolute', left: 0, top: 0, zIndex: 420 });
      this.ctx = this.canvas.getContext('2d');
      this.resize();
      map.on('resize', this.resize, this);
      map.on('move zoom viewreset zoomanim', this.redraw, this);
      map.on('click', this.onClick, this);
      map.on('mousemove', this.onHover, this);
      this.redraw();
    },
    onRemove(map) {
      map.off('resize', this.resize, this);
      map.off('move zoom viewreset zoomanim', this.redraw, this);
      map.off('click', this.onClick, this);
      map.off('mousemove', this.onHover, this);
      this.canvas.remove();
      cancelAnimationFrame(this.raf);
    },
    resize() {
      const size = this.map.getSize();
      this.dpr = Math.min(2, window.devicePixelRatio || 1);
      this.w = size.x; this.h = size.y;
      this.canvas.width = size.x * this.dpr;
      this.canvas.height = size.y * this.dpr;
      this.canvas.style.width = size.x + 'px';
      this.canvas.style.height = size.y + 'px';
      this.redraw();
    },
    setEntities(list) {
      const now = performance.now();
      const seen = new Set();
      for (const e of list || []) {
        if (!e || !valid(e.lat, e.lon)) continue;
        seen.add(e.id);
        const it = this.items.get(e.id);
        if (!it) { this.items.set(e.id, { cur: { lat: e.lat, lon: e.lon }, from: { lat: e.lat, lon: e.lon }, to: { lat: e.lat, lon: e.lon }, t0: now, e, trail: [[e.lat, e.lon]] }); continue; }
        it.from = { ...it.cur };
        if (this.opts.trails) { it.trail.push([e.lat, e.lon]); if (it.trail.length > 24) it.trail.shift(); }
        // 180° boylamını geçen hareket kısa yoldan: hedef boylamı başlangıca göre aç
        let lon = e.lon;
        if (lon - it.from.lon > 180) lon -= 360;
        if (lon - it.from.lon < -180) lon += 360;
        it.to = { lat: e.lat, lon };
        it.t0 = now;
        it.e = e;
      }
      for (const id of [...this.items.keys()]) if (!seen.has(id) && id !== this.selected) this.items.delete(id);
      this.animate();
    },
    get(id) { const it = this.items.get(id); return it ? { ...it.e, lat: it.cur.lat, lon: wrapLon(it.cur.lon) } : null; },
    select(id) { this.selected = id; this.redraw(); },
    animate() {
      if (this.raf) return;
      const step = () => {
        this.raf = 0;
        const now = performance.now();
        let moving = false;
        for (const it of this.items.values()) {
          const k = Math.min(1, (now - it.t0) / EASE_MS);
          it.cur.lat = it.from.lat + (it.to.lat - it.from.lat) * k;
          it.cur.lon = it.from.lon + (it.to.lon - it.from.lon) * k;
          if (k < 1) moving = true;
        }
        this.draw();
        if (moving) this.raf = requestAnimationFrame(step);
      };
      this.raf = requestAnimationFrame(step);
    },
    redraw() { if (this.map) this.draw(); },
    point(lat, lon) {
      // Ekranda görünen dünya kopyasını seç (180° yakınında soldaki/sağdaki kopya)
      const m = this.map;
      let p = m.latLngToContainerPoint([lat, lon]);
      if (p.x < -40 || p.x > this.w + 40) {
        for (const d of [360, -360]) {
          const q = m.latLngToContainerPoint([lat, lon + d]);
          if (q.x >= -40 && q.x <= this.w + 40) { p = q; break; }
        }
      }
      return p;
    },
    draw() {
      const ctx = this.ctx, dpr = this.dpr, w = this.w, h = this.h;
      ctx.setTransform(1, 0, 0, 1, 0, 0);
      ctx.clearRect(0, 0, this.canvas.width, this.canvas.height);
      ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
      const ac2 = css('--m-ac2'), ent = css('--m-entity'), soft = css('--m-ac2-soft');
      this.hits.length = 0;
      let ours = [];
      const vk = { container: css('--m-vk-container'), tanker: css('--m-vk-tanker'), bulk: css('--m-vk-bulk'), cargo: css('--m-vk-cargo') };
      const zoom = this.map.getZoom();
      for (const [id, it] of this.items) {
        const e = it.e;
        const p = this.point(it.cur.lat, wrapLon(it.cur.lon));
        if (p.x < -20 || p.x > w + 20 || p.y < -20 || p.y > h + 20) continue;   // ekran dışı: çizme
        const color = (e.vk && vk[e.vk]) || ent;
        if (this.opts.trails && it.trail.length > 1 && zoom >= 4) this.trail(it, color);
        if (this.opts.vectors && zoom >= 5 && Number.isFinite(e.spd) && e.spd > 1) this.vector(e, p, color);
        if (e.ours || id === this.selected) { ours.push([p, e, id]); continue; }
        this.shape(e, p, false, color);
        this.hits.push({ x: p.x, y: p.y, id });
      }
      // Bizim taşıtlarımız ve seçili olan en üstte, halkalı ve etiketli
      for (const [p, e, id] of ours) {
        ctx.beginPath(); ctx.arc(p.x, p.y, 17, 0, 7); ctx.fillStyle = soft; ctx.fill();
        this.shape(e, p, true, e.ours ? ac2 : '#fff');
        if (e.label) this.label(e.label, p.x + 16, p.y - 14, e.ours ? ac2 : '#fff');
        this.hits.push({ x: p.x, y: p.y, id });
      }
    },
    shape(e, p, big, color) {
      const ctx = this.ctx;
      const a = (e.hdg || 0) * Math.PI / 180;
      ctx.save();
      ctx.translate(p.x, p.y);
      ctx.rotate(a);
      if ((e.kind || KIND[this.opts.mode]) === 'plane') {
        const sc = big ? 1.25 : .8;
        ctx.scale(sc, sc);
        ctx.fillStyle = color; ctx.fill(PLANE);
        ctx.strokeStyle = 'rgba(0,0,0,.5)'; ctx.lineWidth = .8 / sc; ctx.stroke(PLANE);
      } else {
        const s = big ? 8 : (e.kind === 'train' ? 4.5 : 5);
        ctx.beginPath(); ctx.moveTo(0, -s * 1.4); ctx.lineTo(s * .85, s); ctx.lineTo(0, s * .5); ctx.lineTo(-s * .85, s); ctx.closePath();
        ctx.fillStyle = color; ctx.fill();
        if (big) { ctx.strokeStyle = '#fff'; ctx.lineWidth = 2; ctx.stroke(); }
      }
      ctx.restore();
    },
    trail(it, color) {
      const ctx = this.ctx;
      ctx.save();
      ctx.beginPath();
      it.trail.forEach(([lat, lon], i) => { const q = this.point(lat, lon); if (i) ctx.lineTo(q.x, q.y); else ctx.moveTo(q.x, q.y); });
      const q = this.point(it.cur.lat, wrapLon(it.cur.lon)); ctx.lineTo(q.x, q.y);
      ctx.strokeStyle = color; ctx.globalAlpha = .35; ctx.lineWidth = 1.2; ctx.stroke();
      ctx.restore();
    },
    vector(e, p, color) {
      // 30 dakikada gidilecek mesafe (km) → ekran pikseli; yön = heading
      const km = e.spd * .5, a = (e.hdg || 0) * Math.PI / 180;
      const dLat = km / 111 * Math.cos(a), dLon = km / (111 * Math.max(.2, Math.cos(e.lat * Math.PI / 180))) * Math.sin(a);
      const q = this.point(e.lat + dLat, e.lon + dLon);
      const ctx = this.ctx;
      ctx.save(); ctx.beginPath(); ctx.moveTo(p.x, p.y); ctx.lineTo(q.x, q.y);
      ctx.strokeStyle = color; ctx.globalAlpha = .7; ctx.lineWidth = 1; ctx.stroke(); ctx.restore();
    },
    label(text, x, y, color) {
      const ctx = this.ctx;
      ctx.font = '600 12px ' + css('--m-font');
      ctx.lineWidth = 3; ctx.strokeStyle = 'rgba(0,0,0,.65)'; ctx.strokeText(text, x, y);
      ctx.fillStyle = color; ctx.fillText(text, x, y);
    },
    nearest(pt) {
      let best = null, bd = 14 * 14;
      for (const hit of this.hits) {
        const d = (hit.x - pt.x) ** 2 + (hit.y - pt.y) ** 2;
        if (d < bd) { bd = d; best = hit; }
      }
      return best;
    },
    onClick(ev) {
      const hit = this.nearest(ev.containerPoint);
      if (!hit) return;
      this.select(hit.id);
      if (this.opts.onSelect) this.opts.onSelect(this.get(hit.id));
    },
    onHover(ev) {
      const hit = this.nearest(ev.containerPoint);
      this.map.getContainer().style.cursor = hit ? 'pointer' : '';
      if (!this.tip) { this.tip = L.DomUtil.create('div', 'ko-map-tip', this.map.getContainer()); this.tip.hidden = true; }
      if (!hit) { this.tip.hidden = true; return; }
      const e = this.get(hit.id);
      const parts = [e.label || e.id];
      const kinds = { container: 'Konteyner', tanker: 'Tanker', bulk: 'Dökme yük', cargo: 'Kargo uçuşu' };
      if (kinds[e.vk]) parts.push(kinds[e.vk]);
      if (Number.isFinite(e.spd)) parts.push(this.opts.mode === 'sea' ? (e.spd / 1.852).toLocaleString('tr-TR', { maximumFractionDigits: 1 }) + ' kn' : Math.round(e.spd) + ' km/sa');
      if (Number.isFinite(e.hdg)) parts.push(Math.round(e.hdg) + '°');
      if (Number.isFinite(e.alt) && e.alt > 0) parts.push(Math.round(e.alt).toLocaleString('tr-TR') + ' ft');
      this.tip.textContent = parts.join(' · ');
      this.tip.style.left = (hit.x + 14) + 'px';
      this.tip.style.top = (hit.y + 10) + 'px';
      this.tip.hidden = false;
    }
  });

  /** Rota çizgisi: tamamı kesikli, gidilen kısım düz. path: [[lat,lon],...]; boylamlar 180° geçişinde açılır. */
  function unwrap(path) {
    const out = [];
    let prev = null;
    for (const [lat, lon0] of path || []) {
      if (!valid(lat, lon0)) continue;
      let lon = lon0;
      if (prev !== null) { while (lon - prev > 180) lon -= 360; while (lon - prev < -180) lon += 360; }
      out.push([lat, lon]); prev = lon;
    }
    return out;
  }

  function cut(path, progress) {
    if (path.length < 2) return path;
    const seg = [];
    let total = 0;
    for (let i = 1; i < path.length; i++) { const d = L.latLng(path[i - 1]).distanceTo(path[i]); seg.push(d); total += d; }
    let left = Math.max(0, Math.min(1, progress || 0)) * total;
    const out = [path[0]];
    for (let i = 1; i < path.length; i++) {
      if (left >= seg[i - 1]) { out.push(path[i]); left -= seg[i - 1]; continue; }
      const t = seg[i - 1] ? left / seg[i - 1] : 0;
      out.push([path[i - 1][0] + (path[i][0] - path[i - 1][0]) * t, path[i - 1][1] + (path[i][1] - path[i - 1][1]) * t]);
      break;
    }
    return out;
  }

  function create(elId, opts) {
    opts = opts || {};
    const mode = opts.mode || document.documentElement.dataset.mode || 'sea';
    const v = VIEWS[mode] || VIEWS.sea;
    const map = L.map(elId, {
      zoomControl: false, worldCopyJump: true, minZoom: 2, maxZoom: 14, preferCanvas: true,
      zoomSnap: .25, attributionControl: true, dragging: opts.interactive !== false, scrollWheelZoom: opts.interactive !== false
    }).setView([v.lat, v.lon], v.zoom);
    map.attributionControl.setPrefix(false);
    if (opts.interactive !== false) L.control.zoom({ position: 'bottomright', zoomInTitle: 'Yakınlaştır', zoomOutTitle: 'Uzaklaştır' }).addTo(map);
    const basemap = window.KoBasemaps.attach(map);

    const layer = new EntityLayer({ mode, onSelect: opts.onSelect, trails: !!opts.trails, vectors: !!opts.vectors });
    layer.addTo(map);
    if (!map.getPane('route')) { map.createPane('route'); map.getPane('route').style.zIndex = 410; }
    let routeAll = null, routeDone = null;

    return {
      map, basemap, layer,
      setEntities: list => layer.setEntities(list),
      get: id => layer.get(id),
      select: id => layer.select(id),
      flyTo(view) {
        if (!view) return;
        if (view.bounds) map.flyToBounds(view.bounds, { padding: [60, 60], duration: .8 });
        else if (valid(view.lat, view.lon)) map.flyTo([view.lat, view.lon], view.zoom || map.getZoom(), { duration: .8 });
      },
      setShipmentRoute(path, progress) {
        const all = unwrap(path);
        const done = cut(all, progress);
        const ac = css('--m-ac2');
        if (!routeAll) {
          routeAll = L.polyline(all, { pane: 'route', color: ac, weight: 2, opacity: .6, dashArray: '4 6', interactive: false }).addTo(map);
          routeDone = L.polyline(done, { pane: 'route', color: ac, weight: 3.5, opacity: 1, interactive: false }).addTo(map);
        } else { routeAll.setLatLngs(all); routeDone.setLatLngs(done); }
        return all.length ? L.latLngBounds(all) : null;
      }
    };
  }

  window.KoMap = { create, EntityLayer, unwrap, cut, VIEWS };
})();
