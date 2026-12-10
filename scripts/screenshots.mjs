// Yük ekranlarının ekran görüntüleri (Playwright gerektirmez): yerel Chrome/Edge'i başsız açar, DevTools protokolüyle
// giriş yapar, üç modu 390×844 ve 1440×900'de çeker → docs/ekranlar/. Mobilde haritanın görünen oranını da yazar.
// Kullanım (uygulama çalışırken):  KO_EMAIL=kargo@kuryeops.local KO_PASSWORD=... node scripts/screenshots.mjs
// Takip sayfaları: KO_PAGES="takip-deniz=/t/<token>" (token'lar repoya yazılmaz; görüntüde adres çubuğu yok).
// Parola user-secrets'tan gelir; betik onu yazdırmaz ve dosyaya kaydetmez.
import { spawn } from 'node:child_process';
import { mkdirSync, writeFileSync, existsSync, mkdtempSync } from 'node:fs';
import { join, dirname } from 'node:path';
import { tmpdir } from 'node:os';
import { fileURLToPath } from 'node:url';

const BASE = process.env.KO_BASE || 'http://127.0.0.1:5005';
const OUT = join(dirname(fileURLToPath(import.meta.url)), '..', 'docs', 'ekranlar');
const PORT = 9333;
const browsers = [
  'C:/Program Files/Google/Chrome/Application/chrome.exe',
  'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe',
  '/usr/bin/google-chrome', '/usr/bin/chromium'
];
const exe = process.env.KO_BROWSER || browsers.find(existsSync);
if (!exe) throw new Error('Chrome/Edge bulunamadı (KO_BROWSER ile yol verin).');
if (!process.env.KO_EMAIL || !process.env.KO_PASSWORD) throw new Error('KO_EMAIL ve KO_PASSWORD gerekli.');

const profile = mkdtempSync(join(tmpdir(), 'ko-shot-'));
const proc = spawn(exe, ['--headless=new', `--remote-debugging-port=${PORT}`, `--user-data-dir=${profile}`, '--no-first-run',
  '--hide-scrollbars', '--window-size=1440,900', 'about:blank'], { stdio: 'ignore' });
const sleep = ms => new Promise(r => setTimeout(r, ms));

async function version() {
  for (let i = 0; i < 50; i++) {
    try { return await (await fetch(`http://127.0.0.1:${PORT}/json/version`)).json(); } catch { await sleep(200); }
  }
  throw new Error('Tarayıcıya bağlanılamadı.');
}

const { webSocketDebuggerUrl } = await version();
const ws = new WebSocket(webSocketDebuggerUrl);
await new Promise(r => ws.addEventListener('open', r, { once: true }));
let seq = 0;
const pending = new Map();
const waiters = [];
const errors = [];
ws.addEventListener('message', ev => {
  const m = JSON.parse(ev.data);
  if (m.id && pending.has(m.id)) { const p = pending.get(m.id); pending.delete(m.id); m.error ? p.rej(new Error(m.error.message)) : p.res(m.result); return; }
  if (m.method === 'Runtime.exceptionThrown') errors.push(m.params.exceptionDetails.exception?.description || m.params.exceptionDetails.text);
  if (m.method === 'Runtime.consoleAPICalled' && m.params.type === 'error') errors.push(m.params.args.map(a => a.value ?? a.description).join(' '));
  if (m.method === 'Log.entryAdded' && m.params.entry.level === 'error') errors.push(m.params.entry.text + ' ' + (m.params.entry.url || ''));
  for (const w of [...waiters]) if (w.method === m.method && w.session === m.sessionId) { waiters.splice(waiters.indexOf(w), 1); w.res(m.params); }
});
const send = (method, params = {}, sessionId) => new Promise((res, rej) => {
  const id = ++seq; pending.set(id, { res, rej });
  ws.send(JSON.stringify({ id, method, params, sessionId }));
});
const once = (method, session, ms = 20000) => Promise.race([
  new Promise(res => waiters.push({ method, session, res })), sleep(ms)
]);

const { targetId } = await send('Target.createTarget', { url: 'about:blank' });
const { sessionId: s } = await send('Target.attachToTarget', { targetId, flatten: true });
await send('Page.enable', {}, s);
await send('Runtime.enable', {}, s);
await send('Log.enable', {}, s);
const evaluate = async expr => (await send('Runtime.evaluate', { expression: expr, awaitPromise: true, returnByValue: true }, s)).result.value;
async function go(url, wait = 6000) {
  const loaded = once('Page.loadEventFired', s);
  await send('Page.navigate', { url }, s);
  await loaded;
  await sleep(wait);
}

// Giriş
await send('Emulation.setDeviceMetricsOverride', { width: 1440, height: 900, deviceScaleFactor: 1, mobile: false }, s);
await go(`${BASE}/Account/Login`, 500);
await evaluate(`(() => { const f = document.querySelector('form[action*="Login"]') || document.querySelector('form');
  f.querySelector('[name=Email]').value = ${JSON.stringify(process.env.KO_EMAIL)};
  f.querySelector('[name=Password]').value = ${JSON.stringify(process.env.KO_PASSWORD)};
  f.submit(); return true; })()`);
await once('Page.loadEventFired', s);
await sleep(800);

mkdirSync(OUT, { recursive: true });
// KO_PAGES="ad=/yol,ad2=/yol2" ile başka sayfalar (ör. müşteri takip bağlantıları) çekilir.
const pages = process.env.KO_PAGES
  ? process.env.KO_PAGES.split(',').map(x => x.split('=')).map(([n, p]) => [n, p.startsWith('/') ? p : '/' + p])
  : [['deniz', '/Deniz'], ['hava', '/Hava'], ['demiryolu', '/Demiryolu']];
const sizes = [[390, 844, true], [1440, 900, false]];
const report = [];
for (const [w, h, mobile] of sizes) {
  await send('Emulation.setDeviceMetricsOverride', { width: w, height: h, deviceScaleFactor: mobile ? 2 : 1, mobile }, s);
  await send('Emulation.setTouchEmulationEnabled', { enabled: mobile }, s);
  for (const [name, path] of pages) {
    await go(BASE + path, 7000);
    const shot = await send('Page.captureScreenshot', { format: 'png' }, s);
    const file = join(OUT, `${name}-${w}x${h}.png`);
    writeFileSync(file, Buffer.from(shot.data, 'base64'));
    // Haritanın görünen oranı: üstteki panellerin altından çekmecenin üstüne kadar
    const ratio = await evaluate(`(() => {
      const H = innerHeight; const sheet = document.querySelector('.m-sheet');
      const bottom = sheet ? sheet.getBoundingClientRect().top : H;
      const tops = [...document.querySelectorAll('.mode-switch, .air-search, .rail-pick, .m-sheet-top')].map(e => e.getBoundingClientRect().bottom).filter(Boolean);
      const top = tops.length ? Math.max(...tops) : 0;
      return Math.round(Math.max(0, bottom - top) / H * 100);
    })()`);
    const errs = errors.splice(0).filter(e => !/favicon/.test(e));
    if (errs.length) console.log(`  JS/kaynak hataları (${name} ${w}×${h}):\n   - ` + [...new Set(errs)].slice(0, 6).join('\n   - '));
    report.push(`${name} ${w}×${h}: ${file.split(/[\\/]/).slice(-2).join('/')} · harita görünür ≈ %${ratio}`);
    console.log(report.at(-1));
  }
}
ws.close();
proc.kill();
