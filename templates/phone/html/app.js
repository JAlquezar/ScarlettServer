// What is seen. Each view is made again when something changes: it only says how it is with this state. The pieces are explained in kit.js.
'use strict';

views.home = s => {
  const text = written('text'), add = () => { if (text && !app.waiting) order('add', { text }); };
  return {
    title: say('app'),  // with the arrows, what is chosen first is the first of the body, or what says first: true
    body: s.notes.length
      ? s.notes.map(n => row({ title: n.text, sub: when(n.t), press: () => go('note', { id: n.id }), key: 'note ' + n.id }))
      : [empty(say('nothing'))],
    foot: [field('text', { hint: say('hint'), max: s.longest, enter: add }), buttons(press(say('add'), add, { main: true, off: !text, key: 'add' }))],
  };
};

views.note = (s, { id }) => {
  const note_ = s.notes.find(n => n.id === id);
  if (!note_) return { title: say('note'), body: [empty(say('gone'))] };
  return {
    title: say('note'),
    body: [make('p', 'words', note_.text), note(when(note_.t))],
    foot: [buttons(press(say('remove'), () => order('remove', { id }), { sure: say('remove_sure'), key: 'remove' }))],
  };
};

// What the server says of each order: m.key is the word, and m.good whether it was done.
happened = m => {
  if (m.good && m.key === 'added') write('text', '');
  if (m.good && m.key === 'removed') trail.length = 1;
};
