// Scarlett: demostración de páginas (Apache-2.0).
const $ = id => document.getElementById(id);
const call = (name, data = {}) => fetch(`https://${GetParentResourceName()}/${name}`, { method: 'POST', body: JSON.stringify(data) }).then(r => r.json());

window.addEventListener('message', ({ data }) => {
  if (data.type === 'open') {
    $('hello').textContent = `${data.name}, has entrado ${data.visits} veces con la demostración.`;
    $('walk').setAttribute('aria-pressed', 'false');
    document.body.classList.add('open');
    $('text').focus();
  } else if (data.type === 'close') document.body.classList.remove('open');
});

$('text').addEventListener('input', async event => { $('echo').textContent = await call('echo', { text: event.target.value }); });
$('greet').addEventListener('click', () => call('greet'));
$('walk').addEventListener('click', async () => { $('walk').setAttribute('aria-pressed', await call('walk')); });
$('close').addEventListener('click', () => call('close'));
window.addEventListener('keydown', event => { if (event.key === 'Escape') call('close'); });

// La barra se mueve sola: si va a tirones, la página llega tarde al fotograma.
let last = performance.now(), frames = 0;
function step(now) {
  frames++;
  $('dot').style.transform = `translateX(${(Math.sin(now / 700) + 1) / 2 * ($('track').clientWidth - 40)}px)`;
  if (now - last >= 1000) { $('fps').textContent = `${frames} imágenes por segundo.`; last = now; frames = 0; }
  requestAnimationFrame(step);
}
requestAnimationFrame(step);
