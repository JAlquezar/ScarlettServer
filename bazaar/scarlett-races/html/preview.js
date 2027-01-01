// Scarlett Races (Apache-2.0). Only for a browser: it is not in fxmanifest.lua, so the players never receive it.
//   ?view=track, race or record   ?race=open or running, with ?out=1 or ?won=1, and ?two=1 another one   ?recording=1   ?none=1 no tracks   ?player=1 who may not record   ?long=1   ?lang=es or pt   ?phone=1   ?sprint=open or running, with ?out=1
'use strict';
{
  const ask = new URLSearchParams(location.search), lang = ['es', 'pt'].includes(ask.get('lang')) ? ask.get('lang') : 'en', es = lang === 'es', none = ask.has('none'), running = ask.get('race') === 'running';
  const round = (n, x, y, wave) => Array.from({ length: n }, (_, i) => { const a = i / n * 2 * Math.PI, r = 1 + wave * Math.sin(3 * a + 1); return [Math.round(Math.cos(a) * x * r), Math.round(Math.sin(a) * y * r)]; });
  const names = ask.has('long') ? ['circuito-del-puerto-viejo', 'x_1', ...Array.from({ length: 12 }, (_, i) => 'track-' + i)] : ['port', 'dam-2', 'airport'];
  const list = none ? [] : names.map((name, i) => ({ name, points: 32 + i, km: 3.4 + i * 1.3, loop: i % 3 !== 1, kind: ['road', 'water', 'air'][i % 3], author: 'Ana', record: i === 2 ? undefined : { name: i ? 'Bea' : 'Ana Ruiz', time: i ? '2:04.870' : '1:23.456' }, shape: i % 3 === 1 ? round(30, 300, 500, .3).slice(0, 19) : round(30, 500 - i * 100, 260 + i * 90, .28) }));
  const racers = ['Jorge', ask.has('long') ? 'Maximiliano Fernández de Córdoba y Alba' : 'Ana Ruiz', 'Bea', 'Carl'].map((name, i) => ({ player: i + 1, name, passed: 40 - i * 7, place: running && i === (ask.has('won') ? 0 : 1) ? 1 : undefined, time: running && i === (ask.has('won') ? 0 : 1) ? '4:12.034' : undefined, at: list[0]?.shape[(4 + i * 5) % 30] ?? [0, 0] }));
  const state = {
    me: 1, may: !ask.has('player'), laps: 10, wait: 30, fewest: 4, tracks: list, sprints: true, dashWait: 20,
    sprint: ask.has('sprint') ? { by: 'Ana Ruiz', km: 3.24, open: ask.get('sprint') !== 'running', starts: 12, mine: !ask.has('out') || undefined, racers: racers.slice(ask.has('out') ? 1 : 0, 3).map((r, i) => ({ player: r.player, name: r.name, left: 1240 + i * 310 })) } : undefined,
    races: ask.has('race') ? [{ id: 1, track: names[0], laps: 3, by: 'Ana Ruiz', open: !running, starts: 12, racers: 4, mine: !ask.has('out') || undefined }, ...(ask.has('two') ? [{ id: 2, track: names[1], laps: 1, by: 'Carl', open: true, starts: 21, racers: 2 }] : [])] : [],
    race: ask.has('race') ? { track: names[0], laps: 3, by: 'Ana Ruiz', open: !running, starts: 12, total: 96, clock: running ? 254300 : undefined, racers: ask.has('out') ? racers.slice(1) : ask.has('won') ? racers : [racers[1], racers[0], ...racers.slice(2)] } : undefined,
    recording: ask.has('recording') ? { name: 'new-one', points: 14, km: 1.2, shape: round(30, 400, 300, .3).slice(0, 14), at: round(30, 400, 300, .3)[15] } : undefined,
    best: { track: names[0], laps: 1, list: none || ask.has('nobest') ? [] : [{ name: 'Ana Ruiz', time: '1:23.456' }, { name: 'Jorge', time: '1:25.010', gap: '+1.554', mine: true }, { name: 'Bea', time: '1:31.222', gap: '+7.766' }] },
  };
  tell = async name => { if (name === 'order') setTimeout(() => told.state({ state: structuredClone(state) }), 40); return true; };
  preview(lang, w => {
    const place = ask.has('phone') ? { right: 5.1, bottom: 5.1, width: 34.28, height: 70.2, round: 3.4 } : { right: 4, bottom: 4, width: 34, height: 57.24, round: 0 };
    told.open({ app: 'races', language: lang, words: w, place });
    told.state({ state: structuredClone(state) });
    if (ask.has('view')) go(ask.get('view'), { track: names[0] });
  });
}
