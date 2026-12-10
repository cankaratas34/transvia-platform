// Operasyon asistanı çekmecesi. Yanıt metni textContent ile yazılır (HTML olarak yorumlanmaz).
// "Bu öneriyi uygula" mevcut elle atama formunu kullanıcının kendi yetkisi ve antiforgery belirteciyle gönderir.
(() => {
  const fab = document.querySelector('.as-fab');
  const drawer = document.getElementById('as-drawer');
  if (!fab || !drawer) return;
  const log = drawer.querySelector('.as-log');
  const form = drawer.querySelector('.as-form');
  const token = () => drawer.querySelector('input[name="__RequestVerificationToken"]')?.value ?? '';

  const open = () => { drawer.hidden = false; fab.setAttribute('aria-expanded', 'true'); drawer.querySelector('textarea, .as-close')?.focus(); };
  const close = () => { drawer.hidden = true; fab.setAttribute('aria-expanded', 'false'); fab.focus(); };
  fab.addEventListener('click', () => (drawer.hidden ? open() : close()));
  drawer.querySelector('.as-close').addEventListener('click', close);
  document.addEventListener('keydown', e => { if (e.key === 'Escape' && !drawer.hidden) close(); });

  const bubble = (cls, text) => {
    const p = document.createElement('div');
    p.className = 'as-msg ' + cls;
    p.textContent = text;
    log.appendChild(p);
    log.scrollTop = log.scrollHeight;
    return p;
  };

  const applyButton = a => {
    const f = document.createElement('form');
    f.method = 'post';
    f.action = '/Orders/Assign/' + encodeURIComponent(a.orderId);
    for (const [k, v] of [['CourierId', a.courierId], ['__RequestVerificationToken', token()]]) {
      const i = document.createElement('input'); i.type = 'hidden'; i.name = k; i.value = v; f.appendChild(i);
    }
    const b = document.createElement('button');
    b.type = 'submit';
    b.className = 'btn btn-accent btn-sm';
    b.textContent = `Bu öneriyi uygula: ${a.orderNo} → ${a.courierName}`;
    b.dataset.veil = 'Kurye değiştiriliyor';
    f.appendChild(b);
    return f;
  };

  const render = data => {
    const msg = bubble('bot', '');
    const badge = document.createElement('span');
    badge.className = 'as-badge ' + (data.usedAi ? 'ai' : 'rule');
    badge.textContent = data.usedAi ? 'Yapay zeka' : 'Kural tabanlı';
    const text = document.createElement('p');
    text.textContent = data.text;
    msg.append(badge, text);
    for (const a of data.actions ?? []) msg.appendChild(applyButton(a));
    log.scrollTop = log.scrollHeight;
  };

  const send = async (url, body, label) => {
    if (!log) return;
    open();
    bubble('me', label);
    const wait = bubble('bot wait', 'Yanıt hazırlanıyor…');
    const buttons = drawer.querySelectorAll('button[type=submit]');
    buttons.forEach(b => (b.disabled = true));
    try {
      const fd = body ?? new FormData();
      if (!fd.has('__RequestVerificationToken')) fd.append('__RequestVerificationToken', token());
      const res = await fetch(url, { method: 'POST', body: fd, headers: { Accept: 'application/json' } });
      const data = await res.json().catch(() => null);
      wait.remove();
      if (data && typeof data.text === 'string') render(data);
      else bubble('bot err', 'Asistan yanıt veremedi. Biraz sonra tekrar deneyin.');
    } catch {
      wait.remove();
      bubble('bot err', 'Asistana ulaşılamadı. Bağlantınızı kontrol edip tekrar deneyin.');
    } finally {
      buttons.forEach(b => (b.disabled = false));
    }
  };

  form?.addEventListener('submit', e => {
    e.preventDefault();
    const q = form.querySelector('textarea');
    const question = q.value.trim();
    if (!question) { q.focus(); return; }
    send(form.action, new FormData(form), question);
    q.value = '';
  });
  form?.querySelector('textarea').addEventListener('keydown', e => {
    if (e.key === 'Enter' && !e.shiftKey) { e.preventDefault(); form.requestSubmit(); }
  });

  // Yük ekranlarındaki örnek sorular: soruyu yazar ve gönderir.
  drawer.addEventListener('click', e => {
    const chip = e.target.closest('[data-as-suggest]');
    if (!chip || !form) return;
    form.querySelector('textarea').value = chip.dataset.asSuggest;
    form.requestSubmit();
  });

  // Sipariş detayındaki "Neden riskli?" düğmesi.
  document.addEventListener('click', e => {
    const b = e.target.closest('[data-assistant-risk]');
    if (!b) return;
    const no = b.dataset.assistantRisk;
    send('/asistan/risk/' + encodeURIComponent(no), null, `${no} neden riskli?`);
  });
})();
