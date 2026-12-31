// Scarlett Loading Screen (Apache-2.0). The game says how far the player is, and this draws it. It never says more than what is known.
'use strict';

const at = id => document.getElementById(id);
const config = window.LoadScreen ?? {}, ask = new URLSearchParams(location.search);
const TEXTS = {
  en: { game: 'Opening the game', resources: 'Starting the resources', city: 'Arriving in the city', in: 'You are in', players: '{0} of {1} playing', first: 'Nobody is playing yet' },
  es: { game: 'Abriendo el juego', resources: 'Arrancando los recursos', city: 'Llegando a la ciudad', in: 'Ya estás dentro', players: '{0} de {1} jugando', first: 'Aún no juega nadie' },
};
const wanted = ask.get('lang') ?? (['en', 'es'].includes(config.language) ? config.language : navigator.language), lang = wanted.startsWith('es') ? 'es' : 'en', text = TEXTS[lang];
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
function step() {
  const all = total > 0 && started >= total;
  const [what, count] = far >= .999 ? [text.in] : far < .3 ? [text.game] : all ? [text.city] : [text.resources, total ? ` ${started} / ${total}` : ''];
  at('step').textContent = what + (count ?? '');
  at('bar').style.setProperty('--done', far);
  at('bar').setAttribute('aria-valuenow', Math.round(far * 100));
  if (!(config.seconds > 0)) show(far);
  // It is closed a second after all is ready. That second is for the game to appear little by little.
  document.body.classList.toggle('in', far >= .999 && !ask.has('at'));
}
const told = {
  vimpServer(m) {
    name(m.hostname, m.desc);
    if (config.players !== false && m.max > 0) at('players').textContent = m.players > 0 ? text.players.replace('{0}', m.players).replace('{1}', m.max) : text.first;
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
    told.loadProgress({ loadFraction: .1 });
    for (let i = 0; i <= 12; i++) setTimeout(() => { told.onLogLine({ message: `${i} / 12` }); told.loadProgress({ loadFraction: .3 + .5 * i / 12 }); }, 3000 + i * 500);
    setTimeout(() => told.loadProgress({ loadFraction: 1 }), 11000);
  }
}
