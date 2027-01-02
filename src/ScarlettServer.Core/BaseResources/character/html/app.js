// Where the character is made (Apache-2.0). client.lua moves the camera and changes the body and the clothes; this chooses.
'use strict';

const at = id => document.getElementById(id);
const tell = (name, data = {}) => fetch(`https://${GetParentResourceName()}/${name}`, { method: 'POST', body: JSON.stringify(data) }).then(r => r.json()).catch(() => null);
const make = (tag, text, name) => { const e = document.createElement(tag); if (text != null) e.textContent = text; if (name) e.className = name; return e; };

const TABS = ['body', 'face', 'clothes', 'extras'];
const SHOTS = { body: 'body', face: 'face', clothes: 'body', extras: 'upper' };
const look = new Look(KINDS, PIECES);
let words = {}, language = 'en';
const say = names => names[language] ?? names.en;

let open = false, started = false, first = false;
let tab = 'body', chosen = 0;   // the line where the player is: after the lines come the two buttons
let list = null;                // what is open over the lines: { kind } or { people, group, text }
let person = '', trouble = '', working = '';
let back = {};                  // by tab, the line where they were
const waits = new Map();        // kind -> piece: what was chosen and the game has not done yet
let going = false, shot = '', zoom = 1;

// ---------------------------------------------------------------- the lines of each place

const people = PEOPLE.map(([names, all, animals]) => ({ names, animals: !!animals, all: all.split('|').map(one => one.split('=')) }));
const groups = () => people.filter(g => !g.animals || !first);

function lines() {
  if (list?.people) {
    const text = list.text.trim().toLowerCase(), group = groups()[list.group];
    const found = text ? groups().flatMap(g => g.all).filter(([model, name]) => name.toLowerCase().includes(text) || model.includes(text)) : group.all;
    const top = text ? [] : [{ label: say(group.names), value: `${list.group + 1} / ${groups().length}`, turn: by => { list.group = (list.group + by + groups().length) % groups().length; } }];
    return [...top, ...found.slice(0, 900).map(([model, name]) => ({ label: name, worn: look.body === 'ped' && person === model, pick: () => become(model) }))];
  }
  if (list) {
    const on = wanted(list.kind[0]);
    const all = look.of(list.kind[0]).map(([piece, name]) => ({ label: name, worn: on === piece, pick: () => wear(list.kind[0], piece) }));
    return list.kind[3] ? [{ label: words.none, worn: !on, pick: () => wear(list.kind[0], 0) }, ...all] : all;
  }
  if (tab === 'body') return [
    { label: words.him, worn: look.body === 'jason', pick: () => become('jason') },
    { label: words.her, worn: look.body === 'lucia', pick: () => become('lucia') },
    { label: words.street, worn: look.body === 'ped', value: look.body === 'ped' ? personName() : '', note: words.street_note, pick: () => enter({ people: true, group: 0, text: '' }) },
  ];
  return look.rows(tab).map(kind => {
    const on = wanted(kind[0]), name = on ? look.of(kind[0]).find(([piece]) => piece === on)[1] : waits.has(kind[0]) ? words.none : kind[3] ? words.none : words.as_is;
    return { label: say(kind[4]), value: name, kind, turn: by => wear(kind[0], look.next(kind[0], by, on)), pick: () => enter({ kind }) };
  });
}

const personName = () => people.flatMap(g => g.all).find(([model]) => model === person)?.[1] ?? '';
const wanted = kind => waits.has(kind) ? waits.get(kind) : look.now(kind);
const buttons = () => list ? [] : look.dresses ? ['random', 'ready'] : ['ready'];

function enter(next) {
  back[tab] = chosen;
  list = next;
  trouble = '';
  const all = lines();
  chosen = Math.max(0, all.findIndex(l => l.worn));
  at('find').value = '';
  draw();
  if (next.people) at('find').focus();
}

function out() {
  list = null;
  trouble = '';
  chosen = back[tab] ?? 0;
  at('find').blur();
  draw();
}

function go(next) {
  if (next === tab && !list) return;
  if (!look.dresses && next !== 'body') return;
  if (!list) back[tab] = chosen;
  list = null;
  tab = next;
  trouble = '';
  chosen = back[tab] ?? 0;
  draw();
}

// ---------------------------------------------------------------- what the game does

/// One piece after another: the game takes half a second with each. Of the same kind, only the last one that was chosen.
function wear(kind, piece) {
  waits.set(kind, piece);
  trouble = '';
  draw();
  setTimeout(next, 180);  // whoever goes along the list does not try each one on
}

async function next() {
  if (going || !waits.size || !started) return;
  going = true;
  const [kind, piece] = waits.entries().next().value;
  const ask = look.ask(kind, piece);
  if (ask) {
    working = words.dressing;
    draw();
    const did = await tell('wear', ask);
    if (did) look.heard(did.worn);
    if (did?.ok) look.took(kind, piece);
    else trouble = did?.why === 'not worn' ? words.stays : words.refused;
  } else look.took(kind, piece);
  if (waits.get(kind) === piece) waits.delete(kind);
  going = false;
  working = '';
  draw();
  next();
}

async function become(model) {
  if (going || (model === look.body && model !== 'ped')) return;
  going = true;
  working = words.changing;
  trouble = '';
  waits.clear();
  draw();
  const did = await tell('body', { model });
  going = false;
  working = '';
  if (did?.body) { if (did.body !== look.body || did.ok) look.put(did.body, did.worn); if (did.ok) person = did.body === 'ped' ? model : ''; }
  if (!did?.ok) trouble = words.failed;
  draw();
}

function press(name) {
  if (name === 'random') { for (const [kind, piece] of look.chance()) waits.set(kind, piece); trouble = ''; draw(); return next(); }
  if (going || waits.size) { trouble = ''; working = words.dressing; draw(); return void setTimeout(() => press(name), 200); }
  if (!started) return;
  started = false;
  draw();
  tell('done', { pieces: look.keeps() });
}

function camera() {
  const line = lines()[chosen];
  const want = list?.people ? 'body' : list?.kind?.[2] ?? line?.kind?.[2] ?? SHOTS[tab];
  if (want !== shot) { shot = want; zoom = 1; tell('look', { shot, zoom }); }
}

// ---------------------------------------------------------------- draw

function keys(...pairs) {
  return pairs.filter(Boolean).map(([name, does]) => { const span = make('span'); span.append(make('kbd', name), does); return span; });
}

function draw() {
  if (!open) return;
  const all = lines(), ends = buttons();
  chosen = Math.max(0, Math.min(chosen, all.length + ends.length - 1));
  at('title').textContent = list?.people ? words.street : list ? say(list.kind[4]) : words.title;
  at('note').textContent = list ? (list.people ? words.street_note : '') : first ? words.first : words.later;
  at('tabs').hidden = !!list;
  at('tabs').replaceChildren(...TABS.map(name => {
    const b = make('button', words[name]);
    b.setAttribute('role', 'tab');
    b.setAttribute('aria-selected', name === tab);
    b.disabled = !started || (!look.dresses && name !== 'body');
    b.addEventListener('click', () => go(name));
    return b;
  }));
  at('finding').hidden = !list?.people;
  at('rows').replaceChildren(...all.map((line, i) => {
    const row = make('div'), value = make('span');
    row.setAttribute('role', 'option');
    row.setAttribute('aria-selected', i === chosen);
    row.append(make('b', line.label));
    if (line.turn) {
      const less = make('i', '‹'), more = make('i', '›');
      less.addEventListener('click', e => { e.stopPropagation(); chosen = i; line.turn(-1); draw(); });
      more.addEventListener('click', e => { e.stopPropagation(); chosen = i; line.turn(1); draw(); });
      value.append(less, make('em', line.value), more);
    } else if (line.value) value.append(make('em', line.value));
    if (value.childNodes.length) row.append(value);
    row.classList.toggle('on', i === chosen);
    row.classList.toggle('worn', !!line.worn);
    row.addEventListener('mousemove', () => { if (chosen !== i) { chosen = i; mark(); } });
    row.addEventListener('click', () => { chosen = i; enterOn(line); });
    return row;
  }));
  const now = all[chosen];
  at('more').textContent = !started ? words.wait : trouble || (working && `${working}…`) || (list?.people && all.length === 0 ? words.nobody : now?.note ?? '');
  at('more').classList.toggle('bad', !!trouble);
  at('end').replaceChildren(...ends.map((name, i) => {
    const b = make('button', name === 'random' ? words.random : first ? words.enter : words.save);
    b.disabled = !started;
    b.classList.toggle('on', chosen === all.length + i);
    b.addEventListener('mousemove', () => { if (chosen !== all.length + i) { chosen = all.length + i; mark(); } });
    b.addEventListener('click', () => press(name));
    return b;
  }));
  at('keys').replaceChildren(...keys(
    ['Enter', now?.turn && !list ? words.list : words.pick],
    now?.turn && ['← →', words.change],
    !list && look.dresses && ['Tab', words.tabs],
    !list?.people && ['Q E', words.turn],
    list ? ['Esc', words.back] : !first && ['Esc', words.leave]), make('span', '', 'count'));
  mark();
}

/// Only which line is the chosen one: the lines themselves are the same.
function mark() {
  const rows = [...at('rows').children], ends = [...at('end').children];
  rows.forEach((row, i) => { row.classList.toggle('on', i === chosen); row.setAttribute('aria-selected', i === chosen); });
  ends.forEach((b, i) => b.classList.toggle('on', rows.length + i === chosen));
  rows[chosen]?.scrollIntoView({ block: 'nearest' });
  // The ones that do not fit are not seen: the number says that they are there.
  const box = at('rows');
  at('keys').lastChild.textContent = box.scrollHeight > box.clientHeight + 4 ? `${Math.min(chosen + 1, rows.length)} / ${rows.length}` : '';
  if (started) camera();
}

function enterOn(line) {
  if (line.pick) line.pick();
}

// ---------------------------------------------------------------- keys and mouse

let turning = 0;
const turnKeys = { KeyQ: -1, KeyE: 1 };
addEventListener('keydown', e => {
  if (!open) return;
  const typing = document.activeElement === at('find') && at('find').value !== '';  // with nothing written, the arrows are for the groups
  const all = lines(), count = all.length + buttons().length, line = all[chosen];
  if (e.code in turnKeys && !list?.people) { turning = turnKeys[e.code]; return; }
  if (!started) return;
  if (e.key === 'ArrowDown' || e.key === 'ArrowUp') { if (count) { chosen = (chosen + (e.key === 'ArrowDown' ? 1 : -1) + count) % count; draw(); } }
  else if ((e.key === 'ArrowLeft' || e.key === 'ArrowRight') && !typing) { if (line?.turn) { line.turn(e.key === 'ArrowRight' ? 1 : -1); draw(); } else if (chosen >= all.length) { chosen = all.length + (chosen - all.length + 1) % buttons().length; draw(); } }
  else if (e.key === 'Enter') { if (e.repeat) return; if (line) enterOn(line); else if (chosen >= all.length) press(buttons()[chosen - all.length]); }
  else if (e.key === 'Tab') { if (!list && look.dresses) go(TABS[(TABS.indexOf(tab) + (e.shiftKey ? 3 : 1)) % 4]); }
  else if (e.key === 'Escape') { if (list) out(); else if (!first) { started = false; draw(); tell('cancel'); } }
  else return;
  e.preventDefault();
});
addEventListener('keyup', e => { if (turnKeys[e.code] === turning) turning = 0; });
at('find').addEventListener('input', () => { if (list?.people) { list.text = at('find').value; chosen = 0; draw(); } });

let held = null, turned = 0;
at('stage').addEventListener('pointerdown', e => { held = e.clientX; at('stage').classList.add('held'); at('find').blur(); });
addEventListener('pointermove', e => { if (held != null) { turned += (e.clientX - held) * 300 / innerHeight; held = e.clientX; } });
addEventListener('pointerup', () => { held = null; at('stage').classList.remove('held'); });
at('stage').addEventListener('wheel', e => { zoom = Math.max(0.6, Math.min(1.5, zoom + Math.sign(e.deltaY) * 0.1)); tell('look', { zoom }); }, { passive: true });
setInterval(() => {
  if (!started) return;
  turned += turning * 6;
  if (turned) { tell('look', { turn: Math.round(turned * 10) / 10 }); turned = 0; at('hint').classList.add('gone'); }
}, 40);
setInterval(() => { if (open) tell('alive'); }, 3000);

// ---------------------------------------------------------------- what client.lua says

addEventListener('message', ({ data }) => {
  if (data?.type === 'open') {
    (words = data.words), (language = data.language in KINDS[0][4] ? data.language : 'en');
    document.documentElement.lang = language;
    (first = !!data.first), (open = true), (started = false), (tab = 'body'), (chosen = 0), (list = null), (back = {}), (trouble = working = person = shot = ''), (going = false);
    waits.clear();
    at('maker').hidden = at('stage').hidden = false;
    at('find').placeholder = words.search;
    draw();
    // Two frames later it has been on the screen: a page that is not drawn does not get here.
    requestAnimationFrame(() => requestAnimationFrame(() => tell('seen')));
  } else if (data?.type === 'start' && open) {
    look.put(data.body, data.worn);
    started = true;
    chosen = Math.max(0, lines().findIndex(l => l.worn));
    at('hint').textContent = words.turning;
    at('hint').classList.remove('gone');
    at('hint').hidden = false;
    draw();
  } else if (data?.type === 'close') {
    open = started = false;
    turning = 0;
    at('maker').hidden = at('stage').hidden = at('hint').hidden = true;
  }
});

if (typeof GetParentResourceName !== 'undefined') tell('ready');
else if (location.search.startsWith('?look')) {  // in a browser, to see it: a body that wears whatever it is told
  const on = new Set([0x5A25A67E]);
  let body = 'jason';
  window.GetParentResourceName = () => 'character';
  window.fetch = async (url, { body: sent }) => {
    const name = url.split('/').pop(), data = JSON.parse(sent);
    if (name === 'wear') { await new Promise(r => setTimeout(r, 300)); if (data.off) on.delete(data.piece); else { const kind = KINDS.find(k => look.of(k[0]).some(([p]) => p === data.piece)); look.of(kind[0]).forEach(([p]) => on.delete(p)); on.add(data.piece); } }
    if (name === 'body') { await new Promise(r => setTimeout(r, 500)); on.clear(); body = data.model in { jason: 1, lucia: 1 } ? data.model : 'ped'; }
    return { json: async () => ({ ok: true, body, worn: [...on] }) };
  };
  const WORDS = { title: 'Tu personaje', first: 'Elige tu aspecto. Luego puedes cambiarlo con /character', later: 'Lo que elijas lo ven los demás', wait: 'Un momento', body: 'Cuerpo', face: 'Cara', clothes: 'Ropa', extras: 'Extras', him: 'Él', her: 'Ella', street: 'Alguien de la calle', street_note: 'Casi cualquiera que veas por la ciudad. Su cara y su ropa no se pueden cambiar', search: 'Buscar', nobody: 'Nadie se llama así', as_is: 'Como está', none: 'Nada', random: 'Sorpréndeme', enter: 'Entrar al servidor', save: 'Guardarlo', turning: 'Arrastra para girar, rueda para acercar', pick: 'Elegir', change: 'Cambiar', list: 'Ver todo', back: 'Atrás', leave: 'Dejarlo como estaba', tabs: 'Sección', turn: 'Girar', dressing: 'Cambiando la ropa', changing: 'Cambiando de cuerpo', refused: 'Eso no va con este cuerpo', stays: 'Eso no se puede quitar aquí', failed: 'El juego no ha cambiado el cuerpo. Prueba otra vez' };
  document.body.style.background = 'linear-gradient(#7fb6e6, #f3c9a8 60%, #6d7f8d 60%)';
  postMessage({ type: 'open', words: WORDS, language: 'es', first: !location.search.includes('later') });
  setTimeout(() => postMessage({ type: 'start', body, worn: [...on] }), 300);
}
