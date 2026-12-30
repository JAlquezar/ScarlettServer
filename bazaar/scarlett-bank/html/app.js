// Scarlett Bank (Apache-2.0). The page writes the cheque. The server looks at who signs it, whether there is enough, and pays it.
'use strict';

const amount = text => Number(text) || 0;
let cheque = null;  // { to, name, mark, paid }: the mark is of this cheque, so the same one is never paid twice

const signed = n => (n < 0 ? '\u2212' : '+') + dollars(Math.abs(n));
const nameOf = m => m.k === 'in' ? say('cash_in') : m.k === 'out' ? say('cash_out') : m.n ?? m.w;

views.home = s => ({
  title: say('bank'),
  body: [
    big(dollars(s.bank), 10.5),
    note(say('cash', dollars(s.cash))),
    buttons(
      press(say('send'), () => go('who'), { main: true, off: s.bank < 1 }),
      s.deposit && press(say('deposit'), () => go('deposit'), { off: s.cash < 1 }),
    ),
    part(say('movements')),
    s.moves.length ? s.moves.map((m, i) => row({
      title: nameOf(m), sub: [m.n && m.w, when(m.t)].filter(Boolean).join(', '),
      side: make('b', m.k ? '' : m.a < 0 ? 'less' : 'more', m.k ? dollars(m.a) : signed(m.a)), key: 'move ' + i,
    })) : empty(say('no_movements')),
  ],
});

const write_to = (to, name) => { cheque = { to, name, mark: newMark(), paid: false }; forget('amount', 'why'); go('cheque'); };

views.who = s => {
  const number = written('number').replace(/\D/g, '');
  const groups = [['near', p => p.near && !p.mine], ['contacts', p => p.mine], ['others', p => !p.near && !p.mine]];
  const known = n => s.people.find(p => p.number === n);
  return {
    title: say('to'),
    body: [
      field('number', { label: say('number'), hint: say('number_hint'), max: 12, digits: true, enter: () => number && write_to(number, known(number)?.name ?? phone(number)) }),
      number && buttons(press(say('use_number', known(number)?.name ?? phone(number)), () => write_to(number, known(number)?.name ?? phone(number)), { main: true, key: 'use' })),
      groups.map(([title, belongs]) => {
        const some = s.people.filter(belongs);
        return some.length ? [part(say(title)), ...some.map(p => row({ title: p.name, sub: p.here ? phone(p.number) : say('away'), press: () => write_to(p.number, p.name), off: !p.here, key: 'to ' + p.number }))] : [];
      }).flat(),
      !s.people.length && !number && empty(say('nobody')),
    ],
  };
};

views.cheque = s => {
  const n = amount(written('amount')), left = s.bank - n;
  const wrong = n > s.most ? say('too_much', dollars(s.most)) : left < 0 ? say('short', dollars(-left)) : n && n < s.least ? say('too_little', dollars(s.least)) : '';
  const pay = () => { if (n && !wrong && !cheque.paid && !app.waiting) order('send', { to: cheque.to, amount: n, why: written('why') }, cheque.mark); };
  const paper = make('div', cheque.paid ? 'cheque paid' : 'cheque',
    make('p', 'payee', make('small', '', say('pay')), make('strong', '', cheque.name)),
    make('p', 'sum', make('span', '', '$'), field('amount', { hint: '0', max: 9, digits: true, enter: pay })),
    field('why', { label: say('reason'), hint: say('reason_hint'), max: 40, enter: pay }),
    cheque.paid && make('b', 'stamp', say('sent_stamp')),
  );
  for (const input of paper.querySelectorAll('input')) input.disabled = cheque.paid;
  const sum = paper.querySelector('.sum input');
  sum.dataset.first = '';
  sum.style.fontSize = paper.querySelector('.sum span').style.fontSize = `${Math.min(8, 40 / Math.max(4, sum.value.length))}vh`;
  return {
    title: say('send'),
    body: [paper, !cheque.paid && make('p', wrong ? 'note wrong' : 'note', wrong || (n ? say('left', dollars(left)) : say('write_amount')))],
    foot: [cheque.paid
      ? buttons(press(say('another'), () => { trail = trail.slice(0, 1); go('who'); }), press(say('done'), () => { trail = trail.slice(0, 1); notice(''); draw(true); }, { main: true }))
      : buttons(press(n ? say('confirm', dollars(n)) : say('send'), pay, { main: true, off: !n || Boolean(wrong), key: 'pay' }))],
  };
};

views.deposit = s => {
  const n = amount(written('cash')), wrong = n > s.cash ? say('short', dollars(n - s.cash)) : '';
  const put = () => { if (n && !wrong && !app.waiting) order('deposit', { amount: n }); };
  if (s.cash < 1) return { title: say('deposit_title'), body: [empty(say('no_cash'))] };
  return {
    title: say('deposit_title'),
    body: [
      big(dollars(s.cash), 9), note(say('in_cash')),
      field('cash', { label: say('amount'), hint: '0', max: 10, digits: true, enter: put }),
      buttons(press(say('all'), () => { write('cash', String(s.cash)); draw(); })),
      wrong && make('p', 'note wrong', wrong),
    ],
    foot: [buttons(press(n ? say('put_in', dollars(n)) : say('deposit'), put, { main: true, off: !n || Boolean(wrong), key: 'put' }))],
  };
};

// From another application it may come with whom to pay.
begin = (_, about) => {
  go('home');
  if (typeof about.to === 'string') write_to(about.to, String(about.name ?? phone(about.to)));
};
happened = m => {
  if (!m.good) return;
  if (here().view === 'cheque' && m.key === 'sent') cheque.paid = true;
  if (here().view === 'deposit' && m.key === 'deposited') { trail.pop(); forget('cash'); }
};
