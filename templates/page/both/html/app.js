'use strict';
const at = id => document.getElementById(id);
let words = {}, seen = '';

/** To the script of the player: RegisterNUICallback of the same name. */
let tell = (name, data = {}) => fetch(`https://${GetParentResourceName()}/${name}`, { method: 'POST', body: JSON.stringify(data) });

/** What the script says: SendNUIMessage. */
const told = {
  show({ open, language, words: given }) {
    at('panel').hidden = !open;
    if (!open) return;
    document.documentElement.lang = language;
    words = given;
    at('title').textContent = words.title;
    for (const id of ['add', 'close']) at(id).textContent = words[id];
    at('add').focus();
  },
  total({ total, last }) {
    const digits = String(total).padStart(5, ' ');
    at('total').setAttribute('aria-label', total);
    at('total').replaceChildren(...[...digits].map((digit, i) => {
      const drum = document.createElement('span');
      drum.textContent = digit === ' ' ? '0' : digit;
      drum.classList.toggle('empty', digit === ' ');
      drum.classList.toggle('turned', seen !== '' && seen[i] !== digit);
      return drum;
    }));
    seen = digits;
    // textContent, never innerHTML: the name of a player can be anything.
    at('last').textContent = last ? words.last.replace('{0}', () => last) : words.nobody;
  },
};
addEventListener('message', ({ data }) => { if (data && Object.hasOwn(told, data.type)) told[data.type](data); });
at('add').addEventListener('click', () => tell('add'));
at('close').addEventListener('click', () => tell('close'));
addEventListener('keydown', e => { if (e.key === 'Escape') tell('close'); });

// Only in a browser: without the game nobody answers, and this plays the part of the script.
if (!window.GetParentResourceName) {
  const lang = new URLSearchParams(location.search).get('lang') ?? 'en';
  let total = 128;
  document.body.style.background = '#7d8f86';
  tell = name => { if (name === 'add') told.total({ total: ++total, last: 'Ana Ruiz' }); };
  told.show({ open: true, language: lang, words: lang === 'es'
    ? { title: 'Contador', add: 'Sumar uno', close: 'Cerrar', nobody: 'Nadie ha sumado todavía', last: 'El último ha sido {0}' }
    : lang === 'pt' ? { title: 'Contador', add: 'Somar um', close: 'Fechar', nobody: 'Ninguém somou ainda', last: 'O último foi {0}' }
    : { title: 'Counter', add: 'Add one', close: 'Close', nobody: 'Nobody has added any yet', last: 'The last one was {0}' } });
  told.total({ total, last: 'Leo Marín' });
}
