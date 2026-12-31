// One number for everybody. The page only asks to add one: this file says who can, and how much there is.
let total = GetResourceKvpInt('total'), last = GetResourceKvpString('last');
const lately = new Map();

onNet('my-resource:look', () => emitNet('my-resource:total', source, total, last));

onNet('my-resource:add', () => {
  const player = source, now = GetGameTimer();
  if (now - (lately.get(player) ?? -Config.pause) < Config.pause) return;
  lately.set(player, now);
  [total, last] = [total + 1, GetPlayerName(player)];
  SetResourceKvpInt('total', total);
  SetResourceKvp('last', last);
  emitNet('my-resource:total', -1, total, last);  // -1 is everybody
});

on('playerDropped', () => lately.delete(source));
