// Scarlett Groups (Apache-2.0). Only for a browser: it is not in fxmanifest.lua, so the players never receive it.
//   ?view=talk, member or invite   ?alone=1   ?invited=1   ?led=1 another one leads   ?none=1 nobody else   ?long=1 long names and a full group   ?lang=es or pt   ?phone=1
'use strict';
{
  const ask = new URLSearchParams(location.search), lang = ['es', 'pt'].includes(ask.get('lang')) ? ask.get('lang') : 'en', es = lang === 'es', alone = ask.has('alone'), long = ask.has('long'), now = Math.floor(Date.now() / 1000);
  const t = (en, spanish) => es ? spanish : en;
  const state = {
    me: 1, leader: ask.has('led') ? 2 : 1, most: 6, safe: true, invitation: ask.has('invited') ? (long ? 'Maximiliano Fernández de Córdoba y Alba' : 'Ana Ruiz') : undefined,
    members: alone ? [] : [
      { player: 1, name: 'Jorge', x: 0, y: 0, here: true }, { player: 2, name: long ? 'Maximiliano Fernández de Córdoba y Alba' : 'Ana Ruiz', x: 140, y: 190, here: true, number: '5550177' }, { player: 3, name: 'Bea', x: -2400, y: 900, here: true },
      { player: 4, name: 'Carl', x: 4, y: -6, here: true }, ...(long ? [{ player: 5, name: 'Dani', x: 6, y: -7, here: true }, { player: 6, name: 'Eva', x: 0, y: 0, here: false }] : []),
    ],
    people: ask.has('none') ? [] : [{ player: 7, name: 'Leo Marín', near: true }, { player: 8, name: 'Nico', waiting: true }, { player: 9, name: 'Olga', taken: true }, { player: 10, name: 'Pau' }],
    talk: alone || ask.has('none') ? [] : [
      { by: 2, name: 'Ana Ruiz', x: t('Where do we meet?', '¿Dónde quedamos?'), t: now - 900 }, { by: 1, name: 'Jorge', x: t('At the port, by the cranes', 'En el puerto, por las grúas'), t: now },
      { by: 3, name: 'Bea', x: t('I am far. Go without me <b>!</b>', 'Estoy lejos. Id sin mí <b>!</b>'), t: now }, { by: 3, name: 'Bea', x: t('I will be there in ten minutes', 'Llego en diez minutos'), t: now },
    ],
  };
  tell = async (name, { order, about = {} } = {}) => {
    if (name === 'order') setTimeout(() => {
      if (order === 'say') state.talk.push({ by: 1, name: 'Jorge', x: about.text, t: now });
      told.state({ state: structuredClone(state) });
    }, 40);
    return true;
  };
  preview(lang, w => {
    const place = ask.has('phone') ? { right: 5.1, bottom: 5.1, width: 34.28, height: 70.2, round: 3.4 } : { right: 4, bottom: 4, width: 34, height: 57.24, round: 0 };
    told.open({ app: 'group', language: lang, words: w, place });
    told.state({ state: structuredClone(state) });
    if (ask.has('view')) go(ask.get('view'), { player: Number(ask.get('who') ?? 2) });
  });
}
