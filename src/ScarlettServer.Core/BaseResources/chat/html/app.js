// The chat of Scarlett (Apache-2.0). client.lua keeps the lines and says when it opens; this draws them and writes the line. complete.js knows the orders.
'use strict';

const at = id => document.getElementById(id);
const log = at('log'), input = at('text'), body = document.body;
const tell = (name, data = {}) => fetch(`https://${GetParentResourceName()}/${name}`, { method: 'POST', body: JSON.stringify(data) }).then(r => r.json()).catch(() => null);

const MOST_LINES = 200, MOST_SENT = 50;
let words = {}, settings = { style: 'transparent', time: 15, size: 'normal', show: 'auto' }, hints = [], players = [];
let on = false, open = false, unseen = 0;
const sent = [];
let back = 0;  // how many lines of the ones that were sent it has gone back

const session = new Session(() => ({ hints, players, words: { ...words, oneOf: words.one_of } }));

// ---------------------------------------------------------------- the lines

const INKS = ['#ffffff', '#ff7a7a', '#9be88b', '#ffd86b', '#8ab4ff', '#7fe0ea', '#d7a3ff', '#ffffff', '#ff9d5c', '#c9c4d0'];  // ^0 to ^9
const NAMES = ['#8fd3ff', '#ffc27a', '#a6e88b', '#e0b0ff', '#ffa3a3', '#7fe3d0', '#ffe27a', '#b9c4ff'];

/// Always the same for the same name.
const nameColour = name => NAMES[[...name].reduce((n, c) => (n * 31 + c.codePointAt(0)) >>> 0, 7) % NAMES.length];

/// Resources choose colours for another background: the dark ones get lighter until they can be read.
function readable(colour) {
  if (!Array.isArray(colour)) return null;
  const [r, g, b] = colour.map(n => Math.min(255, Math.max(0, n))), light = (r * .3 + g * .59 + b * .11) / 255, white = light < .62 ? (.62 - light) / (1 - light) : 0;
  return `rgb(${[r, g, b].map(n => Math.round(n + (255 - n) * white)).join(' ')})`;
}

/// textContent and never innerHTML: what others write is only text.
function inked(text) {
  let ink = '';
  return text.split(/(\^[0-9*r])/).flatMap(part => {
    if (/^\^[0-9*r]$/.test(part)) { ink = part === '^r' ? '' : INKS[part[1]] ?? ink; return []; }
    const piece = document.createElement('span');
    piece.textContent = part;
    if (ink) piece.style.color = ink;
    return part ? [piece] : [];
  });
}

function show(line, now) {
  const p = document.createElement('p'), time = document.createElement('time'), when = Date.now() - (now - line.at), colour = readable(line.colour);
  p.born = when;
  time.textContent = new Date(when).toLocaleTimeString('en-GB', { hour: '2-digit', minute: '2-digit' });
  p.append(time);
  if (line.author) {
    const name = document.createElement('b');
    name.style.color = colour ?? nameColour(line.author);
    name.append(...inked(line.author));
    p.append(name, '  ', ...inked(line.text));
  } else {
    p.className = 'plain';
    if (colour) p.style.color = colour;
    p.append(...inked(line.text));
  }
  log.append(p);
  if (log.childElementCount > MOST_LINES) log.firstElementChild.remove();
}

/// While it is closed there is no half line at the top: what does not fit is not seen, unless it is the only one.
function fit() {
  log.scrollTop = log.scrollHeight;
  for (const p of log.children) p.classList.toggle('out', !open && p.offsetTop < log.scrollTop && p !== log.lastElementChild);
}

const atEnd = () => log.scrollHeight - log.scrollTop - log.clientHeight < 8;
function toEnd() {
  log.scrollTop = log.scrollHeight;
  unseen = 0;
  drawMore();
}
function drawMore() {
  at('more').hidden = unseen === 0;
  at('more').textContent = unseen === 1 ? words.new_one : fill(words.new_many, unseen);
}

/// The old ones go away, and it wakes up again when the next one has to.
let ageing;
function age() {
  clearTimeout(ageing);
  const lasts = settings.show === 'always' ? Infinity : settings.time * 1000, now = Date.now();
  let next = Infinity;
  for (const p of log.children) {
    const left = p.born + lasts - now;
    p.classList.toggle('gone', left <= 0);
    if (left > 0) next = Math.min(next, left);
  }
  if (next < Infinity) ageing = setTimeout(age, next + 20);
  if (!open) fit();
}

// ---------------------------------------------------------------- the line, with its help

function key(name, does) {
  const span = document.createElement('span'), kbd = document.createElement('kbd');
  kbd.textContent = name;
  span.append(kbd, does);
  return span;
}

function draw() {
  const wasAtEnd = atEnd(), c = open ? session.current : null, items = c && !c.settled ? c.items : [], listed = !!c && (items.length > 0 || !!c.usage);
  body.className = [settings.style, settings.size, settings.show, open ? 'open' : 'idle', listed ? 'list' : ''].join(' ');
  if (wasAtEnd) log.scrollTop = log.scrollHeight;
  at('pick').hidden = !listed;

  at('how').replaceChildren(...(c?.usage?.parts ?? []).flatMap((part, i) => {
    const piece = document.createElement(i === c.usage.active ? 'em' : i === 0 ? 'b' : 'span');
    piece.textContent = part;
    return [piece, ' '];
  }));
  at('about').textContent = c?.usage ? c.problem || c.help : '';
  at('about').classList.toggle('wrong', !!c?.problem);

  at('options').replaceChildren(...items.map((item, i) => {
    const row = document.createElement('div'), name = document.createElement('strong'), help = document.createElement('small');
    row.setAttribute('role', 'option');
    name.textContent = c.start === 1 ? '/' + item.value : item.value;
    help.textContent = item.help;
    row.append(name, help);
    if (item.far != null) row.append(Object.assign(document.createElement('span'), { textContent: fill(words.far, item.far) }));
    row.classList.toggle('on', i === session.selected);
    row.addEventListener('click', () => write(session.accept(i)));
    return row;
  }));
  at('options').children[session.selected]?.scrollIntoView({ block: 'nearest' });

  // What Tab would write, after the caret.
  const caret = input.selectionStart, item = items[Math.max(0, session.selected)], typed = item ? input.value.slice(c.start, caret) : '';
  const rest = item && caret === input.value.length && item.value.toLowerCase().startsWith(typed.toLowerCase()) && input.scrollWidth <= input.clientWidth ? item.value.slice(typed.length) : '';
  at('ghost').children[0].textContent = input.value;
  at('ghost').children[1].textContent = rest;

  input.placeholder = words.write ?? '';
  at('keys').replaceChildren(...(items.length ? [key('Tab', words.complete), key('↑↓', words.choose)] : [key(words.page_up, words.older), ...(sent.length ? [key('↑', words.before)] : [])]),
    key(words.enter, session.pending ? words.use : words.send), key('Esc', words.close));
}

function write(line) {
  if (!line) return;
  if (line.text.length > input.maxLength) { session.close(); return draw(); }  // the server would cut it
  input.value = line.text;
  input.setSelectionRange(line.caret, line.caret);
  input.scrollLeft = input.scrollWidth;
  input.focus();
  draw();
}

function edited() {
  back = 0;
  session.edited(input.value, input.selectionStart);
  draw();
}

function shut() {
  open = false;
  input.blur();
  draw();
  toEnd();
  age();
}

/// What was sent before. It is not completed until it is changed: the arrows are still for the lines.
function recall(step) {
  const to = Math.min(sent.length, Math.max(0, back + step));
  if (to === back) return;
  back = to;
  session.close();
  const text = back ? sent[sent.length - back] : '';
  write({ text, caret: text.length });
}

const KEYS = {
  Tab: e => write(session.tab(e.shiftKey)),
  ArrowUp: () => session.move(-1) ? draw() : recall(1),
  ArrowDown: () => session.move(1) ? draw() : recall(-1),
  PageUp: () => log.scrollBy({ top: -log.clientHeight * .85 }),
  PageDown: () => log.scrollBy({ top: log.clientHeight * .85 }),
  Enter: () => {
    if (session.pending) return write(session.accept(session.selected));
    const line = input.value.trim();
    if (!line) return leave();
    if (sent.at(-1) !== line) sent.push(line);
    if (sent.length > MOST_SENT) sent.shift();
    input.value = '';
    back = 0;
    session.close();
    shut();
    tell('send', { line });
  },
  Escape: () => {
    if (!session.current?.items.length || session.current.settled) return leave();
    session.close();
    draw();
  },
};

function leave() {  // what was written stays for the next time
  shut();
  tell('close');
}

input.addEventListener('keydown', e => {
  if (e.isComposing || !open || !Object.hasOwn(KEYS, e.key) || e.ctrlKey || e.altKey) return;
  e.preventDefault();
  KEYS[e.key](e);
});
input.addEventListener('input', edited);
for (const name of ['keyup', 'click']) input.addEventListener(name, e => {  // the caret moved to another word
  if (open && (name === 'click' || ['ArrowLeft', 'ArrowRight', 'Home', 'End'].includes(e.key))) edited();
});
document.addEventListener('mousedown', e => { if (e.target !== input) e.preventDefault(); });  // the line keeps the keyboard
addEventListener('focus', () => { if (open) input.focus(); });
at('more').addEventListener('click', toEnd);
log.addEventListener('scroll', () => { if (unseen && atEnd()) { unseen = 0; drawMore(); } });

// ---------------------------------------------------------------- what client.lua says

const told = {
  line({ line, now }) {
    const follow = !open || atEnd();
    show(line, now);
    if (!open) age(); else if (follow) log.scrollTop = log.scrollHeight; else { unseen++; drawMore(); }
  },
  clear() { log.replaceChildren(); unseen = 0; drawMore(); },
  hints(m) { hints = m.hints; refresh(); },
  players(m) { players = m.players; refresh(); },
  settings(m) { settings = m.settings; draw(); age(); },
  open(m) {
    players = m.players;
    open = true;
    back = 0;
    session.edited(input.value, input.value.length);
    draw();
    toEnd();
    input.focus();
    input.setSelectionRange(input.value.length, input.value.length);
  },
  close() { if (open) shut(); },
  quiet(m) { document.documentElement.classList.toggle('quiet', m.on === true); },
  off() { on = false; if (open) shut(); body.hidden = true; ready(); },
};

/// Another distance, or another player: not while somebody chooses, or it would move under their hand.
function refresh() {
  if (!open || session.selected >= 0 || !session.current) return;
  session.edited(input.value, input.selectionStart);
  draw();
}

addEventListener('message', ({ data }) => { if (data && Object.hasOwn(told, data.type) && (on || data.type === 'off')) told[data.type](data); });

let asking;
async function ready() {
  clearTimeout(asking);
  const all = await tell('ready');
  if (all?.never) return;
  if (!all?.on) { asking = setTimeout(ready, 1000); return; }
  ({ words, settings, hints } = all);
  on = true;
  body.hidden = false;
  log.replaceChildren();
  for (const line of all.lines) show(line, all.now);
  draw();
  toEnd();
  age();
}

if (window.GetParentResourceName) ready();
else {  // in a browser, without the game: preview.js plays the part of client.lua
  const script = document.createElement('script');
  script.src = 'preview.js';
  body.append(script);
}
