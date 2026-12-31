// The side of the player. It runs in the game of each one, and anybody can change it: it asks, it does not decide.
RegisterCommand('my-resource', () => emitNet('my-resource:hello'), false);

onNet('my-resource:hello', (name, many) => {
  emit('chat:addMessage', { args: ['my-resource', Config.hello(name, many)] });
});
