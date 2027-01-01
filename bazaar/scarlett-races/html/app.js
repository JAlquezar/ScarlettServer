// Scarlett Races (Apache-2.0). Each track is known by its shape, that is drawn from its points. The buttons are the orders of /race.
'use strict';

let tracks = [], laps = 1;
const km = n => new Intl.NumberFormat(lang(), { minimumFractionDigits: 1, maximumFractionDigits: 1 }).format(n);
const trackOf = name => tracks.find(t => t.name === name);
const capital = name => name.slice(0, 1).toUpperCase() + name.slice(1);

/** A curve that goes through all the points: each piece leaves in the direction that its neighbours have. */
function curve(points, loop) {
  const n = points.length, of = i => points[loop ? (i + n) % n : Math.min(n - 1, Math.max(0, i))], text = p => p.map(v => v.toFixed(1)).join(' ');
  let way = 'M' + text(points[0]);
  for (let i = 0; i < (loop ? n : n - 1); i++) {
    const [p, q, r, s] = [of(i - 1), of(i), of(i + 1), of(i + 2)];
    way += `C${text([q[0] + (r[0] - p[0]) / 6, q[1] + (r[1] - p[1]) / 6])} ${text([r[0] - (s[0] - q[0]) / 6, r[1] - (s[1] - q[1]) / 6])} ${text(r)}`;
  }
  return way + (loop ? 'Z' : '');
}

/** The way seen from above, with the north up: a road with its kerbs, where it starts, and who is on it. */
function wayOf(shape, { loop = false, wide = false, tall = 160, racers = [], me = 0, at: here = null } = {}) {
  const all = [...shape, ...(here ? [here] : [])], W = wide ? 300 : 60, H = wide ? tall : 60, edge = wide ? 24 : 8;
  const xs = all.map(p => p[0]), ys = all.map(p => p[1]), x0 = Math.min(...xs), y1 = Math.max(...ys), w = Math.max(...xs) - x0, h = y1 - Math.min(...ys);
  const scale = Math.min((W - 2 * edge) / Math.max(w, 1), (H - 2 * edge) / Math.max(h, 1));
  const put = p => [(W - w * scale) / 2 + (p[0] - x0) * scale, (H - h * scale) / 2 + (y1 - p[1]) * scale];
  const svg = drawn('svg', { viewBox: `0 0 ${W} ${H}`, class: wide ? 'way wide' : 'way', 'aria-hidden': 'true' }), points = shape.map(put);
  if (points.length > 1) for (const name of wide ? ['kerb', 'kerb red', 'road', 'line'] : ['road', 'line']) svg.append(drawn('path', { d: curve(points, loop), class: name }));
  if (here) { const [x, y] = put(here), [a, b] = points[points.length - 1]; svg.append(drawn('path', { d: `M${a} ${b}L${x} ${y}`, class: 'coming' })); }
  const [sx, sy] = points[0], [nx, ny] = points[1] ?? [sx + 1, sy];
  if (wide) {
    // The line of the start, across the road, with its squares.
    const flag = drawn('g', { transform: `translate(${sx} ${sy}) rotate(${Math.atan2(ny - sy, nx - sx) * 180 / Math.PI})`, class: 'start' }, drawn('rect', { x: -4, y: -9, width: 8, height: 18 }));
    for (let i = 0; i < 8; i++) if ((i + (i >> 1)) % 2) flag.append(drawn('rect', { x: i % 2 * 4 - 4, y: (i >> 1) * 4.5 - 9, width: 4, height: 4.5, class: 'dark' }));
    svg.append(flag);
  } else svg.append(drawn('circle', { cx: sx, cy: sy, r: 4, class: 'racer' }));
  if (here) { const [x, y] = put(here); svg.append(drawn('circle', { cx: x, cy: y, r: 7, class: 'racer me' })); }
  for (const r of [...racers].reverse()) {
    const [x, y] = put(r.at);
    if (x < 0 || y < 0 || x > W || y > H) continue;  // who has not come to the start yet
    svg.append(drawn('circle', { cx: x, cy: y, r: r.player === me ? 7.5 : 6, class: r.player === me ? 'racer me' : 'racer' }));
  }
  return svg;
}

function stepper(most) {
  const by = n => () => { laps = Math.min(most, Math.max(1, laps + n)); moved(); draw(); };
  return make('div', 'stepper', press(say('less'), by(-1), { off: laps <= 1, key: 'less', icon: 'minus', bare: true }), make('p', '', make('b', 'big', String(laps)), make('span', '', say(laps === 1 ? 'one_lap' : 'lap').toLowerCase())), press(say('more'), by(1), { off: laps >= most, key: 'more', icon: 'plus', bare: true }));
}

/** The five lights of the start: one more each fifth of the time that is left to join. */
const lights = (left, wait) => make('p', 'lights', ...[1, 2, 3, 4, 5].map(i => make('i', (wait - left) / wait * 5 >= i - .5 ? 'lit' : '')));

/** One line of the board: the place, who it is, and how it goes. */
const line = ({ place, name, sub, side, mine = false, part: done }) => {
  const one = make('div', `time${mine ? ' own' : ''}${place === 1 ? ' first' : ''}`, make('b', 'big', String(place)), make('span', '', make('strong', '', name), sub ? make('small', '', sub) : null), side ? make('b', 'clock', side) : null);
  if (done !== undefined) { const bar = make('i', 'done'); bar.style.setProperty('--done', `${Math.round(done * 100)}%`); one.append(bar); }
  return one;
};

/** One for each race that there is now, with mine first. */
const banners = s => [...s.races].sort((a, b) => Number(b.mine ?? 0) - Number(a.mine ?? 0)).map(r => make('div', 'banner',
  make('strong', '', r.open ? say('opens', r.by) : say('runs')),
  make('p', '', `${capital(r.track)}, ${lapsOf(r.laps)}`),
  r.open && make('div', 'grid', lights(r.starts, s.wait), make('b', 'big', `${r.starts} s`)),
  buttons(
    r.open && !inRace(s) && press(say('join'), () => { go('race', { race: r.id }); order('join', { track: r.track }); }, { main: true, key: 'join ' + r.id, icon: 'flag' }),
    press(say('racers'), () => go('race', { race: r.id }), { key: 'race ' + r.id, icon: 'people' }),
  )));
const inRace = s => s.races.some(r => r.mine) || s.sprint?.mine === true;
/** What kind of track it is: a circuit or not, and where it goes if it is not by road. */
const kindOf = t => say(t.loop ? 'circuit' : 'sprint') + (t.kind && t.kind !== 'road' ? `, ${say(t.kind)}` : '');
/** The sprint that I am in, or the one that can be joined from here. */
const dash = s => s.sprint && make('div', 'banner',
  make('strong', '', s.sprint.open ? say('dash_open', s.sprint.by, km(s.sprint.km)) : `${say('dash')}, ${km(s.sprint.km)} km`),
  s.sprint.open && make('div', 'grid', lights(s.sprint.starts, s.dashWait ?? 20), make('b', 'big', `${s.sprint.starts} s`)),
  ...s.sprint.open ? [make('p', '', s.sprint.racers.map(x => x.name).join(', '))] : s.sprint.racers.map((x, i) => line({ place: i + 1, name: x.name, mine: x.player === s.me, side: say('dash_left', x.left) })),
  s.sprint.mine ? buttons(press(say('leave'), () => order('leave'), { sure: say('leave_sure'), key: 'dash leave', icon: 'out' }))
    : s.sprint.open && !inRace(s) && buttons(press(say('join'), () => order('join'), { main: true, key: 'dash join', icon: 'flag' })));
const lapsOf = n => `${n} ${say(n === 1 ? 'one_lap' : 'lap').toLowerCase()}`;

views.home = s => ({
  title: say('app'),
  action: s.may && !s.recording ? press(say('record'), () => { forget('name'); go('record'); }, { key: 'record', icon: 'plus' }) : null,
  body: [
    s.recording && row({ title: capital(s.recording.name), sub: `${say('recording')}, ${km(s.recording.km)} km`, icon: make('i', 'light'), side: glyph('next'), press: () => go('record'), key: 'recording' }),
    dash(s),
    banners(s),
    s.sprints && !inRace(s) && row({ title: say('dash'), sub: say('dash_help'), icon: glyph('flag'), press: () => order('sprint'), key: 'dash' }),
    tracks.map(t => row({
      title: capital(t.name), sub: `${km(t.km)} km, ${say(t.kind && t.kind !== 'road' ? t.kind : t.loop ? 'circuit' : 'sprint').toLowerCase()}`, icon: wayOf(t.shape, { loop: t.loop }),
      side: t.record && make('span', 'held', make('b', '', t.record.time), make('small', '', t.record.name)), press: () => { laps = 1; go('track', { track: t.name }); }, key: 'track ' + t.name,
    })),
    !tracks.length && empty(`${say('no_tracks')}. ${say(s.may ? 'may_record' : 'may_not')}`, 'flag'),
  ].flat(),
});

views.track = (s, about) => {
  const t = trackOf(about.track), best = s.best?.track === about.track && s.best.laps === laps ? s.best.list : null;
  if (!t) return { title: about.track, body: [] };
  return {
    title: capital(t.name),
    body: [
      wayOf(t.shape, { loop: t.loop, wide: true }),
      stats([say('length'), `${km(t.km)} km`], [say('kind'), kindOf(t)], t.author && [say('author'), t.author]),
      t.loop && stepper(s.laps),
      inRace(s) && make('p', 'note under', say('busy')),
      part(say('best'), t.loop ? lapsOf(laps) : ''),
      best?.length ? best.map((one, i) => line({ place: i + 1, name: one.name, mine: one.mine, sub: one.gap, side: one.time })) : best && note(say('no_best')),
      !inRace(s) && make('p', 'note under', say('start_help', s.wait)),
      s.may && row({ title: say('delete'), icon: 'trash', press: () => order('delete', { track: t.name }), sure: say('delete_sure'), key: 'delete', bad: true }),
    ],
    foot: [buttons(press(say('start'), () => order('start', { track: t.name, laps }), { main: true, off: inRace(s), key: 'start', icon: 'flag', first: true }))],
  };
};

views.race = s => {
  if (!s.race) return { title: say('app'), body: [] };
  const r = s.race, t = trackOf(r.track), me = r.racers.find(x => x.player === s.me);
  return {
    title: capital(r.track),
    action: make('b', 'laps', lapsOf(r.laps)),
    body: [
      t && wayOf(t.shape, { loop: t.loop, wide: true, tall: 132, racers: r.racers, me: s.me }),
      r.open ? make('div', 'grid', lights(r.starts, s.wait), make('b', 'big', `${r.starts} s`))
        : make('div', 'grid', make('p', 'big', me ? `${me.place ?? r.racers.indexOf(me) + 1}` : String(r.racers.length), make('small', '', me ? `/ ${r.racers.length}` : say('racers').toLowerCase())), r.clock !== undefined && make('b', 'big running', '')),
      ...r.racers.map((x, i) => line({ place: x.place ?? i + 1, name: x.name, mine: x.player === s.me, sub: r.open ? say('ready') : x.place && !x.time ? say('finished') : '', side: r.open ? '' : x.time ?? say('racing', x.passed, r.total), part: r.open || x.place ? undefined : x.passed / r.total })),
    ],
    foot: [me ? buttons(
      !r.open && !me.place && press(say('go_back'), () => order('back'), { main: true, key: 'back', icon: 'flag' }),
      press(say('leave'), () => order('leave'), { sure: say('leave_sure'), key: 'leave', icon: 'out' }),
    ) : r.open && !inRace(s) && buttons(press(say('join'), () => order('join', { track: r.track }), { main: true, key: 'join', icon: 'flag' }))],
  };
};

views.record = s => {
  const r = s.recording;
  if (r) return {
    title: capital(r.name),
    action: make('i', 'light'),
    body: [
      wayOf(r.shape, { wide: true, at: r.at }),
      stats([say('length'), `${km(r.km)} km`], [say('marks'), r.points]),
      r.points < s.fewest && make('p', 'note under', say('more_points', s.fewest - r.points)), make('p', 'note under', say('drive')),
    ],
    foot: [buttons(press(say('save'), () => order('save'), { main: true, off: r.points < s.fewest, key: 'save', icon: 'check' }), press(say('cancel'), () => order('cancel'), { sure: say('cancel_sure'), key: 'cancel' }))],
  };
  const name = written('name'), good = /^[\w-]{3,24}$/.test(name), begin = () => { if (good && !app.waiting) order('record', { track: name }); };
  const box = field('name', { label: say('name'), hint: say('name_hint'), max: 24, first: true });
  return { title: say('new_track'), body: [box, make('p', 'note under', say('name_help')), make('p', 'note under', say('in_car'))], foot: [buttons(press(say('begin'), begin, { main: true, off: !good, key: 'begin', icon: 'car' }))] };
};

// The clock of a race runs here between what the server says and what it says next.
let heard = 0;
const timeOf = ms => `${Math.floor(ms / 60000)}:${String(Math.floor(ms / 1000) % 60).padStart(2, '0')}.${Math.floor(ms / 100) % 10}`;
const tick = () => { const face = at('body').querySelector('.running'); if (face && app.state?.race?.clock !== undefined) face.textContent = timeOf(app.state.race.clock + performance.now() - heard); };
setInterval(tick, 100);

// What is on the screen is what is asked for: the tracks when the page opens and after each order, the times of the one that is seen, and what moves.
const wanted = (all = false) => ({ all, track: here()?.view === 'track' ? here().about.track : undefined, race: here()?.view === 'race' ? here().about.race : undefined, laps });
moved = () => { if (app.state) quietly('look', wanted()); };
begin = () => { tracks = []; laps = 1; go('home'); quietly('look', { all: true }); };
setInterval(() => { if (!at('app').hidden && app.state && !app.waiting && !document.hidden) quietly('look', wanted()); }, 2000);
told.state = (draws => m => {
  if (m.state.tracks) tracks = m.state.tracks;
  const view = here()?.view, gone = (view === 'race' && !(here().about.race ? m.state.races.some(r => r.id === here().about.race) : m.state.race)) || (view === 'track' && !trackOf(here().about.track));
  if (gone) trail = trail.slice(0, 1);
  heard = performance.now();
  draws(m);
  tick();
})(told.state);
happened = m => {
  if (m.key === 'saved' && here().view === 'record') trail = trail.slice(0, 1);
  if (m.key === 'cancelled' && here().view === 'record') trail = trail.slice(0, 1);
  if (m.key === 'open' && here().view === 'track') { trail = trail.slice(0, 1); trail.push({ view: 'race', about: {}, scroll: 0 }); }
};
