// Deniz / hava / demiryolu ekranlarının ortak istemcisi:
// - harita (KoMap) + /hubs/feed aboneliği (görünür kutu, mod); SignalR yoksa seçili taşıt 5 sn'de bir yoklanır,
// - seçili sevkiyatın rotası/ilerlemesi (/yuk/{mod}/{ref}/veri), çekmece yenileme (/panel),
// - kilometre taşı düğmeleri (data-mark) ve "taşıta bağla" (data-link-open) — antiforgery ile POST,
// - /hubs/ops "shipmentChanged" gelince çekmece ve liste yenilenir.
(function () {
  'use strict';
  const $ = (s, r) => (r || document).querySelector(s);
  const token = () => ($('input[name="__RequestVerificationToken"]') || {}).value || '';
  const enc = encodeURIComponent;

  function toast(msg, bad) {
    const t = $('[data-toast]');
    if (!t) return;
    t.textContent = msg;
    t.classList.toggle('is-bad', !!bad);
    t.hidden = false;
    clearTimeout(toast.timer);
    toast.timer = setTimeout(() => { t.hidden = true; }, 5000);
  }

  function post(url, data) {
    const body = new FormData();
    body.append('__RequestVerificationToken', token());
    Object.entries(data || {}).forEach(([k, v]) => body.append(k, v));
    return fetch(url, { method: 'POST', body, credentials: 'same-origin', headers: { 'X-Requested-With': 'fetch' } });
  }

  function init(cfg) {
    const mode = cfg.mode;
    const sel = $('#sel');
    let ref = sel ? sel.dataset.selected : null;
    let unitId = null, framed = false;
    const view = window.KoMap.create('mode-map', {
      mode, trails: !!cfg.trails, vectors: !!cfg.vectors,
      onSelect(e) { if (cfg.onEntity) cfg.onEntity(e); }
    });
    const stopsLayer = L.layerGroup().addTo(view.map);

    function decorate(list) {
      return list.map(p => ({
        id: p.id, lat: p.lat, lon: p.lon, hdg: p.hdg, spd: p.spd, alt: p.alt, label: p.lbl, live: p.src === 'live', vk: p.k || null,
        kind: cfg.kind, ours: unitId != null && p.uid === unitId
      }));
    }

    // İsteğe bağlı süzgeç (ör. hava: yalnız kargo uçuşları); bizim taşıtımız her zaman görünür.
    let last = [];
    const visible = list => cfg.filter ? list.filter(e => e.ours || cfg.filter(e)) : list;
    function refilter() { view.setEntities(visible(decorate(last))); }

    async function loadData() {
      if (!ref) return;
      const r = await fetch(`/yuk/${mode}/${enc(ref)}/veri`, { credentials: 'same-origin' });
      if (!r.ok) return;
      const d = await r.json();
      unitId = d.unitId;
      const bounds = view.setShipmentRoute(d.route, d.progress);
      stopsLayer.clearLayers();
      if (cfg.drawStops !== false) (d.stops || []).forEach(s => {
        L.circleMarker([s.lat, s.lon], { pane: 'route', radius: 6, weight: 2.5, color: getComputedStyle(document.documentElement).getPropertyValue('--m-ac').trim(), fillColor: '#06202f', fillOpacity: 1, interactive: false })
          .bindTooltip(s.name, { permanent: true, direction: 'right', className: 'ko-stop-label', offset: [8, 0] }).addTo(stopsLayer);
      });
      if (!framed && bounds) {
        // Mobilde paneller çekmecede: üstte gezinme/şerit, altta kapalı çekmece kadar boşluk yeter.
        const mobile = window.matchMedia('(max-width: 900px)').matches;
        const tl = mobile ? [24, cfg.padTopMobile || 130] : [cfg.padLeft || 60, cfg.padTop || 80];
        const br = mobile ? [24, 130] : [cfg.padRight || 60, cfg.padBottom || 80];
        view.map.fitBounds(bounds, { paddingTopLeft: tl, paddingBottomRight: br, maxZoom: 9 });
        framed = true;
      }
      if (d.position && !connected) view.setEntities([{ id: 'unit:' + d.unitId, lat: d.position.lat, lon: d.position.lon, hdg: d.position.heading, spd: d.position.speedKmh, alt: d.position.altitudeFt, label: d.unitName, kind: cfg.kind, ours: true }]);
      if (cfg.onData) cfg.onData(d);
    }

    async function reloadPanel() {
      if (!ref || !sel) return;
      const r = await fetch(`/yuk/${mode}/${enc(ref)}/panel`, { credentials: 'same-origin' });
      if (r.ok) { sel.innerHTML = await r.text(); await loadData(); }
    }

    async function reloadList() {
      const box = $('[data-list]');
      if (!box) return;
      const q = ($('input[name="q"]') || {}).value || '';
      const r = await fetch(`/yuk/${mode}/liste?q=${enc(q)}`, { credentials: 'same-origin' });
      if (!r.ok) return;
      const items = await r.json();
      items.forEach(it => {
        const a = box.querySelector(`a[data-ref="${CSS.escape(it.reference)}"]`);
        const meta = a && a.querySelector('.m-mut');
        if (meta) meta.firstChild.textContent = `${it.nextMilestone || 'Tamamlandı'} · ${it.done}/${it.total}`;
      });
    }

    // Madde 8: firma kullanıcısı ve operasyon için ortak sonuç işleme (geri al, durak zamanı).
    async function apply(r, okMsg) {
      const msg = decodeURIComponent(r.headers.get('X-Freight-Message') || '');
      if (r.ok) { sel.innerHTML = await r.text(); toast(msg || okMsg); await loadData(); reloadList(); }
      else { toast(msg || await r.text() || 'İşlem yapılamadı.', true); await reloadPanel(); }
    }
    document.addEventListener('submit', async ev => {
      const form = ev.target.closest('[data-leg-form]');
      if (!form || !ref) return;
      ev.preventDefault();
      const f = new FormData(form);
      await apply(await post(`/yuk/rail/${enc(ref)}/durak`, { Seq: form.dataset.seq, Arrival: f.get('Arrival') || '', Departure: f.get('Departure') || '' }), 'Kaydedildi.');
    });
    document.addEventListener('click', async ev => {
      const undo = ev.target.closest('[data-undo]');
      if (!undo || !ref) return;
      undo.disabled = true;
      await apply(await post(`/yuk/${mode}/${enc(ref)}/geri-al`), 'Geri alındı.');
    });

    // Düğmeler: kilometre taşı ve taşıta bağlama
    document.addEventListener('click', async ev => {
      const mark = ev.target.closest('[data-mark]');
      if (mark && ref) {
        mark.disabled = true;
        const r = await post(`/yuk/${mode}/${enc(ref)}/tas`, { Code: mark.dataset.mark });
        const msg = decodeURIComponent(r.headers.get('X-Freight-Message') || '');
        if (r.ok) { sel.innerHTML = await r.text(); toast(msg || 'İşaretlendi.'); await loadData(); reloadList(); }
        else { toast(msg || await r.text() || 'İşlem yapılamadı.', true); await reloadPanel(); }
        return;
      }
      const open = ev.target.closest('[data-link-open]');
      if (open) {
        const list = $('[data-link-list]');
        if (!list) return;
        if (!list.hidden) { list.hidden = true; return; }
        const r = await fetch(`/yuk/${mode}/tasitlar`, { credentials: 'same-origin' });
        const items = r.ok ? await r.json() : [];
        list.replaceChildren(...items.slice(0, 25).map(c => {
          const b = document.createElement('button');
          b.type = 'button'; b.className = 'm-link-item'; b.dataset.link = c.trackId;
          b.textContent = `${c.label} · ${c.trackId}${c.live ? ' · canlı' : ' · sim'}`;
          return b;
        }));
        if (!items.length) list.textContent = 'Bu modda bağlanabilecek taşıt yok.';
        const none = document.createElement('button');
        none.type = 'button'; none.className = 'm-link-item'; none.dataset.link = ''; none.textContent = 'Bağı kaldır (simülasyon)';
        list.append(none);
        list.hidden = false;
        return;
      }
      const pick = ev.target.closest('[data-link]');
      if (pick && ref) {
        const r = await post(`/yuk/${mode}/${enc(ref)}/tasit`, { TrackId: pick.dataset.link });
        toast(r.ok ? (pick.dataset.link ? 'Taşıt bağlandı; canlı konum gelince harita onu izler.' : 'Bağ kaldırıldı.') : 'Bağlanamadı.', !r.ok);
        await reloadPanel();
      }
    });

    // Konum akışı
    let connected = false, conn = null;
    function bbox() { const b = view.map.getBounds(); return [b.getSouth(), b.getWest(), b.getNorth(), b.getEast()]; }
    async function subscribe() { if (connected) await conn.invoke('Subscribe', mode, ...bbox()).catch(() => {}); }
    let t = 0;
    view.map.on('moveend', () => { clearTimeout(t); t = setTimeout(subscribe, 250); });

    if (window.signalR) {
      conn = new signalR.HubConnectionBuilder().withUrl('/hubs/feed').withAutomaticReconnect().build();
      conn.on('positions', list => { last = list; const d = visible(decorate(list)); view.setEntities(d); if (cfg.onPositions) cfg.onPositions(d); });
      conn.onreconnected(() => { connected = true; subscribe(); });
      conn.onclose(() => { connected = false; });
      conn.start().then(() => { connected = true; subscribe(); }).catch(() => { connected = false; });

      const ops = new signalR.HubConnectionBuilder().withUrl('/hubs/ops').withAutomaticReconnect().build();
      ops.on('shipmentChanged', e => { if (e && e.mode === mode) { if (e.reference === ref) reloadPanel(); reloadList(); } });
      ops.start().catch(() => {});
    }
    // Yedek: SignalR yoksa ya da koptuysa seçili taşıt yoklanır; çekmece 20 sn'de bir tazelenir (kalan mesafe, serbest gün).
    setInterval(() => { if (!connected) loadData(); }, 5000);
    setInterval(reloadPanel, 20000);

    loadData();
    return { view, reloadPanel, loadData, refilter };
  }

  window.KoFreight = { init, toast };
})();
