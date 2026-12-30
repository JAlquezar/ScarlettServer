// Scarlett Races (Apache-2.0). Each track is known by its shape, that is drawn from its points. The buttons are the orders of /race.
'use strict';

let tracks = [], laps = 1;
const km = n => new Intl.NumberFormat(lang(), { minimumFractionDigits: 1, maximumFractionDigits: 1 }).format(n);
const trackOf = name => tracks.find(t => t.name === name);
const draws = (tag, about) => { const e = document.createElementNS('http://www.w3.org/2000/svg', tag); for (const [k, v] of Object.entries(about)) e.setAttribute(k, v); return e; };

/** The way seen from above, with the north up: a road with its line, where it starts, and who is on it. */
function wayOf(shape, { loop = false, wide = false, racers = [], me = 0, at: here = null } = {}) {
  const all = [...shape, ...(here ? [here] : [])], W = wide ? 300 : 60, H = wide ? 170 : 60, edge = wide ? 22 : 8;
  const xs = all.map(p => p[0]), ys = all.map(p => p[1]), x0 = Math.min(...xs), y1 = Math.max(...ys), w = Math.max(...xs) - x0, h = y1 - Math.min(...ys);
  const scale = Math.min((W - 2 * edge) / Math.max(w, 1), (H - 2 * edge) / Math.max(h, 1));
  const put = p => [(W - w * scale) / 2 + (p[0] - x0) * scale, (H - h * scale) / 2 + (y1 - p[1]) * scale].map(n => n.toFixed(1));
  const svg = draws('svg', { viewBox: `0 0 ${W} ${H}`, class: wide ? 'way wide' : 'way', 'aria-hidden': 'true' });
  const line = shape.length > 1 ? 'M' + shape.map(p => put(p).join(' ')).join('L') + (loop ? 'Z' : '') : '';
  if (line) svg.append(draws('path', { d: line, class: 'road' }), draws('path', { d: line, class: 'line' }));
  if (here) { const [x, y] = put(here), [a, b] = put(shape[shape.length - 1]); svg.append(draws('path', { d: `M${a} ${b}L${x} ${y}`, class: 'coming' })); }
  const [sx, sy] = put(shape[0]);
  svg.append(draws('circle', { cx: sx, cy: sy, r: wide ? 6 : 4, class: 'start' }));
  if (here) { const [x, y] = put(here); svg.append(draws('circle', { cx: x, cy: y, r: 6, class: 'racer me' })); }
  for (const r of [...racers].reverse()) {
    const [x, y] = put(r.at);
    if (x < 0 || y < 0 || x > W || y > H) continue;  // who has not come to the start yet
    svg.append(draws('circle', { cx: x, cy: y, r: r.player === me ? 7 : 5.5, class: r.player === me ? 'racer me' : 'racer' }));
  }
  return svg;
}

function stepper(most) {
  const by = n => () => { laps = Math.min(most, Math.max(1, laps + n)); moved(); draw(); };
  const less = press('\u2212', by(-1), { off: laps <= 1, key: 'less' }), more = press('+', by(1), { off: laps >= most, key: 'more' });
  less.setAttribute('aria-label', say('less'));
  more.setAttribute('aria-label', say('more'));
  return make('div', 'stepper', make('span', '', say('lap')), less, make('b', 'big', String(laps)), more);
}

const banner = s => s.race && make('div', 'banner',
  make('p', '', s.race.open ? say('opens', s.race.by) : say('runs')),
  make('p', 'note', [s.race.track, say('laps', s.race.laps), s.race.open && say('starts_in', s.race.starts)].filter(Boolean).join('. ')),
  buttons(
    s.race.open && !s.race.racers.some(r => r.player === s.me) && press(say('join'), () => { go('race'); order('join'); }, { main: true, key: 'join' }),
    press(say('racers'), () => go('race'), { key: 'race' }),
  ));

views.home = s => ({
  title: say('app'),
  action: s.may && !s.recording ? press(say('record'), () => { forget('name'); go('record'); }, { key: 'record' }) : null,
  body: [
    s.recording && row({ title: say('recording'), sub: say('points', s.recording.points, km(s.recording.km)), side: make('i', 'light'), press: () => go('record'), key: 'recording' }),
    banner(s),
    tracks.map(t => {
      const line = row({ title: t.name, sub: `${say('points', t.points, km(t.km))}`, press: () => { laps = 1; go('track', { track: t.name }); }, key: 'track ' + t.name });
      line.prepend(wayOf(t.shape, { loop: t.loop }));
      return line;
    }),
    !tracks.length && empty(`${say('no_tracks')}. ${say(s.may ? 'may_record' : 'may_not')}`),
  ].flat(),
});

views.track = (s, about) => {
  const t = trackOf(about.track), best = s.best?.track === about.track && s.best.laps === laps ? s.best.list : null;
  if (!t) return { title: about.track, body: [] };
  return {
    title: t.name,
    body: [
      wayOf(t.shape, { loop: t.loop, wide: true }),
      make('p', 'facts', make('strong', 'big', `${km(t.km)} km`), make('span', 'note', say(t.loop ? 'circuit' : 'sprint'))),
      t.loop && stepper(s.laps),
      note(s.race ? say('busy') : say('start_help', s.wait)),
      part(say('best')),
      best?.length ? best.map((one, i) => row({ title: `${i + 1}. ${one.name}`, side: one.time })) : best && note(say('no_best')),
      s.may && buttons(press(say('delete'), () => order('delete', { track: t.name }), { sure: say('delete_sure'), key: 'delete' })),
    ],
    foot: [buttons(press(say('start'), () => order('start', { track: t.name, laps }), { main: true, off: Boolean(s.race), key: 'start' }))],
  };
};

views.race = s => {
  if (!s.race) return { title: say('app'), body: [] };
  const r = s.race, t = trackOf(r.track), me = r.racers.find(x => x.player === s.me);
  return {
    title: r.track,
    body: [
      t && wayOf(t.shape, { loop: t.loop, wide: true, racers: r.racers, me: s.me }),
      make('p', 'facts', make('strong', 'big', r.open ? `${r.starts} s` : me ? `${me.place ?? r.racers.indexOf(me) + 1} / ${r.racers.length}` : String(r.racers.length)), make('span', 'note', r.open || me ? say('laps', r.laps) : say('racers'))),
      r.racers.map((x, i) => row({ title: r.open ? x.name : `${x.place ?? i + 1}. ${x.name}`, side: r.open ? say('ready') : x.place ? say('finished') : say('racing', x.passed, r.total), key: 'racer ' + x.player })),
    ],
    foot: [me && !me.place ? buttons(press(say('leave'), () => order('leave'), { sure: say('leave_sure'), key: 'leave' })) : r.open && !me && buttons(press(say('join'), () => order('join'), { main: true, key: 'join' }))],
  };
};

views.record = s => {
  const r = s.recording;
  if (r) return {
    title: r.name,
    body: [
      wayOf(r.shape, { wide: true, at: r.at }),
      make('p', 'facts', make('strong', 'big', `${km(r.km)} km`), make('i', 'light')),
      note(r.points < s.fewest ? say('more_points', s.fewest - r.points) : say('points', r.points, km(r.km))), note(say('drive')),
    ],
    foot: [buttons(press(say('cancel'), () => order('cancel'), { sure: say('cancel_sure'), key: 'cancel' }), press(say('save'), () => order('save'), { main: true, off: r.points < s.fewest, key: 'save' }))],
  };
  const name = written('name'), good = /^[\w-]{3,24}$/.test(name), begin = () => { if (good && !app.waiting) order('record', { track: name }); };
  const box = field('name', { label: say('name'), hint: say('name_hint'), max: 24, enter: begin });
  box.querySelector('input').dataset.first = '';
  return { title: say('new_track'), body: [box, make('p', 'note under', say('name_help')), make('p', 'note under', say('in_car'))], foot: [buttons(press(say('begin'), begin, { main: true, off: !good, key: 'begin' }))] };
};

// What is on the screen is what is asked for: the tracks when the page opens and after each order, the times of the one that is seen, and what moves.
const wanted = (all = false) => ({ all, track: here()?.view === 'track' ? here().about.track : undefined, laps });
moved = () => { if (app.state) quietly('look', wanted()); };
begin = () => { tracks = []; laps = 1; go('home'); quietly('look', { all: true }); };
setInterval(() => { if (!at('app').hidden && app.state && !app.waiting && !document.hidden) quietly('look', wanted()); }, 2000);
told.state = (draws => m => {
  if (m.state.tracks) tracks = m.state.tracks;
  const view = here()?.view, gone = (view === 'race' && !m.state.race) || (view === 'track' && !trackOf(here().about.track));
  if (gone) trail = trail.slice(0, 1);
  draws(m);
})(told.state);
happened = m => {
  if (m.key === 'saved' && here().view === 'record') trail = trail.slice(0, 1);
  if (m.key === 'cancelled' && here().view === 'record') trail = trail.slice(0, 1);
  if (m.key === 'open' && here().view === 'track') { trail = trail.slice(0, 1); trail.push({ view: 'race', about: {}, scroll: 0 }); }
};
