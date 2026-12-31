// Scarlett Groups (Apache-2.0). Where the others are, as in a radar with you in the middle, and the orders of /group as buttons.
'use strict';

const mine = s => s.members.find(m => m.player === s.me);
const metres = (s, m) => Math.hypot(m.x - mine(s).x, m.y - mine(s).y);
const away = d => d < 15 ? say('here') : d < 1000 ? say('away', Math.round(d)) : say('far', new Intl.NumberFormat(lang(), { maximumFractionDigits: 1 }).format(d / 1000));
const initial = name => [...name.trim()][0]?.toUpperCase() ?? '?';

/** Each ring is ten times farther than the one before: 100 metres, a kilometre, and ten. The north is up, as in the map. */
function radar(s) {
  const box = make('div', 'radar', make('i', 'ring'), make('i', 'ring'), make('i', 'ring'), make('small', 'north', say('north')), make('b', 'me'));
  const taken = [];
  for (const m of s.members) {
    if (m.player === s.me || !m.here) continue;
    const d = metres(s, m), far = Math.min(1, Math.max(.3, Math.log10(Math.max(d, 10)) / 4 * 1.33 - .33));
    let angle = Math.atan2(m.x - mine(s).x, m.y - mine(s).y);
    while (taken.some(t => Math.hypot(Math.sin(angle) * far - t[0], Math.cos(angle) * far - t[1]) < .3)) angle += .35;  // one over another is not seen
    taken.push([Math.sin(angle) * far, Math.cos(angle) * far]);
    const dot = make('b', 'one', initial(m.name));
    dot.style.left = `${50 + Math.sin(angle) * far * 45}%`;
    dot.style.top = `${50 - Math.cos(angle) * far * 45}%`;
    box.append(dot);
  }
  box.setAttribute('aria-hidden', 'true');  // the list below says the same
  return box;
}

const invitation = s => s.invitation && make('div', 'invitation', make('p', '', say('invites', s.invitation)),
  buttons(press(say('join'), () => order('accept'), { main: true, key: 'join' }), press(say('decline'), () => order('decline'), { key: 'decline' })));

function candidates(s) {
  const line = p => row({ title: p.name, sub: p.taken ? say('taken') : p.waiting ? say('waiting') : '', off: p.taken || p.waiting, press: () => order('invite', { player: p.player }), key: 'invite ' + p.player, side: p.taken || p.waiting ? null : make('b', 'plus'), face: p.name });
  const near = s.people.filter(p => p.near), others = s.people.filter(p => !p.near);
  return [near.length ? [part(say('near')), ...near.map(line)] : [], others.length ? [part(say('others')), ...others.map(line)] : []].flat();
}

views.home = s => {
  if (!s.members.length) return {
    title: say('app'),
    body: [invitation(s), !s.invitation && make('p', 'alone', say('alone')), ...candidates(s), !s.people.length && note(say('nobody'))],
  };
  const leads = s.leader === s.me, others = s.members.filter(m => m.player !== s.me).sort((a, b) => b.here - a.here || metres(s, a) - metres(s, b));
  return {
    title: say('app'),
    action: leads && s.members.length < s.most ? press(say('invite'), () => go('invite'), { key: 'to invite' }) : null,
    body: [
      radar(s),
      make('p', 'size', make('strong', '', say('size', s.members.length, s.most)), s.safe && make('span', 'note', say('safe'))),
      others.map(m => row({ title: m.name, sub: m.player === s.leader ? say('leads') : '', face: m.name, side: m.here ? away(metres(s, m)) : make('b', 'elsewhere', say('elsewhere')), press: leads || m.number ? () => go('member', { player: m.player }) : null, key: 'member ' + m.player })),
      row({ title: say('you'), sub: leads ? say('leads') : '' }),
    ],
    foot: [buttons(press(say('talk'), () => go('talk'), { main: true, key: 'talk' }), press(say('leave'), () => order('leave'), { sure: say('leave_sure'), key: 'leave' }))],
  };
};

views.invite = s => ({
  title: say('invite'),
  body: s.members.length >= s.most ? [empty(say('full'))] : s.people.length ? candidates(s) : [empty(say('nobody'))],
});

views.member = (s, about) => {
  const m = s.members.find(m => m.player === about.player);
  if (!m) return { title: '', body: [] };
  return {
    title: '',
    body: [
      make('div', 'card', face(m.name), make('p', 'who', m.name), note(m.here ? away(metres(s, m)) : say('elsewhere'))),
      m.number && buttons(press(say('message'), () => leave('messages', { to: m.number }), { main: true, key: 'message' })),
      s.leader === s.me && buttons(press(say('make_leader'), () => order('leader', { player: m.player }), { key: 'leader' }), press(say('kick'), () => order('kick', { player: m.player }), { sure: say('kick_sure'), key: 'kick' })),
    ],
  };
};

views.talk = s => {
  const send = () => { const text = written('text'); if (text && !app.waiting) { order('say', { text }); write('text', ''); } };
  const text = field('text', { hint: say('text_hint'), max: 200, first: true, enter: send });
  return {
    title: say('talk'), atEnd: true,
    body: s.talk.length ? s.talk.map((m, i) => {
      const own = m.by === s.me, first = s.talk[i - 1]?.by !== m.by;
      return make('div', own ? 'said mine' : 'said theirs', first && !own && make('small', '', m.name), make('p', '', m.x));
    }) : [empty(say('quiet'))],
    foot: [make('div', 'write', text, written('text') ? press(say('send'), send, { main: true, key: 'send' }) : null)],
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
