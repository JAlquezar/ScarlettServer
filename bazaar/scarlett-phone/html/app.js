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

// A call to the script of this resource: the callback with the same name of RegisterNUICallback.
const tell = (name, data = {}) => fetch(`https://${GetParentResourceName()}/${name}`, { method: 'POST', body: JSON.stringify(data) }).catch(() => {});

function iconOf(app) {
  const item = document.createElement('li'), button = document.createElement('button'), name = document.createElement('span');
  const svg = document.createElementNS('http://www.w3.org/2000/svg', 'svg'), path = document.createElementNS('http://www.w3.org/2000/svg', 'path');
  svg.setAttribute('viewBox', '0 0 24 24');
  path.setAttribute('d', Object.hasOwn(ICONS, app.icon) ? ICONS[app.icon] : app.icon);
  svg.append(path);
  name.textContent = app.label;  // textContent and never innerHTML: what others write is only text
  button.type = 'button';
  button.style.setProperty('--color', app.color);
  if (app.dot) {
    const dot = document.createElement('b');
    dot.textContent = app.dot > 99 ? '99+' : app.dot;
    button.append(dot);
  }
  button.append(svg, name);
  button.addEventListener('click', () => tell('touch', { id: app.id }));
  item.append(button);
  return item;
}

let drawn = '';
function draw(m) {
  const arrives = m.shown && phone.hidden;
  phone.hidden = !m.shown;
  if (!m.shown) return;
  document.documentElement.lang = m.language;
  for (const [name, size] of Object.entries(m.frame)) phone.style.setProperty('--' + name, size + 'vh');
  const [high, low] = skyAt(m.hour + m.minute / 60);
  phone.style.setProperty('--high', high);
  phone.style.setProperty('--low', low);
  phone.classList.toggle('inside', m.inside);
  phone.classList.toggle('glass', Boolean(m.glass));  // in the screen of the phone of the game, that has its own edge
  phone.style.setProperty('--behind', m.bar ?? '');
  phone.classList.toggle('arrives', arrives || (phone.classList.contains('arrives') && !m.inside));
  const time = String(m.hour).padStart(2, '0') + ':' + String(m.minute).padStart(2, '0');
  at('clock').textContent = time;
  at('small').textContent = m.inside ? time : '';
  at('empty').textContent = m.words.empty;
  at('empty').hidden = m.icons.length > 0;
  at('close').setAttribute('aria-label', m.words.close);
  // The clock comes every two seconds: the icons are made again only if they changed, so that a button does not vanish under the cursor.
  const icons = JSON.stringify(m.icons);
  if (icons !== drawn) { drawn = icons; at('icons').replaceChildren(...m.icons.map(iconOf)); }
  if (arrives) at('icons').querySelector('button')?.focus({ focusVisible: false });
}

addEventListener('message', ({ data }) => { if (data?.type === 'phone') draw(data); });
at('close').addEventListener('click', () => tell('close'));
// The arrows go from icon to icon, and Enter opens it: this is also how the gamepad does it. The first one only shows where it is.
let steering = false;
addEventListener('pointermove', () => { steering = false; });
addEventListener('keydown', e => {
  if (phone.hidden) return;
  if (e.key === 'Escape') return tell('close');
  const step = { ArrowLeft: -1, ArrowRight: 1, ArrowUp: -4, ArrowDown: 4 }[e.key], all = [...at('icons').querySelectorAll('button')], now = all.indexOf(document.activeElement);
  if (!step || !all.length) return;
  e.preventDefault();
  (now < 0 || !steering ? all[Math.max(0, now)] : all[now + step] ?? all[now]).focus({ focusVisible: true });
  steering = true;
});

// Without the game there is nobody to send anything: some data to work on the design in a browser. ?hour=20, ?inside=1 and ?glass=1 change it.
if (!window.GetParentResourceName) {
  const ask = new URLSearchParams(location.search), hour = Number(ask.get('hour') ?? 19);
  if (!ask.has('clear')) document.body.style.background = '#6f8a86';
  window.GetParentResourceName = () => 'scarlett-phone';
  draw({
    shown: true, inside: ask.has('inside'), bar: '#123139', hour, minute: 24, language: 'en', words: { empty: 'No applications yet. The resources of the server put them here', close: 'Close the phone' },
    glass: ask.has('glass'),
    frame: ask.has('glass') ? { right: 4, bottom: 4, height: 60.44, width: 34, edge: 0, bar: 3.2 } : { right: 4, bottom: 4, height: 76, width: 36.48, edge: 1.1, bar: 3.6 },
    icons: ask.has('none') ? [] : [
      { id: 'garage', label: 'Garage', icon: 'car', color: '#C93A4B' }, { id: 'a', label: 'Races', icon: 'flag', color: '#2C7A4B' },
      { id: 'b', label: 'Group', icon: 'people', color: '#3A5FB0' }, { id: 'c', label: 'Bank', icon: 'money', color: '#8A6A1F' }, { id: 'd', label: 'Messages', icon: 'chat', color: '#5B6770', dot: 3 },
    ],
  });
}
