// It opens and closes the page, and carries what goes between the page and the server.
let open = false;

function show(yes) {
  open = yes;
  SetNuiFocus(yes, yes);  // the keyboard and the mouse, for the page or for the game
  const language = Texts[GetPlayerLanguage()] ? GetPlayerLanguage() : 'en';
  SendNUIMessage({ type: 'show', open: yes, language, words: Texts[language] });
  if (yes) emitNet('my-resource:look');
}

RegisterCommand('my-resource', () => show(!open), false);
RegisterKeyMapping('my-resource', 'my-resource', 'keyboard', 'F9');

// What the page asks for. Always answer, although there is nothing to say.
RegisterNuiCallback('add', (_, answer) => { emitNet('my-resource:add'); answer(true); });
RegisterNuiCallback('close', (_, answer) => { show(false); answer(true); });

onNet('my-resource:total', (total, last) => SendNUIMessage({ type: 'total', total, last }));

// Shift+Escape takes the control from any page. Then this one closes.
on('scarlett:focusTaken', (name) => { if (name === GetCurrentResourceName() && open) show(false); });
