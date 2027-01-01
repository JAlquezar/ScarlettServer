// Scarlett Garage (Apache-2.0). Only for a browser: it is not in fxmanifest.lua, so the players never receive it.
'use strict';

async function preview(ask) {
  const language = ['es', 'pt'].includes(ask.get('lang')) ? ask.get('lang') : 'en';
  if (!ask.has('clear')) document.body.style.background = '#6f8a86';
  const cars = [['bmx', 'Tuff BMX', 400, 'bicycle'], ['sanchez', 'Maibatsu Sanchez', 6000, 'motorbike'], ['sultan', 'Emperor Sultan', 12000, 'sedan'], ['buffalo6', 'Bravado Buffalo', 16000, 'muscle'], ['elegy', 'Annis Elegy', 22000, 'sports'], ['sandking_4dr', 'Vapid Sandking XL', 24000, 'offroad'], ['dominator9', 'Vapid Dominator GT', 28000, 'muscle'], ['gauntlet4', 'Bravado Gauntlet Hellfire', 38000, 'muscle'], ['banshee', 'Bravado Banshee', 42000, 'sports']]
    .map(([model, name, price, kind]) => ({ model, name, price, kind }));
  const state = { cash: 5000, bank: 15000, most: 10, cars: ask.has('none') ? [] : [{ model: 'sultan', name: 'Emperor Sultan', plate: 'K7PX42MD', back: 6000, out: ask.has('out') }, { model: 'bmx', name: 'Tuff BMX', plate: '9HTRW3LA', back: 200, out: false }, ...(ask.has('many') ? cars.slice(3).map((c, i) => ({ model: c.model, name: c.name, plate: 'AB' + i + 'CD5EF', back: c.price / 2, out: false })) : [])] };
  const answer = (text, good = true) => setTimeout(() => { told.notice({ text, good }); told.state({ state: structuredClone(state) }); }, 150);
  tell = (name, { order, about } = {}) => {
    const car = state.cars[about - 1], outside = state.cars.find(c => c.out);
    if (order === 'buy') {
      const one = cars.find(c => c.model === about);
      state.cash -= one.price;
      if (state.cash < 0) { state.bank += state.cash; state.cash = 0; }
      state.cars.push({ model: one.model, name: one.name, plate: 'NEW2CAR5', back: one.price / 2, out: false });
      answer(`The ${one.name} is yours`);
    }
    if (order === 'sell') { state.cars.splice(about - 1, 1); state.cash += car.back; answer(`You sold the ${car.name} for $${car.back}`); }
    if (order === 'out') { car.out = true; answer(`Your ${car.name} is next to you`); }
    if (order === 'store') { outside.out = false; answer(`Your ${outside.name} is in the garage`); }
    if (order === 'lock') { outside.locked = !outside.locked; answer(outside.locked ? 'Car locked' : 'Car open'); }
    if (order === 'find') answer('Your car is 84 meters away. It is on the map for a minute');
  };
  const read = found => told.open({
    language, view: ask.get('view') ?? 'shop', shop: cars, state: structuredClone(state), place: ask.has('glass') ? { right: 4, bottom: 4, width: 34, height: 57.24, round: 0, keys: { back: 'R', pick: 'ENTER' } } : ask.has('phone') ? { right: 5.1, bottom: 5.1, width: 34.28, height: 70.2, round: 3.4 } : null,
    words: found,
  });
  const text = await (await fetch('../page_texts.lua')).text(), from = text.slice(text.indexOf(`    ${language} = {`)), found = {};
  for (const [, key, , value] of from.slice(0, from.indexOf('\n    },')).matchAll(/(\w+) = (['"])((?:\\.|(?!\2).)*)\2/g)) found[key] = value.replace(/\\(.)/g, '$1');
  read(found);
  if (ask.has('pick')) choose(Number(ask.get('pick')));
  if (ask.has('order')) pick(Number(ask.get('order')));
  if (ask.has('do')) document.querySelectorAll('#orders button')[Number(ask.get('do'))].click();
}
