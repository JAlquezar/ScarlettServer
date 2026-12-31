// The chat of Scarlett (Apache-2.0). What can go in the word that somebody is writing. It does not touch the page: tests/pages runs it alone.
//
// An order: { name: '/group invite', help, params: [{ name, help, type, options, min, max, optional }] }
//   type       'player', 'number', 'choice' with its options (a text, or { value, help }), or nothing for a free text
//   Its name may have several words. They are offered one by one, together with the ones of the other orders that begin the same.
'use strict';

const sorter = new Intl.Collator(undefined, { numeric: true, sensitivity: 'base' });
const same = (a, b) => a.toLowerCase() === b.toLowerCase();
const begins = (whole, part) => whole.toLowerCase().startsWith(part.toLowerCase());
const texts = line => line.split(' ').filter(Boolean);
const fill = (text, ...values) => String(text ?? '').replace(/\{(\d)\}/g, (all, n) => values[n] ?? all);

function known(hints) {
  return hints.filter(h => typeof h?.name === 'string' && /^\/\S/.test(h.name)).map(h => ({
    words: texts(h.name.slice(1)), help: h.help || '',
    params: Array.isArray(h.params) ? h.params.filter(Boolean) : [],
  }));
}

/// The order that those words write, the longest one, or nothing.
function orderOf(all, words) {
  return all.filter(o => o.words.length <= words.length && o.words.every((w, i) => same(w, words[i]))).sort((a, b) => b.words.length - a.words.length)[0];
}

// The last one, when it is a free text, takes all that comes.
const isText = p => !['player', 'number', 'choice'].includes(p.type);
const paramAt = (params, i) => i < params.length ? i : params.length && isText(params.at(-1)) ? params.length - 1 : -1;

// The orders are cut by the spaces, so whoever cannot be told by the name goes by the number.
function playerOptions(players) {
  const alone = p => players.filter(o => same(o.name, p.name)).length === 1;
  return players.map(p => p.name && !/\s|^\d+$/.test(p.name) && alone(p) ? { value: p.name, help: '', far: p.far } : { value: String(p.id), help: p.name, far: p.far })
    .sort((a, b) => sorter.compare(a.value, b.value));
}

function optionsOf(param, players) {
  if (param?.type === 'player') return playerOptions(players);
  if (param?.type !== 'choice' || !Array.isArray(param.options)) return [];
  return param.options.map(o => typeof o === 'object' && o ? { value: String(o.value), help: o.help || '' } : { value: String(o), help: '' });
}

const MOST_NAMED = 8;  // of the options, in a sentence
/// What is wrong with a word that is already written, or an empty text.
function wrong(param, word, players, words) {
  if (param.type === 'player') return players.some(p => String(p.id) === word || begins(p.name, word)) ? '' : words.nobody;
  if (param.type === 'choice') {
    const all = optionsOf(param, players).map(o => o.value);
    return all.length === 0 || all.some(o => same(o, word)) ? '' : fill(words.oneOf, all.slice(0, MOST_NAMED).join(', ') + (all.length > MOST_NAMED ? '...' : ''));
  }
  if (param.type !== 'number') return '';
  if (!/^-?\d+([.,]\d+)?$/.test(word)) return words.number;
  const n = Number(word.replace(',', '.')), low = param.min != null && n < param.min, high = param.max != null && n > param.max;
  if (!low && !high) return '';
  return param.min != null && param.max != null ? fill(words.between, param.min, param.max) : low ? fill(words.least, param.min) : fill(words.most, param.max);
}

/// Nothing when it is not an order, or when nobody told anything about it.
function complete(text, caret, hints, players, words) {
  if (text[0] !== '/') return null;
  caret = Math.min(Math.max(caret, 1), text.length);
  const start = Math.max(1, text.lastIndexOf(' ', caret - 1) + 1), space = text.indexOf(' ', caret), end = space < 0 ? text.length : space;
  const typed = text.slice(start, caret), word = text.slice(start, end), before = texts(text.slice(1, start));

  const all = known(hints), names = new Map();
  for (const o of all) {
    if (o.words.length <= before.length || !before.every((w, i) => same(w, o.words[i])) || !begins(o.words[before.length], typed)) continue;
    const value = o.words[before.length], key = value.toLowerCase(), last = o.words.length === before.length + 1;
    if (last || !names.has(key)) names.set(key, { value, help: o.help });
  }
  const items = [...names.values()].sort((a, b) => sorter.compare(a.value, b.value));

  const whole = word && orderOf(all, [...before, word]);
  const naming = whole && whole.words.length === before.length + 1;
  const order = naming ? whole : before.length ? orderOf(all, before) : null;
  let active = naming ? order.words.length - 1 : -1, help = order?.help || '', problem = '';
  if (order && !naming) {
    const given = before.slice(order.words.length), here = paramAt(order.params, given.length);
    if (here >= 0) {
      const param = order.params[here];
      active = order.words.length + here;
      help = param.help || help;
      const options = optionsOf(param, players), first = o => begins(o.value, typed) || begins(o.help, typed);
      items.push(...options.filter(first), ...options.filter(o => !first(o) && (o.value + ' ' + o.help).toLowerCase().includes(typed.toLowerCase())));
      if (typed && items.length === 0) problem = wrong(param, word, players, words);
    }
    problem = given.map((w, i) => order.params[i] ? wrong(order.params[i], w, players, words) : '').find(Boolean) || problem;
  }
  if (!order && items.length === 0) return null;

  const label = p => p.optional ? `[${p.name || '?'}]` : p.name || '?';
  return {
    start, length: end - start, items, help, problem,
    usage: order ? { parts: order.words.map((w, i) => i ? w : '/' + w).concat(order.params.map(label)), active } : null,
    settled: items.length === 1 && same(items[0].value, word),
  };
}

/// The completion while somebody writes, as in the console of the server: Tab writes the first option and goes on to the next ones, the
/// arrows choose without writing, and any other key begins again. about() gives { hints, players, words }.
class Session {
  #about; #text = ''; #written = false;
  current = null;
  selected = -1;

  constructor(about) { this.#about = about; }

  /// Chosen with the arrows, and not in the line yet.
  get pending() { return this.selected >= 0 && !this.#written; }

  edited(text, caret) {
    const { hints, players, words } = this.#about();
    this.#text = text;
    this.#written = false;
    this.selected = -1;
    this.current = complete(text, caret, hints, players, words);
  }

  close() {
    this.current = null;
    this.selected = -1;
    this.#written = false;
  }

  /// False when there is nothing to choose.
  move(step) {
    if (!this.current?.items.length || this.current.settled) return false;
    this.#next(step);
    this.#written = false;
    return true;
  }

  tab(back = false) {
    if (!this.current?.items.length) return null;
    if (this.#written || this.selected < 0) this.#next(back ? -1 : 1);
    return this.#write();
  }

  accept(index) {
    if (!this.current?.items[index]) return null;
    this.selected = index;
    const line = this.#write();
    this.edited(line.text, line.caret);
    return line;
  }

  #next(step) {
    const many = this.current.items.length;
    this.selected = this.selected < 0 ? (step > 0 ? 0 : many - 1) : (this.selected + step + many) % many;
  }

  #more(text) {
    const all = known(this.#about().hints), words = texts(text.slice(1)), order = orderOf(all, words);
    return all.some(o => o.words.length > words.length && words.every((w, i) => same(w, o.words[i]))) || (order && order.params.length > words.length - order.words.length);
  }

  #write() {
    const { start, length, items } = this.current, { value } = items[this.selected];
    let text = this.#text.slice(0, start) + value + this.#text.slice(start + length), caret = start + value.length;
    if (items.length === 1) {  // nothing else to choose from: on to the next word
      if (caret === text.length && this.#more(text)) text += ' ';
      if (caret < text.length) caret++;
      this.edited(text, caret);
      return { text, caret };
    }
    this.#text = text;
    this.#written = true;
    this.current = { ...this.current, length: value.length };
    return { text, caret };
  }
}
