// Only for a browser: it is not in fxmanifest.lua, so the players never receive it.
//   ?none=1 nothing yet   ?view=note   ?long=1 long texts   ?lang=es or pt   ?phone=1 the one of the screen
'use strict';
{
  const ask = new URLSearchParams(location.search), lang = ['es', 'pt'].includes(ask.get('lang')) ? ask.get('lang') : 'en', es = lang === 'es', now = Math.floor(Date.now() / 1000);
  const texts = es ? ['Devolver la furgoneta el lunes', 'Bea: 555-0177, mecánica', 'Reunión en el puerto a las nueve'] : ['Give the van back on Monday', 'Bea: 555-0177, mechanic', 'Meeting at the port at nine'];
  if (ask.has('long')) texts[0] = 'Lorem ipsum dolor sit amet, consectetur adipiscing elit, sed do eiusmod tempor.';
  const state = { longest: 80, notes: ask.has('none') ? [] : texts.map((text, i) => ({ id: 3 - i, text, t: now - i * 90000 - 600 })) };
  const said = key => { told.notice({ key, good: true, text: say(key) }); told.state({ state: structuredClone(state) }); };
  tell = async (name, { order: what, about } = {}) => {
    if (what === 'add') setTimeout(() => { state.notes.unshift({ id: now + state.notes.length, text: about.text, t: now }); said('added'); }, 60);
    if (what === 'remove') setTimeout(() => { state.notes = state.notes.filter(n => n.id !== about.id); said('removed'); }, 60);
    return true;
  };
  preview(lang, words => {
    const place = ask.has('phone') ? { right: 5.1, bottom: 5.1, width: 34.28, height: 70.2, round: 3.4 } : { right: 4, bottom: 4, width: 34, height: 57.24, round: 0 };
    told.open({ app: 'my-resource', language: lang, words, place });
    told.state({ state: structuredClone(state) });
    if (ask.get('view') === 'note') go('note', { id: 3 });
  });
}
