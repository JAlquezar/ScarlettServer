// To look and choose, of Scarlett (Apache-2.0). client.lua says what there is under the point, and this draws it.
'use strict';

const at = id => document.getElementById(id);
const make = (tag, text) => { const e = document.createElement(tag); e.textContent = text; return e; };
const plain = text => String(text ?? '').replace(/[\^~]\w~?/g, '').trim();
const SEEN = 9;  // lines: the others come when the wheel reaches them
let all = [], on = 1;

function draw() {
  const first = Math.max(0, Math.min(on - 1 - (SEEN >> 1), all.length - SEEN));
  at('options').replaceChildren(...all.slice(first, first + SEEN).map((one, i) => {
    const li = document.createElement('li');
    li.className = first + i === on - 1 ? 'on' : '';
    li.append(make('b', plain(one.label)));
    if (one.note) li.append(make('small', plain(one.note)));
    return li;
  }));
  at('list').hidden = !all.length;
  at('change').hidden = all.length < 2;
  at('look').classList.toggle('found', all.length > 0);
}

addEventListener('message', ({ data }) => {
  if (data?.type === 'open') { all = []; draw(); at('look').hidden = false; }
  if (data?.type === 'options') { all = Array.isArray(data.options) ? data.options : []; on = data.on; draw(); }
  if (data?.type === 'on') { on = data.on; draw(); }
  if (data?.type === 'close') at('look').hidden = true;
});

function speak(words) {
  for (const [id, key, what] of [['pick', words.click, words.pick], ['change', words.wheel, words.change]]) { at(id).firstChild.textContent = key; at(id).lastChild.textContent = what; }
}
async function ready() {
  const got = await fetch(`https://${GetParentResourceName()}/ready`, { method: 'POST', body: '{}' }).then(r => r.json()).catch(() => null);
  if (got?.pick) speak(got); else setTimeout(ready, 1000);
}
if (window.GetParentResourceName) ready();
else {
  const some = ['Abrir el maletero', 'Entrar', 'Mirar el motor', 'Poner gasolina', 'Dar las llaves', 'Pedir una grúa', 'Lavarlo', 'Cerrar con llave', 'Empujarlo', 'Cambiar una rueda', 'Apuntar la matrícula'];
  const many = Number(new URLSearchParams(location.search).get('many') ?? 3);
  speak({ click: 'Clic', pick: 'Elegir', wheel: 'Rueda', change: 'Cambiar' });
  document.body.style.background = '#46525e';
  postMessage({ type: 'open' });
  postMessage({ type: 'options', on: 2, options: Array.from({ length: many }, (_, i) => ({ label: some[i % some.length], note: i === 1 ? 'Es de Ana Ruiz' : null })) });
}
