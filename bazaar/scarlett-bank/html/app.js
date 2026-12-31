// Scarlett Bank (Apache-2.0). The page writes an order. The server looks at who asks for it, whether there is enough, and pays it.
'use strict';

const amount = text => Number(text) || 0;
let paying = null;  // { to, name, mark, paid }: the mark is of this payment, so the same one is never done twice

const signed = n => (n < 0 ? '\u2212' : '+') + dollars(Math.abs(n));
const nameOf = m => m.k === 'in' ? say('cash_in') : m.k === 'out' ? say('cash_out') : m.n ?? m.w;

views.home = s => ({
  title: say('bank'),
  body: [
    big(dollars(s.bank), 9.4),
    note(say('cash', dollars(s.cash))),
    buttons(
      press(say('send'), () => go('who'), { main: true, off: s.bank < 1 }),
      s.deposit && press(say('deposit'), () => go('deposit'), { off: s.cash < 1 }),
    ),
    part(say('movements')),
    s.moves.length ? s.moves.map((m, i) => row({
      title: nameOf(m), sub: [m.n && m.w, when(m.t)].filter(Boolean).join(', '), face: m.n,
      side: make('b', m.k ? '' : m.a < 0 ? 'less' : 'more', m.k ? dollars(m.a) : signed(m.a)), key: 'move ' + i,
    })) : empty(say('no_movements')),
  ],
});

const pay_to = (to, name) => { paying = { to, name, mark: newMark(), paid: false }; forget('amount', 'why'); go('pay'); };

views.who = s => {
  const number = written('number').replace(/\D/g, '');
  const groups = [['near', p => p.near && !p.mine], ['contacts', p => p.mine], ['others', p => !p.near && !p.mine]];
  const known = n => s.people.find(p => p.number === n);
  const some = groups.map(([title, belongs]) => [title, s.people.filter(belongs)]).filter(([, people]) => people.length);
  const line = p => row({ title: p.name, sub: p.here ? phone(p.number) : say('away'), face: p.name, press: () => pay_to(p.number, p.name), off: !p.here, key: 'to ' + p.number });
  const by_number = () => pay_to(number, known(number)?.name ?? phone(number));
  return {
    title: say('to'),
    body: [
      field('number', { label: say('number'), hint: say('number_hint'), max: 12, digits: true, enter: () => number && by_number() }),
      number && buttons(press(say('use_number', known(number)?.name ?? phone(number)), by_number, { main: true, key: 'use' })),
      some.map(([title, people]) => [part(say(title)), ...people.map(line)]).flat(),
      !s.people.length && !number && empty(say('nobody')),
    ],
  };
};

/** The amounts that are used the most, to pay without writing anything. */
const quick = (key, most) => {
  const add = n => () => { write(key, String(Math.min(most, amount(written(key)) + n))); draw(); };
  const some = [100, 1000, 10000].filter(n => n <= most);
  return some.length ? make('div', 'quick', ...some.map(n => press('+' + new Intl.NumberFormat(lang(), { useGrouping: 'always' }).format(n), add(n), { key: `${key} ${n}` })), written(key) && press('\u232b', () => { write(key, ''); draw(); }, { key: key + ' none' })) : null;
};
const sum = (key, first) => {
  const box = field(key, { hint: '0', max: 9, digits: true, name: 'sum', first }), text = box.querySelector('input');
  box.prepend(make('i', '', '$'));
  box.style.setProperty('--size', `${Math.min(8.4, 46 / Math.max(4, text.value.length + 1))}vh`);
  text.style.width = `${Math.max(1, text.value.length) + .15}ch`;
  return box;
};

views.pay = s => {
  const n = amount(written('amount')), left = s.bank - n;
  const wrong = n > s.most ? say('too_much', dollars(s.most)) : left < 0 ? say('short', dollars(-left)) : n && n < s.least ? say('too_little', dollars(s.least)) : '';
  const pay = () => { if (n && !wrong && !paying.paid) order('send', { to: paying.to, amount: n, why: written('why') }, paying.mark); };
  const home = () => { trail = trail.slice(0, 1); notice(''); };
  if (paying.paid) return {
    title: say('sent_stamp'),
    body: [make('div', 'done', make('i', 'tick'), big('\u2212' + dollars(n)), make('strong', '', paying.name), written('why') && note(written('why')))],
    foot: [buttons(press(say('done'), () => { home(); draw(true); }, { main: true, first: true }), press(say('another'), () => { home(); go('who'); }))],
  };
  return {
    title: say('send'),
    body: [
      make('div', 'payee', face(paying.name), make('strong', '', paying.name)),
      sum('amount', true),
      make('p', wrong ? 'note wrong' : 'note', wrong || (n ? say('left', dollars(left)) : say('write_amount'))),
      quick('amount', Math.min(s.bank, s.most)),
      field('why', { label: say('reason'), hint: say('reason_hint'), max: 40 }),
    ],
    foot: [buttons(press(n ? say('confirm', dollars(n)) : say('send'), pay, { main: true, off: !n || Boolean(wrong), key: 'pay' }))],
  };
};

views.deposit = s => {
  const n = amount(written('cash')), wrong = n > s.cash ? say('short', dollars(n - s.cash)) : '';
  const put = () => { if (n && !wrong) order('deposit', { amount: n }); };
  if (s.cash < 1) return { title: say('deposit_title'), body: [empty(say('no_cash'))] };
  return {
    title: say('deposit_title'),
    body: [
      sum('cash', true),
      make('p', wrong ? 'note wrong' : 'note', wrong || say('cash', dollars(s.cash))),
      quick('cash', s.cash),
      buttons(press(say('all'), () => { write('cash', String(s.cash)); draw(); })),
    ],
    foot: [buttons(press(n ? say('put_in', dollars(n)) : say('deposit'), put, { main: true, off: !n || Boolean(wrong), key: 'put' }))],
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
};
