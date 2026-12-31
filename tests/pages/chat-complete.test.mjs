// node --test tests/pages     The orders that the chat completes, without a browser.
import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';

const source = readFileSync(new URL('../../src/ScarlettServer.Core/BaseResources/chat/html/complete.js', import.meta.url), 'utf8');
const { complete, Session } = new Function(source + '; return { complete, Session };')();

const words = { number: 'a number', between: 'from {0} to {1}', least: '{0} or more', most: 'up to {0}', oneOf: 'one of: {0}', nobody: 'nobody with that name is here' };
const hints = [
  { name: '/bring', help: 'Brings a player here', params: [{ name: 'player', help: 'Who', type: 'player' }] },
  { name: '/group', help: 'Your group', params: [] },
  { name: '/group invite', help: 'Asks somebody in', params: [{ name: 'player', type: 'player' }] },
  { name: '/group leave', help: 'You leave it', params: [] },
  { name: '/god', help: 'Nothing hurts you', params: [{ name: 'on or off', type: 'choice', options: ['on', { value: 'off', help: 'as before' }], optional: true }] },
  { name: '/time', help: 'The hour', params: [{ name: 'hour', type: 'number', min: 0, max: 23 }, { name: 'minute', type: 'number', min: 0, optional: true }] },
  { name: '/me', help: 'What you do', params: [{ name: 'text', help: 'What the others read' }] },
  { name: '/Announce', help: '', params: [] },
];
const players = [{ id: 3, name: 'Marta', far: 12 }, { id: 4, name: 'Marcos' }, { id: 5, name: 'Ana Ruiz' }, { id: 6, name: 'leo' }, { id: 7, name: 'Leo' }, { id: 11, name: '' }];
const at = (text, caret = text.length) => complete(text, caret, hints, players, words);
const values = c => c.items.map(i => i.value);

test('only what begins with a bar is an order', () => {
  assert.equal(at('hello'), null);
  assert.equal(at(''), null);
  assert.equal(at(' /bring'), null);
});

test('the names, by how they begin, in order and without looking at capitals', () => {
  assert.deepEqual(values(at('/')), ['Announce', 'bring', 'god', 'group', 'me', 'time']);
  assert.deepEqual(values(at('/G')), ['god', 'group']);
  assert.equal(at('/g').items[1].help, 'Your group');
  assert.deepEqual(values(at('/ann')), ['Announce']);
});

test('an order of several words is offered word by word', () => {
  assert.deepEqual(values(at('/group ')), ['invite', 'leave']);
  assert.equal(at('/group ').items[0].help, 'Asks somebody in');
  assert.deepEqual(values(at('/group l')), ['leave']);
  const c = at('/group invite ma');
  assert.deepEqual(values(c), ['Marcos', 'Marta']);
  assert.deepEqual(c.usage, { parts: ['/group', 'invite', 'player'], active: 2 });
  assert.equal(c.help, 'Asks somebody in');
});

test('the players: by name, and by number when the name has spaces, is repeated or is not there', () => {
  const c = at('/bring ');
  assert.deepEqual(values(c), ['5', '6', '7', '11', 'Marcos', 'Marta']);
  assert.equal(c.items[0].help, 'Ana Ruiz');
  assert.equal(c.items[5].far, 12);
  assert.deepEqual(values(at('/bring ruiz')), ['5']);
  assert.deepEqual(values(at('/bring le')), ['6', '7']);
  assert.equal(at('/bring 4').problem, '');
  assert.equal(at('/bring zed').problem, 'nobody with that name is here');
  assert.equal(at('/bring marta').problem, '');
});

test('the options, and what does not fit', () => {
  assert.deepEqual(values(at('/god ')), ['on', 'off']);
  assert.equal(at('/god of').items[0].help, 'as before');
  assert.equal(at('/god maybe').problem, 'one of: on, off');
  const cars = [{ name: '/buy', help: '', params: [{ name: 'car', type: 'choice', options: Array.from({ length: 200 }, (_, i) => 'car' + i) }] }];
  assert.equal(complete('/buy boat', 9, cars, [], words).problem, 'one of: car0, car1, car2, car3, car4, car5, car6, car7...');
  assert.deepEqual(at('/god ').usage, { parts: ['/god', '[on or off]'], active: 1 });
  assert.equal(at('/time 24').problem, 'from 0 to 23');
  assert.equal(at('/time x').problem, 'a number');
  assert.equal(at('/time 9').problem, '');
  assert.equal(at('/time 9 -1').problem, '0 or more');
  assert.equal(at('/time 99 5').problem, 'from 0 to 23', 'also what was written before');
});

test('a free text is explained and not completed', () => {
  const c = at('/me waves at everybody');
  assert.deepEqual(c.items, []);
  assert.equal(c.usage.active, 1, 'the last one takes the rest');
  assert.equal(c.help, 'What the others read');
});

test('more than what it takes, and orders that nobody explained, are not an error', () => {
  assert.equal(at('/group leave now').usage.active, -1);
  assert.equal(at('/group leave now').problem, '');
  assert.deepEqual(at('/unknown thing'), null);
  assert.deepEqual(at('/xyz'), null);
});

test('in the middle of the line, the word under the caret', () => {
  const c = at('/bring Mar please', 9);
  assert.equal(c.start, 7);
  assert.equal(c.length, 3);
  assert.deepEqual(values(c), ['Marcos', 'Marta']);
});

test('an odd hint does not break the others', () => {
  const odd = [{ name: '/a' }, { name: '/b', params: [{}] }, { name: '/c', params: [{ name: 'x', type: 'choice' }] }, { name: '/d', params: 'no' }, {}];
  assert.deepEqual(values(complete('/', 1, odd, [], words)), ['a', 'b', 'c', 'd']);
  assert.equal(complete('/c ', 3, odd, [], words).problem, '');
  assert.deepEqual(complete('/b ', 3, odd, [], words).usage, { parts: ['/b', '?'], active: 1 });
});

const session = text => { const s = new Session(() => ({ hints, players, words })); s.edited(text, text.length); return s; };

test('Tab writes the first one and goes on to the next', () => {
  const s = session('/g');
  assert.deepEqual(s.tab(), { text: '/god', caret: 4 });
  assert.deepEqual(s.tab(), { text: '/group', caret: 6 });
  assert.deepEqual(s.tab(), { text: '/god', caret: 4 });
  assert.deepEqual(s.tab(true), { text: '/group', caret: 6 });
});

test('with only one, Tab goes on to what comes next', () => {
  const s = session('/br');
  assert.deepEqual(s.tab(), { text: '/bring ', caret: 7 });
  assert.equal(s.current.items.length, 6);
  const end = session('/group le');
  assert.deepEqual(end.tab(), { text: '/group leave', caret: 12 }, 'nothing comes after it');
});

test('the arrows choose without writing, and Enter writes what was chosen', () => {
  const s = session('/g');
  assert.equal(s.pending, false);
  assert.equal(s.move(1), true);
  assert.equal(s.move(1), true);
  assert.equal(s.selected, 1);
  assert.equal(s.pending, true);
  assert.deepEqual(s.accept(s.selected), { text: '/group', caret: 6 });
  assert.equal(s.pending, false);
  s.edited('/g', 2);
  s.move(-1);
  assert.equal(s.selected, 1, 'up from nothing is the last one');
});

test('a word that is already whole has nothing to choose: the arrows are for the lines of before', () => {
  assert.equal(session('/bring').move(1), false);
  assert.equal(session('hello').move(1), false);
  assert.equal(session('hello').tab(), null);
  assert.equal(session('/me ').tab(), null);
});

test('the rest of the line stays where it was', () => {
  const s = new Session(() => ({ hints, players, words }));
  s.edited('/bring mart now', 11);
  assert.deepEqual(s.tab(), { text: '/bring Marta now', caret: 13 });
});
