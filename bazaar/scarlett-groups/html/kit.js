// The kit of the applications of Scarlett Phone (Apache-2.0). It draws the page of an application and talks to kit.lua.
//
//   views.name = (state, about) => ({ title, back, action, body: [...], foot: [...] })     what is seen, made again each time that something changes
//   go('name', about)      to another view    back()      to the one before, or out of the application
//   order('buy', about)    asks the server. Nothing can be touched until it answers
//   leave('bank', about)   to another application
//   say('key', a, b)       words of texts.lua, with {0} and {1} in their place
//
// The pieces: make, row, press, field, part, note, empty, big, buttons. What comes from outside is always written with textContent, never as HTML.
'use strict';

const at = id => document.getElementById(id);
const views = {};
const app = { id: '', state: null, data: {}, waiting: false };  // state: what the server said last. null until it answers
let words = {}, trail = [], kept = {}, sure = null, mark = 0;

// ---- to the script, and from there to the server ----
let tell = (name, data = {}) => fetch(`https://${GetParentResourceName()}/${name}`, { method: 'POST', body: JSON.stringify(data) }).then(r => r.json()).catch(() => null);

// Each thing that is asked has its own mark. If the same one arrives twice, the server does it once.
const newMark = () => `${Date.now().toString(36)}-${(++mark).toString(36)}-${Math.random().toString(36).slice(2, 8)}`;
let patience;
function order(what, about = {}, withMark = newMark()) {
  app.waiting = true;
  sure = null;
  clearTimeout(patience);
  patience = setTimeout(() => { app.waiting = false; draw(); }, 5000);  // nothing stays locked if the answer is lost
  tell('order', { order: what, about, mark: withMark });
  draw();
}
const quietly = (what, about = {}) => tell('order', { order: what, about, mark: newMark() });  // without locking the page
const leave = async (id, about = {}) => { if (!await tell('go', { app: id, about })) notice(say('no_app'), false); };

// ---- the words ----
const say = (key, ...values) => values.reduce((text, value, i) => text.replaceAll(`{${i}}`, value), words[key] ?? key);
const lang = () => document.documentElement.lang || 'en';
const dollars = n => new Intl.NumberFormat(lang(), { style: 'currency', currency: 'USD', currencyDisplay: 'narrowSymbol', maximumFractionDigits: 0, useGrouping: 'always' }).format(n);
const phone = n => { n = String(n ?? ''); return n.length === 7 ? `${n.slice(0, 3)}-${n.slice(3)}` : n.length === 10 ? `${n.slice(0, 3)} ${n.slice(3, 6)}-${n.slice(6)}` : n; };
function when(seconds) {
  const then = new Date(seconds * 1000), days = Math.round((new Date().setHours(0, 0, 0, 0) - new Date(then).setHours(0, 0, 0, 0)) / 864e5);
  const hour = new Intl.DateTimeFormat(lang(), { hour: '2-digit', minute: '2-digit' }).format(then);
  if (days <= 0) return hour;
  if (days === 1) return `${say('yesterday')}, ${hour}`;
  return new Intl.DateTimeFormat(lang(), { day: 'numeric', month: 'short' }).format(then);
}

// ---- the pieces ----
function make(tag, name = '', ...inside) {
  const element = document.createElement(tag);
  if (name) element.className = name;
  element.append(...inside.filter(x => x !== null && x !== undefined && x !== false));  // a text is always only text
  return element;
}
const part = text => make('h2', 'part', text);
const note = text => make('p', 'note', text);
const empty = text => make('p', 'empty', text);
const buttons = (...all) => make('div', 'buttons', ...all);
/** A number that is the first thing to see. It shrinks if it is too long for the phone. */
function big(text, size = 9, name = '') {
  const element = make('p', 'big ' + name, text);
  element.style.fontSize = `${Math.min(size, 62 / Math.max(1, String(text).length))}vh`;
  return element;
}
function touchable(element, key, does, off) {
  element.type = 'button';
  element.dataset.key = key;
  element.disabled = Boolean(off) || app.waiting;
  element.addEventListener('click', does);
  return element;
}
/** One of a list: { title, sub, side, dot, press, off }. Without press it is only seen. */
function row({ title, sub, side, dot, press, off, key }) {
  const text = make('span', '', make('strong', '', title), sub ? make('small', '', sub) : null);
  const inside = [text, side ? (side instanceof Node ? side : make('b', '', side)) : null, dot ? make('b', 'dot', dot > 99 ? '99+' : dot) : null];
  return press ? touchable(make('button', 'row', ...inside), key ?? 'row ' + title, press, off) : make('div', 'row', ...inside);
}
/** A button: { main, off, sure }. With sure, a text, it asks once more in the same place before doing it. */
function press(text, does, { main = false, off = false, sure: ask = '', key = text } = {}) {
  const asking = ask && sure === key;
  return touchable(make('button', `press${main ? ' main' : ''}${asking ? ' sure' : ''}`, asking ? ask : text), key, () => {
    if (!ask || asking) { sure = null; return does(); }
    sure = key;
    draw();
  }, off);
}
/** Somewhere to write. It keeps what it has while the view is made again. input(text) is called with each letter, and enter() with Enter. */
function field(key, { label = '', value = '', max = 60, digits = false, hint = '', input, enter, name = '' } = {}) {
  let element = kept[key];
  if (!element) {
    element = kept[key] = make('input');
    element.value = value;
    element.dataset.key = key;
    element.maxLength = max;
    element.autocomplete = 'off';
    element.spellcheck = false;
    if (digits) element.inputMode = 'numeric';
    element.addEventListener('input', () => {
      if (digits) element.value = element.value.replace(/\D/g, '');
      element.does.input?.(element.value);
      redraw();
    });
    element.addEventListener('keydown', e => { if (e.key === 'Enter' && !e.isComposing) { e.preventDefault(); element.does.enter?.(); } });
  }
  element.does = { input, enter };
  element.placeholder = hint;
  if (!label) element.setAttribute('aria-label', hint);
  return label ? make('label', 'field ' + name, make('span', '', label), element) : make('div', 'field ' + name, element);
}
const written = key => (kept[key]?.value ?? '').trim();
const write = (key, text) => { if (kept[key]) kept[key].value = text; };
const forget = (...keys) => { for (const key of keys) delete kept[key]; };

// ---- drawing ----
function notice(text, good = true) {
  at('notice').textContent = text;
  at('notice').classList.toggle('no', !good);
}
const here = () => trail[trail.length - 1];
function go(view, about = {}) { trail.push({ view, about, scroll: 0 }); sure = null; notice(''); moved(); draw(true); }
function back() {
  if (trail.length < 2) return tell('close');
  trail.pop();
  sure = null;
  notice('');
  moved();
  draw(true);
}
let drawing = false;
function redraw() { if (!drawing) { drawing = true; queueMicrotask(() => { drawing = false; draw(); }); } }

/** Makes the view again and leaves the focus, what is selected and the scroll where they were. */
function draw(entering = false) {
  if (at('app').hidden || !trail.length) return;
  const now = here(), body = at('body'), had = document.activeElement?.dataset?.key, from = document.activeElement?.selectionStart, to = document.activeElement?.selectionEnd;
  if (!entering) now.scroll = body.scrollTop;
  const v = app.state === null ? { title: '', body: [] } : views[now.view](app.state, now.about) ?? {};
  const title = make('h1', '', v.title ?? '');
  at('head').replaceChildren(...[trail.length > 1 ? touchable(make('button', 'back'), 'back', back) : null, title, v.action ?? null].filter(Boolean));
  at('head').querySelector('.back')?.setAttribute('aria-label', say('back'));
  if (at('head').querySelector('.back')) at('head').querySelector('.back').disabled = false;
  body.className = 'view-' + now.view;
  body.replaceChildren(...(v.body ?? []).flat().filter(Boolean));
  at('foot').replaceChildren(...(v.foot ?? []).flat().filter(Boolean));
  body.scrollTop = v.atEnd ? body.scrollHeight : now.scroll;
  const same = had && !entering && [...at('app').querySelectorAll('[data-key]')].find(e => e.dataset.key === had);
  if (same) {
    same.focus({ focusVisible: same.matches('input') || steering, preventScroll: true });
    if (same.setSelectionRange && from !== null && from !== undefined) same.setSelectionRange(from, to);
  } else if (entering) {
    (at('app').querySelector('[data-first]') ?? (steering ? reachable().find(e => e.id !== 'home' && !e.closest('#head')) : null))?.focus({ focusVisible: steering });
  }
}

// ---- the keyboard and the pad: the pad arrives as arrows, Enter and Escape ----
let steering = false;
const reachable = () => [...at('app').querySelectorAll('button:not(:disabled), input')].filter(e => e.offsetParent !== null);
function steer(key) {
  const all = reachable(), now = document.activeElement?.closest?.('#app') ? document.activeElement : null;
  if (!all.length) return;
  steering = true;
  if (!now || !all.includes(now)) return all.find(e => !e.closest('#head'))?.focus({ focusVisible: true });
  const a = now.getBoundingClientRect(), down = { ArrowDown: 1, ArrowUp: -1 }[key], across = { ArrowRight: 1, ArrowLeft: -1 }[key];
  let best = null, least = Infinity;
  for (const other of all) {
    if (other === now) continue;
    const b = other.getBoundingClientRect(), x = (b.left + b.right - a.left - a.right) / 2, y = (b.top + b.bottom - a.top - a.bottom) / 2;
    const ahead = down ? y * down : x * across, aside = down ? Math.max(0, Math.abs(x) - (a.width + b.width) / 2) : Math.abs(y);
    if (ahead < 2 || (across && Math.abs(y) > a.height / 2)) continue;
    const far = ahead + aside * 3;
    if (far < least) { least = far; best = other; }
  }
  best?.focus({ focusVisible: true });
  best?.scrollIntoView({ block: 'nearest' });
  if (!best && down) at('body').scrollBy({ top: down * at('body').clientHeight / 3 });
}
addEventListener('keydown', e => {
  if (at('app').hidden) return;
  if (e.key === 'Escape') { e.preventDefault(); return back(); }
  if (!e.key.startsWith('Arrow')) return;
  if (document.activeElement?.matches('input') && (e.key === 'ArrowLeft' || e.key === 'ArrowRight')) return;  // inside of what is written
  e.preventDefault();
  steer(e.key);
});
addEventListener('pointermove', () => { steering = false; });

// ---- what the script says: SendNUIMessage of kit.lua ----
const told = {
  open(m) {
    document.documentElement.lang = m.language ?? 'en';
    [words, kept, sure] = [m.words ?? {}, {}, null];
    Object.assign(app, { id: m.app, state: null, data: m.data ?? {}, waiting: false });
    for (const [name, size] of Object.entries(m.place ?? {})) at('app').style.setProperty('--' + name, size + 'vh');
    at('home').setAttribute('aria-label', say('home'));
    trail = [];
    notice('');
    at('app').hidden = false;
    begin(m.app, m.about ?? {});
    tell('opened');
  },
  close() { at('app').hidden = true; trail = []; kept = {}; },
  state(m) {
    clearTimeout(patience);
    const first = app.state === null;
    app.waiting = false;
    app.state = m.state;
    draw(first);
  },
  notice(m) {
    app.waiting = false;
    notice(m.text, m.good);
    happened(m);
    draw();
  },
};
/** For the application: where it begins, what it does when the server says how it went, and when another view is seen. */
let begin = () => go('home'), happened = () => {}, moved = () => {};

document.body.insertAdjacentHTML('afterbegin', '<main id="app" hidden><header id="head"></header><section id="body"></section><footer id="foot"></footer><p id="notice" role="status"></p><button id="home" type="button"></button></main>');
at('home').addEventListener('click', () => tell('close'));
addEventListener('message', ({ data }) => { if (data && Object.hasOwn(told, data.type)) told[data.type](data); });

// Without the game there is nobody to send anything: preview.js plays the part of the server, and the page can be designed in a browser.
// The words are the ones of texts.lua. A browser only reads them through a server: python -m http.server, in the folder of the resource.
const preview = async (language, play) => {
  if (!new URLSearchParams(location.search).has('clear')) document.body.style.background = '#6f8a86';
  try {
    const text = await (await fetch('../texts.lua')).text(), from = text.slice(text.indexOf(`    ${language} = {`)), found = {};
    for (const [, key, , value] of from.slice(0, from.indexOf('\n    },')).matchAll(/(\w+) = (['"])((?:\\.|(?!\2).)*)\2/g)) found[key] = value.replace(/\\(.)/g, '$1');
    play(found);
  } catch { document.body.textContent = 'Run "python -m http.server" in the folder of the resource, and open http://localhost:8000/html/'; }
};
if (!window.GetParentResourceName) addEventListener('load', () => {
  window.GetParentResourceName = () => 'preview';
  const script = document.createElement('script');
  script.src = 'preview.js';
  document.body.append(script);
});
