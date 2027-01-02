// What the character has on, without a page and without the game (Apache-2.0).    node --test tests/pages
// The game says which pieces it sees on the body. Some of them it may not say: those count as on while nothing says the opposite.
'use strict';

class Look {
  /// kinds and pieces: the ones of catalogue.js
  constructor(kinds, pieces) {
    this.kinds = kinds;
    this.pieces = pieces;
    this.put('jason', []);
  }

  /// Another body: nothing of what was chosen for the last one counts.
  put(body, worn) {
    this.body = body;
    this.worn = new Set();
    this.chosen = new Map();  // kind -> piece
    this.seen = new Set();    // the ones that the game has said some time
    this.heard(worn);
  }

  heard(worn) {
    this.worn = new Set((Array.isArray(worn) ? worn : []).map(n => n >>> 0));
    for (const piece of this.worn) this.seen.add(piece);
  }

  get dresses() { return this.body !== 'ped'; }
  of(kind) { return this.dresses ? this.pieces[kind][this.body === 'lucia' ? 2 : 1] : []; }
  rows(tab) { return this.kinds.filter(k => k[1] === tab && this.of(k[0]).length > 0); }

  /// The piece of that kind that the character has on, or 0 when nobody knows of any.
  now(kind) {
    const all = this.of(kind), mine = this.chosen.get(kind);
    if (mine && this.worn.has(mine)) return mine;
    const on = all.find(([piece]) => this.worn.has(piece));
    if (on) return on[0];
    return mine && !this.seen.has(mine) ? mine : 0;
  }

  name(kind) { const on = this.now(kind); return on ? this.of(kind).find(([piece]) => piece === on)[1] : ''; }
  place(kind) { return this.of(kind).findIndex(([piece]) => piece === this.now(kind)); }

  /// The next one, and after the last one the first. What can be taken off has "nothing" between them.
  next(kind, by, from = this.now(kind)) {
    const list = this.of(kind).map(([piece]) => piece);
    if (this.kinds.find(k => k[0] === kind)[3]) list.unshift(0);
    const at = list.indexOf(from);
    return list[at < 0 ? (by > 0 ? 0 : list.length - 1) : (at + by + list.length) % list.length];
  }

  /// What the game is asked for: a piece to put on, or the one to take off. Nothing when it is already so.
  ask(kind, piece) {
    const on = this.now(kind);
    if (piece === on) return null;
    return piece ? { piece, off: false } : { piece: on, off: true };
  }

  took(kind, piece) { if (piece) this.chosen.set(kind, piece); else this.chosen.delete(kind); }

  /// The ones to keep, in the order in which they are put on again: first those that the game does not say, so that what is seen wins.
  keeps(most = 32) {
    if (!this.dresses) return [];
    const unsaid = [], said = [];
    for (const [kind] of this.kinds) {
      for (const [piece] of this.of(kind)) if (this.worn.has(piece) && !said.includes(piece)) said.push(piece);
      const mine = this.chosen.get(kind);
      if (mine && !this.seen.has(mine) && this.now(kind) === mine && !unsaid.includes(mine)) unsaid.push(mine);
    }
    return [...unsaid, ...said].slice(0, most);
  }

  /// A whole look by chance: hair, its colour, one thing for each half of the body, and sometimes something more.
  chance(random = Math.random) {
    const any = list => list[Math.floor(random() * list.length)];
    const kinds = [0, 1, any([9, 10, 11]), any([14, 14, 15]), 16];
    if (this.of(2).length && random() < 0.5) kinds.push(2);
    if (random() < 0.35) kinds.push(12);
    if (random() < 0.35) kinds.push(any([18, 20, 21]));
    return kinds.filter(k => this.of(k).length).map(k => [k, any(this.of(k))[0]]);
  }
}

if (typeof module !== 'undefined') module.exports = { Look };
