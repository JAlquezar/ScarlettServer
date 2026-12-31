// Scarlett Garage (Apache-2.0). The page shows what the server says and asks for things: it never decides a price or what somebody has.
'use strict';

const at = id => document.getElementById(id);
const garage = at('garage');
let words = {}, shop = [], mine = { cash: 0, bank: 0, cars: [], most: 0 };
let view = 'shop', chosen = { shop: 0, cars: 0 }, waiting = false, sure = false, fresh = false;
// With the arrows: up and down choose a car, left and right the tab, and Enter goes to what can be done with the car. There the arrows choose
// an order, Enter does it, and back is the list again. picked is the one that is chosen, or -1 while it is in the list.
let picked = -1, keys = null;

// ---- what the page says to the script ----
// Each name is a RegisterNUICallback of page.lua. Outside of the game, preview() answers instead.
let tell = (name, data = {}) => fetch(`https://${GetParentResourceName()}/${name}`, { method: 'POST', body: JSON.stringify(data) }).catch(() => {});
function order(what, about) {
  waiting = true;  // until the server answers: a second click must not buy twice
  sure = false;
  tell('order', { order: what, about: String(about) });
  draw();
}

// ---- drawing ----
const say = (key, ...values) => values.reduce((text, value, i) => text.replaceAll(`{${i}}`, value), words[key] ?? key);
const dollars = n => new Intl.NumberFormat(document.documentElement.lang, { style: 'currency', currency: 'USD', currencyDisplay: 'narrowSymbol', maximumFractionDigits: 0, useGrouping: 'always' }).format(n);
function make(tag, text, name) {
  const element = document.createElement(tag);
  if (text !== undefined) element.textContent = text;  // never innerHTML: what comes from outside is only text
  if (name) element.className = name;
  return element;
}

const inPhone = () => garage.classList.contains('phone');
const kindOf = car => car.kind ?? shop.find(other => other.model === car.model)?.kind;
/** The drawing of a car: what goes inside of its svg. */
const drawing = car => (SHAPES[kindOf(car)] ?? SHAPES.sedan).map(d => {
  const path = document.createElementNS('http://www.w3.org/2000/svg', 'path');
  path.setAttribute('d', d);
  return path;
});
function small(car) {
  const svg = document.createElementNS('http://www.w3.org/2000/svg', 'svg');
  svg.setAttribute('viewBox', '0 0 240 80');
  svg.append(...drawing(car));
  return svg;
}

function rows() {
  if (view === 'shop') return shop.map(car => [...(inPhone() ? [small(car)] : []), make('span', car.name), make('b', dollars(car.price), car.price > mine.cash + mine.bank ? 'far' : '')]);
  return mine.cars.map(car => {
    const name = make('span', car.name), out = car.out ? [make('b', say('outside'), 'state')] : [];
    if (!inPhone()) return [make('span', car.plate, 'plate'), name, ...out];
    name.append(make('small', car.plate));
    return [small(car), name, ...out];
  });
}

function button(text, does, name, off) {
  const b = make('button', text, name);
  b.type = 'button';
  b.tabIndex = -1;
  b.disabled = waiting || Boolean(off);
  b.addEventListener('click', does);
  return b;
}

function ordersFor(car) {
  if (view === 'shop') return [button(say('buy', dollars(car.price)), () => order('buy', car.model), 'pay buy', car.price > mine.cash + mine.bank || mine.cars.length >= mine.most)];
  const number = chosen.cars + 1;
  if (car.out) return [
    button(say('store'), () => order('store'), 'main'), button(say(car.locked ? 'unlock' : 'lock'), () => order('lock')), button(say('find'), () => order('find')),
  ];
  return [
    button(say('out'), () => order('out', number), 'main', mine.cars.some(other => other.out)),
    // What cannot be undone asks twice, in the same place.
    button(say(sure ? 'sell_sure' : 'sell', dollars(car.back)), () => { if (sure) order('sell', number); else { sure = true; draw(); } }, sure ? 'pay' : ''),
  ];
}

function noteFor(car) {
  if (view === 'cars') return car.out ? say(car.locked ? 'is_locked' : 'is_open') : mine.cars.some(other => other.out) ? say('one_out') : say('inside');
  if (mine.cars.length >= mine.most) return say('full', mine.most);
  const left = mine.cash + mine.bank - car.price;
  return left < 0 ? say('short', dollars(-left)) : say('left', dollars(left));
}

function draw() {
  const list = view === 'shop' ? shop : mine.cars;
  chosen[view] = Math.max(0, Math.min(chosen[view], list.length - 1));
  const car = list[chosen[view]];

  at('to-shop').textContent = say('shop');
  at('to-cars').textContent = say('cars', mine.cars.length, mine.most);
  for (const tab of [at('to-shop'), at('to-cars')]) tab.toggleAttribute('aria-current', tab.dataset.view === view);
  at('money').textContent = say('money', dollars(mine.cash), dollars(mine.bank));
  at('close').textContent = 'Esc';
  at('close').setAttribute('aria-label', say('close'));
  at('home').setAttribute('aria-label', say('home'));

  const scroll = at('list').scrollTop;
  at('list').replaceChildren(...rows().map((inside, i) => {
    const row = button(undefined, () => choose(i));
    row.disabled = false;
    row.append(...inside);
    row.setAttribute('aria-pressed', i === chosen[view]);
    return row;
  }));
  if (!list.length) at('list').append(make('p', say(view === 'cars' ? 'no_cars' : 'no_shop')));
  at('list').scrollTop = scroll;
  garage.classList.toggle('ordering', picked >= 0);
  garage.classList.toggle('nothing', !list.length);

  at('stage').style.visibility = car ? '' : 'hidden';
  if (!car) { picked = -1; return hints(); }
  at('shape').replaceChildren(...drawing(car));
  at('stage').dataset.scene = view === 'shop' ? 'shop' : car.out ? 'outside' : 'garage';
  at('kind').textContent = words['kind_' + kindOf(car)] ?? '';
  at('price').textContent = view === 'shop' ? dollars(car.price) : '';
  at('plate').hidden = view === 'shop';
  at('plate').textContent = car.plate ?? '';
  at('plate').className = fresh && view === 'cars' ? 'plate new' : 'plate';
  at('name').textContent = car.name;
  at('note').textContent = noteFor(car);
  at('orders').replaceChildren(...ordersFor(car));
  pick(picked);
}

/** The order that is chosen, or the closest one that can be done. */
function pick(i) {
  const all = [...at('orders').children], can = all.filter(b => !b.disabled || waiting);
  if (i >= 0) i = can.length ? all.indexOf(can.reduce((a, b) => Math.abs(all.indexOf(b) - i) < Math.abs(all.indexOf(a) - i) ? b : a)) : -1;
  picked = i;
  garage.classList.toggle('ordering', picked >= 0);
  all.forEach((b, n) => b.classList.toggle('on', n === picked));
  hints();
}

// The keys are the ones that the player has in the runner, when it is in the phone of the game. On the screen they have the mouse too.
function hints() {
  if (!keys) return at('keys').replaceChildren();
  const list = view === 'shop' ? shop : mine.cars;
  at('keys').replaceChildren(...[list.length && [say('choose'), keys.pick], [say('back'), keys.back]].filter(Boolean).map(([what, key]) => {
    const hint = make('span', what);
    hint.append(make('kbd', /^enter$/i.test(key) ? '\u21b5' : key));
    return hint;
  }));
}

function choose(i) { chosen[view] = i; picked = -1; sure = fresh = false; at('notice').textContent = ''; draw(); at('list').children[i]?.scrollIntoView({ block: 'nearest' }); }
function show(which) { view = which === 'cars' ? 'cars' : 'shop'; picked = -1; sure = fresh = false; at('list').scrollTop = 0; draw(); }

// ---- what the script says to the page: SendNUIMessage of page.lua ----
const told = {
  open(m) {
    document.documentElement.lang = m.language;
    [words, shop, waiting, keys] = [m.words, m.shop, false, m.place?.keys ?? null];
    if (m.state) mine = m.state;
    garage.classList.toggle('phone', Boolean(m.place));
    for (const [name, size] of Object.entries(m.place ?? {})) if (typeof size === 'number') garage.style.setProperty('--' + name, size + 'vh');
    at('notice').textContent = '';
    garage.hidden = false;
    show(m.view);
    tell('opened');  // page.lua writes the list in the chat if this never comes
  },
  close() { garage.hidden = true; },
  state(m) {
    const more = m.state.cars.length > mine.cars.length;
    [mine, waiting] = [m.state, false];
    if (more) { view = 'cars'; chosen.cars = mine.cars.length - 1; picked = -1; fresh = true; }  // just bought: here it is, with its plate
    draw();
    if (more) at('list').children[chosen.cars]?.scrollIntoView({ block: 'nearest' });
    fresh = false;
  },
  notice(m) {
    waiting = false;
    at('notice').textContent = m.text;
    at('notice').classList.toggle('no', !m.good);
    draw();
  },
};
addEventListener('message', ({ data }) => { if (data && Object.hasOwn(told, data.type)) told[data.type](data); });

for (const tab of [at('to-shop'), at('to-cars')]) tab.addEventListener('click', () => { at('notice').textContent = ''; show(tab.dataset.view); });
for (const way of [at('close'), at('home')]) way.addEventListener('click', () => tell('close'));
addEventListener('mousedown', e => e.preventDefault());  // no button has the keys for itself
addEventListener('keydown', e => {
  if (garage.hidden) return;
  const list = view === 'shop' ? shop : mine.cars;
  if (['Escape', 'Backspace', 'r', 'R'].includes(e.key)) {
    e.preventDefault();
    if (e.repeat) return;
    if (picked < 0) return tell('close');
    sure = false;
    picked = -1;
    return draw();
  }
  const step = { ArrowDown: 1, ArrowRight: 1, ArrowUp: -1, ArrowLeft: -1 }[e.key], across = e.key === 'ArrowLeft' || e.key === 'ArrowRight';
  if (!step && e.key !== 'Enter') return;
  e.preventDefault();
  if (!step) {
    if (e.repeat || !list.length) return;
    return picked < 0 ? pick(0) : at('orders').children[picked]?.click();
  }
  if (picked >= 0) {
    const all = [...at('orders').children];
    // On the screen the list is over them, and in the phone, under them.
    let to = inPhone() && e.key === 'ArrowDown' ? -1 : picked + step;
    while (all[to]?.disabled) to += step;
    if (!all[to] && to !== -1) return;
    if (to === -1 && e.key !== (inPhone() ? 'ArrowDown' : 'ArrowUp')) return;
    if (sure) { sure = false; picked = to; return draw(); }
    return pick(to);
  }
  if (across) { if (!e.repeat) { at('notice').textContent = ''; show(step > 0 ? 'cars' : 'shop'); } return; }
  if (inPhone() && step < 0 && list.length && !chosen[view]) return pick(0);
  if (list.length) choose(Math.max(0, Math.min(chosen[view] + step, list.length - 1)));
});

// ---- without the game ----
// There is nobody to send anything, so this plays the part of the script: the design can be done in a browser, with a reload to see each change.
if (!window.GetParentResourceName) {
  const ask = new URLSearchParams(location.search), script = document.createElement('script');
  script.src = 'preview.js';
  script.onload = () => preview(ask);
  document.body.append(script);
}
