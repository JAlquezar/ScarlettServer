// Scarlett Bank (Apache-2.0). Only for a browser: it is not in fxmanifest.lua, so the players never receive it.
//   ?view=who, pay, short, paid, deposit or move, with ?n=2   ?none=1 nothing yet   ?old=1 without the balances   ?long=1 long names and a lot of money   ?lang=es or pt   ?phone=1 the one of the screen   ?machine=1 a cash machine, with ?view=withdraw
'use strict';
{
  const ask = new URLSearchParams(location.search), lang = ['es', 'pt'].includes(ask.get('lang')) ? ask.get('lang') : 'en', es = lang === 'es', now = Date.now() / 1000;
  const long = ask.has('long'), none = ask.has('none');
  const state = {
    cash: none ? 0 : 5000, bank: none ? 0 : long ? 1284350900 : 15000, number: '5550142', least: 1, most: 1000000, deposit: true,
    moves: none ? [] : ask.has('old') ? [{ t: now - 300, a: -250, n: 'Ana Ruiz', w: '' }] : [
      { t: now - 300, a: -250, n: long ? 'Maximiliano Fernández de Córdoba y Alba' : 'Ana Ruiz', w: long ? 'La cena de anoche en el puerto, con todos' : es ? 'La cena' : 'Dinner' }, { t: now - 4000, a: 1200, n: 'Leo Marín', w: '' },
      { t: now - 90000, a: -12000, w: 'garage: sultan' }, { t: now - 95000, a: 3000, k: 'in' }, { t: now - 170000, a: 900, w: 'pay: police' }, { t: now - 172000, a: -120, w: 'fine: speeding' },
      { t: now - 260000, a: 9000, w: 'garage: sold elegy' }, { t: now - 265000, a: -340, w: 'city: clothes' }, { t: now - 400000, a: 500, w: 'race: puerto' }, { t: now - 401000, a: -600, n: 'Bea', w: '' }, { t: now - 402000, a: 2500, w: 'The rent of the flat' },
    ],
    people: none ? [] : [{ number: '5550177', name: 'Bea', mine: true, here: true }, { number: '5550133', name: 'Carl', mine: true, here: false }, { number: '3050199', name: 'Ana Ruiz', near: true, here: true }, { number: '7865550', name: 'Leo Marín', here: true }],
  };
  let after = state.bank;
  for (const m of state.moves) { if (!ask.has('old')) m.b = after; after -= m.a; }
  tell = async (name, { order, about } = {}) => {
    if (order === 'send') setTimeout(() => { state.bank -= about.amount; state.moves.unshift({ t: now, a: -about.amount, n: 'Ana Ruiz', w: about.why, b: state.bank }); told.notice({ key: 'sent', good: true, text: say('sent', dollars(about.amount), 'Ana Ruiz') }); told.state({ state: structuredClone(state) }); }, 60);
    if (order === 'deposit') setTimeout(() => { state.bank += about.amount; state.cash -= about.amount; told.notice({ key: 'deposited', good: true, text: say('deposited', dollars(about.amount)) }); told.state({ state: structuredClone(state) }); }, 60);
    if (order === 'withdraw') setTimeout(() => { state.bank -= about.amount; state.cash += about.amount; told.notice({ key: 'withdrawn', good: true, text: say('withdrawn', dollars(about.amount)) }); told.state({ state: structuredClone(state) }); }, 60);
    return true;
  };
  state.machine = ask.has('machine');
  preview(lang, w => {
    const place = state.machine ? { width: 78, height: 62 } : ask.has('phone') ? { right: 5.1, bottom: 5.1, width: 34.28, height: 70.2, round: 3.4 } : { right: 4, bottom: 4, width: 34, height: 57.24, round: 0 };
    told.open({ ...(state.machine ? { keys: undefined, alone: true } : {}), app: 'bank', language: lang, words: w, place, about: ['pay', 'paid', 'short'].includes(ask.get('view')) ? { to: '3050199', name: long ? 'Maximiliano Fernández de Córdoba y Alba' : 'Ana Ruiz' } : {} });
    told.state({ state: structuredClone(state) });
    const type = (key, value) => { write(key, value); draw(); };
    if (ask.get('view') === 'who') go('who');
    if (ask.get('view') === 'move') go('move', { m: state.moves[Number(ask.get('n') ?? 0)] });
    if (ask.get('view') === 'pay') { type('amount', long ? '999999' : '250'); type('why', es ? 'La cena' : 'Dinner'); }
    if (ask.get('view') === 'short') type('amount', '40000');
    if (ask.get('view') === 'paid') { type('amount', '250'); type('why', es ? 'La cena' : 'Dinner'); setTimeout(() => document.querySelector('#foot .main').click(), 50); }
    if (ask.get('view') === 'withdraw') { go('withdraw'); type('out', '3000'); }
    if (ask.get('view') === 'deposit') { go('deposit'); type('cash', '3000'); }
  });
}
