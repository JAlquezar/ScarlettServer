// Scarlett Loading Screen (Apache-2.0). The game says how far the player is, and this draws it. It never says more than what is known.
'use strict';

const at = id => document.getElementById(id);
const config = window.LoadScreen ?? {}, ask = new URLSearchParams(location.search);
const TEXTS = {
  en: { game: 'Opening the game', resources: 'Starting the resources', city: 'Arriving in the city', in: 'You are in', players: '{0} of {1} playing', first: 'Nobody is playing yet' },
  es: { game: 'Abriendo el juego', resources: 'Arrancando los recursos', city: 'Llegando a la ciudad', in: 'Ya estás dentro', players: '{0} de {1} jugando', first: 'Aún no juega nadie' },
  pt: { game: 'Abrindo o jogo', resources: 'Iniciando os recursos', city: 'Chegando à cidade', in: 'Você já está dentro', players: '{0} de {1} jogando', first: 'Ninguém está jogando ainda' },
};
const wanted = ask.get('lang') ?? (TEXTS[config.language] ? config.language : navigator.language), lang = Object.keys(TEXTS).find(l => wanted.startsWith(l)) ?? 'en', text = TEXTS[lang];
document.documentElement.lang = lang;

// ---- what the server says of itself. All of it is only text: textContent, and never innerHTML ----
const plain = value => String(value ?? '').replace(/\^\d/g, '').trim();  // the colours that names have in FiveM
function name(title, about) {
  title = plain(config.title || title);
  at('title').textContent = title;
  at('title').style.setProperty('--size', `${Math.min(15, Math.max(6.5, 250 / Math.max(1, title.length)))}vh`);
  at('text').textContent = plain(config.text || about);
}
if (config.accent) document.body.style.setProperty('--accent', config.accent);
if (config.logo) { at('logo').src = config.logo; at('logo').onload = () => { at('logo').hidden = false; }; }
at('brand').textContent = config.brand ?? '';
at('links').append(...(config.links ?? []).map(({ label, text }) => {
  const link = document.createElement('li'), what = document.createElement('b');
  what.textContent = label;
  link.append(what, text);
  return link;
}));

// ---- the pictures ----
const pictures = (config.images ?? []).slice(0, 8).map(file => { const picture = new Image(); picture.src = file; return picture; });
at('back').append(...pictures);
/** From 0, only the first one, to 1, the last one over all of them. */
const show = far => pictures.forEach((picture, i) => { if (i) picture.style.opacity = Math.min(1, Math.max(0, far * (pictures.length - 1) - i + 1)); });
if (config.seconds > 0 && pictures.length > 1) {
  let now = 0;
  setInterval(() => { now = (now + 1) % pictures.length; show(now / (pictures.length - 1)); }, config.seconds * 1000);
}

// ---- how far ----
let far = 0, started = 0, total = 0;
let stage;  // 'open', 'resources', 'city' or 'in'. The launchers from before do not say it, and then it is guessed from how far it is
function step() {
  const now = stage ?? (far >= .999 ? 'in' : far < .3 ? 'open' : total > 0 && started >= total ? 'city' : 'resources');
  at('step').textContent = { open: text.game, city: text.city, in: text.in }[now] ?? text.resources + (total ? ` ${started} / ${total}` : '');
  at('bar').style.setProperty('--done', far);
  at('bar').setAttribute('aria-valuenow', Math.round(far * 100));
  if (!(config.seconds > 0)) show(far);
  // It is closed a second after all is ready. That second is for the game to appear little by little.
  document.body.classList.toggle('in', now === 'in' && !ask.has('at'));
}
const told = {
  vimpServer(m) {
    name(m.hostname, m.desc);
    if (config.players !== false && m.max > 0) at('players').textContent = m.players > 0 ? text.players.replace('{0}', m.players).replace('{1}', m.max) : text.first;
  },
  scarlettStage(m) {
    if (!['open', 'resources', 'city', 'in'].includes(m.stage)) return;
    stage = m.stage;
    document.body.classList.add('steady');  // it also says how far it is many times each second: the bar follows it, and does not run ahead
    step();
  },
  loadProgress(m) { far = Math.min(1, Math.max(0, Number(m.loadFraction) || 0)); step(); },
  onLogLine(m) { const count = /^(\d+) \/ (\d+)$/.exec(m.message ?? ''); if (count) { [started, total] = [Number(count[1]), Number(count[2])]; step(); } },
};
addEventListener('message', ({ data }) => { const kind = data?.eventName ?? data?.type; if (Object.hasOwn(told, kind)) told[kind](data); });
name('', '');
step();

// ---- the tips ----
const tips = config.tips?.[lang] ?? config.tips?.en ?? [];
if (tips.length) {
  let now = Math.floor(Math.random() * tips.length);
  at('tip').textContent = tips[now];
  if (tips.length > 1) setInterval(() => {
    at('tip').classList.add('changes');
    setTimeout(() => { now = (now + 1) % tips.length; at('tip').textContent = tips[now]; at('tip').classList.remove('changes'); }, 400);
  }, Math.max(3, config.tipSeconds ?? 7) * 1000);
}

// ---- without the game: somebody comes in, in twelve seconds ----
if (!window.nuiHandoverData && !window.GetParentResourceName) {
  told.vimpServer(ask.has('long') ? { hostname: 'La ciudad que no duerme: roleplay serio en español', desc: 'Trabajos, negocios y una policía que contesta. Lee las normas en nuestro Discord antes de entrar, y preséntate a quien encuentres', players: 118, max: 128 } : { hostname: 'Vice Nights', desc: lang === 'es' ? 'Carreras, garajes y buena gente' : 'Races, garages and good people', players: 7, max: 32 });
  if (ask.has('at')) { told.onLogLine({ message: '5 / 12' }); told.loadProgress({ loadFraction: ask.get('at') }); }
  else {
    const begin = performance.now(), run = setInterval(() => {
      const now = Math.min(1, (performance.now() - begin) / 12000), count = Math.min(12, Math.max(0, Math.floor((now - .7) / .02)));
      told.scarlettStage({ stage: now < .7 ? 'open' : now < .94 ? 'resources' : now < 1 ? 'city' : 'in' });
      if (now >= .7) told.onLogLine({ message: `${count} / 12` });
      told.loadProgress({ loadFraction: now });
      if (now >= 1) clearInterval(run);
    }, 100);
  }
}
