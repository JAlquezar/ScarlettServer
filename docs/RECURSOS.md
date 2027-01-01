# Hacer un recurso para Scarlett

Un recurso es una carpeta con scripts y, si hace falta, una página. El servidor se lo envía a los jugadores al entrar: nadie instala nada.
Se escribe en Lua, o en JavaScript, con los nombres de FiveM. Quien venga de allí reconocerá casi todo.

Esta guía hace un recurso pequeño desde cero y después desmonta uno más grande que puedes instalar: el garaje.
English version: [RESOURCES.md](RESOURCES.md).

## El primero: un regalo cada día

`/gift` abre una página con un botón. El servidor da 250 $, una vez al día. Crea la carpeta `my-gift` dentro de `resources`, junto al servidor, con estos cuatro archivos.

**Lo que hay en la carpeta.** Lo que no esté en esta lista no llega a los jugadores.

```lua
-- my-gift/fxmanifest.lua
fx_version 'cerulean'
game 'gta6'
scarlett_dialect 'fivem'

name 'my-gift'
version '1.0.0'

server_script 'server.lua'
client_script 'client.lua'

ui_page 'html/index.html'
files { 'html/index.html' }
```

`scarlett_dialect 'fivem'` hace que los ángulos vayan en grados, como en FiveM. Sin esa línea, `game 'gta6'` usa las unidades de GTA VI: radianes, y salud de 0 a 1.

**El servidor decide.** Sabe quién lo pide y si ya lo tuvo, y mueve el dinero.

```lua
-- my-gift/server.lua
local AMOUNT = 250

local function gift(player)
    local key = 'last:' .. (GetPlayerIdentifierByType(player, 'license') or GetPlayerIdentifier(player, 0))
    local today = os.date('%Y-%m-%d')
    if GetResourceKvpString(key) == today then
        return TriggerClientEvent('my-gift:say', player, 'Come back tomorrow')
    end
    SetResourceKvp(key, today)
    GivePlayerMoney(player, AMOUNT, 'daily gift')
    TriggerClientEvent('my-gift:say', player, ('Here is your $%d'):format(AMOUNT))
end

RegisterNetEvent('my-gift:take', function() gift(source) end)
```

**El lado del jugador** abre la página y lleva los mensajes.

```lua
-- my-gift/client.lua
local function page(open)
    SendNUIMessage({ open = open, text = 'One gift each day' })
    SetNuiFocus(open, open)
end

RegisterCommand('gift', function() page(true) end, false)
RegisterKeyMapping('gift', 'Open the daily gift', 'keyboard', 'F6')

RegisterNUICallback('take', function(_, cb) cb(true) TriggerServerEvent('my-gift:take') end)
RegisterNUICallback('close', function(_, cb) cb(true) page(false) end)

RegisterNetEvent('my-gift:say', function(text) SendNUIMessage({ open = true, text = text }) end)

AddEventHandler('scarlett:focusTaken', function(name)
    if name == GetCurrentResourceName() then page(false) end
end)
```

**La página** es HTML como cualquier otro.

```html
<!-- my-gift/html/index.html -->
<!doctype html>
<meta charset="utf-8">
<style>
  body { margin: 0; height: 100vh; display: grid; place-items: center; background: transparent; font: 2vh sans-serif; }
  main { padding: 4vh; background: #fff; border-radius: 1vh; }
</style>
<main hidden><p></p><button id="take">Take it</button> <button id="close">Close</button></main>
<script>
  const box = document.querySelector('main'), words = document.querySelector('p');
  const tell = name => fetch(`https://${GetParentResourceName()}/${name}`, { method: 'POST', body: '{}' });
  addEventListener('message', ({ data }) => {
    box.hidden = !data.open;
    if (data.text) words.textContent = data.text;
  });
  for (const button of document.querySelectorAll('button')) button.onclick = () => tell(button.id);
  addEventListener('keydown', e => { if (e.key === 'Escape') tell('close'); });
</script>
```

Escribe `/resource reload` y `/resource start my-gift` en la consola del servidor. Dentro del juego, `/gift` o F6. Desde entonces, al guardar un archivo el recurso se reinicia solo.

## Empezar con una plantilla

Escribe una de estas en la consola del servidor. Crea la carpeta, arranca el recurso y te dice cómo abrirlo en el juego.

```
/resource new page my-shop
/resource new page my-shop js
```

| Plantilla | Lo que trae | Lenguajes |
|---|---|---|
| `empty` | Una orden que pregunta al servidor y contesta en el chat. Lo mínimo que necesita un recurso | Lua, JavaScript |
| `page` | Una página con su tecla, F9: un contador que comparten todos y que se guarda | Lua, JavaScript |
| `phone` | Una aplicación del móvil: notas de cada jugador. Usa las mismas piezas que el banco | Lua |

El nombre lleva de 2 a 40 letras minúsculas, números, `-` o `_`. Nunca escribe encima de una carpeta que ya esté.
Abre el `html/index.html` de `page` o de `phone` en un navegador para verlo con datos de muestra, sin el juego. `?lang=es` cambia el idioma.

## Quién hace qué

| | Servidor | Jugador |
|---|---|---|
| Se ejecuta en | El equipo del servidor, una vez | El juego de cada jugador |
| Sirve para | Dinero, permisos, lo que se guarda, quién tiene qué | La página, las teclas, el mapa, lo que se ve |
| Archivos | `server_script`, `server_scripts` | `client_script`, `client_scripts`, `ui_page`, `files` |
| ¿Puede alguien leerlo o cambiarlo? | No | Sí. Nunca te fíes de lo que venga de aquí |

Los `shared_scripts` se ejecutan en los dos lados. Es el sitio de los ajustes y los textos. Ahí nunca va una contraseña.

## Lo que te da Scarlett

| Para | Funciones | Lado |
|---|---|---|
| Órdenes | `RegisterCommand`, `ExecuteCommand`, `RegisterKeyMapping` | Los dos; las teclas, solo el jugador |
| Hablar entre los dos lados | `RegisterNetEvent`, `TriggerServerEvent`, `TriggerClientEvent` | Los dos |
| Dinero, el mismo del panel | `GetPlayerMoney`, `TakePlayerMoney`, `GivePlayerMoney` | Servidor |
| Dinero de un jugador a otro, y entre su efectivo y su banco | `SendPlayerMoney`, `DepositPlayerMoney`, `WithdrawPlayerMoney` | Servidor |
| Guardar cosas | `SetResourceKvp`, `GetResourceKvpString`, `DeleteResourceKvp` | Los dos, cada uno lo suyo |
| Quién es quién | `GetPlayers`, `GetPlayerName`, `GetPlayerIdentifierByType` | Servidor |
| Permisos | `IsPlayerAceAllowed`, y `true` como último valor de `RegisterCommand` | Servidor |
| Estado que ven todos | `GlobalState`, `Player`, `Entity` | Los dos |
| Coches que ven todos | `CreateVehicle`, `DeleteEntity`, `SetVehicleNumberPlateText` | Servidor |
| Cerrar un coche con llave | `ScarlettLockVehicle(coche, true)`, `ScarlettGiveVehicleKey(coche, jugador)`, `ScarlettTakeVehicleKey`, `ScarlettHasVehicleKey` | Servidor |
| Coches aparcados que solo existen si hay alguien cerca | `ScarlettParkVehicle(modelo, x, y, z, rumbo, opciones)`, `ScarlettUnparkVehicle(sitio)`, `ScarlettGetParkedVehicle(sitio)` | Servidor |
| Combustible, de 0 a 100 | `GetVehicleFuelLevel`, `SetVehicleFuelLevel` | Los dos |
| Mapa | `AddBlipForCoord`, `AddBlipForEntity`, `AddBlipForRadius`, `RemoveBlip` | Jugador |
| Cómo es una marca | `SetBlipSprite`, `SetBlipColour`, `BeginTextCommandSetBlipName`, `EndTextCommandSetBlipName`, `SetBlipAsShortRange`, `SetBlipFlashes` | Jugador |
| Destino y ruta | `SetNewWaypoint`, `SetWaypointOff`, `SetBlipRoute` | Jugador |
| Una marca en el suelo | `DrawMarker` en cada fotograma; `CreateCheckpoint` y `DeleteCheckpoint` para un punto de carrera con su luz | Jugador |
| Páginas | `SendNUIMessage`, `RegisterNUICallback`, `SetNuiFocus`, `SetNuiZindex` | Jugador |
| La web | `PerformHttpRequest`, `SetHttpHandler` | Servidor |
| Idioma del jugador | `GetPlayerLanguage` | Jugador |
| Tiempo | `CreateThread`, `Wait`, `SetTimeout`, `GetGameTimer` | Los dos |
| La fecha y la hora de fuera del juego | `os.time`, `os.date`, `GetCloudTimeAsInt`, `GetLocalTime` | Los dos, cada uno con su reloj |
| La hora del juego | `GetClockHours`, `GetClockMinutes`, `GetClockSeconds` | Los dos |
| Otros recursos | `exports`, `GetResourceState`, `GetInvokingResource` | Los dos |

`TakePlayerMoney` devuelve si había bastante y lo cobra de una vez: no hace falta comprobarlo antes. `SendPlayerMoney(de, a, cantidad, motivo)` va de banco a banco, entero o nada.
Cada movimiento que hace un recurso lanza el evento de servidor `scarlett:moneyMoved`, con el jugador, lo que ha cambiado en el efectivo, lo que ha cambiado en el banco, el motivo, el recurso y el otro jugador si lo hay.
`ScarlettParkVehicle` deja un coche parado en un sitio. Aparece cuando un jugador está a 300 metros y desaparece cuando no queda nadie a 400, así que puedes poner cientos: hasta 1024 por recurso. Las opciones son `{ plate = 'ABC 123', fuel = 60, locked = true, refill = 600 }`, y `refill` son los segundos que tarda en haber otro cuando alguien se lo lleva (0, nunca). Al llevárselo, el coche pasa a ser del jugador y salta el evento de servidor `scarlett:parkedVehicleTaken`, con el sitio, el coche y el jugador.
`DrawMarker` con un círculo (tipo 1) o una flecha (2, 20, 21 y 22) es un objeto del juego, con su luz y tapado por las paredes, si su color se parece a rojo, azul, verde, amarillo o blanco y no se mueve. Los demás se dibujan encima de la imagen, como antes. Con `setr scarlett_markers drawn` en `server.cfg`, todos.
`ScarlettGameNotice(tipo, título, línea, segundos)` dice algo con el aspecto del juego. El tipo es `'big'`, `'band'`, `'card'`, `'tip'` o `'line'`, y devuelve `false` si el juego no lo acepta: entonces dilo de otra forma. Uno cada medio segundo por recurso.
Todos los nombres están en [functions-server.txt](compat/functions-server.txt) y [functions-client.txt](compat/functions-client.txt). Si un nombre está ahí, existe; algunos hacen menos que en FiveM, y lo dicen en el registro la primera vez.
Si un recurso de FiveM lleva al personaje a más de 30 metros, Scarlett lo deja en el suelo de ese sitio, o lo devuelve si no hay suelo. Con `scarlett_dialect 'gta6'` no: ahí los sitios son tuyos.

## La lista de jugadores

F2 enseña quién está en el servidor. Tu recurso puede escribir algo junto a un nombre, desde el servidor: `Player(player).state:set('badge', 'Policía', true)`. Con `nil` se quita. Si prefieres otra lista, un recurso tuyo llamado `playerlist` ocupa su sitio.

## El núcleo: menús, dinero, mochila y sitios

Desde Scarlett Server v2.19.0, el recurso `scarlett` viene encendido y hace por ti lo que casi todos los recursos vuelven a escribir. Con dos archivos tienes una tienda entera: un sitio en el mapa, su menú, el cobro, un objeto que se guarda en la mochila y una orden con ayuda en el chat.

```lua
-- my-bakery/fxmanifest.lua
fx_version 'cerulean'
game 'gta6'

dependency 'scarlett'
shared_script '@scarlett/lib.lua'
server_script 'server.lua'
```

```lua
-- my-bakery/server.lua
local PRICE = 12

Scarlett.item('bread', { label = { en = 'Bread', es = 'Pan' }, most = 5, use = function(player)
    Scarlett.notify(player, { en = 'Still warm', es = 'Todavía está caliente' }, 'good')
    TriggerEvent('scarlett:consumed', player, { food = 30 })  -- for the hunger of roleplay
end })

local function buy(player)
    if not Scarlett.money.take(player, PRICE, 'bakery') then
        Scarlett.notify(player, { en = 'You have no money', es = 'No tienes dinero' }, 'bad')
    elseif not Scarlett.bag.give(player, 'bread', 1) then
        Scarlett.money.give(player, PRICE, 'bakery')
        Scarlett.notify(player, { en = 'It does not fit', es = 'No te cabe' }, 'bad')
    end
end

Scarlett.place('bakery', { label = { en = 'Bakery', es = 'Panadería' }, use = function(player)
    return { title = { en = 'Bakery', es = 'Panadería' }, options = {
        { label = { en = 'Bread', es = 'Pan' }, value = Scarlett.cash(PRICE), action = buy },
    } }
end })

Scarlett.command('bread', {
    help = { en = 'Gives bread to somebody', es = 'Da pan a alguien' }, admin = true,
    args = { { name = 'loaves', type = 'number', min = 1, max = 5 }, { name = 'player', type = 'player', optional = true } },
}, function(player, loaves, other)
    Scarlett.bag.give(other or player, 'bread', loaves)
end)
```

Arranca el servidor, entra en el juego, ve a donde quieras la tienda y escribe `/place bakery`. Quien pase por allí verá un círculo y lo abrirá con **E**.

| Función | Qué hace | Lado |
|---|---|---|
| `Scarlett.menu(player, menu)` | Abre un menú, con el aspecto de los del servidor | Los dos |
| `Scarlett.ask(player, question, answer)` | Hace una pregunta: un número o un texto | Los dos |
| `Scarlett.notify(player, text, tone)` | Un aviso. El tono es `'good'`, `'bad'` o nada | Los dos |
| `Scarlett.bar(id, bar)` | Una barra que se llena y se vacía, como la del hambre | Jugador |
| `Scarlett.money.get`, `.take`, `.give` | El dinero del jugador: el de Scarlett, o el de ESX o QBCore si lo hay | Servidor |
| `Scarlett.data.get`, `.set` | Lo que guardas de cada jugador | Servidor |
| `Scarlett.item(id, item)` | Declara un objeto de la mochila | Servidor |
| `Scarlett.bag.count`, `.give`, `.take`, `.all` | Lo que lleva cada uno | Servidor |
| `Scarlett.place(kind, place)` | Declara un tipo de sitio, que el dueño pone con `/place`. Con `colour = { 90, 215, 110 }` e `icon = 52` (el número de un icono del mapa de GTA V) eliges cómo sale en el mapa | Servidor |
| `Scarlett.command(name, about, act)` | Una orden que se explica en el chat y llega ya comprobada | Servidor |
| `Scarlett.hold(player, on)` | Deja a un jugador quieto y con las manos atadas, o lo suelta | Servidor |
| `Scarlett.near(player, metres)`, `.find`, `.where`, `.name`, `.owner` | Quién está cerca, y quién es quién | Servidor |

Del lado del jugador no se escribe `player`: solo hay uno.

**Las opciones de un menú.** `label` es lo que se lee, `note` una segunda línea y `value` lo que va a la derecha. Al elegirla se llama a `action`. Lo que devuelve decide qué pasa después: un menú se abre encima, `false` lo cierra todo, y cualquier otra cosa vuelve a dibujar el mismo. Con `choices` se elige entre varios valores con las flechas de los lados, con `ask` se pide un número o un texto, `danger = true` pide pulsar dos veces y `off = true` la deja a la vista sin poder elegirla.

**Un menú que cambia** es una función que lo devuelve: se llama cada vez que se dibuja. Así el dinero o las existencias salen siempre al día.

- Los menús viven en el servidor. Lo que llega del juego es solo "la opción 2 del menú que te acabo de enseñar", así que nadie puede elegir algo que no tiene delante.
- Vuelve a comprobar en `action` lo que pudo cambiar con el menú abierto. En un sitio del mapa ya se comprueba que el jugador siga allí.
- Los nombres de `Scarlett.data` y de los objetos son de todos los recursos: ponles el tuyo delante, como `bakery:visits`.
- Si se apaga el núcleo (`/base menus off`), se paran con él nuestra ciudad y nuestro rol. Tu recurso sigue: sin el núcleo, `Scarlett.menu` avisa de que falta y el dinero responde que no se ha podido.
- `Scarlett.hold(player, true)` deja quieto a un jugador, sin usar, dar ni comprar nada, como unas esposas. Termina con `false`, y también cuando se para tu recurso.

## En JavaScript

Un archivo que acaba en `.js` se ejecuta como JavaScript, en el servidor y en el juego del jugador. Un recurso puede tener archivos en los dos lenguajes: comparten los eventos, los exports y todo lo demás. Este es el servidor del regalo, y su manifiesto dice `server_script 'server.js'`:

```js
// my-gift/server.js
const AMOUNT = 250;

onNet('my-gift:take', () => {
  const player = source;
  const key = `last:${GetPlayerIdentifierByType(player, 'license') ?? GetPlayerIdentifier(player, 0)}`;
  const today = new Date().toISOString().slice(0, 10);
  if (GetResourceKvpString(key) === today) return emitNet('my-gift:say', player, 'Come back tomorrow');
  SetResourceKvp(key, today);
  GivePlayerMoney(player, AMOUNT, 'daily gift');
  emitNet('my-gift:say', player, `Here is your $${AMOUNT}`);
});
```

| En Lua | En JavaScript |
|---|---|
| `AddEventHandler`, `RegisterNetEvent` | `on`, `onNet`, o los mismos nombres |
| `TriggerEvent`, `TriggerServerEvent`, `TriggerClientEvent` | `emit`, `emitNet`, o los mismos nombres. En el servidor, el jugador va después del nombre del evento |
| `CreateThread` con `Wait` en un bucle | `setTick`, `setInterval`, o `await Wait(500)` en una función `async` |
| `exports('buy', fn)`, `exports.shop:buy(1)` | `exports('buy', fn)`, `exports.shop.buy(1)`. Si el otro contesta más tarde, es una promesa |
| `GlobalState.x`, `Player(id).state`, `Entity(car).state` | Igual |
| `vector3(1, 2, 3)` | `vector3(1, 2, 3)`. Es una lista que además tiene `x`, `y` y `z` |

Las funciones del juego y las de Scarlett se llaman igual en los dos.

**Lo que no hay.** Esto no es Node.js: no hay `require` de módulos, ni `fs`, ni `process`, ni npm. Un recurso de FiveM que venga empaquetado en un archivo sin nada de eso sí funciona.
JavaScript está encendido. `/js off` lo apaga en todo el servidor, y los recursos que lo usan arrancan otra vez sin sus archivos `.js`; `/js on` los devuelve. Los jugadores necesitan el launcher `v2.11.0` o posterior para los scripts de su lado.

## Que el chat explique tus órdenes

Desde Scarlett Server v2.18.0, el chat enseña las órdenes mientras se escriben, con lo que va detrás. Las de tu recurso salen solas, por su nombre. Para que digan qué hacen, explícalas. Con una orden registrada en el servidor, así, y solo la ve quien puede usarla:

```lua
local function explain()
    TriggerEvent('chat:describe', 'shop', { en = 'What there is today', es = 'Lo que hay hoy' })
    TriggerEvent('chat:describe', 'shop give', { en = 'Gives money to somebody', es = 'Da dinero a alguien' }, {
        { name = { en = 'player', es = 'jugador' }, type = 'player' },
        { name = { en = 'amount', es = 'cantidad' }, type = 'number', min = 1, max = 250, optional = true },
    })
end
AddEventHandler('chat:ready', explain)  -- the chat may start after this one
explain()
```

- Cada texto es uno para todos, o uno por idioma, con `en` y `es`.
- `type` es `player` (ofrece los jugadores), `choice` (ofrece `options`, que son textos o `{ value, help }`) o `number`, con `min` y `max`. Sin él, cualquier texto.
- `optional = true` es lo que se puede dejar sin escribir.
- Un cuarto valor en `chat:describe` es el permiso que pide esa forma de la orden, si es distinto del de la orden.
- Una orden registrada del lado del jugador, como `/gift`, se explica allí, con los mismos textos: `TriggerEvent('chat:addSuggestion', '/gift', { en = 'Your gift of today', es = 'Tu regalo de hoy' })`. Lo que va detrás, en un tercer valor. Es el evento de FiveM.

La ayuda avisa, pero no impide nada: tu orden tiene que comprobar igual lo que recibe.

Cada jugador elige cómo ve el chat: `/chat window` o `/chat transparent`, `/chat size`, `/chat time` y `/chat show`. El dueño puede volver al chat que dibuja el launcher con `setr scarlett_chat native`, y al de la página con `setr scarlett_chat page`.

## Páginas

- El fondo es transparente: lo que no pintes es el juego. No pongas `color-scheme` en `html`; si quieres controles oscuros, ponlo en `body`.
- Mide en `vh`. La página ocupa toda la pantalla, y así se ve igual a 1080p y a 4K.
- `SetNuiFocus(true, true)` da a la página el teclado y el ratón. Devuélvelos al cerrarla.
- **Mayús+Escape** quita el control a cualquier página. Escucha `scarlett:focusTaken` y cierra la tuya.
- Cada `RegisterNUICallback` llama a `cb`, aunque no tenga nada que decir.
- Escribe con `textContent`, no con `innerHTML`: el nombre de un jugador puede llevar cualquier cosa.
- Una página lee los archivos de su recurso y solo llama a su recurso.
- Una página puede pedir cosas a internet. Di a quién en el manifiesto: `page_hosts { 'cdn.example.com', '*.example.org' }`. Lo que no esté ahí funciona igual, y queda escrito una vez en el `scarlett_net.log` del jugador.
- Una página no llega a la red de casa del jugador ni a su PC, aunque los nombre. La excepción es tu servidor cuando está ahí, y solo en el puerto de su web. Para pedir algo a un servidor que no está en el mismo PC, el navegador exige `https`. Mientras escribes tu página con el servidor en tu PC, vale también `ui_page 'http://localhost:5173'`.
- Las llamadas entre navegadores (WebRTC) solo salen por un servidor TURN con TCP.
- Con mando: la palanca izquierda mueve el puntero y A hace clic. La cruceta son las flechas, y después de usarla A es Intro. La palanca derecha es la rueda y B es Escape. View y Menu, mantenidos un segundo, quitan el control a cualquier página. A tu página le llegan teclas y clics como los demás: si funciona con el teclado, funciona así. Para escribir hace falta un teclado.
- Un jugador puede no tener páginas (`/nui off` las apaga para todos). `page.lua` del garaje espera tres segundos a que su página diga que está. Si no lo dice, devuelve el teclado y usa el chat.

Para diseñar no hace falta el juego. Las páginas del garaje y del móvil traen datos de muestra para cuando no hay juego: abre [index.html](../bazaar/scarlett-garage/html/index.html) en un navegador, o `index.html?phone=1`.

- Una página de la que no se ve nada deja de pintarse a los tres segundos, así que tenerla abierta no cuesta nada. Sus relojes, su sonido y sus mensajes siguen, y cualquier mensaje o cambio la trae de vuelta. Mientras tanto no se llama a `requestAnimationFrame`: no cuentes el tiempo con él.
- Si una página tiene el control y no se ve nada de ella durante cinco segundos, el jugador recupera las teclas y tu script oye `scarlett:focusTaken`. Con `SetNuiFocusKeepInput(true)` no pasa. `setr scarlett_pages_rest off` apaga las dos cosas.

## Un icono en el móvil

`scarlett-phone` viene dentro del servidor desde la v2.12.0, encendido. Se apaga con `/base scarlett-phone off`. Dibuja el móvil y los iconos; lo que hace cada icono es cosa del recurso que lo añade.

```lua
local function addIcon()
    if GetResourceState('scarlett-phone') ~= 'started' then return end
    exports['scarlett-phone']:AddApp({
        id = 'gift', label = 'Gift', icon = 'money', color = '#8A6A1F', event = 'my-gift:phone',
    })
end
AddEventHandler('scarlett-phone:ready', addIcon)  -- the phone started after this resource
addIcon()                                         -- it was already there
```

`icon` es un nombre de la lista de su `app.js` (`car`, `flag`, `people`, `group`, `money`, `chat`, `map`, `house`, `sun`, `news`, `camera`, `photos`, `sport`, `gear`) o el trazo de un SVG de 24 x 24. Con `order`, los más bajos van primero: los del servidor tienen del 1 al 3, y sin él el tuyo es 100.

Cuando alguien lo toca, el móvil suelta el teclado y le dice a tu evento dónde dibujar. Tu página va en ese sitio, en centésimas del alto de la pantalla. `round` es lo que se redondean las esquinas de abajo:

```lua
AddEventHandler('my-gift:phone', function(place)
    SetNuiZindex(10)  -- over the page of the phone
    SendNUIMessage({ open = true, place = place })
    SetNuiFocus(true, true)
end)
```

```js
for (const [name, size] of Object.entries(data.place)) if (typeof size === 'number') document.documentElement.style.setProperty('--' + name, size + 'vh');
```

```css
main { position: fixed; right: var(--right); bottom: var(--bottom); width: var(--width); height: var(--height); border-radius: 0 0 var(--round) var(--round); }
```

| Para | Usa |
|---|---|
| Volver a los iconos | `exports['scarlett-phone']:Back()`, después de cerrar tu página |
| Guardar el móvil | `exports['scarlett-phone']:Close()` |
| Quitar tu icono | `exports['scarlett-phone']:RemoveApp('gift')`. Si tu recurso se para, se va solo |
| Saber que el móvil se ha ido | El evento `scarlett-phone:closed`, con el `id` de la aplicación |
| Pintar la barra del reloj | `bar = '#123139'` en `AddApp` |
| Usarla andando, en el móvil del juego | `keys = true` en `AddApp`. Está explicado [más abajo](#andar-con-tu-aplicación-abierta) |
| Ocupar el sitio de una del juego | `replaces = 'bank'` en `AddApp`. Está explicado [más abajo](#el-móvil-del-juego) |
| Decir que hay algo nuevo | `exports['scarlett-phone']:Dot('gift', 3)`. Con 0 se quita |
| Abrir otra aplicación | `exports['scarlett-phone']:Open('messages')`. Devuelve si está |

Un icono que solo escribe una orden no necesita código. El dueño del servidor lo añade en `shortcuts`, en el `config.lua` del móvil.

## El móvil del juego

Desde Scarlett Launcher v2.7.0, el icono de `AddApp` sale también en el móvil que saca el personaje, después de los del juego. No tienes que cambiar nada.

Desde la v2.8.0, si lo tocan ahí, tu página se ve **en la pantalla de ese móvil**. Recibes un sitio como siempre y dibujas en él: el launcher lo recorta y lo copia al móvil, y no se ve en ninguna otra parte. El ratón se queda dentro, con un punto como cursor. Al cerrarla o llamar a `Back()` se vuelve a los iconos del juego, y si el personaje guarda el móvil, tu recurso recibe `scarlett-phone:closed`.

Esta parte es nueva y todavía no se ha comprobado en muchas partidas. En la consola del servidor, sin reiniciar (desde la v2.15.0; para que siga al volver a abrirlo, escríbelo en `server.cfg`):

| Orden | Efecto |
|---|---|
| `setr scarlett_phone icons` | Solo los iconos: las páginas se abren en la esquina de la pantalla |
| `setr scarlett_phone off` | Ese móvil, como lo hizo el juego |
| `setr scarlett_phone on` | De fábrica |
| `setr scarlett_phone_game all` | Vuelven todas las aplicaciones del juego, también las que quitamos |
| `setr scarlett_phone_walk off` | Las páginas del móvil usan el ratón y el jugador se queda quieto, como antes de la v2.17.0 |

- **Tamaño.** En ese móvil tu página tiene 34 de ancho y unos 57 de alto. Usa letras de 1,6vh o más: el móvil se ve pequeño en la mano.
- **Si no se puede.** Con un launcher anterior, o si el juego no enseña esa pantalla, la página se abre en la esquina. El registro del jugador dice por qué.
- **Sitio.** El móvil tiene 16 huecos y el juego suele ocupar 14. Si hay más iconos que sitio, uno es "Apps", que abre en esa misma pantalla el móvil de `scarlett-phone` con todos.
- **La tecla M.** Abre el móvil de la pantalla solo si el del juego no puede tener iconos, por ejemplo con un launcher antiguo. Con `both = true` en `game` lo abre siempre.
- **Hacer sitio.** En `game`, en el `config.lua` de `scarlett-phone`, el dueño escribe qué iconos del juego se quitan (`hide`) y cuáles se quedan sin hacer nada (`lock`). Se llaman `settings`, `social`, `houses`, `weather`, `news`, `snapmatic`, `gallery`, `fitness`, `bank`, `camera`, `contacts`, `taxi`, `scooter` y `messages`; otro cualquiera, por su número. Para tener tu `config.lua`, copia la carpeta `base-resources/scarlett-phone` a `resources`: la copia ocupa su lugar, y desde entonces la actualizas tú.
- **Lo del juego que choca.** Desde la v2.18.0 no salen las casas, el taxi ni el patinete, que gastan el dinero de la historia, y el servidor no lo conoce. Si tu aplicación hace lo mismo que una del juego, dilo con `replaces` en `AddApp`: un nombre de la lista de arriba, un número o varios. La del juego se va mientras la tuya está, y vuelve si tu recurso se para. Así lo hacen el banco, los contactos y los mensajes.
- **Cuándo.** Un icono nuevo aparece la próxima vez que se saca el móvil. Quitar uno es inmediato.
- **Dibujo.** Con `picture` en `AddApp`, un PNG de tu recurso (`picture = 'img/taxi.png'`, mira [tus propios dibujos](#tus-propios-dibujos)) o uno de los que tiene el juego: el número que da `ScarlettPhoneIcons()`. Sin él, cada nombre de la lista de `icon` lleva el del juego que le pega, y el resto el de los ajustes.

El móvil que saca un jugador también está en su mano en el juego de los demás, hasta 40 metros y a pie: ven el móvil, y no lo que hay en él. Lo hace el recurso `heldphones`, que tienen todos los servidores, y `/base heldphones off` en la consola lo apaga. Un script lo lee en `Player(number).state.scarlettPhone`: 9 mientras lo mira, 13 con su cámara, 0 y 4 en una llamada, y `nil` sin móvil.

### Andar con tu aplicación abierta

Desde Scarlett Launcher v2.12.0, el jugador puede andar, saltar y mover la cámara con una aplicación abierta en el móvil del juego, igual que con las del juego. Dilo en `AddApp` con `keys = true`. Las que usan el kit ya lo dicen.

- **Las teclas son las del móvil.** Las flechas o la cruceta mueven, Intro o A elige, y R o B vuelve atrás. Tu página las recibe siempre como `ArrowUp`, `ArrowDown`, `ArrowLeft`, `ArrowRight`, `Enter` y `Escape`, también con mando y si el jugador las tiene cambiadas en el runner. No recibe ninguna otra.
- **No hay cursor.** Ten siempre algo elegido y que se vea. Sin `keys = true`, tu página tiene su cursor y el jugador se queda quieto.
- **Escribir.** Mientras el cursor de texto está en un campo, todo el teclado es de la página y el jugador se para. Por eso no pongas el foco en un campo al abrir: espera a que lo elijan con Intro, y quítaselo con Intro o Escape.
- **Cómo se llaman.** El sitio que recibe tu evento trae `keys = { back = 'R', pick = 'ENTER' }`, con las teclas de ese jugador, para escribirlas al pie. Si no viene, es que hay ratón.

Si no quieres depender de `scarlett-phone`, estas son las funciones, todas del lado del jugador. Empiezan por `Scarlett` porque son nuevas y pueden cambiar:

| Función | Qué hace |
|---|---|
| `ScarlettPhoneAdd(id, nombre, evento, dibujo, punto)` | Un icono. El nombre tiene 40 bytes como máximo, sin `~`, `<` ni `>`. `dibujo` es un PNG de tu recurso o uno del juego. `dibujo` y `punto` pueden faltar. Devuelve `true`, o `false` y por qué. Con el mismo `id`, lo cambia |
| `ScarlettPhoneRemove(id)` | Lo quita. Si tu recurso se para, se va solo |
| `ScarlettPhoneDot(id, sí)` | El punto de que hay algo nuevo |
| `ScarlettPhoneIcons()` | Los iconos del juego: `{ id, name, picture }`. Vacía hasta que el móvil haya salido una vez |
| `ScarlettPhoneHide(id, sí)`, `ScarlettPhoneLock(id, sí)` | Un icono del juego se quita, o se queda sin hacer nada |
| `ScarlettPhoneGlass(derecha, abajo, ancho, alto, andar)` | Lo que tus páginas dibujan en ese sitio, en vh, se ve en la pantalla del móvil. Con `andar` a `true`, se usa con las teclas del móvil y sin cursor. Sin nada, termina; también termina solo al guardarse el móvil. Devuelve `true`, o `false` y por qué. La forma de esa pantalla es 9 x 16 |
| `ScarlettPhoneKeys()` | Cómo se llaman las teclas de volver y de elegir de ese jugador |
| `ScarlettPhoneState()` | Si se puede usar, si está fuera, cuántos iconos de los recursos caben (`nil` hasta que haya salido una vez), y todo en una línea para el registro |

```lua
ScarlettPhoneAdd('bank', 'Bank', 'my-bank:touched')
AddEventHandler('my-bank:touched', function(id) print(id .. ' was touched') end)
AddEventHandler('scarlett:gamePhone', function(out) print(out and 'the phone is out' or 'the phone is away') end)
```

Cuando varios recursos añaden iconos, el primero de cada uno va antes que el segundo de cualquiera.

## Una aplicación como las del servidor

El banco, los contactos, los mensajes, el grupo y las carreras están hechos con los mismos cinco archivos. Cópialos de [bazaar/scarlett-bank](../bazaar/scarlett-bank) a tu recurso y tienes el icono, abrir y cerrar, los pedidos al servidor y las piezas para dibujar.

| Archivo | Qué hace |
|---|---|
| `kit.lua` | El lado del jugador. `PhoneApp({ id, label, icon, color, words })` crea el icono y lleva lo que va entre la página y el servidor |
| `kit_server.lua` | El lado del servidor. `PhoneOrders(orders, { state })`: una función por cada cosa que se puede pedir, y una que dice cómo está todo para un jugador |
| `html/kit.js` | La página. `views.home = state => ({ title, body, foot })` es lo que se ve, y `order('buy', { model: 'bmx' })` pide al servidor |
| `html/kit.css` | Las medidas y las piezas: filas, botones, campos. En tu archivo pones `--tint`, el color de detrás del título, `--ground`, el del resto, y `--accent`, el que destaca |
| `html/kit.woff2` | La letra: Roboto, con su licencia abierta (SIL OFL) |

Arriba de cada uno está lo que ofrece. El kit se ocupa de lo que es fácil olvidar: un pedido que llega dos veces se hace una, hay una pausa entre dos órdenes del mismo jugador, nada se escribe como HTML, y se maneja con las flechas, el ratón y el mando.

Estas son las piezas que más trabajo ahorran: unas caras entre las que elegir, una gráfica, unas cifras, una lista por días con un dibujo para cada cosa, y una orden que pregunta dos veces.

```js
views.home = s => ({
  title: say('app'),
  action: press(say('add'), () => go('add'), { icon: 'plus', bare: true }),
  body: [
    strip(s.friends.map(f => ({ name: f.name, here: f.here, press: () => go('friend', f) }))),
    chart(s.prices, { tall: 8 }),
    stats([say('today'), dollars(s.today)], [say('sold'), s.sold]),
    part(dayOf(s.when), dollars(s.total)),
    s.things.map(t => row({ title: t.name, sub: when(t.t), icon: 'car', side: dollars(t.price), press: () => go('thing', t) })),
    row({ title: say('remove'), icon: 'trash', bad: true, sure: say('remove_sure'), press: () => order('remove') }),
  ].flat(),
});
```

Los nombres de los dibujos están en `GLYPHS`, en `kit.js`, y también vale el trazado de un SVG de 24 x 24. Mientras el servidor no contesta, la página enseña ella sola la forma de una lista.

Para que la tuya no se parezca a las demás, cambia los colores en tu `style.css`: están explicados al principio de `kit.css`. Una aplicación clara se hace igual, con `--ink` y `--quiet` oscuros, y `--chosen` también oscuro, porque lo elegido se tiene que ver de lejos. Pon el color de `--tint` en el `bar` de `PhoneApp`: sobre uno claro, el reloj se escribe oscuro.

Abre `html/index.html` del banco en un navegador para verlo con datos de muestra. `?lang=es`, `?view=pay` y los demás están al principio de su `preview.js`.

### De quién es el móvil, y su dinero

Pregúntaselo a `scarlett-phone`, desde el servidor, y tu aplicación funciona igual use lo que use ese servidor para guardar los personajes:

```lua
local phone = exports['scarlett-phone']
print(phone:GetNumber(source), phone:GetName(source))
```

| Export del servidor | Qué da |
|---|---|
| `GetOwner(player)` | De quién es el móvil. Guarda las cosas con esto, y no con el número del jugador, que cambia cada vez. `nil` si todavía no ha entrado |
| `GetNumber(player)`, `GetPlayerByNumber(number)`, `HasOwner(number)` | El número, siempre el mismo. El segundo da el jugador que lo tiene, si está jugando |
| `GetName(player)`, `GetPeople(player)`, `SeesEverybody()` | El nombre que se enseña, y a quién se puede ver sin saber su número: `{ { name, number, near } }` |
| `GetMoney(player)` | `{ cash, bank }` |
| `SendMoney(from, to, amount, why)`, `DepositMoney(player, amount, why)` | De banco a banco, y del efectivo al banco. Devuelven si se ha hecho |

Con [ESX o QBCore](ROL.md) en marcha, todo eso es del personaje y de su dinero: se mueve con las funciones del marco. Sin ellos es el de Scarlett. El dueño lo puede fijar con `setr scarlett_phone_money scarlett` (o `esx`, `qbcore`; de fábrica, `auto`).

Dos eventos del servidor, para no tener que preguntar cada poco:

```lua
AddEventHandler('scarlett-phone:moneyMoved', function(player, cash, bank, why, resource) end)  -- how much each one changed
AddEventHandler('scarlett-phone:character', function(player) end)                              -- somebody chose a character: ask again whose phone it is
```

## El garaje por dentro

![La tienda en la pantalla](img/garage.png) ![La misma página en el móvil](img/garage-phone.png)

Instálalo desde la página "Recursos" del servidor, o léelo en [bazaar/scarlett-garage](../bazaar/scarlett-garage).

| Archivo | En qué fijarse |
|---|---|
| `config.lua` | Los ajustes. El dueño conserva su archivo al actualizar, así que un ajuste nuevo tiene que funcionar cuando falta: `Config.page == false`, no `not Config.page` |
| `server.lua` | `orders`: una función por cada cosa que se puede hacer. El chat y la página acaban en las mismas |
| `page.lua` | Abrir, cerrar, lo que pide la página y el icono del móvil |
| `client.lua` | Las puertas de un coche cerrado, con el estado de la entidad |
| `html/app.js` | La página: enseña lo que dice el servidor y nunca decide un precio |
| `html/preview.js` | Los datos de muestra para el navegador. No está en el manifiesto, así que no llega a los jugadores |

Esto es lo que pasa cuando alguien compra un coche:

```
app.js      order('buy', 'sultan')            the button is off until there is an answer
page.lua    RegisterNUICallback('order')      passes it on, decides nothing
server.lua  scarlett-garage:order             is it one of the orders? is it text? too soon?
            orders.buy                        is it in the shop? is there room? TakePlayerMoney
            scarlett-garage:tell, :state      what happened, and how the garage is now
page.lua    SendNUIMessage                    to the page if it is open; if not, to the chat
app.js      told.notice, told.state           draws it again
```

## La pantalla de carga

Todos los servidores traen una: [bazaar/scarlett-loadscreen](../bazaar/scarlett-loadscreen). Cómo cambiarla está en [bazaar/README.md](../bazaar/README.md). Si haces la tuya, la nuestra se aparta sola. Con varias, `setr scarlett_loadscreen <recurso>` elige.

```lua
-- fxmanifest.lua
loadscreen 'html/index.html'
files { 'html/*' }
```

| Lo que tienes | Qué es |
|---|---|
| `window.nuiHandoverData` | Los datos del servidor, desde el primer momento |
| Mensaje con `eventName: 'loadProgress'` | `loadFraction`, de 0 a 1 |
| `loadscreen_manual_shutdown 'yes'` | La cierras tú, con `ShutdownLoadingScreenNui()` en un script de cliente. A los 3 minutos se cierra sola |
| `loadscreen_cursor 'yes'` | Enseña el ratón, por si hay enlaces |

Sin `loadscreen_manual_shutdown`, se va cuando el jugador ya está en el mundo.

## Un mapa de objetos

Bancos, vallas, una rampa, un mercado: cosas que el juego ya tiene, donde tú quieras. Es un archivo de texto. No necesita script y viaja con el recurso como cualquier otro archivo.

```lua
-- fxmanifest.lua
fx_version 'cerulean'
game 'gta6'
scarlett_maps { 'maps/*.map' }
```

```
scarlett-map 1
# A bench, a table that is turned and two things that are only seen. Then, two lights.
object prop_am_bench_01a 105.5 -220 30.2 heading 90
object prop_am_table_picnic_01a 108 -220 30.2 turn 0 0 45
object prop_am_flagpole_01a 110 -218 30.2 solid no distance 250
object 0xE35F4C932B2E9C3F 112 -218 30.2 solid no
light 105.5 -221 33
light 108 -221 33 color 255 120 80 range 15 power 8 distance 120
# A piece of the city that is in the way, and a part that the game keeps hidden.
hide 0x3505FBFE0F42198F 112.4 -221 30.6 radius 0.5
show int_ufo_1
```

| Lo que escribes | Lo que hace |
|---|---|
| `object` modelo x y z | Una cosa. El modelo es su nombre, o su número como `0x` y 16 cifras |
| `heading` grados, o `turn` x y z | Cómo está girada, de -360 a 360 |
| `solid no` | Se ve, y todos la atraviesan |
| `distance` metros | Desde qué distancia está: 150 si no lo dices, y hasta 300 |
| `light` x y z | Una luz. `color` lleva tres números de 0 a 255; `range` llega a 50 metros, `power` a 20 y `distance` a 200 |
| `hide` modelo x y z | Las piezas de la ciudad con ese modelo que tocan ese lugar ni se ven ni se tocan. `radius` va de 0.1 a 25 metros: 1 si no lo dices |
| `show` nombre | Una parte de la ciudad que el juego tiene y no enseña |
| `#` | El resto de la línea es para ti |

- El servidor lee el mapa al arrancar el recurso y dice en su consola qué línea está mal y por qué. Esa línea se queda fuera y las demás siguen. De un nombre que el juego no tiene avisa el primer jugador que entra.
- Cada jugador solo tiene las cosas que están cerca, hasta 300, y las 32 luces más cercanas. Llegan unas pocas en cada fotograma, y esperan cuando el juego no tiene sitio: `/limits` lo enseña.
- `/piece` en el chat dice qué pieza de la ciudad tienes delante y la línea que la oculta: también queda en el registro del launcher, de donde se puede copiar. `/piece int_ufo_1` dice si el juego tiene una parte con ese nombre.
- Al parar el recurso, la ciudad vuelve a estar como estaba.
- Un archivo lleva hasta 4096 objetos, 1024 luces, 256 piezas ocultas, 64 partes y 1 MB. Las cosas no se mueven: ni se caen ni las empuja nadie.
- `setr scarlett_maps off` en la consola apaga todos los mapas a la vez, y `on` los devuelve. Cada jugador tiene `/maps`, `/maps off` y `/maps on`.

Para hacer uno sin escribir números, siendo administrador usa `/build prop_am_bench_01a` dentro del juego: la cosa va delante de ti, `B` la pone y la ven todos. `/build light 255 120 80` pone una luz, `/build hide` oculta la pieza de la ciudad que miras, `/build remove` quita lo más cercano y `/build save mercado` escribe el archivo para tu recurso. `/base builder off` lo quita.

Un script también puede poner un mapa mientras funciona, para un evento o para la casa de un jugador:

```lua
-- client.lua
local ok, why = ScarlettMapPut('stand', [[
scarlett-map 1
object prop_am_table_plastic_01a 105.5 -220 30.2
light 105.5 -220 33
]])
if why then print(why) end
```

| Función | Lo que hace |
|---|---|
| `ScarlettMapPut(name, text)` | Pone un mapa. Con el mismo nombre ocupa el lugar del anterior, y lo que es igual en los dos no se mueve. Devuelve `true`, o `false` y por qué. Si solo fallan algunas líneas devuelve `true` y cuáles |
| `ScarlettMapRemove(name)` | Lo quita. Al parar el recurso se van todos |
| `ScarlettMapState()` | Cuántos objetos hay ahora y cuántos hay en todos los mapas, y lo mismo de las luces |
| `ScarlettPieceInFront(metres)` | La pieza de la ciudad que mira este jugador: su modelo como lo escribe un mapa, su centro, su tamaño, a qué distancia está y cuántas pantallas tiene su modelo. `nil` si no hay ninguna |
| `CreateModelHide(x, y, z, radius, model, false)` | Oculta piezas de la ciudad hasta `RemoveModelHide` con los mismos valores, o hasta que el recurso pare |
| `RequestIpl(name)` | Enseña una parte de la ciudad, como en FiveM. `RemoveIpl` la oculta e `IsIplActive` dice si está a la vista. Los nombres de GTA V no valen aquí |

## Sonidos

Una campanilla en una puerta, la música de un bar, una alarma que se oye desde la calle. El sonido es un archivo de tu recurso, y cada jugador lo oye desde donde está, más flojo cuanto más se aleja. Salen por los mismos altavoces que la voz.

```lua
-- fxmanifest.lua
fx_version 'cerulean'
game 'gta6'
client_script 'client.lua'
scarlett_sounds { 'sounds/*.ogg' }
```

```lua
-- client.lua
local music = ScarlettPlaySound('sounds/song.ogg', { at = vector3(105.5, -220.0, 30.2), range = 25.0, volume = 0.6, loop = true })
Wait(60000)
ScarlettStopSound(music, 2000)
```

Los archivos son WAV de 16 bits u Opus. Un mp3 o un `.ogg` antiguo (Vorbis) se cambia con [ffmpeg](https://ffmpeg.org), y el servidor te avisa en su consola cuando alguno no vale:

```
ffmpeg -i song.mp3 -c:a libopus -b:a 96k song.ogg
```

| Lo que pides | Qué hace |
|---|---|
| `at` | Dónde está, como `vector3`. Sin él se oye igual desde cualquier sitio |
| `entity` | Va con ese coche, persona o cosa, y acaba con ella |
| `range` | A partir de cuántos metros deja de oírse: de 1 a 300, y 30 si no lo dices |
| `volume` | De 0 a 1 |
| `loop` | Cuando acaba, empieza otra vez |
| `from` | En qué segundo empieza. Así quien llega tarde oye la misma parte que los demás |
| `fade` | Cuántos milisegundos tarda en llegar, y en irse cuando se pausa |
| `paused` | `true` lo deja esperando donde está |

| Función | Qué hace |
|---|---|
| `ScarlettPlaySound(file, options)` | Empieza un sonido y da su número. `@bar/sounds/song.ogg` es el del recurso `bar`. `nil` si no está |
| `ScarlettChangeSound(number, options)` | Cambia lo que digas de un sonido que está puesto, y lo demás se queda |
| `ScarlettStopSound(number, ms)` | Lo acaba, despacio si dices en cuántos milisegundos |
| `ScarlettSoundState(number)` | Su `state` (loading, playing o paused), `seconds`, `length`, `volume` y si se oye desde aquí (`heard`). `nil` cuando ha acabado |
| `ScarlettFindSound(name)` | Qué recurso tiene un sonido con ese nombre, sin su carpeta ni su terminación |

- Para que lo oigan todos, el servidor manda un evento a todos y cada juego lo pone.
- Un archivo lleva hasta 8 MB y 15 minutos. Cada recurso puede tener 32 sonidos puestos, y de todos ellos suenan los 8 que más se oyen.
- Cada jugador tiene `/sounds`, con un número de 0 a 100, por encima de lo que digan los recursos: 0 los apaga. `setr scarlett_sounds off` en la consola apaga los de todo el servidor.
- Un script de FiveM que usa `xsound` o `interact-sound` funciona sin instalarlos: el recurso `sounds`, que tienen todos los servidores, contesta en su lugar con los archivos de tus recursos. Busca `bell` en `sounds/bell.ogg` o `sounds/bell.wav` de cualquiera de ellos. Las direcciones de internet no se oyen; si las necesitas, pon el original en `resources` y se usa ese. `/base sounds off` lo quita.

## Tus propios dibujos

Un PNG de tu recurso puede ser el icono de tu aplicación en el móvil del juego, y una marca del mapa.

```lua
-- fxmanifest.lua
fx_version 'cerulean'
game 'gta6'
client_script 'client.lua'
scarlett_pictures { 'img/*.png' }
```

```lua
-- client.lua
ScarlettPhoneAdd('taxi', 'Taxi', 'my-taxi:open', 'img/taxi.png')
local stop = AddBlipForCoord(105.5, -220.0, 30.2)
SetBlipSprite(stop, 'img/taxi.png')
SetBlipColour(stop, 5)
```

- **Cómo tiene que ser.** Mejor cuadrado, de 8 a 512 puntos por lado y hasta 512 KB. Para un icono sobra con 256 x 256. El servidor te dice en su consola cuándo no vale alguno. Si lo guardaste entrelazado, guárdalo otra vez sin eso.
- **En el mapa solo cuenta la forma.** Lo transparente no se ve y el resto toma el color de la marca, como los iconos del juego. Por eso el fondo tiene que ser transparente: si no, se ve un cuadrado entero.
- **Cuántos.** 32 distintos en el móvil desde que se abrió el juego, y 10 a la vez en el mapa, entre todos los recursos. Los del mapa ocupan el sitio de iconos que el juego tiene y no usa, y esos vuelven cuando tu recurso se para.
- Si un dibujo no se puede usar, el icono lleva el de siempre y la marca se queda como estaba. El registro del jugador dice por qué.
- `@taxis/img/taxi.png` es el del recurso `taxis`.
- `setr scarlett_pictures off` en la consola los apaga para todos, también con el servidor en marcha.

## Fotos del juego

Un recurso puede hacer una foto de lo que ve el jugador: para la cámara de un móvil, una denuncia o un anuncio. En ella solo sale el juego, nunca una página, el chat ni nada más del ordenador.

```lua
-- client.lua
local number, why = ScarlettTakePhoto({ width = 1280, quality = 0.8 })
if not number then return print(why) end
local photo
repeat Wait(0) photo = ScarlettPhoto(number, 'uri') until photo
if photo.data then SendNUIMessage({ picture = photo.data }) else print(photo.why) end
```

| Función | Qué hace |
|---|---|
| `ScarlettTakePhoto(opciones)` | Pide una. `width` va de 64 a 1920 puntos y `quality` de 0.1 a 1. Devuelve su número, o `nil` y por qué no |
| `ScarlettPhoto(numero, forma)` | `nil` mientras no está hecha. Después, una sola vez, su `data`, `width` y `height`, o `why` no ha podido ser. Con `'uri'`, `data` sirve tal cual para el `src` de una imagen de tu página, y sin eso es el archivo JPEG |

- Cada recurso puede hacer una por segundo. El juego admite cuatro sin recoger como máximo, y la que nadie recoge en 20 segundos se tira.
- Un evento lleva hasta 60 KB, y una foto ocupa más. Para tenerla en el servidor, pídela desde allí: `exports['screenshot-basic']:requestClientScreenshot(player, {}, function(err, data) end)`. El recurso `photos`, que tienen todos los servidores, responde en lugar de `screenshot-basic` y la trae a trozos. Siempre es un JPEG, de 240 KB como máximo una vez pasado a letras.
- `requestScreenshotUpload` no hace nada, porque el juego de un jugador no envía archivos a internet. Pídela desde el servidor y envíala desde allí.
- El jugador tiene `/photos`, que dice qué recursos han hecho fotos, y `/photos off`, que no deja hacer ninguna. `setr scarlett_photos off` en la consola las apaga en todo el servidor, y `/base photos off` solo el recurso.

## Una página en un objeto

Una página puede estar en la pantalla de un objeto del mundo: la televisión de un bar, el ordenador de una tienda, un móvil encima de una mesa. Las funciones son las que FiveM llama DUI, y una de Scarlett dice en qué objeto va.

```lua
local tv = CreateObject(model, x, y, z, false, false, false)
local page = CreateDui('html/tv.html', 1280, 720)

CreateThread(function()
    local on, why
    repeat Wait(200) on, why = ScarlettDuiOnObject(page, tv) until on or not DoesEntityExist(tv)
    if not on then return print(why) end
    SendDuiMessage(page, json.encode({ channel = 3 }))
end)

AddEventHandler('onResourceStop', function(name)
    if name == GetCurrentResourceName() then DestroyDui(page) DeleteEntity(tv) end
end)
```

| Función | Qué hace |
|---|---|
| `CreateDui(direccion, ancho, alto)` | Una página de 16 a 4096 puntos por lado. La dirección es un archivo de tu recurso, que va en `files`, o una dirección `https`. Devuelve su número. No se abre nada hasta que está en un objeto |
| `ScarlettDuiOnObject(pagina, objeto, cual)` | La pone en la pantalla de un objeto. Devuelve `true`, o `false` y por qué no. El último dato es para los modelos que tienen varias, desde 0. La misma página puede estar en varios objetos |
| `ScarlettDuiOffObject(pagina, objeto)` | La quita de ese objeto, o de todos si no dices de cuál |
| `ScarlettDuiState(pagina)` | Cómo va: en cuántos objetos está (`on`), si el jugador está cerca de alguno (`near`) y si ha cargado (`loaded`). `drawn` sube mientras el juego la dibuja |
| `SendDuiMessage(pagina, texto)` | La página lo oye como `message`, igual que los de `SendNUIMessage`. Lo que le digas antes de que se abra la espera |
| `SetDuiUrl(pagina, direccion)` | Otra dirección en la misma página |
| `SendDuiMouseMove(pagina, x, y)` | Mueve su ratón, en puntos de la página. No es el del jugador |
| `SendDuiMouseDown(pagina, boton)` | Pulsa `'left'`, `'right'` o `'middle'`. `SendDuiMouseUp` suelta, y `SendDuiMouseWheel(page, 120)` mueve la rueda un paso hacia arriba |
| `DestroyDui(pagina)` | La termina. También termina con tu recurso |

- **El modelo necesita una pantalla.** Mira una cosa de la ciudad y escribe `/piece`: dice si su modelo la tiene. `GetRenderTargetHashOfEntity(object)` lo dice de un objeto que ya tengas, y es 0 si no hay ninguna.
- La página llama a tu script con `fetch`, como una `ui_page`, y tu recurso no necesita tener una.
- Hay hasta 4 páginas en objetos a la vez, entre todos los recursos, y hasta 16 objetos con una. A partir de 80 metros, una página no se dibuja.
- La imagen tiene hasta 1022 x 766 puntos, y una página mayor se hace más pequeña. Cambia hasta 30 veces por segundo.
- Un objeto conserva su pantalla, en negro, cuando se va su página: borra también el objeto. Por eso la página se va primero.
- Cambiar una textura de la ciudad por su nombre (`AddReplaceTexture`) no es posible: `CreateRuntimeTxd` y las que van con ella no hacen nada.
- El jugador tiene `/screens`, que dice qué recursos tienen páginas en objetos, y `/screens off`, que no dibuja ninguna. `setr scarlett_screens off` en la consola las apaga en todo el servidor.

## Preguntar a la web

`PerformHttpRequest(url, function(status, body, headers, problem) end, 'GET')` pregunta a cualquier sitio de internet, y `SetHttpHandler` responde en `http://<servidor>:<puerto>/<tu recurso>/`. Si algo va mal, `status` es 0 o el error, y `problem` dice qué ha pasado.

Un recurso también puede preguntar a **su propio servidor**, con `http://localhost:<puerto del servidor>/<recurso>/`. Para eso no hay que cambiar nada.

Cualquier otro programa de tu ordenador o de tu red, como un bot, un panel o un NAS, está cerrado hasta que el dueño del servidor lo abre. La consola lo dice la primera vez, con la orden que hay que escribir:

```
/web allow localhost:3000
/web allow 192.168.1.20
/web allow 192.168.1.0/24
/web forget localhost:3000
```

Vale un nombre, una dirección o un rango, con puerto o sin él. `/web` enseña los que están abiertos, y `/web allow *` lo abre todo. Se guardan en `WebAllow`, en `server-config.json`. La base de datos del servidor no tiene que ver con esto: un MySQL en casa no necesita permiso.

## Antes de compartirlo

1. **Comprueba en el servidor todo lo que venga de un jugador.** Cualquier evento puede traer cualquier cosa dentro. Quién lo envía se toma de `source`, nunca del mensaje.
2. **No envíes precios ni cantidades desde la página.** Envía lo que quiere, y que el servidor busque el precio.
3. **Pon un límite.** El garaje no atiende dos veces en un cuarto de segundo.
4. **Recoge al parar**, con `onResourceStop`: los coches que creaste, las marcas del mapa, el teclado.
5. **Funciona sin los demás.** Pregunta con `GetResourceState` antes de usar otro recurso. Si no puedes pasar sin él, decláralo con `dependency`.
6. **Di qué ha fallado y qué hacer.** "Guarda el que tienes fuera antes de sacar este" ayuda; "Error" no.

## Encontrar un fallo

- La consola del servidor enseña los errores del servidor con su archivo y su línea, y también los scripts que no cargan en el juego de un jugador.
- Lo que escriben `print` y la página (`console.log`) en el lado del jugador va al archivo `scarlett_net.log` de ese jugador.
- `ScarlettServer.Headless --validate-resources resources` revisa los manifiestos sin abrir el servidor.

El código de esta guía se ejecuta en los tests del servidor (`GuideTests`), así que no es solo un ejemplo.
