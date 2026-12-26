// Scarlett: demostración de pantalla de carga (Apache-2.0).
const by = id => document.getElementById(id);
const given = window.nuiHandoverData || {};
if (given.name) by('hello').textContent = `Hola, ${given.name}`;

window.addEventListener('message', ({ data }) => {
  if (data.eventName === 'vimpServer') by('server').textContent = data.hostname || 'Entrando';
  if (data.eventName === 'loadProgress') by('bar').style.width = `${Math.round(data.loadFraction * 100)}%`;
  if (data.eventName === 'onLogLine') by('step').textContent = `Recursos: ${data.message}`;
});
