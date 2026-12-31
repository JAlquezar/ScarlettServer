// Scarlett Groups (Apache-2.0). Where the others are, as in a radar with you in the middle, and the orders of /group as buttons.
'use strict';

const mine = s => s.members.find(m => m.player === s.me);
const metres = (s, m) => Math.hypot(m.x - mine(s).x, m.y - mine(s).y);
const away = d => d < 15 ? say('here') : d < 1000 ? say('away', Math.round(d)) : say('far', new Intl.NumberFormat(lang(), { maximumFractionDigits: 1 }).format(d / 1000));

/** Each ring is ten times farther than the one before: 100 metres, a kilometre, and ten. The north is up, as in the map. */
function radar(s) {
  const ring = text => make('i', 'ring', make('small', '', text));
  const box = make('div', 'dial', ring(say('far', 10)), ring(say('far', 1)), ring(say('away', 100)), make('b', 'me'));
  const taken = [];
  for (const m of s.members) {
    if (m.player === s.me || !m.here) continue;
    const d = metres(s, m), far = Math.min(1, Math.max(.3, Math.log10(Math.max(d, 10)) / 4 * 1.33 - .33));
    let angle = Math.atan2(m.x - mine(s).x, m.y - mine(s).y);
    while (taken.some(t => Math.hypot(Math.sin(angle) * far - t[0], Math.cos(angle) * far - t[1]) < .3)) angle += .35;  // one over another is not seen
    taken.push([Math.sin(angle) * far, Math.cos(angle) * far]);
    const dot = face(m.name);
    dot.style.left = `${50 + Math.sin(angle) * far * 46}%`;
    dot.style.top = `${50 - Math.cos(angle) * far * 46}%`;
    box.append(dot);
  }
  const all = make('div', 'radar', make('b', 'north', say('north')), box);
  all.setAttribute('aria-hidden', 'true');  // the seats below say the same
  return all;
}

/** A seat of the group: somebody, or nobody yet. */
function seat(name, sub, { leads = false, off = false, does, key } = {}) {
  const picture = name ? face(name) : make('i', 'free', does ? glyph('plus') : null);
  if (leads) picture.append(make('i', 'leads', glyph('star')));
  const inside = [picture, make('strong', '', name ? name.split(' ')[0] : say(does ? 'invite' : 'free')), make('small', '', sub ?? '')];
  return does ? touchable(make('button', 'seat', ...inside), key, does) : make('div', off ? 'seat off' : 'seat', ...inside);
}

const invitation = s => s.invitation && make('div', 'invitation', face(s.invitation), make('p', '', say('invites', s.invitation)),
  buttons(press(say('join'), () => order('accept'), { main: true, key: 'join', icon: 'check' }), press(say('decline'), () => order('decline'), { key: 'decline' })));

function candidates(s) {
  const line = p => row({ title: p.name, sub: p.taken ? say('taken') : p.waiting ? say('waiting') : '', off: p.taken || p.waiting, press: () => order('invite', { player: p.player }), key: 'invite ' + p.player, side: p.taken || p.waiting ? null : glyph('plus'), face: p.name });
  const near = s.people.filter(p => p.near), others = s.people.filter(p => !p.near);
  return [near.length ? [part(say('near')), ...near.map(line)] : [], others.length ? [part(say('others')), ...others.map(line)] : []].flat();
}

views.home = s => {
  if (!s.members.length) return {
    title: say('app'),
    body: [
      invitation(s),
      !s.invitation && make('div', 'line-up', ...Array.from({ length: Math.min(6, s.most) }, (_, i) => make('i', i ? 'free' : 'free me', i ? null : glyph('person')))),
      !s.invitation && make('p', 'alone', say('alone')),
      ...candidates(s), !s.people.length && note(say('nobody')),
    ],
  };
  const leads = s.leader === s.me, others = s.members.filter(m => m.player !== s.me).sort((a, b) => b.here - a.here || metres(s, a) - metres(s, b));
  return {
    title: say('app'),
    action: make('b', 'size', say('size', s.members.length, s.most)),
    body: [
      radar(s),
      make('div', 'seats',
        ...others.map(m => seat(m.name, m.here ? away(metres(s, m)) : say('elsewhere'), { leads: m.player === s.leader, off: !m.here, does: leads || m.number ? () => go('member', { player: m.player }) : null, key: 'member ' + m.player })),
        seat(mine(s).name, say('you'), { leads }),
        ...Array.from({ length: Math.max(0, s.most - s.members.length) }, (_, i) => seat('', '', { does: leads && i === 0 ? () => go('invite') : null, key: 'to invite' }))),
      s.safe && make('p', 'safe', glyph('shield'), say('safe')),
    ],
    foot: [buttons(press(say('talk'), () => go('talk'), { main: true, key: 'talk', icon: 'chat' }), press(say('leave'), () => order('leave'), { sure: say('leave_sure'), key: 'leave', icon: 'out' }))],
  };
};

views.invite = s => ({
  title: say('invite'),
  body: s.members.length >= s.most ? [empty(say('full'), 'people')] : s.people.length ? candidates(s) : [empty(say('nobody'), 'people')],
});

/** Which way they are, with the north up. */
function arrowTo(s, m) {
  if (metres(s, m) < 15) return null;
  const arrow = glyph('M12 3l6.5 17L12 16l-6.5 4z');
  arrow.style.transform = `rotate(${Math.atan2(m.x - mine(s).x, m.y - mine(s).y)}rad)`;
  return arrow;
}

views.member = (s, about) => {
  const m = s.members.find(m => m.player === about.player);
  if (!m) return { title: '', body: [] };
  return {
    title: '',
    body: [
      make('div', 'card', face(m.name), make('p', 'name', m.name), m.player === s.leader && note(say('leads'))),
      m.here ? make('div', 'to', arrowTo(s, m), big(away(metres(s, m)), 5)) : make('p', 'to', say('elsewhere')),
      m.number && buttons(press(say('message'), () => leave('messages', { to: m.number }), { main: true, key: 'message', icon: 'chat' })),
      s.leader === s.me && row({ title: say('make_leader'), icon: 'star', press: () => order('leader', { player: m.player }), key: 'leader' }),
      s.leader === s.me && row({ title: say('kick'), icon: 'out', press: () => order('kick', { player: m.player }), sure: say('kick_sure'), key: 'kick', bad: true }),
    ],
  };
};

views.talk = s => {
  const send = () => { const text = written('text'); if (text && !app.waiting) { order('say', { text }); write('text', ''); } };
  const text = field('text', { hint: say('text_hint'), max: 200, first: true, enter: send });
  return {
    title: say('talk'), atEnd: true,
    body: s.talk.length ? s.talk.flatMap((m, i) => {
      const before = s.talk[i - 1], after = s.talk[i + 1], own = m.by === s.me, pause = !before || m.t - before.t > 600;
      const first = pause || before.by !== m.by, last = after?.by !== m.by || after.t - m.t > 600;
      return [pause && make('p', 'pause', when(m.t)), make('div', `said ${own ? 'mine' : 'theirs'}${first ? '' : ' goes-on'}${last ? ' ends' : ''}`, !own && (last ? face(m.name) : make('i', 'face none')), make('p', '', first && !own && make('small', '', m.name), m.x))];
    }) : [empty(say('quiet'), 'chat')],
    foot: [make('div', 'write', text, written('text') ? press(say('send'), send, { main: true, key: 'send', icon: 'arrow', bare: true }) : null)],
  };
};

// The others move, and somebody may talk or leave: every two seconds, while the page is open.
setInterval(() => { if (!at('app').hidden && app.state && !app.waiting && !document.hidden) quietly('look'); }, 2000);
told.said = () => quietly('look');
told.state = (draws => m => {
  draws(m);
  // Who is not in the group any more has nothing to do in its pages.
  const now = here();
  if (now && ((!m.state.members.length && now.view !== 'home') || (now.view === 'member' && !m.state.members.some(x => x.player === now.about.player)))) { trail = trail.slice(0, 1); draw(true); }
})(told.state);
happened = m => { if (m.good && m.key === 'invited' && here().view === 'invite') trail.pop(); };
