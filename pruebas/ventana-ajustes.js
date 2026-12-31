// La ventana principal de verdad (con --remote-debugging-port=9334): los periodos de «Partidas» y los ajustes nuevos
// (1.9.11: ventana para otro monitor y sin aceleración gráfica), pulsados como el usuario. No usa la carpeta de datos real.
// Uso: node pruebas/ventana-ajustes.js <carpeta de salida> <MAYHEM_DATA_DIR de la app abierta>
const fs = require('node:fs'), path = require('node:path');
const [out, dataDir] = process.argv.slice(2); fs.mkdirSync(out, { recursive: true });
const sleep = ms => new Promise(r => setTimeout(r, ms));
let fails = 0; const check = (ok, what) => { console.log(`${ok ? 'ok    ' : 'FALLO '} ${what}`); if (!ok) fails++; };
(async () => {
  let t; for (let i = 0; i < 60 && !t; i++) { try { t = (await (await fetch('http://127.0.0.1:9334/json')).json()).find(x => x.url.includes('mayhem.local')); } catch { } if (!t) await sleep(1000); }
  if (!t) { console.log('FALLO: no encuentro la ventana principal'); process.exit(1); }
  const ws = new WebSocket(t.webSocketDebuggerUrl); await new Promise(r => ws.onopen = r);
  let id = 0; const pend = new Map(), errors = [];
  ws.onmessage = e => { const m = JSON.parse(e.data); if (pend.has(m.id)) { pend.get(m.id)(m); pend.delete(m.id); } if (m.method === 'Runtime.exceptionThrown') errors.push(m.params.exceptionDetails.exception?.description ?? m.params.exceptionDetails.text); };
  const cdp = (method, params = {}) => new Promise(r => { const i = ++id; pend.set(i, r); ws.send(JSON.stringify({ id: i, method, params })); });
  const js = async e => (await cdp('Runtime.evaluate', { expression: e, returnByValue: true, awaitPromise: true })).result?.result?.value;
  const shot = async n => fs.writeFileSync(path.join(out, n + '.png'), Buffer.from((await cdp('Page.captureScreenshot')).result.data, 'base64'));
  await cdp('Runtime.enable'); await sleep(5000);
  await js('showTab("games")'); await sleep(2000);
  // Lo que tiene que salir, contado aparte con el archivo de partidas.
  const file = path.join(dataDir, 'my-matches.jsonl');
  const mine = fs.existsSync(file) ? [...new Map(fs.readFileSync(file, 'utf8').split('\n').filter(l => l.trim()).map(l => JSON.parse(l)).map(m => [m.id, m])).values()].filter(m => m.dur >= 300) : [];
  const start = days => { const d = new Date(); d.setHours(0, 0, 0, 0); d.setDate(d.getDate() - days + 1); return d.getTime(); };
  for (const [key, days] of [['today', 1], ['week', 7], ['month', 30], ['all', 0]]) {
    const want = mine.filter(m => days === 0 || m.date >= start(days)), wins = want.filter(m => m.w).length;
    await js(`document.querySelector('[data-period="${key}"]').click()`); await sleep(1500);
    const got = await js(`JSON.stringify({ on: document.querySelector('.periods .on')?.dataset.period, n: document.querySelector('.periods .on small')?.innerText, wl: document.querySelector('.rec .wl')?.innerText ?? '' })`);
    const g = JSON.parse(got); const ok = g.on === key && Number(g.n.replace(/\D/g, '')) === want.length && (want.length === 0 ? g.wl === '' : g.wl.replace(/\s+/g, ' ') === `${wins}V ${want.length - wins}D`);
    check(ok, `periodo ${key}: ${got} (esperado ${want.length} partidas, ${wins} victorias)`); await shot('periodo-' + key);
  }
  const settings = () => JSON.parse(fs.readFileSync(path.join(dataDir, 'settings.json'), 'utf8').replace(/^\uFEFF/, ''));
  const log = () => fs.readFileSync(path.join(dataDir, 'overlay.log'), 'utf8');
  await js('showTab("settings")'); await sleep(1200); await shot('ajustes');
  for (const [key, field] of [['monitorWindow', 'MonitorWindow'], ['noGpu', 'NoGpu'], ['noGpu', 'NoGpu'], ['monitorWindow', 'MonitorWindow']]) {
    const before = !!settings()[field], starts = log().split('Overlay Electron conectado').length;
    await js(`document.querySelector('[data-key="${key}"]').click()`); await sleep(key === 'noGpu' ? 6000 : 1500);
    check(settings()[field] === !before && await js(`document.querySelector('[data-key="${key}"]').checked`) === !before, `ajuste ${key}: ${before} → ${settings()[field]}`);
    if (key === 'noGpu') check(log().split('Overlay Electron conectado').length === starts + 1, 'el panel se reinició solo y volvió a conectarse');
  }
  check(!/se cerró solo|no arrancó/.test(log()), 'sin cierres raros del panel en el registro');
  await js('send({ type: "setLanguage", value: "de" })'); await sleep(2500); await js('showTab("games")'); await sleep(1500);
  check(/Heute/.test(await js('document.querySelector(".periods").innerText')), 'periodos en alemán'); await js('showTab("settings")'); await sleep(800); await shot('ajustes-aleman');
  await js('send({ type: "setLanguage", value: "es" })'); await sleep(1500);
  check(errors.length === 0, `sin errores en la página ${errors.slice(0, 2).join(' ')}`);
  console.log(fails ? `${fails} FALLOS` : 'TODO BIEN'); process.exit(fails ? 1 : 0);
})();
