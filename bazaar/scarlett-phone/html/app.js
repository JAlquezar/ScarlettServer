// Scarlett Phone (Apache-2.0). The page only draws what client.lua sends, and tells it what was touched.
'use strict';

const at = id => document.getElementById(id);
const phone = at('phone');

// Names that a resource can use as its icon. Any other text is taken as the path of an SVG of 24 x 24.
const ICONS = {
  car: 'M5 11l1.6-4.5A2 2 0 0 1 8.5 5h7a2 2 0 0 1 1.9 1.5L19 11a2 2 0 0 1 2 2v5h-2v2h-3v-2H8v2H5v-2H3v-5a2 2 0 0 1 2-2zm2.2 0h9.6l-1.2-3.6H8.4zM6.5 13.2a1.3 1.3 0 1 0 0 2.6 1.3 1.3 0 0 0 0-2.6zm11 0a1.3 1.3 0 1 0 0 2.6 1.3 1.3 0 0 0 0-2.6z',
  flag: 'M5 3h2v1h12l-2.5 5L19 14H7v7H5z',
  people: 'M8.5 11a3.5 3.5 0 1 0 0-7 3.5 3.5 0 0 0 0 7zm7.5 0a3 3 0 1 0 0-6 3 3 0 0 0 0 6zM2 19c0-3.6 2.9-6 6.5-6s6.5 2.4 6.5 6v1H2zm14.6 1H22v-1c0-3-2.4-5-5.4-5-.7 0-1.3.1-1.9.3 1.2 1.2 1.9 2.8 1.9 4.7z',
  money: 'M3 6h18v12H3zm9 3a3 3 0 1 0 0 6 3 3 0 0 0 0-6zM5 8v2a2 2 0 0 0 2-2zm14 0h-2a2 2 0 0 0 2 2zM5 16h2a2 2 0 0 0-2-2zm14 0v-2a2 2 0 0 0-2 2z',
  chat: 'M4 4h16a1.5 1.5 0 0 1 1.5 1.5v10A1.5 1.5 0 0 1 20 17h-8l-5 4v-4H4a1.5 1.5 0 0 1-1.5-1.5v-10A1.5 1.5 0 0 1 4 4z',
  map: 'M12 2a7 7 0 0 1 7 7c0 5-7 13-7 13S5 14 5 9a7 7 0 0 1 7-7zm0 4.5a2.5 2.5 0 1 0 0 5 2.5 2.5 0 0 0 0-5z',
  group: 'M12 11a3.5 3.5 0 1 0 0-7 3.5 3.5 0 0 0 0 7zM5 12.5a2.5 2.5 0 1 0 0-5 2.5 2.5 0 0 0 0 5zm14 0a2.5 2.5 0 1 0 0-5 2.5 2.5 0 0 0 0 5zM6 20c0-4 2.4-7 6-7s6 3 6 7zM1 18.5C1 16 2.7 14 5 14c.6 0 1.1.1 1.6.3A8 8 0 0 0 4.4 18.5zm22 0c0-2.5-1.7-4.5-4-4.5-.6 0-1.1.1-1.6.3a8 8 0 0 1 2.2 4.2z',
  house: 'M12 3l9 8h-2.5v9H14v-6h-4v6H5.5v-9H3z',
  sun: 'M12 7a5 5 0 1 0 0 10 5 5 0 0 0 0-10zM11 1.5h2v3.5h-2zm0 17.5h2v3.5h-2zM1.5 11H5v2H1.5zM19 11h3.5v2H19zM4 5.4 5.4 4l2.5 2.5-1.4 1.4zM16.1 17.5l1.4-1.4 2.5 2.5-1.4 1.4zM4 18.6l2.5-2.5 1.4 1.4L5.4 20zM16.1 6.5 18.6 4 20 5.4l-2.5 2.5z',
  news: 'M3 4h14v14a2 2 0 0 0 2 2H5a2 2 0 0 1-2-2zm15 4h3v10a1.5 1.5 0 0 1-3 0zM5.5 6.5v4h4v-4zm5.5 0V8h3.5V6.5zm0 2.5v1.5h3.5V9zM5.5 12.5V14h9v-1.5zm0 3V17h9v-1.5z',
  camera: 'M9 4h6l1.5 2.5H20A1.5 1.5 0 0 1 21.5 8v10a1.5 1.5 0 0 1-1.5 1.5H4A1.5 1.5 0 0 1 2.5 18V8A1.5 1.5 0 0 1 4 6.5h3.5zm3 4.5a4.5 4.5 0 1 0 0 9 4.5 4.5 0 0 0 0-9zm0 2a2.5 2.5 0 1 1 0 5 2.5 2.5 0 0 1 0-5z',
  photos: 'M3 4h18v16H3zm2 2v9.5l4-4 4 4 2.5-2.5 3.5 3.5V6zm10 1.5a1.75 1.75 0 1 1 0 3.5 1.75 1.75 0 0 1 0-3.5z',
  sport: 'M2 10h2V7h3v4h10V7h3v3h2v4h-2v3h-3v-4H7v4H4v-3H2z',
  gear: 'M10.5 2h3l.6 2.7 1.7.7 2.3-1.5 2.1 2.1-1.5 2.3.7 1.7 2.6.5v3l-2.6.6-.7 1.7 1.5 2.3-2.1 2.1-2.3-1.5-1.7.7-.6 2.6h-3l-.6-2.6-1.7-.7-2.3 1.5-2.1-2.1 1.5-2.3-.7-1.7L2 13.5v-3l2.6-.5.7-1.7-1.5-2.3 2.1-2.1 2.3 1.5 1.7-.7zM12 8.5a3.5 3.5 0 1 0 0 7 3.5 3.5 0 0 0 0-7z',
  square: 'M5 5h14v14H5z',
};

// The sky of the game: [hour, colour above, colour below]. Between two of them, the mix.
const SKY = [[0, 0x14213d, 0x2f4a6d], [5, 0x2b3a67, 0x8a6f8f], [7, 0x4f86b0, 0xf0a878], [10, 0x2f7fb8, 0x8cc9dd], [16, 0x2a78ad, 0x9fcbd0], [19, 0x5b4a86, 0xf0855f], [21, 0x232f5c, 0x7d4f7c], [24, 0x14213d, 0x2f4a6d]];
function skyAt(hour) {
  const next = SKY.findIndex(([h]) => h > hour), [h1, high1, low1] = SKY[next - 1], [h2, high2, low2] = SKY[next];
  const part = (hour - h1) / (h2 - h1);
  const mix = (a, b) => 'rgb(' + [16, 8, 0].map(bit => Math.round((a >> bit & 255) * (1 - part) + (b >> bit & 255) * part)).join(' ') + ')';
  return [mix(high1, high2), mix(low1, low2)];
}
const nightAt = hour => Math.min(1, Math.max(0, hour < 12 ? (7 - hour) / 2 : (hour - 19) / 2));  // how much of the picture of the night is seen

/** What is written on a colour: white, or dark if it is a light one. */
function inkOn(colour) {
  const [, r, g, b] = /^#(..)(..)(..)$/.exec(colour ?? '') ?? [];
  return r && parseInt(r, 16) * .3 + parseInt(g, 16) * .59 + parseInt(b, 16) * .11 > 150 ? '#17162a' : '#fff';
}

// A call to the script of this resource: the callback with the same name of RegisterNUICallback.
const tell = (name, data = {}) => fetch(`https://${GetParentResourceName()}/${name}`, { method: 'POST', body: JSON.stringify(data) }).catch(() => {});

function pictureOf(app) {
  const svg = document.createElementNS('http://www.w3.org/2000/svg', 'svg'), path = document.createElementNS('http://www.w3.org/2000/svg', 'path');
  svg.setAttribute('viewBox', '0 0 24 24');
  svg.style.setProperty('--color', app.color);
  path.setAttribute('d', Object.hasOwn(ICONS, app.icon) ? ICONS[app.icon] : app.icon);
  svg.append(path);
  return svg;
}

/** Under the clock, what is waiting: the applications that have something new, and how much. */
function newOf(app) {
  const item = document.createElement('li'), name = document.createElement('span'), many = document.createElement('b');
  name.textContent = app.label;
  many.textContent = app.dot > 99 ? '99+' : app.dot;
  item.append(pictureOf(app), name, many);
  item.addEventListener('click', () => tell('touch', { id: app.id }));
  return item;
}

function iconOf(app) {
  const item = document.createElement('li'), button = document.createElement('button'), name = document.createElement('span'), svg = pictureOf(app);
  name.textContent = app.label;  // textContent and never innerHTML: what others write is only text
  button.type = 'button';
  if (app.dot) {
    const dot = document.createElement('b');
    dot.textContent = app.dot > 99 ? '99+' : app.dot;
    button.append(dot);
  }
  button.append(svg, name);
  button.tabIndex = -1;
  button.addEventListener('click', () => tell('touch', { id: app.id }));
  button.addEventListener('pointermove', () => { if (chosen !== app.id) { chosen = app.id; choose(); } });
  item.append(button);
  return item;
}

const keyOf = ([what, key]) => {
  const hint = document.createElement('span'), cap = document.createElement('kbd');
  cap.textContent = /^enter$/i.test(key) ? '\u21b5' : key;
  hint.append(what, cap);
  return hint;
};

// One icon is always chosen, as in the phone of the game: the arrows choose another, and Enter opens it.
let icons = [], chosen = null, drawn = '';
const buttons = () => [...at('icons').querySelectorAll('button')];
function choose() {
  const now = Math.max(0, icons.findIndex(app => app.id === chosen));
  chosen = icons[now]?.id ?? null;
  buttons().forEach((button, i) => button.classList.toggle('on', i === now));
  buttons()[now]?.scrollIntoView({ block: 'nearest' });
  at('name').textContent = icons[now]?.label ?? '';
}

function draw(m) {
  const arrives = m.shown && phone.hidden;
  phone.hidden = !m.shown;
  if (!m.shown) return;
  document.documentElement.lang = m.language;
  for (const [name, size] of Object.entries(m.frame)) phone.style.setProperty('--' + name, size + 'vh');
  const [high, low] = skyAt(m.hour + m.minute / 60);
  phone.style.setProperty('--high', high);
  phone.style.setProperty('--low', low);
  phone.style.setProperty('--night', nightAt(m.hour + m.minute / 60));
  phone.classList.toggle('inside', m.inside);
  phone.classList.toggle('glass', Boolean(m.glass));  // in the screen of the phone of the game, that has its own edge
  phone.style.setProperty('--behind', m.bar ?? '');
  phone.style.setProperty('--on-behind', inkOn(m.bar));
  phone.classList.toggle('arrives', arrives || (phone.classList.contains('arrives') && !m.inside));
  const time = String(m.hour).padStart(2, '0') + ':' + String(m.minute).padStart(2, '0');
  at('clock').textContent = time;
  at('small').textContent = m.inside ? time : '';
  at('empty').textContent = m.words.empty;
  at('empty').hidden = m.icons.length > 0;
  at('close').setAttribute('aria-label', m.words.close);
  // The clock comes every two seconds: the icons are made again only if they changed, so that a button does not vanish under the cursor.
  const all = JSON.stringify([m.icons, m.keys, m.language]);
  if (arrives) chosen = null;
  if (all === drawn && !arrives) return;
  drawn = all;
  icons = m.icons;
  at('icons').replaceChildren(...icons.map(iconOf));
  at('dock').hidden = !icons.length;
  at('news').replaceChildren(...icons.filter(app => app.dot > 0).slice(0, 2).map(newOf));
  at('keys').replaceChildren(...(m.keys ? [icons.length && [m.words.open, m.keys.pick], [m.words.back, m.keys.back]].filter(Boolean).map(keyOf) : []));
  choose();
}

addEventListener('message', ({ data }) => { if (data?.type === 'phone') draw(data); });
at('close').addEventListener('click', () => tell('close'));
addEventListener('mousedown', e => e.preventDefault());  // no button has the keys for itself
// The gamepad arrives as these same keys. R goes back, as in the phone of the game.
addEventListener('keydown', e => {
  if (phone.hidden || phone.classList.contains('inside')) return;
  if (['Escape', 'Backspace', 'r', 'R'].includes(e.key)) return e.repeat || tell('close');
  const step = { ArrowLeft: -1, ArrowRight: 1, ArrowUp: -4, ArrowDown: 4 }[e.key], now = icons.findIndex(app => app.id === chosen);
  if ((!step && e.key !== 'Enter') || now < 0) return;
  e.preventDefault();
  if (!step) return e.repeat || tell('touch', { id: chosen });
  // The last row may be shorter: down from over its hole goes to its last icon.
  const to = now + step, row = Math.floor(now / 4), last = icons.length - 1;
  if (to < 0 || (to > last && (step < 4 || row === Math.floor(last / 4)))) return;
  chosen = icons[Math.min(to, last)].id;
  choose();
});

// Without the game there is nobody to send anything: some data to work on the design in a browser. ?hour=20, ?inside=1, ?glass=1, ?none=1, ?all=1 and ?lang=es or pt change it.
if (!window.GetParentResourceName) {
  const ask = new URLSearchParams(location.search), hour = Number(ask.get('hour') ?? 19), lang = ['es', 'pt'].includes(ask.get('lang')) ? ask.get('lang') : 'en', es = lang === 'es';
  if (!ask.has('clear')) document.body.style.background = '#6f8a86';
  window.GetParentResourceName = () => 'scarlett-phone';
  draw({
    shown: true, inside: ask.has('inside'), bar: '#' + (ask.get('bar') ?? '0b3b2e'), keys: ask.has('glass') ? { back: 'R', pick: 'ENTER' } : undefined, hour, minute: 24, language: lang, words: { empty: es ? 'Todavía no hay aplicaciones. Las ponen aquí los recursos del servidor' : 'No applications yet. The resources of the server put them here', close: 'Close the phone', open: es ? 'Abrir' : 'Open', back: es ? 'Atrás' : 'Back' },
    glass: ask.has('glass'),
    frame: ask.has('glass') ? { right: 4, bottom: 4, height: 60.44, width: 34, edge: 0, bar: 3.2 } : { right: 4, bottom: 4, height: 76, width: 36.48, edge: 1.1, bar: 3.6 },
    icons: ask.has('none') ? [] : ask.has('all') ? Object.keys(ICONS).map((icon, i) => ({ id: icon, label: icon, icon, color: ['#3E7D5A', '#6A5BB5', '#C93A4B', '#A87C12'][i % 4], dot: i % 5 ? 0 : i * 11 })) : [
      { id: 'messages', label: es ? 'Mensajes' : 'Messages', icon: 'chat', color: '#E0527F', dot: 3 }, { id: 'contacts', label: es ? 'Contactos' : 'Contacts', icon: 'people', color: '#6A5BD0' },
      { id: 'bank', label: es ? 'Banco' : 'Bank', icon: 'money', color: '#1E8A63' }, { id: 'group', label: es ? 'Grupo' : 'Group', icon: 'group', color: '#2E7BD6', dot: 1 },
      { id: 'races', label: es ? 'Carreras' : 'Races', icon: 'flag', color: '#33363F' }, { id: 'garage', label: es ? 'Garaje' : 'Garage', icon: 'car', color: '#E2662E' },
    ],
  });
}
