// node --test tests/pages     What a character has on while it is made, without a browser and without the game.
import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';

const read = name => readFileSync(new URL(`../../src/ScarlettServer.Core/BaseResources/character/html/${name}`, import.meta.url), 'utf8');
const { Look, KINDS, PIECES, PEOPLE } = new Function(['catalogue.js', 'people.js', 'look.js'].map(read).join('\n') + '; return { Look, KINDS, PIECES, PEOPLE };')();
const HAIR = 0, BEARD = 2, SHIRT = 9, DRESS = 13, HAT = 18;
const piece = (kind, body, i) => PIECES[kind][body][i][0];
const made = (body = 'jason', worn = []) => { const look = new Look(KINDS, PIECES); look.put(body, worn); return look; };

test('each body has its own clothes, and the people of the street none', () => {
  assert.ok(made().rows('face').some(k => k[0] === BEARD));
  assert.ok(!made('lucia').rows('face').some(k => k[0] === BEARD));
  assert.deepEqual(made('ped').rows('clothes'), []);
  assert.deepEqual(made('ped', [5, 6]).keeps(), []);
  for (const tab of ['face', 'clothes', 'extras']) for (const body of ['jason', 'lucia']) assert.ok(made(body).rows(tab).length > 3, `${tab} ${body}`);
});

test('what the game says that it wears is what counts', () => {
  const [a, b] = [piece(SHIRT, 1, 0), piece(SHIRT, 1, 1)];
  const look = made('jason', [a, 12345]);
  assert.equal(look.now(SHIRT), a);
  look.took(SHIRT, b);
  look.heard([b]);
  assert.equal(look.now(SHIRT), b);
  look.heard([]);  // something that it put on later took it away
  assert.equal(look.now(SHIRT), 0);
  assert.deepEqual(look.keeps(), []);
});

test('a piece that the game never says counts as on', () => {
  const hair = piece(HAIR, 1, 3), shirt = piece(SHIRT, 1, 2), look = made('jason', [shirt]);
  look.took(HAIR, hair);
  look.heard([shirt]);
  assert.equal(look.now(HAIR), hair);
  assert.deepEqual(look.keeps(), [hair, shirt]);
});

test('numbers that arrive with their sign are the same piece', () => {
  const big = PIECES[SHIRT][1].find(([n]) => n > 0x7FFFFFFF)[0];
  assert.equal(made('jason', [big | 0]).now(SHIRT), big);
});

test('the next one goes round, and what can be taken off has nothing in between', () => {
  const look = made(), hats = PIECES[HAT][1].map(([n]) => n), shirts = PIECES[SHIRT][1].map(([n]) => n);
  assert.equal(look.next(HAT, 1), hats[0]);
  assert.equal(look.next(HAT, -1), hats.at(-1));
  assert.equal(look.next(HAT, 1, hats.at(-1)), 0);
  assert.equal(look.next(SHIRT, 1), shirts[0]);
  assert.equal(look.next(SHIRT, 1, shirts.at(-1)), shirts[0]);
});

test('to take something off is to ask for the piece that is on', () => {
  const hat = piece(HAT, 2, 4), look = made('lucia', [hat]);
  assert.deepEqual(look.ask(HAT, 0), { piece: hat, off: true });
  assert.equal(look.ask(HAT, hat), null);
  assert.deepEqual(look.ask(HAT, piece(HAT, 2, 5)), { piece: piece(HAT, 2, 5), off: false });
  assert.equal(made('lucia').ask(HAT, 0), null);
});

test('another body forgets what was chosen', () => {
  const look = made();
  look.took(HAIR, piece(HAIR, 1, 0));
  look.put('lucia', []);
  assert.equal(look.now(HAIR), 0);
});

test('a look by chance is of that body, and has one of each', () => {
  for (const body of ['jason', 'lucia']) for (let n = 0; n < 200; n++) {
    const all = made(body).chance();
    assert.equal(new Set(all.map(([kind]) => kind)).size, all.length);
    for (const [kind, one] of all) assert.ok(PIECES[kind][body === 'lucia' ? 2 : 1].some(([p]) => p === one));
    assert.ok(all.length >= 5 && !all.some(([kind]) => kind === DRESS));
  }
});

test('the lists are whole: no number twice in a place, and every body with its name', () => {
  for (const [kind] of KINDS) for (const body of [1, 2]) { const all = PIECES[kind][body].map(([p]) => p); assert.equal(new Set(all).size, all.length); }
  const bodies = PEOPLE.flatMap(([, all]) => all.split('|').map(one => one.split('=')));
  assert.ok(bodies.length > 2000);
  assert.ok(bodies.every(([model, name]) => /^[a-z0-9_]+$/.test(model) && name));
});
