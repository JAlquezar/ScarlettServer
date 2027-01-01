// Scarlett Contacts (Apache-2.0). Only for a browser: it is not in fxmanifest.lua, so the players never receive it.
//   ?view=chat, chats, write_to, contact, about, edit or contacts   ?none=1 nothing yet   ?many=1 a long book   ?long=1 long names and texts   ?lang=es or pt   ?phone=1   ?call=asks, rings or talks
'use strict';
{
  const ask = new URLSearchParams(location.search), lang = ['es', 'pt'].includes(ask.get('lang')) ? ask.get('lang') : 'en', es = lang === 'es', now = Math.floor(Date.now() / 1000), none = ask.has('none'), long = ask.has('long');
  const t = (en, spanish) => es ? spanish : en, view = ask.get('view') ?? 'chats';
  const ana = long ? 'Maximiliano Fernández de Córdoba y Alba' : 'Ana Ruiz';
  const list = [
    { i: 1, t: now - 90000, k: 'card', name: ana }, { i: 2, t: now - 5000, x: t('Are you at the port?', '¿Estás en el puerto?') }, { i: 3, t: now - 4900, mine: true, x: t('Almost. Five minutes', 'Casi. Cinco minutos') },
    { i: 4, t: now - 4880, k: 'place', d: 1240 }, { i: 5, t: now - 120, mine: true, x: t('On my way', 'Voy para allá') }, { i: 7, t: now - 115, mine: true, x: t('Is anybody with you?', '¿Hay alguien contigo?') },
    { i: 8, t: now - 90, k: 'missed' },
    { i: 6, t: now - 60, x: long ? 'Aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa <b>no</b> ' + 'texto largo '.repeat(14) : t('Bring the car, the red one', 'Trae el coche, el rojo') },
  ];
  const state = {
    number: '5550142', longest: 240, messages: true, places: true, logged: ask.has('logged'), bank: true, calls: true, call: ask.has('call') ? { number: '5550177', name: ana, mine: ask.get('call') === 'rings', talking: ask.get('call') === 'talks', seconds: 83 } : undefined, blocked: ask.has('blocked') ? ['5550177'] : [],
    contacts: none ? [] : [{ number: '5550177', name: ana, here: true }, { number: '5550133', name: 'Bea' }, { number: '7860101', name: 'Carl', here: true }, { number: '3055521', name: 'Dani', here: true }, { number: '3055522', name: 'Eva Sol', here: true }, { number: '3055523', name: 'Fran Vidal', here: true }, ...(ask.has('many') ? ['Gael', 'Gema', 'Hugo', 'Iris', 'Zoe'].map((name, i) => ({ number: '305111' + i, name, here: i % 3 === 0 })) : [])],
    people: none ? [] : [{ number: '5550177', name: 'Ana', near: true }, { number: '3050199', name: 'Leo Marín', near: true }, { number: '7865550', name: 'Nico' }],
    chats: none ? [] : [{ number: '5550177', name: ana, unread: 2, text: list[6].x, t: now - 60, here: true }, { number: '7860101', name: 'Carl', text: t('Thanks', 'Gracias'), mine: true, t: now - 7000 }, { number: '5550133', name: 'Bea', kind: 'card', mine: true, t: now - 80000 }, { number: '9540020', kind: 'place', t: now - 200000 }],
    chat: { number: '5550177', name: ana, here: true, list: none ? [] : list },
  };
  const answer = (key, ...values) => { told.notice({ key, good: true, text: say(key, ...values) }); };
  tell = async (name, { order, about = {} } = {}) => {
    if (name === 'order') setTimeout(() => {
      if (order === 'send') state.chat.list.push({ i: 99, t: now, mine: true, x: about.text });
      if (order === 'keep') answer('saved', about.name);
      if (order === 'share') answer('shared', 'Ana, Leo Marín');
      told.state({ state: structuredClone(state) });
    }, 40);
    return true;
  };
  preview(lang, w => {
    const place = ask.has('phone') ? { right: 5.1, bottom: 5.1, width: 34.28, height: 70.2, round: 3.4 } : { right: 4, bottom: 4, width: 34, height: 57.24, round: 0 };
    told.open({ app: ['contacts', 'contact', 'edit'].includes(view) ? 'contacts' : 'messages', language: lang, words: w, place });
    told.state({ state: structuredClone(state) });
    const about = { number: '5550177', name: ana };
    if (['chat', 'contact', 'about'].includes(view)) go(view, about);
    if (view === 'write_to') go(view);
    if (view === 'edit') go(view, ask.has('new') ? {} : about);
  });
}
