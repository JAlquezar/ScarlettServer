// The chat of Scarlett (Apache-2.0). Only for a browser: it is not in fxmanifest.lua, so the players never receive it.
//   ?view=idle, open, orders, forms, players, wrong or more   ?style=window   ?size=small or large   ?show=always   ?lang=es or pt   ?many=1 200 lines   ?odd=1 what somebody could write to break it
'use strict';
(async () => {
  const ask = new URLSearchParams(location.search), lang = ['es', 'pt'].includes(ask.get('lang')) ? ask.get('lang') : 'en', es = lang === 'es', view = ask.get('view') ?? 'idle';
  const text = await (await fetch('../texts.lua')).text(), from = text.slice(text.indexOf(`    ${lang} = {`)), found = {};
  for (const [, key, value] of from.slice(0, from.indexOf('\n    },')).matchAll(/(\w+) = '((?:\\.|[^'])*)'/g)) found[key] = value;
  const say = (en, spanish) => es ? spanish : en, now = 1e6;
  let lines = [
    ['Leo', say('anybody for a ride?', '¿alguien se viene a dar una vuelta?')], ['Marta', say('me, one minute and I finish the race', 'yo, dame un minuto que termino la carrera')],
    ['Marcos', say('I am on the bike, see you at the bridge', 'voy en la moto, os espero en el puente')], [null, say('You won $1,200 in the race North Coast', 'Has ganado 1.200 $ en la carrera Costa Norte')],
    ['Leo', say('I bought the convertible, at last', 'he comprado el descapotable, por fin')], ['Marcos', say('haha let us see how long it lasts', 'jajaja a ver cuánto te dura entero')],
    ['Marta', say('pick me up at the garage in Ocean Beach, somebody left me without a car again', 'recogedme en el garaje de Ocean Beach, que me han dejado sin coche los de siempre')],
    ['Leo', say('on my way', 'voy para allá')], ['admin', say('The server starts again in 10 minutes', 'Reinicio en 10 minutos'), [20, 20, 90]], ['Marta', say('shall we meet at the beach?', '¿quedamos en la playa?')],
  ];
  if (ask.has('odd')) lines.push(['<img src=x onerror=alert(1)>', '<b>bold</b> <script>alert(1)</script> &amp; ^1red ^2green ^rplain ^'], ['W'.repeat(64), 'W'.repeat(180)], [null, 'one\ntwo\nthree']);
  if (ask.has('many')) lines = Array.from({ length: 200 }, (_, i) => lines[i % 10]);
  lines = lines.map(([author, words, colour], i) => ({ author, text: words, colour, at: now - (lines.length - i) * (view === 'idle' ? 1500 : 40000) }));

  const player = { name: say('player', 'jugador'), type: 'player' };
  const hints = [
    { name: '/garage', help: say('Your cars: take out, store and sell', 'Tus coches: sacar, guardar y vender') }, { name: '/god', help: say('Nothing hurts you', 'Nadie puede hacerte daño') },
    { name: '/give', help: say('Gives money or a thing to a player', 'Da dinero o un objeto a un jugador'), params: [player, { name: say('amount', 'cantidad'), type: 'number', min: 1, max: 5000 }, { name: say('reason', 'motivo'), optional: true }] },
    { name: '/group', help: say('Your group', 'Tu grupo') }, { name: '/group invite', help: say('Asks somebody in', 'Invita a alguien'), params: [player] }, { name: '/group leave', help: say('You leave it', 'Sales de él') },
    ...['shop', 'race', 'time', 'weather', 'tp', 'bring', 'players'].map(name => ({ name: '/' + name, help: '' })),
  ];
  const players = [{ id: 3, name: 'Marta', far: 12 }, { id: 4, name: 'Marcos', far: 340 }, { id: 5, name: 'Ana Ruiz' }, { id: 6, name: 'Leo', far: 27 }];
  const settings = { style: ask.get('style') ?? 'transparent', time: 15, size: ask.get('size') ?? 'normal', show: ask.get('show') ?? 'auto' };

  window.GetParentResourceName = () => 'preview';
  window.fetch = async (url, { body: data }) => {
    const name = url.split('/').pop(), { line } = JSON.parse(data);
    (window.calls ??= []).push([name, line]);
    if (name === 'send') setTimeout(() => postMessage({ type: 'line', now, line: { author: 'Leo', text: line, at: now } }), 50);
    return { json: async () => name === 'ready' ? { on: true, now, lines, hints, words: found, settings } : true };
  };
  document.body.style.background = '#6f8a86';
  addEventListener('keydown', e => { if (e.key === 'y' && !open) { e.preventDefault(); postMessage({ type: 'open', players }); } });
  await ready();
  if (view === 'idle') return;
  told.open({ players });
  const type = line => { input.value = line; input.setSelectionRange(line.length, line.length); edited(); };
  if (view === 'orders') { type('/g'); session.move(1); session.move(1); draw(); }
  if (view === 'forms') type('/group ');
  if (view === 'players') { type('/give Mar'); session.move(1); draw(); }
  if (view === 'wrong') type('/give Marta 9000');
  if (view === 'more') { log.scrollTop = 0; for (let i = 0; i < 3; i++) told.line({ now, line: { author: 'Leo', text: 'hey', at: now } }); }
})();
