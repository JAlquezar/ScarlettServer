// The menus, notices, money and bars of Scarlett (Apache-2.0). client.lua says what there is; this draws it, and answers with a number.
'use strict';

const at = id => document.getElementById(id);
const tell = (name, data = {}) => fetch(`https://${GetParentResourceName()}/${name}`, { method: 'POST', body: JSON.stringify(data) }).then(r => r.json()).catch(() => null);
const make = (tag, text, name) => { const e = document.createElement(tag); if (text != null) e.textContent = text; if (name) e.className = name; return e; };
const fill = (text, ...values) => (text ?? '').replace(/\{(\d)\}/g, (_, n) => values[n]);

let words = {}, language = 'en';
const cash = n => new Intl.NumberFormat(language, { style: 'currency', currency: 'USD', currencyDisplay: 'narrowSymbol', maximumFractionDigits: 0, useGrouping: 'always' }).format(n);

function keys(...pairs) {
  return pairs.filter(Boolean).map(([name, does]) => { const span = make('span'); span.append(make('kbd', name), does ?? ''); return span; });
}

// ---------------------------------------------------------------- the menu

let menu = null;     // what is open: { token, title, note, options, depth, asks }
let chosen = 0;      // the line where the player is
let asking = null;   // the line that has a question open
let sure = false;    // a dangerous line that was pressed once
let waiting = false; // it was answered, and what comes next has not arrived
let unlock;
const places = [];   // by depth, the line where they were

const options = () => menu?.options ?? [];
const can = option => option && !option.off;

function open(next) {
  const back = menu && next.depth <= menu.depth, same = menu && next.depth === menu.depth;
  const turned = same ? options().map(o => o.turned) : [];
  if (menu) places[menu.depth] = chosen; else places.length = 0;
  menu = next;
  menu.options = Array.isArray(next.options) ? next.options : [];
  // What was turned and not accepted yet is still there after a notice draws the same menu again.
  if (same) options().forEach((o, i) => { if (o.choices && turned[i] != null && turned[i] <= o.choices.length) o.turned = turned[i]; });
  waiting = false;
  sure = false;
  asking = null;
  chosen = Math.min(back ? places[next.depth] ?? 0 : 0, Math.max(0, options().length - 1));
  if (!can(options()[chosen])) { const first = options().findIndex(can); if (first >= 0) chosen = first; }
  at('menu').hidden = false;
  if (menu.asks && can(options()[0])) ask(0); else draw();
  tell('seen', { token: menu.token });
}

function shut() {
  menu = asking = null;
  at('menu').hidden = true;
  at('text').blur();
  drawPlace();
}

function draw() {
  if (!menu) return;
  const now = options()[chosen];
  at('title').textContent = menu.title ?? '';
  at('note').textContent = menu.note ?? '';
  at('options').hidden = !!asking;
  at('ask').hidden = !asking;
  at('options').replaceChildren(...options().map((o, i) => {
    const row = make('div'), value = make('span');
    row.setAttribute('role', 'option');
    row.setAttribute('aria-selected', i === chosen);
    row.append(make('b', o.label));
    if (o.choices?.length) {
      const less = make('i', '‹'), more = make('i', '›');
      less.addEventListener('click', e => { e.stopPropagation(); chosen = i; turn(-1); });
      more.addEventListener('click', e => { e.stopPropagation(); chosen = i; turn(1); });
      value.append(less, o.choices[(o.turned ?? o.chosen ?? 1) - 1] ?? '', more);
    } else value.textContent = o.value ?? '';
    if (value.childNodes.length) row.append(value);
    row.classList.toggle('on', i === chosen && can(o));
    row.classList.toggle('off', !!o.off);
    row.classList.toggle('danger', !!o.danger);
    row.classList.toggle('sure', sure && i === chosen);
    if (can(o)) {
      row.addEventListener('mousemove', () => { if (chosen !== i) { chosen = i; sure = false; draw(); } });
      row.addEventListener('click', () => { chosen = i; pick(); });
    }
    return row;
  }));
  at('options').children[chosen]?.scrollIntoView({ block: 'nearest' });
  at('more').textContent = asking ? asking.ask.note ?? '' : options().length === 0 ? menu.empty || words.empty : sure ? words.sure : now?.note ?? '';
  // The ones that do not fit are not seen: the number says that they are there.
  const list = at('options'), many = !asking && list.scrollHeight > list.clientHeight + 4 ? [make('span', `${chosen + 1} / ${options().length}`, 'count')] : [];
  at('keys').replaceChildren(...keys(
    (asking || can(now)) && ['Enter', asking ? words.send : words.pick],
    !asking && now?.choices?.length > 1 && ['← →', words.change],
    menu.depth > 1 || (asking && !menu.asks) ? ['Esc', words.back] : ['Esc', words.close]), ...many);
}

function move(by) {
  const all = options();
  if (!all.some(can)) return;
  sure = false;
  do chosen = (chosen + by + all.length) % all.length; while (!can(all[chosen]));
  draw();
}

function turn(by) {
  const o = options()[chosen];
  if (!o?.choices?.length) return;
  o.turned = ((o.turned ?? o.chosen ?? 1) - 1 + by + o.choices.length) % o.choices.length + 1;
  draw();
}

/// One answer for each menu that is drawn. If nothing comes back, it can be tried again.
function answer(index, value) {
  if (waiting) return;
  waiting = true;
  clearTimeout(unlock);
  unlock = setTimeout(() => { waiting = false; }, 3000);
  tell('pick', { token: menu.token, index, value });
}

function pick() {
  const o = options()[chosen];
  if (!can(o) || waiting) return;
  if (o.ask) return ask(chosen);
  if (o.danger && !sure) { sure = true; return draw(); }
  sure = false;
  answer(chosen + 1, o.choices ? o.turned ?? o.chosen ?? 1 : undefined);
}

function ask(i) {
  chosen = i;
  asking = options()[i];
  const q = asking.ask;
  at('what').textContent = asking.label === menu.title ? '' : asking.label;
  at('text').value = q.value ?? '';
  at('text').maxLength = q.type === 'number' ? 12 : q.length;
  at('text').inputMode = q.type === 'number' ? 'numeric' : 'text';
  at('wrong').textContent = '';
  draw();
  at('text').focus();
  at('text').select();
}

function send() {
  const q = asking.ask, text = at('text').value.trim();
  if (q.type === 'number') {
    const n = /^\d{1,12}$/.test(text) ? Number(text) : NaN;
    if (!(n >= q.min && n <= q.max)) { at('wrong').textContent = fill(words.number, q.min, q.max); return; }
    return answer(chosen + 1, n);
  }
  if (!text) { at('wrong').textContent = words.write; return; }
  answer(chosen + 1, text);
}

function back() {
  if (!menu) return;
  if (asking && !menu.asks) { asking = null; at('text').blur(); return draw(); }
  if (menu.depth > 1) return answer(0);
  shut();
  tell('close');
}

at('ask').addEventListener('submit', e => { e.preventDefault(); if (menu && asking) send(); });

addEventListener('keydown', e => {
  if (!menu) return;
  if (e.key === 'Escape' || (e.key === 'Backspace' && !asking)) { e.preventDefault(); if (!e.repeat) back(); return; }
  if (asking) {
    if (document.activeElement !== at('text')) at('text').focus();
    return;
  }
  const does = { ArrowDown: () => move(1), ArrowUp: () => move(-1), ArrowRight: () => turn(1), ArrowLeft: () => turn(-1), Enter: () => { if (!e.repeat) pick(); }, Home: () => { chosen = -1; move(1); }, End: () => { chosen = options().length; move(-1); } }[e.key];
  if (does) { e.preventDefault(); does(); }
});
addEventListener('contextmenu', e => { e.preventDefault(); back(); });

// ---------------------------------------------------------------- notices, money and bars

const LASTS = 5000, MOST = 4;
function notice({ text, tone }) {
  const p = make('p', text, tone === 'good' || tone === 'bad' ? tone : '');
  at('notices').append(p);
  while (at('notices').childElementCount > MOST) at('notices').firstElementChild.remove();
  const lasts = LASTS + Math.min(4000, text.length * 35);
  setTimeout(() => p.classList.add('gone'), lasts);
  setTimeout(() => p.remove(), lasts + 450);
}

// The money is always there, small. When it changes it grows, says how much, and the figures run to the new ones.
const GROWN = 4500, RUN = 700;
const purse = { cash: { now: null }, bank: { now: null } };
let growing;
function amount(id, to, moved) {
  const line = at(id), it = purse[id], from = it.now ?? to, begin = performance.now();
  it.now = to;
  line.querySelector('small').textContent = words[id] ?? '';
  if (moved) {
    line.querySelector('em').textContent = (moved > 0 ? '+' : '') + cash(moved);
    line.querySelector('em').className = moved < 0 ? 'less' : '';
  }
  cancelAnimationFrame(it.frame);
  const figures = line.querySelector('span'), run = time => {
    const far = Math.min(1, (time - begin) / RUN);
    figures.textContent = cash(far < 1 ? Math.round(from + (to - from) * (1 - (1 - far) ** 3)) : to);
    if (far < 1) it.frame = requestAnimationFrame(run);
  };
  if (from === to) figures.textContent = cash(to); else run(begin);
}
function showMoney({ money, look = 'moves', top = 17, asks, hidden }) {
  document.documentElement.style.setProperty('--money-top', `${Number(top)}vh`);
  const box = at('money'), moves = !!(money.inHand || money.saved);
  amount('cash', money.cash, money.inHand);
  amount('bank', money.bank, money.saved);
  box.classList.toggle('left', look === 'left');
  box.classList.toggle('always', look === 'on' || look === 'left');
  box.classList.toggle('covered', !!hidden);
  box.hidden = false;
  if (!asks && (!moves || look === 'off')) return;
  box.classList.add('grown');
  clearTimeout(growing);
  growing = setTimeout(() => { box.classList.remove('grown'); for (const e of box.querySelectorAll('em')) e.textContent = ''; }, GROWN);
}

const LOW = .25, bars = new Map();  // id -> { row, full, timer }
function drawBars(all) {
  const now = new Set(all.map(b => b.id));
  for (const [id, bar] of bars) if (!now.has(id)) { clearTimeout(bar.timer); bar.row.remove(); bars.delete(id); }
  for (const { id, label, full, colour, line } of all) {
    let bar = bars.get(id);
    if (!bar) {
      bar = { row: make('div'), full: null };
      bar.row.append(make('span'), make('i'));
      bars.set(id, bar);
      at('bars').append(bar.row);
    }
    bar.row.firstElementChild.textContent = label ?? '';
    bar.row.classList.toggle('line', line === true);
    if (line === true) { clearTimeout(bar.timer); bar.row.classList.remove('low', 'quiet'); bar.full = null; continue; }  // only words, that stay
    bar.row.lastElementChild.style.setProperty('--full', full);
    if (Array.isArray(colour)) bar.row.lastElementChild.style.setProperty('--colour', `rgb(${colour.map(Number).join(' ')})`);
    bar.row.classList.toggle('low', full <= LOW);
    // It is seen when it has just gone up, when it is low, and otherwise it does not take room.
    if (full <= LOW) { clearTimeout(bar.timer); bar.row.classList.remove('quiet'); }
    else if (bar.full === null || full > bar.full || bar.full <= LOW) {
      bar.row.classList.remove('quiet');
      clearTimeout(bar.timer);
      bar.timer = setTimeout(() => bar.row.classList.add('quiet'), 6000);
    }
    bar.full = full;
  }
}

let place = null;
function drawPlace() {
  at('place').hidden = !place?.label || !!menu;
  if (at('place').hidden) return;
  at('place').replaceChildren(make('kbd', place.key ?? 'E'), place.label);
  if (place.note) at('place').append(make('small', place.note));
}

// ---------------------------------------------------------------- what client.lua says

addEventListener('message', ({ data }) => {
  switch (data?.type) {
    case 'menu': open(data); drawPlace(); break;
    case 'close': shut(); break;
    case 'notice': notice(data); break;
    case 'money': showMoney(data); break;
    case 'bars': drawBars(Array.isArray(data.bars) ? data.bars : []); break;
    case 'place': place = data; drawPlace(); break;
  }
});

async function ready() {
  const got = await tell('ready');
  if (!got?.words) return setTimeout(ready, 1000);
  ({ words, language } = got);
  document.documentElement.lang = language;
}
if (window.GetParentResourceName) ready();
