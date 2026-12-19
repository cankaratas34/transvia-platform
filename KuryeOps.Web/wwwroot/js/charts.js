// Rapor grafikleri: kütüphanesiz SVG. Tek seri, sektör vurgu rengi (--a); ızgara ve eksen silik.
// Her işaretin <title>'ı fareyle üzerine gelince ayrıntıyı gösterir; tam veri kartın tablo görünümündedir.
(() => {
  const el = document.getElementById('rp-data');
  if (!el) return;
  const data = JSON.parse(el.textContent);
  const NS = 'http://www.w3.org/2000/svg';
  const fmt = new Intl.NumberFormat(data._locale || 'tr-TR', { maximumFractionDigits: 1 });

  function svg(w, h) {
    const s = document.createElementNS(NS, 'svg');
    s.setAttribute('viewBox', `0 0 ${w} ${h}`);
    s.setAttribute('width', '100%');
    s.setAttribute('preserveAspectRatio', 'xMinYMin meet');
    s.setAttribute('aria-hidden', 'true');
    return s;
  }
  function node(name, attrs, parent, text) {
    const n = document.createElementNS(NS, name);
    for (const [k, v] of Object.entries(attrs)) n.setAttribute(k, v);
    if (text != null) n.textContent = text;
    if (parent) parent.appendChild(n);
    return n;
  }
  function tip(mark, text) { node('title', {}, mark, text); return mark; }
  function empty(host) { const p = document.createElement('p'); p.className = 'rp-empty'; p.textContent = data._empty || 'Bu aralıkta veri yok.'; host.replaceChildren(p); }
  // Üst kenarı yuvarlatılmış, tabana oturan çubuk yolu.
  function barPath(x, y, w, h, r) {
    r = Math.min(r, w / 2, h);
    return `M${x},${y + h}V${y + r}Q${x},${y} ${x + r},${y}H${x + w - r}Q${x + w},${y} ${x + w},${y + r}V${y + h}Z`;
  }
  // Adet ekseni: 4 aralık, adım tam sayı ve 1-2-5 dizisinden (3,8 gibi kesirli işaret çıkmaz).
  function niceMax(v) {
    const raw = Math.max(1, v / 4), p = Math.pow(10, Math.floor(Math.log10(raw)));
    const step = [1, 2, 5, 10].map(m => m * p).find(m => m >= raw);
    return Math.max(4, Math.ceil(step) * 4);
  }

  const kinds = {
    // dikey çubuk (günlük)
    vbar(host, points) {
      if (!points.some(p => p.value > 0)) return empty(host);
      const W = 560, H = 220, L = 34, B = 26, T = 10;
      const s = svg(W, H), max = niceMax(Math.max(...points.map(p => p.value)));
      const ph = H - B - T, slot = (W - L) / points.length, bw = Math.max(4, Math.min(28, slot - 6));
      for (let i = 0; i <= 4; i++) {
        const y = T + ph - ph * i / 4;
        node('line', { x1: L, x2: W, y1: y, y2: y, class: 'grid' }, s);
        node('text', { x: L - 6, y: y + 4, class: 'ax', 'text-anchor': 'end' }, s, fmt.format(max * i / 4));
      }
      const every = Math.ceil(points.length / 10);
      points.forEach((p, i) => {
        const x = L + slot * i + (slot - bw) / 2, h = ph * p.value / max;
        if (h > 0) tip(node('path', { d: barPath(x, T + ph - h, bw, h, 4), class: 'rp-bar' }, s), p.tip);
        tip(node('rect', { x: L + slot * i, y: T, width: slot, height: ph, class: 'hit' }, s), p.tip);
        if (i % every === 0) node('text', { x: x + bw / 2, y: H - 8, class: 'ax', 'text-anchor': 'middle' }, s, p.label);
      });
      host.appendChild(s);
    },
    // çizgi (yüzde, 0-100); veri olmayan gün boşluk bırakır
    line(host, points) {
      if (!points.some(p => p.value != null)) return empty(host);
      const W = 560, H = 220, L = 40, R = 12, B = 26, T = 12;
      const s = svg(W, H), ph = H - B - T, pw = W - L - R;
      const x = i => L + (points.length === 1 ? pw / 2 : pw * i / (points.length - 1));
      const y = v => T + ph - ph * v / 100;
      [0, 25, 50, 75, 100].forEach(v => {
        node('line', { x1: L, x2: W - R, y1: y(v), y2: y(v), class: 'grid' }, s);
        node('text', { x: L - 6, y: y(v) + 4, class: 'ax', 'text-anchor': 'end' }, s, v + ' %');
      });
      let d = '', pen = false;
      points.forEach((p, i) => {
        if (p.value == null) { pen = false; return; }
        d += (pen ? 'L' : 'M') + x(i) + ',' + y(p.value); pen = true;
      });
      node('path', { d, class: 'stroke' }, s);
      const every = Math.ceil(points.length / 10);
      points.forEach((p, i) => {
        if (p.value != null) tip(node('circle', { cx: x(i), cy: y(p.value), r: 4.5, class: 'dot' }, s), p.tip);
        tip(node('rect', { x: x(i) - pw / points.length / 2, y: T, width: Math.max(8, pw / points.length), height: ph, class: 'hit' }, s), p.tip);
        if (i % every === 0) node('text', { x: x(i), y: H - 8, class: 'ax', 'text-anchor': 'middle' }, s, p.label);
      });
      host.appendChild(s);
    },
    // yatay çubuk (sıralı kategoriler), değer etiketi çubuğun sonunda
    hbar(host, rows) {
      if (!rows.length || !rows.some(r => r.value > 0)) return empty(host);
      rows = rows.slice(0, 10);
      const W = 560, row = 30, L = 220, R = 44, H = rows.length * row + 6;
      const s = svg(W, H), max = Math.max(...rows.map(r => r.value), 1);
      rows.forEach((r, i) => {
        const y = i * row + 6, w = Math.max(r.value > 0 ? 3 : 0, (W - L - R) * r.value / max);
        const label = r.label.length > 34 ? r.label.slice(0, 33) + '…' : r.label;
        node('text', { x: L - 10, y: y + 15, class: 'lbl', 'text-anchor': 'end' }, s, label);
        if (w > 0) tip(node('path', { d: `M${L},${y}H${L + w - 4}Q${L + w},${y} ${L + w},${y + 4}V${y + 16}Q${L + w},${y + 20} ${L + w - 4},${y + 20}H${L}Z`, class: 'rp-bar' }, s), r.tip);
        node('text', { x: L + w + 8, y: y + 15, class: 'val' }, s, r.display);
        tip(node('rect', { x: 0, y: y - 4, width: W, height: row, class: 'hit' }, s), r.tip);
      });
      host.appendChild(s);
    },
    // ısı haritası: tek ton, opaklıkla yoğunluk (sıralı ölçek)
    heat(host, h) {
      const max = Math.max(...h.values.flat());
      if (max === 0) return empty(host);
      const W = 1080, L = 44, T = 18, cw = (W - L) / 24, ch = 26, H = T + ch * 7 + 4;
      const s = svg(W, H);
      for (let hr = 0; hr < 24; hr += 2) node('text', { x: L + cw * hr + cw / 2, y: 12, class: 'ax', 'text-anchor': 'middle' }, s, String(hr).padStart(2, '0'));
      h.values.forEach((row, d) => {
        node('text', { x: L - 8, y: T + ch * d + 17, class: 'ax', 'text-anchor': 'end' }, s, h.rows[d]);
        row.forEach((v, hr) => {
          const cell = node('rect', { x: L + cw * hr + 1, y: T + ch * d + 1, width: cw - 2, height: ch - 2, rx: 4, class: v ? 'cell' : 'cell zero' }, s);
          if (v) cell.style.fillOpacity = (0.15 + 0.85 * v / max).toFixed(2);
          tip(cell, `${h.rows[d]} ${String(hr).padStart(2, '0')}:00–${String(hr + 1).padStart(2, '0')}:00 · ${v} sipariş`);
        });
      });
      host.appendChild(s);
    }
  };

  document.querySelectorAll('[data-chart]').forEach(host => {
    const draw = kinds[host.dataset.chart], src = data[host.dataset.source];
    if (draw && src) draw(host, src);
  });
})();
