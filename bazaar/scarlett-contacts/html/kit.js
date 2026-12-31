// The kit of the applications of Scarlett Phone (Apache-2.0). It draws the page of an application and talks to kit.lua.
//
//   views.name = (state, about) => ({ title, back, action, body: [...], foot: [...] })     what is seen, made again each time that something changes
//   go('name', about)      to another view    back()      to the one before, or out of the application
//   order('buy', about)    asks the server. Nothing can be touched until it answers
//   leave('bank', about)   to another application
//   say('key', a, b)       words of texts.lua, with {0} and {1} in their place
//
// The pieces: make, row, press, field, part, note, empty, big, buttons, face. What comes from outside is always written with textContent, never as HTML.
//
// It is used as the phone of the game: one thing is always chosen, the arrows choose another, Enter does it and R goes back. Meanwhile the player
// goes on walking. Only while they write in a field does the page have the whole keyboard. With the mouse, where there is one, it works too.
'use strict';

const at = id => document.getElementById(id);
const views = {};
const app = { id: '', state: null, data: {}, waiting: false, walk: false };  // state: what the server said last. null until it answers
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
function big(text, size = 8.4, name = '') {
  const element = make('p', 'big ' + name, text);
  element.style.fontSize = `${Math.min(size, 62 / Math.max(1, String(text).length))}vh`;
  return element;
}
/** The first letters of a name, on a colour that is always the same for it. */
function face(name) {
  const letters = String(name ?? '').trim().split(/\s+/).slice(0, 2).map(w => [...w][0] ?? '').join('').toUpperCase();
  const element = make('i', 'face', /^\p{L}/u.test(letters) ? letters : '#');
  element.style.setProperty('--face', ['#c2557a', '#7a5cc7', '#3f7fc0', '#2f9384', '#b8742c', '#a8485a'][[...String(name)].reduce((sum, c) => sum + c.codePointAt(0), 0) % 6]);
  return element;
}
/** Something that can be chosen. Two of them with the same key are the same one when the view is made again. */
function touchable(element, key, does, off, first) {
  element.dataset.key = key;
  if (first) element.dataset.first = '';
  element.off = Boolean(off);
  element.setAttribute('aria-disabled', element.off);
  if (element.tagName === 'BUTTON') element.type = 'button';
  element.addEventListener('click', () => { if (!element.off && !app.waiting) does(); });
  return element;
}
/** One of a list: { title, sub, side, dot, face, press, off }. Without press it is only seen. */
function row({ title, sub, side, dot, face: who, press, off, key, first }) {
  const text = make('span', '', make('strong', '', title), sub ? make('small', '', sub) : null);
  const inside = [who ? face(who) : null, text, side ? (side instanceof Node ? side : make('b', '', side)) : null, dot ? make('b', 'dot', dot > 99 ? '99+' : dot) : null];
  return press ? touchable(make('button', 'row', ...inside), key ?? 'row ' + title, press, off, first) : make('div', 'row', ...inside);
}
/** A button: { main, off, sure, first }. With sure, a text, it asks once more in the same place before doing it. */
function press(text, does, { main = false, off = false, sure: ask = '', key = text, first = false } = {}) {
  const asking = ask && sure === key;
  return touchable(make('button', `press${main ? ' main' : ''}${asking ? ' sure' : ''}`, asking ? ask : text), key, () => {
    if (!ask || asking) { sure = null; return does(); }
    sure = key;
    draw();
  }, off, first);
}
/** Somewhere to write. It keeps what it has while the view is made again. input(text) is called with each letter. Enter ends it: then enter()
    is called, or without it the main button is chosen, so that nothing is paid with the same key that ends a number. */
function field(key, { label = '', value = '', max = 60, digits = false, hint = '', input, enter, name = '', first = false } = {}) {
  let element = kept[key];
  if (!element) {
    element = kept[key] = make('input');
    element.value = value;
    element.maxLength = max;
    element.tabIndex = -1;
    element.autocomplete = 'off';
    element.spellcheck = false;
    if (digits) element.inputMode = 'numeric';
    element.addEventListener('input', () => {
      if (digits) element.value = element.value.replace(/\D/g, '');
      element.does.input?.(element.value);
      redraw();
    });
  }
  element.does = { input, enter };
  element.placeholder = hint;
  element.setAttribute('aria-label', label || hint);
  return touchable(make('div', 'field ' + name, label && make('span', '', label), element), key, () => {
    if (document.activeElement === element) return;
    element.focus();
    element.setSelectionRange(element.value.length, element.value.length);
  }, false, first);
}
const written = key => (kept[key]?.value ?? '').trim();
const write = (key, text) => { if (kept[key]) kept[key].value = text; };
const forget = (...keys) => { for (const key of keys) delete kept[key]; };

// ---- drawing ----
let fades;
function notice(text, good = true) {
  at('notice').textContent = text;
  at('notice').classList.toggle('no', !good);
  clearTimeout(fades);
  if (text) fades = setTimeout(() => notice(''), 6000);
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

/** Makes the view again and leaves what is chosen, what is being written and the scroll where they were. */
function draw(entering = false) {
  if (at('app').hidden || !trail.length) return;
  const now = here(), body = at('body'), text = writing(), from = text?.selectionStart, to = text?.selectionEnd;
  if (!entering) now.scroll = body.scrollTop;
  const v = app.state === null ? { title: '', body: [] } : views[now.view](app.state, now.about) ?? {};
  const out = touchable(make('button', 'back'), 'back', back);
  out.setAttribute('aria-label', say('back'));
  at('head').replaceChildren(...[trail.length > 1 && !app.walk ? out : null, make('h1', '', v.title ?? ''), v.action ?? null].filter(Boolean));
  body.className = 'view-' + now.view;
  body.replaceChildren(...(v.body ?? []).flat().filter(Boolean));
  at('foot').replaceChildren(...(v.foot ?? []).flat().filter(Boolean));
  at('app').classList.toggle('waiting', app.waiting);
  body.scrollTop = v.atEnd ? body.scrollHeight : now.scroll;
  if (text && !entering && text.isConnected) {
    text.focus({ preventScroll: true });
    text.setSelectionRange(from, to);
  }
  if (app.state === null) return;
  const all = reachable(), same = all.find(e => e.dataset.key === now.on);
  choose(same ?? (now.on === undefined ? null : all[Math.min(now.place, all.length - 1)]) ?? beginning(all), entering);
  // With the whole keyboard, who comes to write can already do it.
  if (entering && !app.walk && now.on !== undefined && at('app').querySelector('.on')?.matches('.field')) at('app').querySelector('.on').click();
  hints();
}

// ---- what is chosen: the arrows, Enter and R. The gamepad arrives as those same keys ----
const writing = () => (document.activeElement?.matches('#app input') ? document.activeElement : null);
const reachable = () => [...at('app').querySelectorAll('[data-key]')].filter(e => !e.off && e.offsetParent !== null);
function beginning(all) {
  const first = at('app').querySelector('[data-first]')?.closest('[data-key]'), body = all.filter(e => e.closest('#body')), foot = all.filter(e => e.closest('#foot'));
  return (first && !first.off ? first : null) ?? body.find(e => e.matches('.main')) ?? body[0] ?? foot.find(e => e.matches('.main')) ?? foot[0] ?? all.find(e => !e.matches('.back'));
}
function choose(element, show = true) {
  for (const old of at('app').querySelectorAll('.on')) if (old !== element) old.classList.remove('on');
  if (!element) return;
  const now = here();
  if (now.on !== element.dataset.key && sure && sure !== element.dataset.key) sure = null;
  [now.on, now.place] = [element.dataset.key, reachable().indexOf(element)];
  element.classList.add('on');
  if (show) element.scrollIntoView({ block: 'nearest', inline: 'nearest' });
}
const roll = down => at('body').scrollBy({ top: down * at('body').clientHeight / 3, behavior: 'smooth' });
function steer(key) {
  const all = reachable(), now = at('app').querySelector('.on'), body = at('body'), view = body.getBoundingClientRect();
  const down = { ArrowDown: 1, ArrowUp: -1 }[key], across = { ArrowRight: 1, ArrowLeft: -1 }[key];
  if (!now) { choose(beginning(all)); return down && roll(down); }
  const asked = sure, a = now.getBoundingClientRect();
  let best = null, least = Infinity;
  for (const other of all) {
    if (other === now) continue;
    const b = other.getBoundingClientRect(), x = (b.left + b.right - a.left - a.right) / 2, y = (b.top + b.bottom - a.top - a.bottom) / 2;
    const ahead = down ? y * down : x * across, aside = down ? Math.max(0, Math.abs(x) - (a.width + b.width) / 2) : Math.abs(y);
    if (ahead < 2 || (down && Math.abs(y) < a.height / 2) || (across && Math.abs(y) > a.height / 2)) continue;
    const far = ahead + aside * 3;
    if (far < least) { least = far; best = other; }
  }
  // Between two things that can be chosen there may be a lot to read: that is seen first.
  const more = down > 0 ? body.scrollTop + body.clientHeight < body.scrollHeight - 2 : body.scrollTop > 2;
  const mine = now.closest('#body'), theirs = best?.closest('#body'), b = theirs && best.getBoundingClientRect();
  const hidden = b && (down > 0 ? b.top - view.bottom : view.top - b.bottom) > a.height;
  if (down && more && (!best || hidden || (mine && !theirs))) return roll(down);
  if (!best) return;
  choose(best);
  if (asked) draw();
}
function finish(text) {
  text.blur();
  if (text.does.enter) return text.does.enter();
  const main = reachable().find(e => e.matches('.main') && e.closest('#foot')) ?? reachable().find(e => e.matches('.main'));
  if (main) choose(main);
}
addEventListener('keydown', e => {
  if (at('app').hidden) return;
  const text = writing(), arrow = e.key.startsWith('Arrow');
  if (text) {
    if (e.isComposing || (!arrow && e.key !== 'Enter' && e.key !== 'Escape') || e.key === 'ArrowLeft' || e.key === 'ArrowRight') return;
    e.preventDefault();
    if (e.key === 'Enter') return e.repeat || finish(text);
    text.blur();
    return arrow ? steer(e.key) : hints();
  }
  const out = e.key === 'Escape' || e.key === 'Backspace' || e.key === 'r' || e.key === 'R';
  if (!arrow && !out && e.key !== 'Enter' && e.key !== ' ') return;
  e.preventDefault();
  if (arrow) return steer(e.key);
  if (e.repeat) return;
  if (out) return back();
  at('app').querySelector('.on')?.click();
});
// Only one thing is chosen, also with the mouse, and a button never has the keys for itself.
addEventListener('mousedown', e => { if (!e.target.closest?.('input')) e.preventDefault(); });
addEventListener('pointermove', e => { const over = e.target.closest?.('#app [data-key]'); if (over && !over.off && !over.classList.contains('on') && !writing()) choose(over, false); });
addEventListener('focusin', () => { const box = writing()?.closest('[data-key]'); if (box && here()) choose(box, false); hints(); });
addEventListener('focusout', () => setTimeout(hints));

// The keys are the ones that the player has in the runner. Without them there is a mouse, and a bar to touch.
const HINTS = { en: { pick: 'Choose', back: 'Back', write: 'Write', done: 'Done' }, es: { pick: 'Elegir', back: 'Atrás', write: 'Escribir', done: 'Listo' } };
let keys = null;
function hints() {
  if (!keys) return;
  const text = HINTS[lang()] ?? HINTS.en, on = at('app').querySelector('.on');
  const all = writing() ? [[text.done, 'Enter'], [text.back, 'Esc']] : [on && [on.matches('.field') ? text.write : text.pick, keys.pick], [text.back, keys.back]];
  at('keys').replaceChildren(...all.filter(Boolean).map(([what, key]) => make('span', '', what, make('kbd', '', /^enter$/i.test(key) ? '\u21b5' : key))));
}

// ---- what the script says: SendNUIMessage of kit.lua ----
const told = {
  open(m) {
    document.documentElement.lang = m.language ?? 'en';
    [words, kept, sure, keys] = [m.words ?? {}, {}, null, m.keys ?? null];
    Object.assign(app, { id: m.app, state: null, data: m.data ?? {}, waiting: false, walk: Boolean(m.keys) });
    for (const [name, size] of Object.entries(m.place ?? {})) if (typeof size === 'number') at('app').style.setProperty('--' + name, size + 'vh');
    at('home').setAttribute('aria-label', say('home'));
    at('app').classList.toggle('walk', app.walk);
    trail = [];
    notice('');
    at('app').hidden = false;
    begin(m.app, m.about ?? {});
    tell('opened');
  },
  close() { writing()?.blur(); at('app').hidden = true; trail = []; kept = {}; },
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

document.body.insertAdjacentHTML('afterbegin', '<main id="app" hidden><header id="head"></header><section id="body"></section><footer id="foot"></footer><p id="notice" role="status"></p><p id="keys"></p><button id="home" type="button"></button></main>');
at('home').addEventListener('click', () => tell('close'));
addEventListener('message', ({ data }) => { if (data && Object.hasOwn(told, data.type)) told[data.type](data); });

// Without the game there is nobody to send anything: preview.js plays the part of the server, and the page can be designed in a browser.
// The words are the ones of texts.lua. A browser only reads them through a server: python -m http.server, in the folder of the resource.
// It is seen as in the phone of the game, with its keys. With ?phone=1, as in the one of the screen, with the mouse.
const preview = async (language, play) => {
  const ask = new URLSearchParams(location.search), open = told.open;
  told.open = m => open({ keys: ask.has('phone') ? undefined : { back: 'R', pick: 'ENTER' }, ...m });
  if (!ask.has('clear')) document.body.style.background = '#6f8a86';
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
