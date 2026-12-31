// The side of the server. It runs once, and the players cannot read this file: what matters is decided here.
onNet('my-resource:hello', () => {
  const player = source;  // who sent it, said by the server. Never take it from what comes inside the message
  emitNet('my-resource:hello', player, GetPlayerName(player), GetNumPlayerIndices());
});
