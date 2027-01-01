// Scarlett Contacts (Apache-2.0). Two applications in one page, because one leads to the other: the contacts and the messages.
'use strict';

const same = (a, b) => a.number === b.number;
const nameOf = one => one.name ?? phone(one.number);
const inBook = (s, number) => s.contacts.find(c => c.number === number);
const CALL = 'M6 3.5h3.2l1.6 4.4-2.1 1.6a12 12 0 0 0 5.8 5.8l1.6-2.1 4.4 1.6V18a2.5 2.5 0 0 1-2.7 2.5A16 16 0 0 1 3.5 6.2 2.5 2.5 0 0 1 6 3.5z';
const isBlocked = (s, number) => s.blocked.includes(number);

// ---- contacts ----
views.contacts = s => {
  const known = p => s.contacts.some(c => same(c, p)), near = s.people.filter(p => p.near && !known(p)), others = s.people.filter(p => !p.near && !known(p));
  const line = p => row({ title: nameOf(p), sub: phone(p.number), face: nameOf(p), here: p.here && s.contacts.includes(p), press: () => go('contact', { number: p.number, name: p.name }), key: 'to ' + p.number });
  // A long book has its letters, as the ones of paper.
  const letter = p => ([...p.name.normalize('NFD')][0] ?? '#').toUpperCase();
  const book = s.contacts.length > 7 ? s.contacts.flatMap((p, i) => [letter(p) !== letter(s.contacts[i - 1] ?? { name: '' }) && part(letter(p)), line(p)]) : s.contacts.map(line);
  return {
    title: say('contacts'),
    action: press(say('add'), () => { forget('name', 'number'); go('edit', {}); }, { key: 'add', icon: 'plus', bare: true }),
    body: [
      make('div', 'mine-card', make('small', '', say('my_number')), big(phone(s.number), 5.4), s.messages && press(say('share'), () => order('share'), { key: 'share', icon: 'share' })),
      book,
      near.length ? [part(say('near')), ...near.map(line)] : [],
      others.length ? [part(say('playing')), ...others.map(line)] : [],
      !s.contacts.length && !s.people.length && empty(say('no_contacts'), 'person'),
    ].flat(),
  };
};

views.contact = (s, about) => {
  const saved = inBook(s, about.number), who = saved ?? s.people.find(p => same(p, about)) ?? about, blocked = isBlocked(s, about.number);
  const there = who.here ?? s.people.some(p => same(p, about));
  return {
    title: '',
    body: [
      make('div', 'card', face(nameOf(who), there), make('p', 'name', nameOf(who)), who.name && note(phone(about.number)), (blocked || there) && make('p', blocked ? 'state no' : 'state', say(blocked ? 'is_blocked' : 'here_now'))),
      make('div', 'does',
        s.messages && here().view !== 'about' && press(say('write'), () => go('chat', about), { key: 'write', icon: 'chat' }),
        s.calls && there && !s.call && press(say('call'), () => order('call', { number: about.number }), { key: 'call', icon: CALL }),
        s.bank && press(say('pay'), () => leave('bank', { to: about.number, name: nameOf(who) }), { key: 'pay', icon: 'cash' }),
      ),
      row({ title: say(saved ? 'edit' : 'add_them'), icon: saved ? 'pencil' : 'plus', press: () => { forget('name', 'number'); go('edit', { number: about.number, name: who.name ?? '' }); }, key: 'edit' }),
      row({ title: say(blocked ? 'unblock' : 'block'), icon: 'block', press: () => order('block', { number: about.number, on: !blocked }), sure: blocked ? '' : say('block_sure'), key: 'block', bad: !blocked }),
      saved && row({ title: say('remove'), icon: 'trash', press: () => order('remove', { number: about.number }), sure: say('remove_sure'), key: 'remove', bad: true }),
    ],
  };
};

views.edit = (s, about) => {
  const number = about.number ?? written('number'), save = () => { if (number && written('name') && !app.waiting) order('keep', { number, name: written('name') }); };
  const name = field('name', { label: say('name'), hint: say('name_hint'), value: about.name ?? '', max: 32, first: true });
  return {
    title: say(about.number ? 'edit' : 'new_contact'),
    body: [make('div', 'card', face(written('name') || about.name || '')), name, about.number ? make('p', 'fixed', make('small', '', say('number')), make('strong', '', phone(about.number))) : field('number', { label: say('number'), hint: say('number_hint'), max: 12, digits: true })],
    foot: [buttons(press(say('save'), save, { main: true, icon: 'check', off: !number || !written('name') }))],
  };
};

// ---- messages ----
const summary = c => { if (c.kind === 'missed') return say(c.mine ? 'you_called' : 'missed'); const text = c.kind === 'place' ? say('a_place') : c.kind === 'card' ? say(c.mine ? 'gave_number' : 'gives_number') : c.text; return c.mine ? say('you', text) : text; };

views.chats = s => {
  // Whom to write to with one key: who is in the book, playing, and has no conversation yet that is seen at once.
  const there = s.contacts.filter(p => p.here && !s.chats.slice(0, 4).some(c => same(c, p)));
  const line = (c, i) => {
    const one = row({ title: nameOf(c), sub: summary(c), face: nameOf(c), here: c.here, side: make('span', 'side', make('small', '', daysAgo(c.t) === 1 ? say('yesterday') : when(c.t)), c.unread ? make('b', 'dot', c.unread > 99 ? '99+' : c.unread) : null), press: () => go('chat', { number: c.number }), key: 'chat ' + c.number, first: i === 0 });
    one.classList.toggle('new', c.unread > 0);
    return one;
  };
  return {
    title: say('messages'),
    action: press(say('new_chat'), () => { forget('to'); go('write_to'); }, { key: 'new', icon: 'pencil', bare: true }),
    body: [
      s.logged && make('p', 'warn', glyph('shield'), make('span', '', say('logged'))),
      there.length > 1 && strip(there.map(p => ({ name: p.name, here: true, key: 'to ' + p.number, press: () => go('chat', { number: p.number }) }))),
      s.chats.length ? s.chats.map(line) : empty(say('no_chats'), 'chat'),
    ].flat(),
  };
};

views.write_to = s => {
  const number = written('to'), open = to => go('chat', { number: to });
  const others = s.people.filter(p => !s.contacts.some(c => same(c, p)));
  const line = p => row({ title: nameOf(p), sub: phone(p.number), face: nameOf(p), here: p.here ?? s.people.includes(p), press: () => open(p.number), key: 'to ' + p.number });
  return {
    title: say('write_to'),
    body: [
      field('to', { label: say('number'), hint: say('number_hint'), max: 12, digits: true, enter: () => number && open(number) }),
      number && buttons(press(say('use_number', phone(number)), () => open(number), { main: true, key: 'use', icon: 'chat' })),
      s.contacts.length ? [part(say('contacts')), ...s.contacts.map(line)] : [],
      others.length ? [part(say(others.every(p => p.near) ? 'near' : 'playing')), ...others.map(line)] : [],
    ].flat(),
  };
};

const far = meters => meters < 1000 ? `${Math.round(meters / 10) * 10} m` : `${new Intl.NumberFormat(lang(), { maximumFractionDigits: 1 }).format(meters / 1000)} km`;
// Some streets, a canal and a pin. It is not the place: that one is seen on the map of the game.
const streets = () => drawn('svg', { viewBox: '0 0 120 52', class: 'streets', preserveAspectRatio: 'xMidYMid slice', 'aria-hidden': 'true' },
  drawn('path', { d: 'M-5 44C25 34 38 50 62 40S100 22 126 30V60H-5z', class: 'water' }), drawn('path', { d: 'M18-5 30 60M52-5 60 60M88-5 84 60M-5 12 126 6M-5 28 126 20' }), drawn('path', { d: 'M-5 2C40 6 70 26 126 48', class: 'wide' }),
  drawn('path', { d: 'M60 32s-9-8.5-9-15a9 9 0 0 1 18 0c0 6.5-9 15-9 15z', class: 'pin' }), drawn('circle', { cx: 60, cy: 17, r: 3.2, class: 'eye' }));

/** One message, and before it when it was, if some time went by. The ones that somebody says in a row go together. */
function bubble(s, m, before, after, left) {
  const newDay = !before || daysAgo(m.t) !== daysAgo(before.t), pause = newDay || m.t - before.t > 600, number = here().about.number;
  const ends = !after || Boolean(after.mine) !== Boolean(m.mine) || after.t - m.t > 600;
  const side = `${m.mine ? 'mine' : 'theirs'}${!pause && Boolean(before.mine) === Boolean(m.mine) ? ' goes-on' : ''}${ends ? ' ends' : ''}`;
  const said = m.k === 'place' ? make('div', `said ${side} gives place`, streets(), make('p', '', make('strong', '', say('a_place')), typeof m.d === 'number' && make('small', '', say('from_here', far(m.d)))), !m.mine && press(say('on_map'), () => quietly('mark', { number, i: m.i }), { key: 'map ' + m.i, icon: 'pin' }))
    : m.k === 'card' ? make('div', `said ${side} gives`, make('div', 'names', face(m.name ?? ''), make('p', '', make('strong', '', m.name ?? ''), make('small', '', phone(m.mine ? s.number : number)))),
      !m.mine && (inBook(s, number) ? make('small', 'in-book', glyph('check'), say('in_contacts')) : press(say('add_them'), () => order('keep', { number, name: m.name ?? phone(number) }), { key: 'add ' + m.i, icon: 'plus' })))
    : m.k === 'missed' ? make('p', `said ${side} missed`, glyph(CALL), make('span', '', say(m.mine ? 'you_called' : 'missed')))
    : make('p', `said ${side}`, m.x);
  said.style.setProperty('--sun', `${Math.min(100, left * 14)}%`);
  return [pause && make('p', 'pause', newDay ? `${dayOf(m.t)}, ${hourOf(m.t)}` : hourOf(m.t)), said];
}

views.chat = (s, about) => {
  const chat = s.chat?.number === about.number ? s.chat : null, who = inBook(s, about.number) ?? s.people.find(p => same(p, about)) ?? { number: about.number };
  const send = text => { if (text && !app.waiting) { order('send', { to: about.number, text }); write('text', ''); } };
  const text = field('text', { hint: say('text_hint'), max: s.longest, first: true, enter: () => send(written('text')) });
  const there = chat?.here ?? who.here;
  return {
    title: make('span', 'peer', face(nameOf(who), there), make('span', '', make('b', '', nameOf(who)), make('small', '', there ? say('here_now') : who.name ? phone(about.number) : say('not_in_book')))), atEnd: true,
    action: press(say('more'), () => go('about', about), { key: 'about', icon: 'more', bare: true }),
    body: chat ? chat.list.length ? chat.list.flatMap((m, i) => bubble(s, m, chat.list[i - 1], chat.list[i + 1], chat.list.length - 1 - i)) : [empty(say('no_words'), 'chat')] : [],
    foot: [
      !written('text') && make('div', 'quick', ...[1, 2, 3, 4].map(i => press(say('quick' + i), () => send(say('quick' + i)), { key: 'quick' + i }))),
      make('div', 'write', s.places && !written('text') && press(say('place'), () => order('place', { to: about.number }), { key: 'place', icon: 'pin', bare: true }), text, written('text') ? press(say('send'), () => send(written('text')), { main: true, key: 'send', icon: 'arrow', bare: true }) : null),
    ],
  };
};

views.about = (s, about) => {
  const v = views.contact(s, about);
  v.body.push(row({ title: say('clear'), icon: 'erase', press: () => order('clear', { number: about.number }), sure: say('clear_sure'), key: 'clear', bad: true }));
  return v;
};

// ---- a call is under whatever is open ----
let since = 0, clock = 0;
const lasts = seconds => `${Math.floor(seconds / 60)}:${String(seconds % 60).padStart(2, '0')}`;
function callBar(call) {
  const time = make('small', '', call.talking ? '' : say(call.mine ? 'ringing' : 'calls_you')), tick = () => { time.textContent = `${lasts(Math.max(0, Math.round((performance.now() - since) / 1000)))}`; };
  clearInterval(clock);
  if (call.talking) { since = performance.now() - call.seconds * 1000; tick(); clock = setInterval(() => time.isConnected ? tick() : clearInterval(clock), 1000); }
  return make('div', `call ${call.talking ? 'talks' : call.mine ? 'rings' : 'asks'}`, face(nameOf(call), true), make('p', '', make('strong', '', nameOf(call)), time),
    !call.talking && !call.mine && press(say('answer'), () => quietly('answer'), { key: 'answer', icon: CALL, main: true }), press(say('hang'), () => quietly('hang'), { key: 'hang', icon: 'cross' }));
}
for (const [name, view] of Object.entries(views)) views[name] = (s, about) => {
  const v = view(s, about);
  return s.call ? { ...v, foot: [callBar(s.call), ...(v.foot ?? [])] } : v;
};

// ---- what the server has to know: which conversation is on the screen, that is read while it is ----
let watched = '';
moved = () => {
  const now = here()?.view === 'chat' ? here().about.number : '';
  if (now === watched) return;
  watched = now;
  quietly('look', now ? { chat: now } : {});
};
begin = (id, about) => {
  watched = '';
  go(id === 'contacts' ? 'contacts' : 'chats');
  if (typeof about.to === 'string') go('chat', { number: about.to });
};
happened = m => {
  if (!m.good) return;
  if (m.key === 'saved' && here().view === 'edit') { trail.pop(); moved(); }
  if (m.key === 'removed' && here().view === 'contact' && trail.length > 1) trail.pop();
  if (m.key === 'cleared') { trail = trail.slice(0, 1); moved(); }
};
