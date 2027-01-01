// Scarlett Bank (Apache-2.0). The page writes an order. The server looks at who asks for it, whether there is enough, and pays it.
'use strict';

const amount = text => Number(text) || 0;
let paying = null;  // { to, name, mark, paid }: the mark is of this payment, so the same one is never done twice

const signed = n => (n < 0 ? '\u2212' : '+') + dollars(Math.abs(n));
const capital = text => text.slice(0, 1).toUpperCase() + text.slice(1);

// Why the money moved, as the resources write it: "garage: sultan". What goes before says which drawing it has, and where it was.
const FROM = { garage: 'car', race: 'flag', city: 'bag', shop: 'bag', pay: 'work', help: 'work', bill: 'work', fund: 'people', fine: 'shield', admin: 'star' };
/** A movement, told: what it was, where, and with what drawing. */
function tale(m) {
  if (m.k) return { title: say(m.k === 'in' ? 'cash_in' : 'cash_out'), icon: m.k === 'in' ? 'deposit' : 'withdraw' };
  if (m.n) return { title: m.n, where: m.w, face: m.n };
  const [, from, what] = /^([a-z]+)(?:: *(.*))?$/.exec(m.w ?? '') ?? [];
  if (!Object.hasOwn(FROM, from ?? '')) return { title: capital(m.w || say('movement')), icon: 'cash' };
  const sold = from === 'garage' && /^sold (.+)/.exec(what ?? '');
  return { title: sold ? say('sold', capital(sold[1])) : what ? capital(what) : say('from_' + from), where: what && say('from_' + from), icon: FROM[from] };
}
const sideOf = m => m.k ? dollars(m.a) : make('b', m.a < 0 ? '' : 'good', signed(m.a));
const total = moves => moves.reduce((sum, m) => sum + (m.k ? 0 : m.a), 0);

views.home = s => {
  const days = Object.entries(Object.groupBy(s.moves.map((m, i) => ({ m, i })), ({ m }) => dayOf(m.t)));
  const today = total(s.moves.filter(m => daysAgo(m.t) <= 0));
  // What there was in the bank after each movement. The old ones do not have it.
  const known = s.moves.filter(m => Number.isFinite(m.b)).map(m => m.b).reverse();
  return {
    title: say(s.machine ? 'machine' : 'bank'),
    action: s.machine && press(say('leave'), () => tell('close'), { icon: 'cross', bare: true }),
    body: [
      big(dollars(s.bank), 9.4),
      known.length > 1 && chart([...known, s.bank], { tall: 7, steps: true }),
      stats([say('in_cash'), dollars(s.cash)], s.moves.length && [say('today'), today ? signed(today) : dollars(0)]),
      s.machine ? buttons(
        press(say('take'), () => go('withdraw'), { main: true, off: s.bank < 1, icon: 'withdraw' }),
        press(say('put'), () => go('deposit'), { off: s.cash < 1, icon: 'deposit' }),
      ) : buttons(
        press(say('send'), () => go('who'), { main: true, off: s.bank < 1, icon: 'send' }),
        s.deposit && press(say('deposit'), () => go('deposit'), { off: s.cash < 1, icon: 'deposit' }),
      ),
      days.length ? days.map(([day, moves]) => [
        part(day, total(moves.map(({ m }) => m)) ? signed(total(moves.map(({ m }) => m))) : ''),
        ...moves.map(({ m, i }) => {
          const { title, where, face: who, icon } = tale(m);
          return row({ title, sub: [where, hourOf(m.t)].filter(Boolean).join(', '), face: who, icon, side: sideOf(m), key: `move ${m.t} ${s.moves.length - i}`, press: () => go('move', { m }) });
        }),
      ]).flat() : empty(say('no_movements'), 'cash'),
    ],
  };
};

/** The paper of a movement: how much, with whom, why, when, and what there was after it. */
const receipt = (sum, ...lines) => make('div', 'receipt', big(sum, Math.min(7.6, 54 / sum.length)), ...lines.filter(([, value]) => value).map(([what, value]) => make('p', '', make('span', '', what), make('strong', '', value))));
const longDate = t => new Intl.DateTimeFormat(lang(), { day: 'numeric', month: 'short', hour: '2-digit', minute: '2-digit' }).format(new Date(t * 1000));

views.move = (s, { m }) => {
  const { title, where } = tale(m), again = m.n && s.people.find(p => p.name === m.n && p.here);
  return {
    title: say(m.k ? 'movement' : m.a < 0 ? 'paid' : 'received'),
    body: [receipt(m.k ? dollars(m.a) : signed(m.a), [m.n ? say(m.a < 0 ? 'to_whom' : 'from_whom') : say('reason'), title], [m.n ? say('reason') : say('where'), where], [say('date'), longDate(m.t)], [say('after'), Number.isFinite(m.b) && dollars(m.b)])],
    foot: again && [buttons(press(say('send_to', m.n), () => pay_to(again.number, m.n), { main: true, icon: 'send', off: s.bank < 1 }))],
  };
};

const pay_to = (to, name) => { paying = { to, name, mark: newMark(), paid: false }; forget('amount', 'why'); go('pay'); };

views.who = s => {
  const number = written('number').replace(/\D/g, '');
  const groups = [['near', p => p.near && !p.mine], ['contacts', p => p.mine], ['others', p => !p.near && !p.mine]];
  const known = n => s.people.find(p => p.number === n);
  const some = groups.map(([title, belongs]) => [title, s.people.filter(belongs)]).filter(([, people]) => people.length);
  // The last ones that were paid, to do it again with one key.
  const last = [...new Set(s.moves.filter(m => m.n && m.a < 0).map(m => m.n))].map(name => s.people.find(p => p.name === name && p.here)).filter(Boolean).slice(0, 6);
  const line = p => row({ title: p.name, sub: p.here ? phone(p.number) : say('away'), face: p.name, here: p.here, press: () => pay_to(p.number, p.name), off: !p.here, key: 'to ' + p.number });
  const by_number = () => pay_to(number, known(number)?.name ?? phone(number));
  return {
    title: say('to'),
    body: [
      last.length > 0 && !number && strip(last.map(p => ({ name: p.name, key: 'last ' + p.number, press: () => pay_to(p.number, p.name) }))),
      field('number', { label: say('number'), hint: say('number_hint'), max: 12, digits: true, enter: () => number && by_number() }),
      number && buttons(press(say('use_number', known(number)?.name ?? phone(number)), by_number, { main: true, key: 'use', icon: 'send' })),
      some.map(([title, people]) => [part(say(title)), ...people.map(line)]).flat(),
      !s.people.length && !number && empty(say('nobody'), 'people'),
    ],
  };
};

/** The amounts that are used the most, to pay without writing anything. */
const quick = (key, most) => {
  const add = n => () => { write(key, String(Math.min(most, amount(written(key)) + n))); draw(); };
  const some = [100, 1000, 10000].filter(n => n <= most);
  return some.length ? make('div', 'quick', ...some.map(n => press('+' + new Intl.NumberFormat(lang(), { useGrouping: 'always' }).format(n), add(n), { key: `${key} ${n}` })), written(key) && press(say('erase'), () => { write(key, ''); draw(); }, { key: key + ' none', icon: 'erase', bare: true })) : null;
};
const sum = (key, first) => {
  const box = field(key, { hint: '0', max: 9, digits: true, name: 'sum', first }), text = box.querySelector('input');
  box.prepend(make('i', '', '$'));
  box.style.setProperty('--size', `${Math.min(8.4, 46 / Math.max(4, text.value.length + 1))}vh`);
  text.style.width = `${Math.max(1, text.value.length) + .15}ch`;
  return box;
};
/** What is left of what there was, seen. */
const rest = (left, all) => {
  const bar = make('div', 'rest' + (left < 0 ? ' none' : ''), make('i'));
  bar.style.setProperty('--left', `${all > 0 ? Math.max(0, Math.min(100, left / all * 100)) : 0}%`);
  return bar;
};

views.pay = s => {
  const n = amount(written('amount')), left = s.bank - n;
  const wrong = n > s.most ? say('too_much', dollars(s.most)) : left < 0 ? say('short', dollars(-left)) : n && n < s.least ? say('too_little', dollars(s.least)) : '';
  const pay = () => { if (n && !wrong && !paying.paid) order('send', { to: paying.to, amount: n, why: written('why') }, paying.mark); };
  const home = () => { trail = trail.slice(0, 1); notice(''); };
  if (paying.paid) return {
    title: say('sent_stamp'),
    body: [receipt('\u2212' + dollars(n), [say('to_whom'), paying.name], [say('reason'), written('why')], [say('date'), longDate(Date.now() / 1000)], [say('after'), dollars(s.bank)])],
    foot: [buttons(press(say('done'), () => { home(); draw(true); }, { main: true, first: true }), press(say('another'), () => { home(); go('who'); }))],
  };
  return {
    title: say('send'),
    body: [
      make('div', 'payee', face(paying.name), make('span', '', make('small', '', say('to_whom')), make('strong', '', paying.name))),
      sum('amount', true),
      rest(left, s.bank),
      make('p', wrong ? 'note wrong' : 'note', wrong || (n ? say('left', dollars(left)) : say('write_amount'))),
      quick('amount', Math.min(s.bank, s.most)),
      field('why', { label: say('reason'), hint: say('reason_hint'), max: 40 }),
    ],
    foot: [buttons(press(n ? say('confirm', dollars(n)) : say('send'), pay, { main: true, off: !n || Boolean(wrong), key: 'pay', icon: 'send' }))],
  };
};

views.deposit = s => {
  const n = amount(written('cash')), wrong = n > s.cash ? say('short', dollars(n - s.cash)) : '';
  const put = () => { if (n && !wrong) order('deposit', { amount: n }); };
  if (s.cash < 1) return { title: say('deposit_title'), body: [empty(say('no_cash'), 'cash')] };
  return {
    title: say('deposit_title'),
    body: [
      sum('cash', true),
      rest(s.cash - n, s.cash),
      make('p', wrong ? 'note wrong' : 'note', wrong || (n ? say('carry', dollars(s.cash - n)) : say('cash', dollars(s.cash)))),
      quick('cash', s.cash),
      buttons(press(say('all'), () => { write('cash', String(s.cash)); draw(); })),
    ],
    foot: [buttons(press(n ? say('put_in', dollars(n)) : say('deposit'), put, { main: true, off: !n || Boolean(wrong), key: 'put', icon: 'deposit' }))],
  };
};

views.withdraw = s => {
  const n = amount(written('out')), wrong = n > s.bank ? say('short', dollars(n - s.bank)) : '';
  const take = () => { if (n && !wrong) order('withdraw', { amount: n }); };
  if (s.bank < 1) return { title: say('take_title'), body: [empty(say('no_bank'), 'cash')] };
  return {
    title: say('take_title'),
    body: [
      sum('out', true),
      rest(s.bank - n, s.bank),
      make('p', wrong ? 'note wrong' : 'note', wrong || say('left', dollars(s.bank - n))),
      quick('out', s.bank),
    ],
    foot: [buttons(press(n ? say('take_out', dollars(n)) : say('take'), take, { main: true, off: !n || Boolean(wrong), key: 'take', icon: 'withdraw' }))],
  };
};

// From another application it may come with whom to pay.
begin = (_, about) => {
  go('home');
  if (typeof about.to === 'string') pay_to(about.to, String(about.name ?? phone(about.to)));
};
happened = m => {
  if (!m.good) return;
  if (here().view === 'pay' && m.key === 'sent') { paying.paid = true; here().on = undefined; notice(''); }
  if (here().view === 'deposit' && m.key === 'deposited') { trail.pop(); forget('cash'); }
  if (here().view === 'withdraw' && m.key === 'withdrawn') { trail.pop(); forget('out'); }
};
