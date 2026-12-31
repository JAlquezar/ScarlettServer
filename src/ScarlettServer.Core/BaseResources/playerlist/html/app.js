// The list of players of Scarlett (Apache-2.0). client.lua sends who is here, and this draws it.
'use strict';

const at = id => document.getElementById(id);
const make = (tag, name, text) => { const e = document.createElement(tag); if (name) e.className = name; if (text != null) e.textContent = text; return e; };
const COLOURS = ['#c2701c', '#c43d6b', '#7a4fd6', '#2f74d0', '#1c8a78', '#a8423a', '#4d7a26', '#9a3fa8'];  // white is read on all of them
const plain = text => String(text ?? '').replace(/\^\d/g, '').trim();
let words = { you: 'You', alone: '' };

/** The first letters of two words, or one. */
const letters = name => { const all = name.split(/[\s_.-]+/).filter(Boolean); return ([...(all[0] ?? '?')][0] + (all.length > 1 ? [...all.at(-1)][0] : '')).toUpperCase(); };
const signal = ping => ping <= 60 ? 4 : ping <= 110 ? 3 : ping <= 200 ? 2 : 1;

function row(one, me) {
  const li = make('li', one.id === me ? 'me' : ''), face = make('i', 'face', letters(one.name)), bars = make('span', `signal s${signal(one.ping)}`);
  face.style.background = COLOURS[one.id % COLOURS.length];
  for (let i = 0; i < 4; i++) bars.append(make('i'));
  li.append(make('span', 'id', one.id), face, make('b', '', one.name));
  if (one.badge) li.append(make('span', 'badge', plain(one.badge)));
  if (one.id === me) li.append(make('span', 'you', words.you));
  li.append(make('span', 'ping', `${one.ping} ms`), bars);
  return li;
}

function show({ players, most, name, me }) {
  const all = Array.isArray(players) ? players : [], columns = all.length <= 14 ? 1 : all.length <= 34 ? 2 : all.length <= 66 ? 3 : 4;
  at('name').textContent = plain(name);
  at('here').textContent = all.length;
  at('most').textContent = most > 0 ? ` / ${most}` : '';
  at('list').style.setProperty('--columns', columns);
  at('list').style.setProperty('--lines', Math.max(8, Math.ceil(all.length / columns)));
  at('list').className = `c${columns}`;
  at('players').replaceChildren(...all.map(one => row({ ...one, name: plain(one.name) || '?', ping: Math.max(0, Number(one.ping) || 0) }, me)));
  at('alone').textContent = words.alone;
  at('alone').hidden = all.length !== 1;
  at('list').hidden = false;
}

addEventListener('message', ({ data }) => {
  if (data?.type === 'list') show(data);
  if (data?.type === 'close') at('list').hidden = true;
});

async function ready() {
  const got = await fetch(`https://${GetParentResourceName()}/ready`, { method: 'POST', body: '{}' }).then(r => r.json()).catch(() => null);
  if (got?.you) words = got; else setTimeout(ready, 1000);
}
if (window.GetParentResourceName) ready();
else {
  const names = ['Ana Ruiz', 'Marcos Iglesias', 'xX_Turbo_Xx', 'Leo', 'Maximiliano Fernández de Córdoba y Alba', 'Bea Sol', 'Nico', 'Olga Prieto', 'dani.r', 'Fran Vidal'], many = Number(new URLSearchParams(location.search).get('many') ?? 7);
  words = { you: 'Tú', alone: 'Por ahora solo estás tú' };
  document.body.style.background = '#46525e';
  show({ name: 'Vice Nights', most: 128, me: 2, players: Array.from({ length: many }, (_, i) => ({ id: i + 1, name: names[i % names.length], ping: 18 + (i * 47) % 260, badge: i % 5 === 3 ? 'Policía' : null })) });
}
