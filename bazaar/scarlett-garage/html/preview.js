// Scarlett Garage (Apache-2.0). Only for a browser: it is not in fxmanifest.lua, so the players never receive it.
'use strict';

function preview(ask) {
  if (!ask.has('clear')) document.body.style.background = '#6f8a86';
  const cars = [['bmx', 'Tuff BMX', 400, 'bicycle'], ['sanchez', 'Maibatsu Sanchez', 6000, 'motorbike'], ['sultan', 'Emperor Sultan', 12000, 'sedan'], ['buffalo6', 'Bravado Buffalo', 16000, 'muscle'], ['elegy', 'Annis Elegy', 22000, 'sports'], ['sandking_4dr', 'Vapid Sandking XL', 24000, 'offroad'], ['dominator9', 'Vapid Dominator GT', 28000, 'muscle'], ['gauntlet4', 'Bravado Gauntlet Hellfire', 38000, 'muscle'], ['banshee', 'Bravado Banshee', 42000, 'sports']]
    .map(([model, name, price, kind]) => ({ model, name, price, kind }));
  const state = { cash: 5000, bank: 15000, most: 10, cars: ask.has('none') ? [] : [{ model: 'sultan', name: 'Emperor Sultan', plate: 'K7PX42MD', back: 6000, out: ask.has('out') }, { model: 'bmx', name: 'Tuff BMX', plate: '9HTRW3LA', back: 200, out: false }] };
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
  told.open({
    language: 'en', view: ask.get('view') ?? 'shop', shop: cars, state: structuredClone(state), place: ask.has('glass') ? { right: 4, bottom: 4, width: 34, height: 57.24, round: 0 } : ask.has('phone') ? { right: 5.1, bottom: 5.1, width: 34.28, height: 70.2, round: 3.4 } : null,
    words: {
      shop: 'Shop', cars: 'My cars {0}/{1}', money: 'Cash {0}, bank {1}', close: 'Close', home: 'Back to the phone', outside: 'Outside', buy: 'Buy for {0}', left: 'You keep {0}', short: 'You are {0} short', full: 'Your garage is full: {0} cars',
      out: 'Take out', store: 'Put away', lock: 'Lock', unlock: 'Unlock', find: 'Find', sell: 'Sell for {0}', sell_sure: 'Yes, sell for {0}', inside: 'In the garage', one_out: 'In the garage. Put away the one outside before you take this one', is_open: 'Outside and open', is_locked: 'Outside and locked',
      no_cars: 'You have no cars yet. Choose your first one in the shop', no_shop: 'The shop has nothing to sell',
    },
  });
  if (ask.has('pick')) choose(Number(ask.get('pick')));
  if (ask.has('do')) document.querySelectorAll('#orders button')[Number(ask.get('do'))].click();
}
