// Scarlett Contacts (Apache-2.0). Two applications in one page, because one leads to the other: the contacts and the messages.
'use strict';

const same = (a, b) => a.number === b.number;
const nameOf = one => one.name ?? phone(one.number);
const inBook = (s, number) => s.contacts.find(c => c.number === number);
const isBlocked = (s, number) => s.blocked.includes(number);

// ---- contacts ----
views.contacts = s => {
  const known = p => s.contacts.some(c => same(c, p)), near = s.people.filter(p => p.near && !known(p)), others = s.people.filter(p => !p.near && !known(p));
  const line = p => row({ title: nameOf(p), sub: p.here || p.here === undefined ? phone(p.number) : phone(p.number), side: p.here && s.contacts.includes(p) ? make('i', 'here') : null, press: () => go('contact', { number: p.number, name: p.name }), key: 'to ' + p.number });
  return {
    title: say('contacts'),
    action: press(say('add'), () => { forget('name', 'number'); go('edit', {}); }, { key: 'add' }),
    body: [
      make('p', 'mine', make('small', '', say('my_number')), make('strong', 'big', phone(s.number))),
      s.messages && buttons(press(say('share'), () => order('share'), { key: 'share' })),
      s.contacts.map(line),
      near.length ? [part(say('near')), ...near.map(line)] : [],
      others.length ? [part(say('playing')), ...others.map(line)] : [],
      !s.contacts.length && !s.people.length && empty(say('no_contacts')),
    ].flat(),
  };
};

views.contact = (s, about) => {
  const saved = inBook(s, about.number), who = saved ?? s.people.find(p => same(p, about)) ?? about, blocked = isBlocked(s, about.number);
  return {
    title: '',
    body: [
      make('p', 'who big', nameOf(who)),
      note(phone(about.number)),
      blocked ? note(say('is_blocked')) : (who.here ?? s.people.some(p => same(p, about))) && note(say('here_now')),
      buttons(
        s.messages && press(say('write'), () => go('chat', about), { main: true, key: 'write' }),
        s.bank && press(say('pay'), () => leave('bank', { to: about.number, name: nameOf(who) }), { key: 'pay' }),
      ),
      buttons(
        press(say(saved ? 'edit' : 'add_them'), () => { forget('name', 'number'); go('edit', { number: about.number, name: who.name ?? '' }); }, { key: 'edit' }),
        press(say(blocked ? 'unblock' : 'block'), () => order('block', { number: about.number, on: !blocked }), { sure: blocked ? '' : say('block_sure'), key: 'block' }),
        saved && press(say('remove'), () => order('remove', { number: about.number }), { sure: say('remove_sure'), key: 'remove' }),
      ),
    ],
  };
};

views.edit = (s, about) => {
  const number = about.number ?? written('number'), save = () => { if (number && written('name') && !app.waiting) order('keep', { number, name: written('name') }); };
  const name = field('name', { label: say('name'), hint: say('name_hint'), value: about.name ?? '', max: 32, enter: save });
  name.querySelector('input').dataset.first = '';
  return {
    title: say(about.number ? 'edit' : 'new_contact'),
    body: [name, about.number ? make('p', 'fixed', make('small', '', say('number')), make('strong', '', phone(about.number))) : field('number', { label: say('number'), hint: say('number_hint'), max: 12, digits: true, enter: save })],
    foot: [buttons(press(say('save'), save, { main: true, off: !number || !written('name') }))],
  };
};

// ---- messages ----
const summary = c => { const text = c.kind === 'place' ? say('a_place') : c.kind === 'card' ? say('gives_number') : c.text; return c.mine ? say('you', text) : text; };

views.chats = s => ({
  title: say('messages'),
  action: press(say('new_chat'), () => { forget('to'); go('write_to'); }, { key: 'new' }),
  body: [
    s.logged && note(say('logged')),
    s.chats.length ? s.chats.map(c => row({ title: nameOf(c), sub: summary(c), side: make('span', 'time', when(c.t)), dot: c.unread, press: () => go('chat', { number: c.number }), key: 'chat ' + c.number })) : empty(say('no_chats')),
  ],
});

views.write_to = s => {
  const number = written('to'), open = to => go('chat', { number: to });
  const others = s.people.filter(p => !s.contacts.some(c => same(c, p)));
  const line = p => row({ title: nameOf(p), sub: phone(p.number), press: () => open(p.number), key: 'to ' + p.number });
  return {
    title: say('write_to'),
    body: [
      field('to', { label: say('number'), hint: say('number_hint'), max: 12, digits: true, enter: () => number && open(number) }),
      number && buttons(press(say('use_number', phone(number)), () => open(number), { main: true, key: 'use' })),
      s.contacts.length ? [part(say('contacts')), ...s.contacts.map(line)] : [],
      others.length ? [part(say(others.every(p => p.near) ? 'near' : 'playing')), ...others.map(line)] : [],
    ].flat(),
  };
};

function bubble(s, m, before) {
  const pause = !before || m.t - before.t > 600, side = m.mine ? 'mine' : 'theirs';
  const said = m.k === 'place' ? make('div', `said ${side} card`, make('span', '', say('a_place')), !m.mine && press(say('on_map'), () => quietly('mark', { number: here().about.number, i: m.i }), { key: 'map ' + m.i }))
    : m.k === 'card' ? make('div', `said ${side} card`, make('small', '', say(m.mine ? 'my_number' : 'gives_number')), make('strong', '', m.name ?? ''), make('span', '', phone(m.mine ? s.number : here().about.number)),
      !m.mine && (inBook(s, here().about.number) ? make('small', '', say('in_contacts')) : press(say('add_them'), () => order('keep', { number: here().about.number, name: m.name ?? phone(here().about.number) }), { key: 'add ' + m.i })))
    : make('p', `said ${side}`, m.x);
  return [pause && make('p', 'pause', when(m.t)), said];
}

views.chat = (s, about) => {
  const chat = s.chat?.number === about.number ? s.chat : null, who = inBook(s, about.number) ?? s.people.find(p => same(p, about)) ?? { number: about.number };
  const send = text => { if (text && !app.waiting) { order('send', { to: about.number, text }); write('text', ''); } };
  const text = field('text', { hint: say('text_hint'), max: s.longest, enter: () => send(written('text')) });
  text.querySelector('input').dataset.first = '';
  return {
    title: nameOf(who), atEnd: true,
    action: press('\u22ee', () => go('about', about), { key: 'about' }),
    body: chat ? chat.list.length ? chat.list.flatMap((m, i) => bubble(s, m, chat.list[i - 1])) : [empty(say('no_words'))] : [],
    foot: [
      !written('text') && make('div', 'quick', ...[1, 2, 3, 4].map(i => press(say('quick' + i), () => send(say('quick' + i)), { key: 'quick' + i })), s.places && press(say('place'), () => order('place', { to: about.number }), { key: 'place' })),
      make('div', 'write', text, written('text') ? press(say('send'), () => send(written('text')), { main: true, key: 'send' }) : null),
    ],
  };
};

views.about = (s, about) => {
  const v = views.contact(s, about);
  v.body.push(buttons(press(say('clear'), () => order('clear', { number: about.number }), { sure: say('clear_sure'), key: 'clear' })));
  return v;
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
  if (m.key === 'removed' && here().view === 'contact') trail.pop();
  if (m.key === 'cleared') { trail = trail.slice(0, 1); moved(); }
};
