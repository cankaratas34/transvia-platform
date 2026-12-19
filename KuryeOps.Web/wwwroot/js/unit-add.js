// TUR3 madde 11: sevkiyat formunda satır içi taşıt ekleme. Yeni taşıt ayrı istekle kaydedilir ve listede seçili gelir.
(function () {
  const field = document.querySelector('[data-unit-field]');
  if (!field) return;
  const $ = s => field.querySelector(s);
  const open = $('[data-unit-open]'), box = $('[data-unit-add]'), select = $('[data-unit-select]'), err = $('[data-unit-error]');
  const token = document.querySelector('input[name="__RequestVerificationToken"]');
  const merchant = document.querySelector('[name="MerchantId"]');
  open.addEventListener('click', () => {
    box.hidden = !box.hidden;
    open.setAttribute('aria-expanded', String(!box.hidden));
    if (!box.hidden) $('[data-unit-name]').focus();
  });
  $('[data-unit-save]').addEventListener('click', async () => {
    err.hidden = true;
    const body = new URLSearchParams({
      Name: $('[data-unit-name]').value, Ref: $('[data-unit-ref]').value,
      Hired: $('[data-unit-hired]').checked ? 'true' : 'false', MerchantId: merchant ? merchant.value : ''
    });
    if (token) body.append('__RequestVerificationToken', token.value);
    let r;
    try {
      r = await fetch('/yuk/' + field.dataset.mode + '/tasit/yeni', { method: 'POST', body, credentials: 'same-origin' });
    } catch { r = null; }
    const data = r ? await r.json().catch(() => ({})) : {};
    if (!r || !r.ok) { err.textContent = data.error || field.dataset.failed || ''; err.hidden = false; return; }
    const opt = new Option(data.text, data.value, true, true);
    select.add(opt);
    select.value = data.value;
    box.hidden = true;
    open.setAttribute('aria-expanded', 'false');
    $('[data-unit-name]').value = ''; $('[data-unit-ref]').value = ''; $('[data-unit-hired]').checked = false;
  });
})();
