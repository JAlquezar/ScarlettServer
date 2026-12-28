// Scarlett Garage (Apache-2.0). The page shows what the server says and asks for things: it never decides a price or what somebody has.
'use strict';

const at = id => document.getElementById(id);
const garage = at('garage');
let words = {}, shop = [], mine = { cash: 0, bank: 0, cars: [], most: 0 };
let view = 'shop', chosen = { shop: 0, cars: 0 }, waiting = false, sure = false, fresh = false;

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
const dollars = n => new Intl.NumberFormat(document.documentElement.lang, { style: 'currency', currency: 'USD', currencyDisplay: 'narrowSymbol', maximumFractionDigits: 0 }).format(n);
function make(tag, text, name) {
  const element = document.createElement(tag);
  if (text !== undefined) element.textContent = text;  // never innerHTML: what comes from outside is only text
  if (name) element.className = name;
  return element;
}

function rows() {
  if (view === 'shop') return shop.map(car => [make('span', car.name), make('b', dollars(car.price), car.price > mine.cash + mine.bank ? 'far' : '')]);
  return mine.cars.map(car => [make('span', car.plate, 'plate'), make('span', car.name), ...(car.out ? [make('b', say('outside'))] : [])]);
}

function button(text, does, name, off) {
  const b = make('button', text, name);
  b.type = 'button';
  b.disabled = waiting || Boolean(off);
  b.addEventListener('click', does);
  return b;
}

function ordersFor(car) {
  if (view === 'shop') return [button(say('buy', dollars(car.price)), () => order('buy', car.model), 'pay', car.price > mine.cash + mine.bank || mine.cars.length >= mine.most)];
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
  const car = list[chosen[view]], held = document.activeElement?.closest('#list') !== null && document.activeElement !== document.body;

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
  if (held) at('list').children[chosen[view]]?.focus({ focusVisible: true });

  at('stage').style.visibility = car ? '' : 'hidden';
  if (!car) return;
  const kind = car.kind ?? shop.find(other => other.model === car.model)?.kind;
  at('shape').replaceChildren(...(SHAPES[kind] ?? SHAPES.sedan).map(d => {
    const path = document.createElementNS('http://www.w3.org/2000/svg', 'path');
    path.setAttribute('d', d);
    return path;
  }));
  at('price').textContent = view === 'shop' ? dollars(car.price) : '';
  at('plate').hidden = view === 'shop';
  at('plate').textContent = car.plate ?? '';
  at('plate').className = fresh && view === 'cars' ? 'plate new' : 'plate';
  at('name').textContent = car.name;
  at('note').textContent = noteFor(car);
  at('orders').replaceChildren(...ordersFor(car));
}

function choose(i) { chosen[view] = i; sure = fresh = false; at('notice').textContent = ''; draw(); at('list').children[i]?.scrollIntoView({ block: 'nearest' }); }
function show(which) { view = which === 'cars' ? 'cars' : 'shop'; sure = fresh = false; at('list').scrollTop = 0; draw(); }

// ---- what the script says to the page: SendNUIMessage of page.lua ----
const told = {
  open(m) {
    document.documentElement.lang = m.language;
    [words, shop, waiting] = [m.words, m.shop, false];
    if (m.state) mine = m.state;
    garage.classList.toggle('phone', Boolean(m.place));
    for (const [name, size] of Object.entries(m.place ?? {})) garage.style.setProperty('--' + name, size + 'vh');
    at('notice').textContent = '';
    garage.hidden = false;
    show(m.view);
    at('list').querySelector('button')?.focus({ focusVisible: false });
    tell('opened');  // page.lua writes the list in the chat if this never comes
  },
  close() { garage.hidden = true; },
  state(m) {
    const more = m.state.cars.length > mine.cars.length;
    [mine, waiting] = [m.state, false];
    if (more) { view = 'cars'; chosen.cars = mine.cars.length - 1; fresh = true; }  // just bought: here it is, with its plate
    draw();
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
addEventListener('keydown', e => {
  if (garage.hidden) return;
  if (e.key === 'Escape') return tell('close');
  const step = { ArrowDown: 1, ArrowUp: -1 }[e.key], list = view === 'shop' ? shop : mine.cars;
  if (!step || !list.length) return;
  e.preventDefault();
  choose(Math.max(0, Math.min(chosen[view] + step, list.length - 1)));
  at('list').children[chosen[view]].focus({ focusVisible: true });
});

// ---- without the game ----
// There is nobody to send anything, so this plays the part of the script: the design can be done in a browser, with a reload to see each change.
if (!window.GetParentResourceName) {
  const ask = new URLSearchParams(location.search), script = document.createElement('script');
  script.src = 'preview.js';
  script.onload = () => preview(ask);
  document.body.append(script);
}
