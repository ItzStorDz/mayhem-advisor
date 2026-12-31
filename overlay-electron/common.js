// Utilidades compartidas por el overlay y la ventana de selección de campeón.

// Idioma: lo manda el programa en C# en cada mensaje (Ajustes → Idioma). Los textos que vienen calculados
// (motivos, nombres de objetos y aumentos) ya llegan traducidos; aquí van las etiquetas fijas.
let LANG = 'es';
const OT = {
  es: {
    best: '★ NOTA MÁS ALTA', noData: 'sin datos', allChampsAvg: 'media de todos', yours: n => `${n} tuyas`, tabBuy: 'Compra', tabAdapt: 'Adaptar', tabAugs: 'Aumentos',
    buyNow: 'COMPRA AHORA', other: (i, n) => `OTRA OPCIÓN (${i}/${n})`, affordable: '¡Ya te alcanza!', missing: g => `Te faltan ${g} de oro`,
    otherOpt: 'Otra opción ›', backFirst: 'Volver a la primera ›', keep: n => `Me quedo con ${n}`, full: (a, b) => `Inventario lleno: vende <b>${a}</b> y compra <b>${b}</b>`,
    keepMine: 'Me quedo con mi objeto', yourBuild: 'BUILD COMPLETA', showDetails: 'Ver detalles ▾', hideDetails: 'Ocultar detalles ▴', enemyTeam: 'EQUIPO ENEMIGO',
    finish: 'TERMINAR LO QUE LLEVAS', items: 'OBJETOS', boots: 'BOTAS', yourAugs: 'TUS AUMENTOS', skills: 'HABILIDADES', maxOrder: o => `Maximiza <b>${o}</b>`,
    noEnemy: 'Aún no hay datos del equipo enemigo.', magicMost: m => `El <b class="mag-t">${m} % del daño</b> enemigo es <b class="mag-t">mágico</b>`,
    physMost: m => `El <b class="phy-t">${m} % del daño</b> enemigo es <b class="phy-t">físico</b>`, mixed: (a, b) => `Daño enemigo <b>mixto</b>: ${a} % mágico, ${b} % físico`,
    buyCat: c => `COMPRA ${c}`, avoid: 'EVITA', showMore: 'Ver más ▾', showLess: 'Ver menos ▴', situational: 'BUILD SITUACIONAL',
    wrGames: (w, g) => `${w} de victorias · ${g} partidas`, noChampData: 'sin datos con este campeón',
    augsWait: 'Cuando te salgan cartas de aumento verás aquí los mejores de esa rareza para tu campeón.', bestOf: (r, c) => `${r} CON MEJOR NOTA PARA ${c}`,
    gotIt: '¡Te ha salido!', reroll: 'Ninguno de estos está en tus cartas: si te queda re-roll, puede valer la pena.',
    kept: 'Hecho: no te diré que cambies ese objeto en esta partida', minimize: 'Minimizar', restore: 'Mostrar el panel', up: 'Subir', down: 'Bajar',
    dead: s => s > 0 ? `💀 Estás muerto (${s} s): es momento de comprar` : '💀 Estás muerto: es momento de comprar', dragHint: 'Arrastra para mover · doble clic: volver a su sitio', resizeHint: 'Arrastra para cambiar el tamaño · doble clic: tamaño normal',
    anvil: 'Yunque', dirTitle: 'TU ESTILO:', gamesWith: (n, c) => `${n} partidas con ${c}`, buildTitle: 'TIPO DE BUILD:', autoTag: 'AUTO', anyChamp: 'general', lockedTag: 'TUYA', chipWr: p => `${p} vict.`,
    lockHint: n => `Fijar la build ${n} el resto de la partida`, unlockHint: 'Soltar: que vuelva a elegir la app',
    styleLocked: n => `Build fijada: ${n}. Las compras la siguen.`, styleAuto: 'La app vuelve a elegir tu build.', selectTitle: 'Selección de campeón', you: 'tuyo', whoFits: 'QUIÉN TE CONVIENE', bestShort: 'MEJOR', mayhemGames: n => `${n} partidas en Mayhem`, yourGames: n => `${n} partidas tuyas`, bestPick: '★ MEJOR OPCIÓN', games: n => `${n} partidas`, spells: 'HECHIZOS',
    tradeAsk: n => `Un aliado te ofrece ${n}`, accept: 'Aceptar', decline: 'Rechazar', wins: 'victorias', take: 'Coger',
    fullscreen: 'El juego está en pantalla completa: así el lector de cartas no ve nada.', toBorderless: 'Pasar a sin bordes',
    inShop: c => `Build de ${c} en la tienda del juego`, youShort: (w, g) => `tú ${w}/${g}`,
    canBuyPart: (n, g) => `Con tu oro ya puedes: <b>${n}</b> (${g})`,
    allies: (ad, ap, mx) => `Tus aliados: <b>${ad}</b> de AD · <b>${ap}</b> de AP${mx ? ` · ${mx} mixto${mx > 1 ? 's' : ''}` : ''}`, mixedDmg: 'mixto',
    adaptPut: "Ponerlo en mi build", adaptMine: "PUESTO POR TI EN LA BUILD", adaptUndo: n => `Volver a ${n}`, hidePanel: "Ocultar el panel hasta la próxima partida",
    monitorWait: "Aquí verás tu build en vivo cuando empiece la partida.<br>Pon esta ventana donde quieras: recuerda su sitio y su tamaño.",
    compactView: 'Panel pequeño: solo qué comprar', fullView: 'Panel completo', nothingToBuy: 'Nada que comprar ahora.',
    skillLine: (o, sh) => `🎯 Habilidades: maximiza <b>${o}</b>${sh ? ` (el ${Math.round(sh * 100)} % de los jugadores)` : ''}`,
    skillsShort: o => `Habilidades: <b>${o}</b>`,
    onHitHint: n => `Tienes aumentos de ataques (${n}): si quieres ir a por ellos, pulsa <b>on-hit</b> aquí arriba y todas las compras la seguirán.`,
    makeRoom: n => `🧪 Lo que te llena el inventario es <b>${n}</b>: si lo vendes o lo usas, tienes sitio (no vendas un objeto).`,
    recipe: 'Piezas:', earlyPart: (n, g, f) => `💧 Compra pronto la <b>${n}</b> (${g}): se carga con el tiempo y la necesitas para ${f}.`,
    spareGold: (e, g, s, sg) => `💰 Te sobra oro: <b>${e}</b> (${g})${s ? ` o <b>${s}</b> (${sg}, estadísticas para siempre)` : ''}.`,
    dmgTitle: 'MÁS DAÑO CON TUS AUMENTOS', dmgHint: "Cuánto sube el daño de cada aumento con estos objetos (calculado):", dmgPut: (a, b) => `Poner ${a} en mi build (sale ${b})`,
    changeTitle: 'CAMBIA EN TU BUILD', swapFor: (a, b) => `Cambia ${a} por ${b}`,
    panelHint: 'Muévelo arrastrando esta barra · cambia su tamaño con la esquina de abajo a la izquierda · <b>⊟</b> = panel pequeño · <b>–</b> = minimizar',
  },
  en: {
    best: '★ TOP SCORE', noData: 'no data', allChampsAvg: 'all-champ avg', yours: n => `${n} yours`, tabBuy: 'Buy', tabAdapt: 'Adapt', tabAugs: 'Augments',
    buyNow: 'BUY NOW', other: (i, n) => `OTHER OPTION (${i}/${n})`, affordable: 'You can afford it!', missing: g => `${g} gold to go`,
    otherOpt: 'Other option ›', backFirst: 'Back to the first ›', keep: n => `Keep building ${n}`, full: (a, b) => `Inventory full: sell <b>${a}</b> and buy <b>${b}</b>`,
    keepMine: 'Keep my item', yourBuild: 'FULL BUILD', showDetails: 'Show details ▾', hideDetails: 'Hide details ▴', enemyTeam: 'ENEMY TEAM',
    finish: 'FINISH WHAT YOU HAVE', items: 'ITEMS', boots: 'BOOTS', yourAugs: 'YOUR AUGMENTS', skills: 'SKILLS', maxOrder: o => `Max <b>${o}</b>`,
    noEnemy: 'No enemy team data yet.', magicMost: m => `<b class="mag-t">${m}% of enemy damage</b> is <b class="mag-t">magic</b>`,
    physMost: m => `<b class="phy-t">${m}% of enemy damage</b> is <b class="phy-t">physical</b>`, mixed: (a, b) => `<b>Mixed</b> enemy damage: ${a}% magic, ${b}% physical`,
    buyCat: c => `BUY ${c}`, avoid: 'AVOID', showMore: 'Show more ▾', showLess: 'Show less ▴', situational: 'SITUATIONAL BUILD',
    wrGames: (w, g) => `${w} win rate · ${g} games`, noChampData: 'no data with this champion',
    augsWait: 'When augment cards show up you will see the best of that rarity for your champion here.', bestOf: (r, c) => `TOP-SCORED ${r} FOR ${c}`,
    gotIt: 'You got it!', reroll: 'None of these are in your cards: if you have a reroll left, it may be worth it.',
    kept: "Done: I won't tell you to change that item this game", minimize: 'Minimize', restore: 'Show the panel', up: 'Up', down: 'Down',
    dead: s => s > 0 ? `💀 You're dead (${s}s): time to shop` : "💀 You're dead: time to shop", dragHint: 'Drag to move · double-click: put it back', resizeHint: 'Drag to resize · double-click: normal size',
    anvil: 'Anvil', dirTitle: 'YOUR STYLE:', gamesWith: (n, c) => `${n} ${c} games`, buildTitle: 'BUILD TYPE:', autoTag: 'AUTO', anyChamp: 'all champs', lockedTag: 'YOURS', chipWr: p => `${p} WR`,
    lockHint: n => `Lock the ${n} build for the rest of the game`, unlockHint: 'Unlock: let the app choose again',
    styleLocked: n => `Build locked: ${n}. Purchases follow it.`, styleAuto: 'The app picks your build again.', selectTitle: 'Champion select', you: 'yours', whoFits: 'WHO TO PICK', bestShort: 'BEST', mayhemGames: n => `${n} Mayhem games`, yourGames: n => `${n} of your games`, bestPick: '★ BEST PICK', games: n => `${n} games`, spells: 'SPELLS',
    tradeAsk: n => `A teammate offers you ${n}`, accept: 'Accept', decline: 'Decline', wins: 'win rate', take: 'Take',
    fullscreen: 'The game is in fullscreen: the card reader can’t see anything like that.', toBorderless: 'Switch to borderless',
    inShop: c => `${c} build in the in-game shop`, youShort: (w, g) => `you ${w}/${g}`,
    canBuyPart: (n, g) => `You can buy now: <b>${n}</b> (${g})`,
    allies: (ad, ap, mx) => `Your allies: <b>${ad}</b> AD · <b>${ap}</b> AP${mx ? ` · ${mx} mixed` : ''}`, mixedDmg: 'mixed',
    adaptPut: "Put it in my build", adaptMine: "ADDED TO YOUR BUILD BY YOU", adaptUndo: n => `Back to ${n}`, hidePanel: "Hide the panel until the next game",
    monitorWait: "Your live build will show up here when the game starts.<br>Put this window wherever you like: it remembers its place and size.",
    compactView: 'Small panel: just what to buy', fullView: 'Full panel', nothingToBuy: 'Nothing to buy right now.',
    skillLine: (o, sh) => `🎯 Skills: max <b>${o}</b>${sh ? ` (${Math.round(sh * 100)}% of players)` : ''}`,
    skillsShort: o => `Skills: <b>${o}</b>`,
    onHitHint: n => `You have attack augments (${n}): if you want to lean into them, tap <b>on-hit</b> above and every purchase will follow it.`,
    makeRoom: n => `🧪 Inventory full because of <b>${n}</b>: sell or use it to make room (don't sell an item).`,
    recipe: 'Parts:', earlyPart: (n, g, f) => `💧 Buy <b>${n}</b> early (${g}): it charges over time and you need it for ${f}.`,
    spareGold: (e, g, s, sg) => `💰 Spare gold: <b>${e}</b> (${g})${s ? ` or <b>${s}</b> (${sg}, permanent stats)` : ''}.`,
    dmgTitle: 'MORE DAMAGE FROM YOUR AUGMENTS', dmgHint: "How much each item raises that augment's damage (calculated):", dmgPut: (a, b) => `Put ${a} in my build (${b} out)`,
    changeTitle: 'CHANGE IN YOUR BUILD', swapFor: (a, b) => `Swap ${a} for ${b}`,
    panelHint: 'Drag this bar to move it · resize it from the bottom-left corner · <b>⊟</b> = small panel · <b>–</b> = minimize',
  },
};
// Portugués, francés, alemán y vietnamita: en i18n.js (se carga después). Lo que falte en esos sale en inglés.
const tr = (k, ...a) => { const v = OT[LANG]?.[k] ?? (LANG === 'es' ? undefined : OT.en[k]) ?? OT.es[k] ?? k; return typeof v === 'function' ? v(...a) : v; };
// Español, francés y alemán ponen un espacio antes del % («54 %»); inglés, portugués y vietnamita no («54%»).
const pctSign = () => ['es', 'fr', 'de'].includes(LANG) ? ' %' : '%';
const esc = s => String(s ?? '').replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
const pct = (v, digits = 1) => v == null ? '–' : (v * 100).toLocaleString(LANG, { minimumFractionDigits: digits, maximumFractionDigits: digits }) + pctSign();
const num = v => (v ?? 0).toLocaleString(LANG);
const signed = (v, digits = 1) => (v >= 0 ? '+' : '') + (v * 100).toLocaleString(LANG, { minimumFractionDigits: digits, maximumFractionDigits: digits });
const GRADES = ['OP', 'S', 'A', 'B', 'C', 'D'];
const gradeClass = g => 'g-' + (GRADES.includes(g) ? g : 'C');
// Fiabilidad de una nota en 3 rayitas (por las partidas que la respaldan).
const confBars = c => c ? `<span class="conf c${c}"><i></i><i></i><i></i></span>` : '';
const icon = (url, cls = 'icon', title = '') => url ? `<img class="${cls}" src="${esc(url)}" alt="" title="${esc(title)}">` : '';
