// La ventana aparte («segundo monitor») de verdad: hace de programa en C# (tubería), abre el overlay real y comprueba
// cuándo sale, qué enseña estrecha y ancha, qué pasa con la X y si recuerda su sitio. ~25 s. No toca la app instalada
// (perfil aparte) ni mueve el ratón.   Uso:  node pruebas/ventana-monitor/probar.js <salida>
const net = require('node:net'), path = require('node:path'), fs = require('node:fs'), { spawn, execFileSync } = require('node:child_process');
const root = path.join(__dirname, '..', '..'), out = path.resolve(process.argv[2] ?? 'salida-monitor');
fs.rmSync(path.join(out, 'perfil'), { recursive: true, force: true }); fs.mkdirSync(path.join(out, 'perfil'), { recursive: true });
const ps = fs.readFileSync(path.join(__dirname, 'ventana.ps1'), 'utf8');
const electron = path.join(root, 'overlay-electron/node_modules/electron/dist/electron.exe');
const sleep = ms => new Promise(r => setTimeout(r, ms));
let fails = 0; const check = (ok, what) => { console.log(`${ok ? 'ok    ' : 'FALLO '} ${what}`); if (!ok) fails++; };
// La partida de ejemplo de pruebas/panel-juego.
const src = fs.readFileSync(path.join(root, 'pruebas/panel-juego/main.js'), 'utf8');
const game = new Function(src.slice(src.indexOf('const ICONS'), src.indexOf('\n};\n', src.indexOf('const game = ')) + 4) + 'return game;')()('es');
const card = (id, name, score, grade, best) => ({ id, name, score, grade, best, scoreLabel: 'Buena', games: 4200, global: true, confidence: 3, goodItems: [], box: { x: 0, y: 0, w: 10, h: 10 } });
const cards = [card(1, 'Mazo de Hielo', 82, 'S', true), card(2, 'Goliat', 61, 'A'), card(3, 'Tormenta', 44, 'C')];

async function session(steps, extra = []) {
  const pipe = `mayhem-prueba-monitor-${process.pid}-${Date.now()}`, received = [];
  let sock = null;
  const server = net.createServer(s => { sock = s; s.setEncoding('utf8'); let buf = '';
    s.on('data', d => { buf += d; let i; while ((i = buf.indexOf('\n')) >= 0) { try { received.push(JSON.parse(buf.slice(0, i))); } catch { } buf = buf.slice(i + 1); } }); s.on('error', () => { }); }).listen('\\\\.\\pipe\\' + pipe);
  const child = spawn(electron, [path.join(root, 'overlay-electron'), `--mayhem-pipe=${pipe}`, `--user-data-dir=${path.join(out, 'perfil')}`, ...extra],
    { env: { ...process.env, MAYHEM_OVERLAY_SHOT: out }, stdio: ['ignore', 'ignore', 'pipe'] });
  let errors = ''; child.stderr.setEncoding('utf8'); child.stderr.on('data', d => errors += d);
  for (let i = 0; i < 60 && !sock; i++) await sleep(150);
  const send = m => sock.write(JSON.stringify(m) + '\n');
  const live = (phase, on, extra = {}) => send({ type: 'live', phase, lang: extra.lang ?? 'es', champSelect: [], area: { x: 0, y: 0, w: 1920, h: 1080 }, panel: extra.panel ?? false, monitorWindow: on, game: phase === 'ingame' ? { ...game, ...extra.game } : null });
  // Ventanas visibles de este Electron con título «Mayhem Advisor» y marco: sitio y tamaño (user32).
  const win = action => JSON.parse(execFileSync('powershell.exe', ['-NoProfile', '-NonInteractive', '-Command', `$ProcessId = ${child.pid}; $Action = '${action}'\n${ps}`], { encoding: 'utf8' }).trim() || 'null');
  try { await steps({ send, live, win, received }); }
  finally { send({ type: 'quit' }); await sleep(1200); check(child.exitCode === 0, `se cierra sola con la app (código ${child.exitCode})`); if (child.exitCode === null) child.kill(); server.close();
    const page = errors.split('\n').filter(l => /\[(monitor|overlay) page\].*(Error|error)/.test(l)); check(page.length === 0, `sin errores en las páginas ${page.slice(0, 2).join(' ')}`); }
}
const text = () => { try { return fs.readFileSync(path.join(out, 'monitor.txt'), 'utf8'); } catch { return ''; } };
const keep = name => { for (const e of ['png', 'txt']) try { fs.renameSync(path.join(out, 'monitor.' + e), path.join(out, `${name}.${e}`)); } catch { } };

(async () => {
  let placed;
  await session(async ({ send, live, win, received }) => {
    live('home', false); await sleep(1200);
    check(win('ver') === null, 'con el ajuste quitado no hay ventana');
    live('ingame', false); await sleep(800); check(win('ver') === null, 'tampoco en partida');
    live('home', true); await sleep(800); check(win('ver') === null, 'puesto y sin partida: espera sin molestar');
    send({ type: 'monitor', on: true }); await sleep(2200);
    check(win('ver')?.activable === true, 'al activarlo sale ya, como una ventana normal'); check(/cuando empiece la partida/.test(text()), 'y dice que espera la partida'); keep('1-espera');
    win('mover 60 70 360 700'); await sleep(900);
    live('ingame', true); await sleep(1800);
    let w = win('ver'); check(w?.activable === false && w?.encima, 'en partida no le quita el foco al juego y queda encima');
    check(/Guinsoo/.test(text()) && /Compra\s+Adaptar\s+Aumentos/.test(text()), 'estrecha: pestañas y la compra (con el panel del juego quitado)'); keep('2-estrecha');
    win('mover 60 70 1180 760'); await sleep(1500);
    check(/BUILD COMPLETA/.test(text()) && /RESISTENCIA MÁGICA/.test(text()), 'ancha: Compra y Adaptar a la vez'); keep('3-ancha');
    live('ingame', true, { game: { cards } }); await sleep(1300); check(/Mazo de Hielo/.test(text()) && /82/.test(text()), 'las notas de las cartas salen también'); keep('4-cartas');
    live('ingame', true, { lang: 'de' }); await sleep(1200); check(/Kaufen/i.test(text()), 'en otro idioma'); keep('5-aleman');
    win('mover 140 90 820 640'); await sleep(1000); placed = win('ver');
    live('home', true); await sleep(800); check(win('ver') === null, 'al acabar la partida se guarda');
    live('ingame', true); await sleep(900); check(win('ver') !== null, 'y vuelve en la siguiente');
    check(!received.some(m => m.type === 'monitorClosed'), 'nadie la ha cerrado aún');
    win('cerrar'); await sleep(900); check(win('ver') === null && received.filter(m => m.type === 'monitorClosed').length === 1, 'la X la cierra y avisa a la app');
  });
  for (const time of ['2.ª', '3.ª']) await session(async ({ live, win, received, send }) => {
    live('ingame', true); await sleep(2500); const w = win('ver');
    check(w && placed && ['x', 'y', 'w', 'h'].every(k => Math.abs(w[k] - placed[k]) <= 2), `${time} vez: mismo sitio y tamaño (${JSON.stringify(placed)} → ${JSON.stringify(w)})`);
    win(`mover ${placed.x + 1} ${placed.y} ${placed.w} ${placed.h}`); await sleep(900); // guarda otra vez
    if (time === '3.ª') check(/Guinsoo/.test(text()), 'y sin aceleración gráfica se dibuja igual'), keep('6-sin-grafica');
  }, time === '3.ª' ? ['--mayhem-sin-gpu'] : []);
  // Guardada en un monitor que ya no está: tiene que salir donde se vea.
  fs.writeFileSync(path.join(out, 'perfil', 'monitor.json'), JSON.stringify({ x: 9000, y: 200, width: 500, height: 500 }));
  await session(async ({ live, win }) => { live('ingame', true); await sleep(2500); const w = win('ver'); check(w && w.x < 6000 && w.x >= -6000, `si su monitor ya no está, sale en uno que sí (${JSON.stringify(w)})`); });
  console.log(fails ? `${fails} FALLOS` : 'TODO BIEN'); process.exit(fails ? 1 : 0);
})();
