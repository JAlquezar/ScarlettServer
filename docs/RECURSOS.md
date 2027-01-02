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

## Probar tu recurso sin el juego

`/resource test my-shop` prueba un recurso en el servidor, aparte: con jugadores que no existen, con una copia de sus archivos y sin tocar lo que hay guardado. Los jugadores que estén dentro no notan nada. En unos segundos dice:

- las funciones que tu recurso llama y no existen, o que no hacen nada, con el archivo y la línea;
- los archivos que faltan y el Lua mal escrito, también el del lado del jugador;
- los errores al arrancar, al entrar un jugador, al salir y al parar;
- si pasan tus pruebas.

Las pruebas son archivos Lua que nombras en el manifiesto con `scarlett_test 'tests/*.lua'`. Las plantillas `empty` y `page` ya traen una. Cada prueba empieza con un jugador dentro:

```lua
test('the shop takes the money', function(player)
    player:says('/shop bread')
    equal(player:hears('my-shop:bought'), 'bread')
end)
```

| Para | Escribe |
|---|---|
| Que alguien escriba una orden | `player:says('/shop bread')` |
| Que su juego envíe un evento | `player:emits('my-shop:buy', 'bread')` |
| Esperar lo que le llega, o comprobar que no le llega | `player:hears(event)`, `player:hearsNothing(event)` |
| Lo que su juego contesta a `TriggerClientCallback`, y lo que recibe cuando pregunta él | `player:answers('name', function(...) return 1 end)`, `player:asks('name', ...)` |
| Ponerlo en un sitio, o en un coche | `player:goes(x, y, z)`, `player:sits(vehicle)` |
| Que entre otro, también con un rol | `join('Leo')`, `join('Eva', 'admin')` |
| Que se vaya | `player:leaves()` |
| Que pase una hora | `skip(3600000)` |
| Abrir una página de tu recurso (`SetHttpHandler`) | `local status, body = visit('my-shop/list')` |
| Comparar | `equal(got, want)` |

Dentro de una prueba también puedes llamar a cualquier función del servidor. El número de un jugador es `player.number`. Hay ejemplos de todas en [REFERENCE-SERVER.md](compat/REFERENCE-SERVER.md).

Lo que no hace: el lado del jugador se lee y no se ejecuta, porque necesita el juego. Y las peticiones a internet no salen. Para usarlo en tu repositorio, sin abrir un servidor: `ScarlettServer.Headless --test-resource my-shop`. Termina con 0 si no hay nada mal, y con 1 si lo hay.

## Probar una función

Instala `scarlett-try` desde el Bazar y, como administrador, escribe en el chat:

- `/try GetEntityCoords(me)` la ejecuta en tu juego y dice qué contesta. `me` eres tú, `car` el coche en el que vas y `at` dónde estás.
- `/tryserver GetPlayers()` la ejecuta en el servidor. También vale en la consola.
- `/tryat 2 GetEntityHealth(me)` la ejecuta en el juego del jugador 2.

Lo que deja una línea está ahí para la siguiente: `/try mine = CreateVehicle(...)` y luego `/try DeleteEntity(mine)`. Todo queda también en el registro. Quien pueda usar estas órdenes puede hacer cualquier cosa, así que no se las des a nadie más: son `command.try`, `command.tryserver` y `command.tryat`.

## Con un asistente

`ScarlettServer.exe --mcp` deja que un asistente como Claude trabaje con tu servidor: lo arranca y lo cierra, escribe en su consola, lee lo que dice, crea un recurso desde una plantilla, lo prueba, y busca en estas guías y en la lista de funciones. Habla el Model Context Protocol, y no hay que instalar nada más. En Linux es `ScarlettServer.Headless --mcp`. En los ajustes de tu asistente:

```json
{ "mcpServers": { "scarlett": {
    "command": "C:\\Scarlett\\ScarlettServer.exe",
    "args": ["--mcp", "--profile", "tests"]
} } }
```

En Claude Code es una línea: `claude mcp add scarlett -- C:\Scarlett\ScarlettServer.exe --mcp --profile tests`.

- `--profile tests` le da un servidor suyo, con su carpeta en `profiles/tests`. Usa uno así, y no el de tus jugadores: quien usa el asistente tiene la consola entera.
- Con `--start-server` el servidor arranca al momento. Sin eso, lo arranca el asistente cuando lo necesita. Se cierra con el asistente.
- No abre ninguna puerta a la red. Las claves de tus ajustes salen tapadas en lo que lee.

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
| Tablas de una base de datos | `MySQL.query.await`, `MySQL.insert.await` y las demás de oxmysql, con `server_script '@oxmysql/lib/MySQL.lua'` | Servidor |
| Archivos de la carpeta del recurso | `LoadResourceFile`, `SaveResourceFile`, `ListResourceFiles`, `RenameResourceFile`, `DeleteResourceFile` | Servidor; leer, los dos |
| Partir el código en archivos | `require 'carpeta.archivo'`; con los de otro recurso, `require '@otro/archivo'` | Los dos |
| Quién es quién | `GetPlayers`, `GetPlayerName`, `GetPlayerIdentifierByType` | Servidor |
| Permisos | `IsPlayerAceAllowed`, y `true` como último valor de `RegisterCommand` | Servidor |
| Estado que ven todos | `GlobalState`, `Player(id).state`, `Entity(id).state` | Los dos |
| Lo que solo puede saber un jugador | `Player(id).private` en el servidor, `LocalPlayer.private` en su juego | Lo escribe el servidor |
| Cada cuánto puede llegar un evento | `SetNetEventLimit(evento, porSegundo, deGolpe, bytes)` | Servidor |
| Una palabra que nadie adivina | `GetRandomToken(largo)` | Servidor |
| El tiempo, la hora y la calle | `SetServerWeather`, `SetServerTime`, `SetServerTraffic`, `SetServerPeds`, `SetServerCops`, `GetServerWorld` | Servidor |
| Coches que ven todos | `CreateVehicle`, `DeleteEntity`, `SetVehicleNumberPlateText` | Servidor |
| La pintura y las piezas de un coche | `ScarlettGetVehicleLook(coche)` da un texto para guardarlo, o nil si va como de fábrica. `ScarlettSetVehicleLook(coche, texto)` se lo vuelve a poner | Servidor |
| Cerrar un coche con llave | `ScarlettLockVehicle(coche, true)`, `ScarlettGiveVehicleKey(coche, jugador)`, `ScarlettTakeVehicleKey`, `ScarlettHasVehicleKey` | Servidor |
| Coches aparcados que solo existen si hay alguien cerca | `ScarlettParkVehicle(modelo, x, y, z, rumbo, opciones)`, `ScarlettUnparkVehicle(sitio)`, `ScarlettGetParkedVehicle(sitio)` | Servidor |
| Objetos y personas que no se mueven del sitio | `ScarlettPlaceObject(modelo, x, y, z, rumbo, opciones)`, `ScarlettPlacePed(modelo, x, y, z, rumbo, opciones)`, `ScarlettMovePlaced(número, x, y, z, rumbo)`, `ScarlettActPlaced(número, { scenario = 'nombre' })`, `ScarlettGetPlaced(número)`, `ScarlettRemovePlaced(número)` | Servidor |
| Personajes que andan, conducen y pelean | `CreatePed(tipo, modelo, x, y, z, rumbo)`, `ScarlettPedTasks(personaje, pasos, opciones)`, `ScarlettGetPedTask(personaje)`, y las de FiveM: `TaskGoToCoordAnyMeans`, `TaskEnterVehicle`, `TaskVehicleDriveToCoord`, `TaskCombatPed`, `ClearPedTasks`... | Servidor |
| Los coches de la calle, los de nadie | `ScarlettGetStreetCars(x, y, z[, metros])`, `ScarlettStopStreetCar(coche)`, `ScarlettFreeStreetCar(coche)`, `ScarlettWatchStreet(encendido)`, `GetEntityPopulationType(entidad)` | Servidor |
| Un objeto en la mano de alguien o en un vehículo | `ScarlettAttachObject(quién, modelo, hueso, x, y, z, inclinación, ladeo, giro)` | Servidor |
| Un fuego que ven todos | `ScarlettStartFire(x, y, z, alcance, opciones)` | Servidor |
| Cargar con un jugador | `ScarlettAttachPlayer(jugador, quién, hueso, x, y, z, inclinación, ladeo, giro)`, `ScarlettDetachPlayer(jugador)`, `ScarlettGetPlayerCarrier(jugador)` | Servidor |
| Combustible, de 0 a 100 | `GetVehicleFuelLevel`, `SetVehicleFuelLevel` | Los dos |
| Estrellas de búsqueda, de 0 a 6 | `GetPlayerWantedLevel(jugador)`, `SetPlayerWantedLevel(jugador, estrellas, false)`, `ClearPlayerWantedLevel(jugador)` | Los dos |
| Cuántas estrellas puede haber | `ScarlettSetMaxStars(jugador, estrellas)`, `ScarlettAddPoliceArea(x, y, z, metros, estrellas)`, `ScarlettRemovePoliceArea(zona)` | Servidor |
| Las tiendas del juego | `ScarlettCloseGameShops(jugador, true)`, `ScarlettSetShopPrice(cosa, dólares)` | Servidor |
| Los sistemas de la historia | `ScarlettSetWorldSystem(jugador, 'ATMs', false)` | Servidor |
| El personaje que guarda el servidor | `ScarlettGetCharacter(jugador)`, `ScarlettSaveCharacter(jugador, cuerpo, modelo, piezas)`, `ScarlettCreatorSettings()` | Servidor |
| Las puertas de los edificios | `ScarlettLockDoors(jugador, x, y, z, metros, true)` | Servidor |
| Las calles de una dimensión | `ScarlettSetPopulation(dimensión, tráfico, gente, policía)` | Servidor |
| Una plaza o una calle con otra cantidad | `ScarlettAddPopulationArea(x, y, z, metros, tráfico, gente[, dimensión])`, `ScarlettRemovePopulationArea(número)` | Servidor |
| La calle más cercana, su sentido y su nombre | `GetClosestVehicleNodeWithHeading(x, y, z)`, `ScarlettGetStreet(x, y, z)`, `ScarlettFindStreetSpot(x, y, z[, mínimo, máximo])` | Cliente |
| Los bancos, las sillas y los sitios para apoyarse que tiene la ciudad | `ScarlettFindSeat(sitio, metros, qué)`, `ScarlettUseSeat(sitio, qué)`, `ScarlettLeaveSeat(rápido)` | Cliente |
| Que nadie vea a un jugador | `ScarlettHidePlayer(jugador, true)`, `ScarlettIsPlayerHidden(jugador)` | Servidor |
| Quién mató a quién | `AddEventHandler('scarlett:playerKilled', function(victima, asesino) end)`. Sin el segundo si no fue un jugador | Servidor |
| Que nadie haga daño a un jugador, ni él a los demás | `ScarlettSetPlayerSafe(jugador, true)`, `ScarlettIsPlayerSafe(jugador)` | Servidor |
| El clima de todos | `ScarlettSetWeather('rain', segundos)`, `ScarlettGetWeather()` | Servidor |
| La hora de todos | `ScarlettSetTime(hora, minuto, ritmo)`, `GetClockHours()` | Servidor |
| Mapa | `AddBlipForCoord`, `AddBlipForEntity`, `AddBlipForRadius`, `RemoveBlip` | Jugador |
| Cómo es una marca | `SetBlipSprite`, `SetBlipColour`, `BeginTextCommandSetBlipName`, `EndTextCommandSetBlipName`, `SetBlipAsShortRange`, `SetBlipFlashes` | Jugador |
| Muchas placas con letras en el mapa grande | `ScarlettMapPlates(lista, opciones)` | Cliente |
| En qué partes del mapa hay calles | `ScarlettGetStreetGrid(x, y, lado, columnas, filas)` | Cliente |
| Destino y ruta | `SetNewWaypoint`, `SetWaypointOff`, `SetBlipRoute` | Jugador |
| Una marca en el suelo | `DrawMarker` en cada fotograma; `CreateCheckpoint` y `DeleteCheckpoint` para un punto de carrera con su luz | Jugador |
| Pintar un coche y cambiar sus piezas | `SetVehicleColours`, `SetVehicleCustomPrimaryColour`, `SetVehicleMod`, `SetVehicleLivery`; qué admite, `GetVehicleSlots` y `GetVehicleSlotParts` | Jugador; pintar, también el servidor |
| La radio de un coche, que oye quien esté cerca | `SetVehRadioStation`, `IsVehicleRadioOn`, `GetVehicleRadioStation` | Jugador |
| Páginas | `SendNUIMessage`, `RegisterNUICallback`, `SetNuiFocus`, `SetNuiZindex` | Jugador |
| La web | `PerformHttpRequest`, `SetHttpHandler` | Servidor |
| Idioma del jugador | `GetPlayerLanguage` | Jugador |
| Tiempo | `CreateThread`, `Wait`, `SetTimeout`, `SetInterval`, `ClearInterval`, `GetGameTimer` | Los dos |
| La fecha y la hora de fuera del juego | `os.time`, `os.date`, `GetCloudTimeAsInt`, `GetLocalTime` | Los dos, cada uno con su reloj |
| La hora del juego | `GetClockHours`, `GetClockMinutes`, `GetClockSeconds` | Los dos |
| Otros recursos | `exports`, `GetResourceState`, `GetInvokingResource` | Los dos |

`TakePlayerMoney` devuelve si había bastante y lo cobra de una vez: no hace falta comprobarlo antes. `SendPlayerMoney(de, a, cantidad, motivo)` va de banco a banco, entero o nada.
Cada movimiento que hace un recurso lanza el evento de servidor `scarlett:moneyMoved`, con el jugador, lo que ha cambiado en el efectivo, lo que ha cambiado en el banco, el motivo, el recurso y el otro jugador si lo hay.
`ScarlettParkVehicle` deja un coche parado en un sitio. Aparece cuando un jugador está a 300 metros y desaparece cuando no queda nadie a 400, así que puedes poner cientos: hasta 1024 por recurso. Las opciones son `{ plate = 'ABC 123', fuel = 60, locked = true, refill = 600 }`, y `refill` son los segundos que tarda en haber otro cuando alguien se lo lleva (0, nunca). Al llevárselo, el coche pasa a ser del jugador y salta el evento de servidor `scarlett:parkedVehicleTaken`, con el sitio, el coche y el jugador.
`ScarlettPlaceObject` y `ScarlettPlacePed` ponen algo para todos, también para quien entre después, y dan su número. Cada juego lo hace cuando su jugador se acerca (120 metros un objeto, 80 una persona), así que puedes poner cientos: hasta 1024 por recurso. Las opciones de los dos son `{ bucket = 5, sight = 60 }`, la dimensión y desde cuántos metros se ve, hasta 250. Un objeto admite además `pitch`, `roll` y `solid = false`, para atravesarlo; una persona, `scenario = 'nombre'` o `clip = { 'diccionario', 'clip' }`, que repite. La escena puede ser el número de una de este juego, `'0x087CD49C'`, o `'hands'`, con las manos arriba; `ScarlettActPlaced` la cambia sin hacer otra vez a la persona, y sin nada más la termina. La `z` de una persona es la que da `GetEntityCoords` con un jugador de pie en ese sitio. No se mueven, a esas personas no les pasa nada, y se quitan al parar tu recurso. Para que se puedan elegir mirándolos, `Scarlett.target('puesto', { placed = número, label = 'Comprar', use = ... })`. En los scripts del jugador, `ScarlettPlacedEntity(número)` da lo que es en su juego, o 0 si está lejos.
`ScarlettPedTasks` le dice a un personaje de `CreatePed` lo que tiene que hacer, paso a paso: `ScarlettPedTasks(personaje, { { go = vector3(10.0, 20.0, 5.0), run = true }, { enter = coche, seat = -1 }, { drive = vector3(900.0, 40.0, 6.0), car = coche, speed = 20.0 }, { leave = true } })`. Devuelve `true`, o `false` y por qué no. La lista se queda en el servidor: la hace el juego que tenga cerca al personaje, otro la sigue por donde iba si ese se va, y sin nadie cerca espera. Cada paso dice una cosa:
- A un sitio (`vector3`) o a alguien (un jugador con `GetPlayerPed`, o un personaje): `go` andando, con `run` o `sprint`; `drive` en coche, con `car` y `speed` en metros por segundo; `look`; y `flee`, que huye.
- Con alguien: `follow` va detrás, `protect` además pelea con quien le ataque, y `attack` le ataca. Con `ride = true`, los dos primeros suben también a su coche.
- Con un coche: `enter`, con `seat` (-1 conductor; sin él, el primero libre) y `warp = true` para aparecer sentado; `cruise`, que conduce sin rumbo; `pull`, que va al lado de la calle y se para; y `leave`.
- En el sitio: `stay`, `hands`, `cower` y `wander`, con `true` o los milisegundos; `scenario = 'nombre'`; y `clip = { 'diccionario', 'clip' }`, con `loop = true` para repetirlo.
`near` son los metros a los que ha llegado, a los que va detrás o a los que ya está a salvo. `ms` es cuánto dura lo que no acaba solo, y en lo demás, cuánto puede tardar. Las opciones son `{ loop = true }`, que empieza otra vez al acabar, y `{ reacts = true }`, que le deja asustarse por su cuenta. Una lista vacía o `ClearPedTasks` lo para. Son 32 pasos como mucho.
El servidor cuenta cómo va con el evento `scarlett:task`: el personaje, `'step'`, `'done'`, `'failed'` o `'dead'`, el número del paso, su palabra y, si ha fallado, por qué: `'gone'` (ya no está ese coche o esa persona), `'time'`, `'blocked'`, `'seat'`, `'scenario'` o `'clip'`. `ScarlettGetPedTask` da la palabra, el paso y cuántos hay. Las funciones de FiveM dan una lista de un solo paso. Sus números para la forma de conducir son los de GTA V y no se usan: aquí conducen como el tráfico. Un personaje de un recurso se queda donde lo pones hasta que le digas algo, y el arma de `GiveWeaponToPed` va con él de un juego a otro. Mira `scarlett-escort`, en el Bazar.

A los coches del tráfico también se les manda. `ScarlettGetStreetCars(x, y, z, 45)` da los que conduce alguien de la calle, el más cercano primero y hasta 16: `{ { car, driver, at, distance, busy }, ... }`. `ScarlettStopStreetCar(coche)` hace que uno vaya al lado de la calle, se pare y espere, y devuelve `true` y quién lo conduce, o `false` y por qué. Desde ahí, quien conduce es un personaje como los demás: `ScarlettPedTasks(conductor, { { drive = sitio, car = coche, speed = 12.0 } })` lo manda a un sitio, y `{ { leave = true }, { hands = true } }` lo baja con las manos arriba. `ScarlettFreeStreetCar(coche)` lo termina: quien se bajó vuelve a subir, y es tráfico como el resto. Cualquiera de la calle acepta una lista de la misma forma. Nadie los quita mientras los tienes, y la orden sigue si cambia el juego que los mueve. Un recurso tiene hasta 24 a la vez, cada uno de un solo recurso, y los suelta al pararse, a los 30 segundos sin nadie cerca y a los diez minutos sin nada nuevo que hacer. La policía que persigue a un jugador no obedece.
La calle de un jugador que está solo no se registra, porque nadie más la vería. `ScarlettGetStreetCars` la pide hasta que el recurso se para, y también `ScarlettWatchStreet(true)`, que te hace falta si partes de un personaje de la calle y no de un coche. `GetEntityPopulationType(entidad)` es 5 en lo que la calle tiene por sí sola y 7 en lo que hizo un recurso. La orden `/fullsync tasks off` apaga todo esto con el servidor en marcha.

`ScarlettAttachObject` cuelga un objeto de un jugador (`GetPlayerPed(jugador)`) o de un vehículo, y lo ven todos. El hueso es su número de FiveM (57005, la mano derecha) o, en un vehículo, su nombre. Ocho como mucho en cada uno, a menos de 5 metros. Lo que un script del jugador cuelga de su propio cuerpo con `CreateObject(modelo, x, y, z, true)` y `AttachEntityToEntity`, como en FiveM, también lo ven los demás: seis como mucho.
`ScarlettStartFire` enciende un fuego que sigue hasta que lo quites con `ScarlettRemovePlaced` o pasen los segundos: `{ gas = true, seconds = 60, bucket = 5 }`. El alcance va de 0 a 25, y hay 64 fuegos como mucho entre todos los recursos.

`ScarlettAttachPlayer` cuelga a un jugador de otro (`GetPlayerPed(otro)`) o de un vehículo, y lo ven todos. Responde `true`, o `false` y por qué. Cada jugador carga con uno, un vehículo con cuatro, y nunca a quien va sentado en un vehículo. Tienen que estar a menos de 10 metros y en la misma dimensión. Acaba con `ScarlettDetachPlayer`, y también solo si uno se va, sube a un vehículo, cambia de dimensión o acaba lejos: el servidor lanza entonces `scarlett:playerDetached` (jugador, quién lo llevaba, por qué). Pregunta antes al otro jugador: `scarlett-roleplay` lo trae hecho, con `/carry`. Lo que un script del jugador hace con su propio cuerpo con `AttachEntityToEntity`, como en FiveM, también lo ven los demás.

`SetPedToRagdoll` y `SetPedToRagdollWithFall` hacen caer a un jugador, desde el servidor o desde su propio juego, diez segundos como mucho. Lo ven los demás. Dentro de un vehículo no se cae nadie.
En `ScarlettSetMaxStars`, el jugador -1 son todos, y sin estrellas quita lo que tu recurso había puesto. Una zona sin estrellas no tiene policía. Gana siempre el número más bajo, y al parar tu recurso se va lo suyo.
El servidor lanza `scarlett:starsChanged` (jugador, estrellas, las de antes) y `scarlett:playerArrested` (jugador, estrellas que tenía) cuando la policía del juego lo detiene: el juego lo suelta sin estrellas, y tu recurso decide qué le cuesta. Las mismas estrellas solo se cuentan una vez, aunque el juego repita la detención. `scarlett-roleplay` le cobra una multa y lo lleva a la calle de una comisaría.
`ScarlettCloseGameShops` cierra todas las tiendas del juego, y con ellas los surtidores de sus gasolineras, para un jugador o para todos (-1). Se abren otra vez con `false`, o al parar tu recurso; quien esté en la puerta tiene que irse y volver. Para cambiar un precio, míralo en la tienda y pregunta, en un script del jugador, qué cuesta eso con `ScarlettFindShopItems(45)`: los números que da son los de `ScarlettSetShopPrice('1a2b3c4d', 150)`. Sin los dólares, cuesta lo que dice el juego. Las armerías tienen además una lista propia, que no cambia.
Cada bocado y cada trago de la comida del juego lanza `scarlett:itemConsumed`: en el servidor con el jugador, `'food'`, `'drink'` o `'alcohol'`, y el número de la cosa; en el juego, sin el jugador. Lo dice el juego de ese jugador, así que úsalo para el hambre y no para dar dinero. `scarlett-roleplay` lo cuenta para el hambre y la sed.
En un servidor no empieza ninguna misión de la historia. Lo que la historia deja en la calle se apaga y se enciende con `ScarlettSetWorldSystem`, para un jugador o para todos (-1), y vuelve si no pones el último valor o al parar tu recurso. Los nombres son `ATMs`, `Rentals`, `Shops`, `PlayerVehicles`, `FenceContact`, `RealEstate`, `Collectibles`, `ActivityLocations`, `Basketball`, `Stunts`, `PhotoOps`, `Enterprises`, `AmbientMisc` y `EntityInteractions`: son los que usa el juego, y lo que quita cada uno todavía no se ha mirado uno por uno.
`ScarlettSetPopulation` dice cuánto tráfico y cuánta gente hay en una dimensión, de 0 a 1,5, y si hay policía. Con `nil` es lo que diga el servidor, y con los tres en `nil`, o al parar tu recurso, queda como antes. Para un interior o una carrera, lleva al jugador a una dimensión suya con `SetPlayerRoutingBucket(jugador, 5)` y déjala vacía con `ScarlettSetPopulation(5, 0, 0, false)`: la calle de los demás sigue igual de llena. Sin policía tampoco hay estrellas. `SetRoutingBucketPopulationEnabled(5, false)`, de FiveM, quita el tráfico y la gente.

`ScarlettAddPopulationArea` hace lo mismo en un solo sitio, como la plaza de un concierto o una calle cortada, y devuelve un número para quitarlo con `ScarlettRemovePopulationArea`. Con `nil` en el tráfico o en la gente, eso queda como alrededor. Con 0 no aparece nada dentro, y lo que había de la calle se retira. Las cantidades entre medias solo se notan en zonas de más de 60 metros, porque el juego reparte el tráfico alrededor de cada jugador. Hay 64 zonas por recurso y 128 en total, de hasta 5000 metros, y se van con tu recurso. En el cliente, `AddPopMultiplierSphere` y `AddPopMultiplierArea`, de FiveM, lo hacen solo para ese jugador.

En el cliente, `GetClosestVehicleNode`, `GetClosestVehicleNodeWithHeading`, `GetNthClosestVehicleNode`, `GetNthClosestVehicleNodeWithHeading` y `GetRandomVehicleNode` buscan puntos de las calles cargadas, hasta 300 metros, con el sentido del tráfico y los carriles. `GetPointOnRoadSide` da el bordillo. `ScarlettGetStreet(x, y, z)` devuelve el nombre de la calle y el de la que la cruza, en el idioma del jugador. Para hacer aparecer un coche cerca sin que se vea, `local sitio, rumbo, oculto = ScarlettFindStreetSpot(x, y, z, 55, 115)` da un punto libre de una calle a esa distancia, mejor si el jugador no lo ve, o `nil` si no hay.
`ScarlettSetPlayerSafe` protege a un jugador de los demás jugadores hasta que digas `false`, se vaya o se pare tu recurso. Quien acaba de herir a alguien no queda protegido hasta que pasa un minuto. No protege de la policía, de la gente de la calle ni de una caída.
`ScarlettSetWeather` cambia el clima de todos, poco a poco en los segundos que digas (10 si no dices nada, 0 de golpe). Con `'cycle'` cambia solo, y sin nombre, o al parar tu recurso, vuelve el del dueño. `ScarlettGetWeather` da dos valores: el clima que hay o que está llegando, y si cambia solo. Cada cambio se avisa al servidor con `scarlett:weatherChanged` (ahora, antes). El ritmo de `ScarlettSetTime` es cuántos minutos del juego hay en uno real, de 0 a 60. Para un solo jugador usa las funciones de FiveM en los scripts del jugador: mientras uno de ellos dice el clima (`SetWeatherTypeNowPersist`) o la hora (`NetworkOverrideClockTime`), lo que diga el servidor espera.
`ScarlettLockDoors` cierra con llave las puertas de los edificios que hay alrededor de un sitio, para todos (-1) o para un jugador. Lo que digas de un jugador cuenta más: cierra una comisaría para todos y ábrela para cada agente con `false`. Sin el último valor, o al parar tu recurso, quedan como las tenía el juego. La puerta que abre un jugador está abierta para los demás, y cuando alguien rompe una el servidor recibe `scarlett:doorForced` con (jugador, x, y, z). En los scripts del jugador, `ScarlettGetDoors(metros)` da las puertas de alrededor con su `id`, `x`, `y`, `z`, `distance`, `locked` y `open`. `AddDoorToSystem`, `DoorSystemSetDoorState` y las demás funciones de puertas de FiveM actúan sobre la puerta de este juego que esté a menos de 1,5 metros del sitio que des, así que hay que cambiar los sitios de un recurso hecho para GTA V.
`DrawMarker` con un círculo (tipo 1) o una flecha (2, 20, 21 y 22) es un objeto del juego, con su luz y tapado por las paredes, si su color se parece a rojo, azul, verde, amarillo o blanco y no se mueve. Los demás se dibujan encima de la imagen, como antes. Con `setr scarlett_markers drawn` en `server.cfg`, todos.
`ScarlettGameNotice(tipo, título, línea, segundos)` dice algo con el aspecto del juego. El tipo es `'big'`, `'band'`, `'card'`, `'tip'` o `'line'`, y devuelve `false` si el juego no lo acepta: entonces dilo de otra forma. Uno cada medio segundo por recurso.
`ScarlettPrompt('Llamar')` pone en la esquina un botón del propio juego con tu texto, de hasta 60 letras, y devuelve su número. Con un sitio detrás, `ScarlettPrompt('Abrir', vector3(x, y, z))`, el botón está en ese sitio y solo sale al acercarse. Con un número de control de FiveM o el nombre de uno de este juego usa otra tecla, solo en la esquina. `ScarlettPromptPressed(número)` dice si se ha pulsado desde la última vez, y `ScarlettRemovePrompt(número)` lo quita. Hay 8 a la vez por recurso y se van con él. Devuelve `false` si el juego no lo acepta: entonces dilo con `BeginTextCommandDisplayHelp`.
`ScarlettGameList({'Agua', 'Pan'}, 1)` abre la lista del propio juego, la de las estanterías, con entre 1 y 12 filas y una elegida. Con un sitio detrás sale allí. El jugador la mueve con sus botones, y `ScarlettGameListAnswer()` devuelve la fila que elige, `false` cuando ya no hay lista porque ha vuelto atrás o la ha abierto otro recurso, y `nil` si no ha pasado nada. Sigue abierta hasta que llames a `ScarlettGameList()` sin filas. El juego solo tiene una. Devuelve `false` si no se puede: entonces usa un menú propio.
`TaskPlayAnim` hace la animación si es de este juego. Las de GTA V no están aquí: las más conocidas (manos arriba, beber, comer, el móvil, arrodillarse, bailar…) pasan a ser una escena parecida de este juego, con su objeto en la mano, y las demás no se ven, pero tu código sigue como si se vieran. Lo mismo con `TaskStartScenarioInPlace` y los nombres `WORLD_HUMAN_…`. Los demás jugadores lo ven.
`ScarlettFindMapModel(modelos, metros)`, en los scripts del jugador, busca una pieza del mapa que esté cerca: un modelo o hasta 16, y hasta 50 metros, 2 si no se dice. Devuelve el primero que esté, tal como lo escribiste, o nada. Así sabe `scarlett-bank` que hay un cajero delante.

`ScarlettHideHud('minimap', 'money', true)`, en los scripts del jugador, esconde los paneles del juego uno a uno, y con `false` al final vuelven. Son `minimap` (mapa), `compass` (brújula), `clock` (reloj), `health` (vida), `stamina` (resistencia), `focus` (concentración), `money` (dinero), `weapon` (arma), `ammo` (munición), `stars` (estrellas), `vehicle` (vehículo), `profile` (relación y perfil criminal) y `parachute` (paracaídas), y `'all'` son todos. Se pide una vez, no en cada fotograma. Un panel que esconden dos recursos vuelve cuando lo sueltan los dos, y todo vuelve al parar el recurso. Devuelve `false` si el juego es otra versión, y entonces `ScarlettGetHudParts()` da una lista vacía. Las de FiveM también sirven: `DisplayRadar`, `DisplayHud`, `HideHudAndRadarThisFrame`, `IsRadarHidden` y `HideHudComponentThisFrame` con 1 (estrellas), 2 (arma), 3, 4 y 13 (dinero), 6 y 8 (vehículo).

`ScarlettScreenEffect('hurt')` salpica la pantalla de rojo unos tres segundos. También admite el número de un efecto de este juego, y sin nada se acaba. `ScarlettScreenFilter(nombre, fuerza, segundos)` cambia los colores hasta `ScarlettScreenFilter()`: `MKU_drugtrip_intro`, `POSTFX_DRUG_cokeGOOD`, `Drug_Mandy_Spangled` y `timelapse_sleep`, que hace correr las nubes. La fuerza va de 0 a 1, y es 0,5 si no se dice. Las dos devuelven `false` con lo que no se sabe que funcione. `StartScreenEffect` y `AnimpostfxPlay` de FiveM las usan para los efectos de drogas y de morir; el registro dice qué otros nombres no tienen nada parecido aquí.

`ScarlettGetCameraOwner()` dice de qué recurso es la cámara que se ve (`RenderScriptCams`), `character` mientras el jugador hace su personaje, o nada. Míralo antes de poner la tuya.
`ScarlettPlayClip(persona, diccionario, clip, opciones)` hace un clip de este juego. Las opciones son `{ ms = 4000, flags = 49, speed = 1.0, only = 'upper' }`, y devuelve `false` si el diccionario no está cargado. Para un gesto de la lista del menú, `exports['scarlett-gestures']:play('sit')`, y `:stop()` para pararlo.

Un movimiento hecho fuera del juego se guarda en un archivo `.bvh`, el formato que exportan Blender y casi todos los programas de animación, y se pone en `files` como cualquier otro. En los scripts del jugador, `ScarlettMotion('motions/saludo.bvh')` lo lee: da `nil` mientras tanto, `false` si no sirve, con el motivo en el registro, y luego `{ length, frames, x, y, heading }`. `ScarlettPlayMotion(persona, 'motions/saludo.bvh', { ms = 4000, speed = 1.0, only = 'upper' })` lo hace, y devuelve `false` si aún no puede. También admite `again = true` para repetirlo, `stays = true` para quedarse en la última postura, `from` para empezar en otro segundo, `fade` con los milisegundos que tarda en entrar y salir, `only = 'arms'`, e `inplace = true` para no moverse del sitio. `ScarlettMotionNow(persona)` dice cuál hace y por dónde va, y `ScarlettStopMotion(persona)` lo para. Vale para el jugador y para las personas que crea tu recurso, y los demás lo ven porque ya reciben la postura de cada uno. Se acaba al morir, al caer y al subir a un vehículo.
Los huesos se reconocen por su nombre en inglés (`Hips`, `Spine`, `LeftArm`, `LeftForeArm`, `LeftUpLeg`…), también con los de Mixamo y los de Blender. El archivo llega hasta 24 MB y 15 minutos. Para dos personas, guarda un archivo de cada una en el mismo sitio: `x`, `y` y `heading` dicen dónde empieza cada una. Así están hechos los gestos de dos de `scarlett-gestures`, y puedes añadir los tuyos en su `config.lua`. Usa solo movimientos que sean tuyos o que su licencia te deje repartir: los de otros juegos no.

La ciudad ya tiene sitios para sentarse y para apoyarse. `ScarlettFindSeat(sitio, metros, qué)` da el libre más cercano como `{ at, heading, scene, distance }`, o `nil`: sin sitio, alrededor del jugador; 6 metros si no lo dices, y 15 como mucho. `qué` es `'sit'` (si no dices nada, ese), `'lean'`, o los números de las escenas que buscas. `ScarlettUseSeat(asiento)` manda allí al personaje del jugador, y devuelve el asiento, o `false` y por qué: `'none'`, `'far'`, `'vehicle'` o `'dead'`. El servidor dice de quién es cada uno, para que dos jugadores no se sienten en el mismo. El evento `scarlett:seat`, en los scripts del jugador, cuenta cómo va, con la palabra, el sitio y por qué: `'using'`, `'failed'` (`'taken'`, `'off'`, `'time'`...) o `'left'`. Se queda ahí hasta `ScarlettLeaveSeat()`: qué lo levanta lo decides tú. Los gestos lo traen hecho, con `/e asiento` y `/e apoyo`. `set scarlett_seats off` lo apaga con el servidor en marcha, y quien esté sentado se levanta.
Cambiar con las funciones `SetServer…` el tiempo, la hora o la calle de todos, y usar `ScarlettSetTime`, necesita el permiso del dueño, en `server.cfg`: `add_ace resource.mi-tormenta command.weather allow`, y lo mismo con `time`, `traffic`, `peds` y `cops`. Dura hasta que se cierra el servidor; los ajustes del dueño no se tocan. `ScarlettSetWeather` y `ScarlettSetPopulation` no lo necesitan: son prestados, y al parar tu recurso vuelve lo que tenía el dueño.
La base de datos se escribe en MySQL. Si el dueño no tiene un MySQL, el servidor la guarda en un archivo suyo y traduce: cambiar una columna, las funciones de fechas, textos y JSON, `SHOW` y `DESCRIBE` también funcionan. Lo que deja fuera, porque ese archivo no puede: un `FOREIGN KEY` o un `CHECK` añadido a una tabla que ya existe, y el sitio de una columna (`FIRST`, `AFTER`).
Todos los nombres están en [functions-server.txt](compat/functions-server.txt) y [functions-client.txt](compat/functions-client.txt). Si un nombre está ahí, existe; algunos hacen menos que en FiveM, y lo dicen en el registro la primera vez. Cómo se usa cada una, con un ejemplo que se prueba, está en [REFERENCE-SERVER.md](compat/REFERENCE-SERVER.md); las del jugador, con lo que llevan y lo que contestan, en [REFERENCE-CLIENT.md](compat/REFERENCE-CLIENT.md). Qué se ha visto funcionar de verdad en el juego, función por función, está en [FUNCTIONS.md](compat/FUNCTIONS.md). Para ayudar a llenarla, instala `scarlett-lab` y escribe `/lab functions` en el juego.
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
| `Scarlett.bar(id, bar)` | Una barra que se llena y se vacía, como la del hambre. Con `line = true`, solo el texto, que se queda | Jugador |
| `Scarlett.money.get`, `.take`, `.give` | El dinero del jugador: el de Scarlett, o el de ESX o QBCore si lo hay | Servidor |
| `Scarlett.data.get`, `.set` | Lo que guardas de cada jugador | Servidor |
| `Scarlett.item(id, item)` | Declara un objeto de la mochila | Servidor |
| `Scarlett.bag.count`, `.give`, `.take`, `.all` | Lo que lleva cada uno | Servidor |
| `Scarlett.place(kind, place)` | Declara un tipo de sitio, que el dueño pone con `/place`. `exports.scarlett:GetPlaces(kind)` los da, `{ { id, at, heading } }`, con hacia dónde miraba el dueño, y el evento `scarlett:placesChanged` avisa cuando cambian. Con `colour = { 90, 215, 110 }` e `icon = 52` (el número de un icono del mapa de GTA V) eliges cómo sale en el mapa | Servidor |
| `Scarlett.target(id, target)` | Algo que se elige mirándolo, con **Alt** pulsado | Los dos |
| `Scarlett.command(name, about, act)` | Una orden que se explica en el chat y llega ya comprobada | Servidor |
| `Scarlett.hold(player, on)` | Deja a un jugador quieto y con las manos atadas, o lo suelta | Servidor |
| `Scarlett.t(key, ...)` | Un texto de tus archivos `locales/en.json`, `locales/es.json`... | Los dos |
| `Scarlett.near(player, metres)`, `.find`, `.where`, `.name`, `.owner` | Quién está cerca, y quién es quién | Servidor |

Del lado del jugador no se escribe `player`: solo hay uno.

**Las opciones de un menú.** `label` es lo que se lee, `note` una segunda línea y `value` lo que va a la derecha. Al elegirla se llama a `action`. Lo que devuelve decide qué pasa después: un menú se abre encima, `false` lo cierra todo, y cualquier otra cosa vuelve a dibujar el mismo. Con `choices` se elige entre varios valores con las flechas de los lados, con `ask` se pide un número o un texto, `danger = true` pide pulsar dos veces y `off = true` la deja a la vista sin poder elegirla.

**Un menú que cambia** es una función que lo devuelve: se llama cada vez que se dibuja. Así el dinero o las existencias salen siempre al día.

**Mirar y elegir.** Con **Alt** pulsado hay un punto en el centro de la pantalla y, a su lado, lo que se puede hacer con lo que tiene debajo. La rueda pasa de una cosa a otra y un clic la hace.

```lua
Scarlett.target('oven', { at = vector3(100.0, 20.0, 5.0), label = Scarlett.text('Oven', 'Horno'), use = function(player, what)
    return { title = 'Oven', options = { { label = 'Bake', action = function() Scarlett.bag.give(player, 'bread', 1) end } } }
end })
Scarlett.target('bins', { model = 'prop_bin_01a', label = 'Search', use = function(player, what) end })
Scarlett.target('people', { kind = 'player', reach = 3.0, options = {
    { label = 'Give a hand', use = function(player, what) Scarlett.notify(what.player, 'Hello') end },
} })
```

Vale para un sitio (`at`, y `size` en metros), para una cosa (`entity`), para lo que pone `ScarlettPlaceObject` o `ScarlettPlacePed` (`placed`), para todas las de un modelo (`model`, uno o varios) o para una clase: `'player'`, `'vehicle'`, `'ped'` u `'object'`. `reach` es desde qué distancia, 2 metros si no se dice, y `dead = true`, con una clase, solo quien esté muerto. Lo que devuelve `use` se abre como un menú, y `Scarlett.target(id)` lo quita. Puesto en el servidor, es el servidor quien vuelve a mirar a quien lo usa: que la cosa existe y es la que dice, que está cerca, que el jugador está vivo y libre, y que no lo hace demasiado seguido. Solo las cosas del mapa, que no están en la red, están donde dice el juego del jugador.

Un recurso que usa `ox_target`, `qtarget` o `qb-target` no necesita ninguno: sus nombres responden aquí, con zonas, modelos, entidades, `canInteract`, trabajos y objetos. Los iconos no se dibujan. Si el dueño instala uno de esos, responde el suyo. `/base target off` apaga el nuestro.

**Los textos en archivos.** Con `files { 'locales/*.json' }` en el manifiesto y un archivo por idioma, quien traduce tu recurso no toca su código. Cada jugador lee el suyo, y el inglés donde falte un texto:

```json
{ "found": "You found %s", "apples": { "one": "%d apple", "other": "%d apples" }, "shop": { "title": "Shop" } }
```

`Scarlett.t('shop.title')` vale en cualquier sitio donde va un texto, `Scarlett.t('apples', 3)` elige entre `one` y `other`, y un texto puede ir dentro de otro: `Scarlett.t('found', Scarlett.t('apples', 3))`.

**Más idiomas sin tocar las llamadas.** `Scarlett.text('It costs %s', 'Cuesta %s')` y `{ en = 'Water', es = 'Agua' }` van en dos idiomas. Para cualquier otro, pon `files { 'words/*.json' }` en el manifiesto y un archivo con su código, por el texto en inglés:

```json
{ "It costs %s": "Custa %s", "Water": "Água" }
```

Eso es `words/pt.json`. Los `%s` y `%d` van en el mismo orden. Lo que no está en el archivo se lee en inglés, y los textos del propio `lib.lua` ya están en portugués. Así funcionan todos los recursos que trae el servidor.

**Zonas que pone el dueño.** Con `server_scripts { '@scarlett/zones.lua', 'server.lua' }` y `client_script '@scarlett/zones_client.lua'`, tu recurso tiene una orden para poner círculos en el mapa y sabe quién está dentro de cada uno:

```lua
-- server.lua. In the game, Scarlett.zones('park') is enough
local parks = Scarlett.zones('park', {
    help = Scarlett.text('The parks', 'Los parques'),
    enter = function(player, zone) Scarlett.notify(player, zone.name) end,
    leave = function(player, zone) end,
})
```

El dueño va al sitio y escribe `/park add centro 60`; también hay `/park remove centro` y `/park list`. Se guardan solas. `parks.of(player)` es la zona de un jugador, `parks.inside(zone)` quién está en ella, `parks.all` todas, y `parks.save()` guarda lo que hayas escrito en una. Con `look = function(zone) return nombre, color end` decides cómo se ve en el mapa.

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

**Lo que no hay.** Esto no es Node.js: `require('./otro.js')` abre los archivos de tu recurso, también los `.json`, pero no hay módulos de Node, ni `fs`, ni `process`, ni npm. Un recurso de FiveM que venga empaquetado en un archivo sin nada de eso sí funciona.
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

Para escribir a una sola persona, `/w Ana hola`, y `/r` contesta a la última. El registro del servidor no guarda esas líneas, y quien tiene el chat silenciado no puede escribirlas.

Cada jugador elige cómo ve el chat: `/chat window` o `/chat transparent`, `/chat size`, `/chat time` y `/chat show`. `/chat hide` y una palabra la tapa en lo que escriben los demás, y `/chat unhide` la vuelve a enseñar. El dueño puede volver al chat que dibuja el launcher con `setr scarlett_chat native`, y al de la página con `setr scarlett_chat page`.

Cada jugador elige también qué paneles del juego ve: `/hidehud` abre la lista, y lo que esconde sigue escondido en su PC.

Cuando alguien entra, una cámara baja del cielo hasta él mientras se va la pantalla de carga. Andar o saltar la corta, y `/sky` la enseña otra vez. No sale a quien está haciendo su personaje hasta que termina, ni si otro recurso enseña una cámara suya. `setr scarlett_sky off` la quita, también con el servidor en marcha.

### El personaje de cada jugador

Quien entra por primera vez elige su cuerpo, su cara y su ropa en una página, con el personaje delante. Lo hace el recurso `character`, que tienen todos los servidores. Está solo mientras elige, y nadie se mueve de su sitio hasta que la página se ve. Después, cada uno se cambia con `/character` allí donde esté.

- **Apagarlo.** `/creator off` en la consola: nadie tiene que hacer su personaje. `setr scarlett_character_edit off`: nadie se cambia después con `/character`. `/base character off`: vuelve el menú que dibujaba el launcher.
- **Saber que alguien lo ha hecho.** El servidor lanza `scarlett:characterMade` (jugador, `'jason'`, `'lucia'` o `'ped'`, y si es la primera vez).
- **Hacer el tuyo.** Apaga el nuestro y guarda con `ScarlettSaveCharacter`: el servidor lo recuerda, lo pone cada vez que ese jugador entra y se lo enseña a los demás. `piezas` es una lista de números de ropa, hasta 32, y `modelo` solo hace falta con `'ped'`. Responde si lo ha guardado. `ScarlettGetCharacter` da lo guardado, o nada, y `ScarlettCreatorSettings` da si el dueño pide el personaje, el sitio donde se hace y el sitio donde se aparece.

## Páginas

- El fondo es transparente: lo que no pintes es el juego. No pongas `color-scheme` en `html`; si quieres controles oscuros, ponlo en `body`.
- Mide en `vh`. La página ocupa toda la pantalla, y así se ve igual a 1080p y a 4K.
- Hay quien pide las letras más grandes en F1. Tu página lo sabe por `--scarlett-text`, que vale entre 1 y 1.3: `font-size: calc(2vh * var(--scarlett-text, 1))`. Deja que los textos largos pasen de línea.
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
| `setr scarlett_phone whole` | Nuestros iconos son lo que se ve nada más sacarlo, con sitio para todos. Atrás desde ellos enseña los del juego. Desde la v2.26.0 |
| `setr scarlett_phone_game all` | Vuelven todas las aplicaciones del juego, también las que quitamos |
| `setr scarlett_phone_walk off` | Las páginas del móvil usan el ratón y el jugador se queda quieto, como antes de la v2.17.0 |

- **Tamaño.** En ese móvil tu página tiene 34 de ancho y unos 57 de alto. Usa letras de 1,6vh o más: el móvil se ve pequeño en la mano.
- **Si no se puede.** Con un launcher anterior, o si el juego no enseña esa pantalla, la página se abre en la esquina. El registro del jugador dice por qué.
- **Sitio.** El móvil tiene 16 huecos y el juego suele ocupar 14. Si hay más iconos que sitio, uno es "Apps", que abre en esa misma pantalla el móvil de `scarlett-phone` con todos.
- **Sin tecla propia.** El móvil se saca como siempre en el juego. Solo si el del juego no puede tener iconos (un launcher antiguo), o con `both = true` en `game`, F6 y `/phone` abren otro dibujado en la pantalla. Hasta la 1.11 era la M, que en este juego es la del mapa y lo pone en pausa.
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

Un servidor que trae su propio móvil, con su propia portada, puede ponerlo ahí desde que el jugador lo saca. Hace falta un icono suyo, aunque nadie lo toque, y `scarlett-phone` apagado o sin `whole`. La pantalla tarda un momento en estar, así que se intenta varias veces:

```lua
ScarlettPhoneAdd('home', 'My phone', 'my-phone:touched')
AddEventHandler('scarlett:gamePhone', function(out)
    if not out then return SendNUIMessage({ shown = false }) end
    for _ = 1, 60 do
        if GetMobilePhoneStateForPed(PlayerPedId()) == 9 and ScarlettPhoneGlass(4, 4, 34, 60, true) then
            SendNUIMessage({ shown = true })
            return SetNuiFocus(true, true)
        end
        Wait(50)
    end
end)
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
| `SendMoney(from, to, amount, why)`, `DepositMoney(player, amount, why)`, `WithdrawMoney(player, amount, why)` | De banco a banco, del efectivo al banco, y al revés. Devuelven si se ha hecho |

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

## Pintar un coche y cambiarle piezas

Las funciones de FiveM valen tal cual con `scarlett_dialect 'fivem'`:

```lua
local car = GetVehiclePedIsIn(PlayerPedId(), false)
SetVehicleColours(car, 27, 0)                       -- red and black, with the numbers of GTA V
SetVehicleCustomPrimaryColour(car, 30, 90, 200)     -- or a colour of your own
SetVehicleEnginePowerMultiplier(car, 20.0)          -- a fifth more power
```

Cada coche de GTA VI admite unas pinturas y unas piezas, las suyas. Scarlett pone la pintura que más se parece al color pedido, así que el tono puede variar un poco. Las piezas van por sitios del coche, y cada modelo tiene los suyos: `GetNumVehicleMods` da 0 si el coche no tiene ese sitio o si aún no sabemos cómo se llama.

Para ver qué admite un coche, desde cualquier recurso:

```lua
for _, slot in ipairs(GetVehicleSlots(car)) do
    print(('0x%08X'):format(slot & 0xFFFFFFFF), #GetVehicleSlotParts(car, slot))
end
SetVehiclePart(car, GetVehicleSlotParts(car, 'livery')[1])   -- one of them, put on the car
```

Ponlo desde el juego de quien conduce: así lo ven los demás. La potencia va de la mitad al triple, y solo en coches y motos.

## La ropa por números

Los menús de ropa de FiveM, como `skinchanger`, `qb-clothing` o `illenium-appearance`, piden cada prenda con un número. Con `scarlett_dialect 'fivem'` funcionan como son, con la ropa de GTA VI:

```lua
local me = PlayerPedId()
SetPedComponentVariation(me, 4, 12, 0, 0)        -- trousers number 12
SetPedPropIndex(me, 0, 3, 0, true)               -- hat number 3
print(GetNumberOfPedDrawableVariations(me, 4))   -- how many trousers there are
```

- **De dónde salen los números.** El juego dice qué prendas tiene de cada clase y para qué cuerpo. Cada una lleva un número, siempre en el mismo orden mientras no cambie la versión del juego. No son las prendas de GTA V: el pantalón 12 de allí no se parece al 12 de aquí.
- **El 0 es nada** en los componentes y en las gafas. En los demás accesorios, nada es -1. Nadie se queda sin ropa en el torso, las piernas o los pies: si pides el 0, sigue con lo que llevaba.
- **Lo que no hay.** La cara, el pelo y los brazos (componentes 0, 2 y 3) no tienen prendas, y los calcetines, los guantes y los anillos no tienen sitio en FiveM. El registro del jugador lo dice al cargar, con cuántas prendas hay de cada clase.
- **Solo tu personaje.** En otra persona no hacen nada, y el registro dice por qué. Por eso el personaje que enseña `qb-multicharacter` al elegir sale con otra ropa. Los demás jugadores te ven con la ropa nueva, y se guarda al salir, como con `SetPlayerOutfit`.
- **Una sola vez.** Todo lo que pidas en el mismo fotograma es un solo cambio de ropa. Si el juego no lo acepta, se prueba cuatro veces y el registro lo dice.

Si tu servidor quiere sus propios números, los dice un recurso y valen para todos los demás. Lo que no esté en la tabla sigue como estaba:

```lua
ScarlettSetClothesNumbers({
    components = {
        [4] = {
            [1] = 0x1A2B3C4D,                            -- trousers number 1
            [2] = { [0] = 0x2B3C4D5E, [1] = 0x3C4D5E6F } -- number 2, with two textures
        },
        [8] = { [15] = false }                           -- number 15 is nothing
    },
    props = { [0] = { [5] = { item = 0x4D5E6F70, variant = 0x5E6F7081 } } },
    male = { components = { [11] = { [15] = 0x6F708192 } } },
    female = { components = { [11] = { [15] = 0x708192A3 } } }
})
```

`components` y `props` valen para los dos cuerpos, y lo que pongas dentro de `male` o `female` cuenta más. Caben 8192 prendas. Si algo está mal, el error dice dónde, y no se usa nada de esa tabla. Otra tabla sustituye a la anterior, y `ScarlettSetClothesNumbers(nil)` la quita.

Para saber qué es cada prenda, instala `scarlett-lab` y escribe en el juego `/lab clothes`: dice lo que llevas puesto, ya escrito como va en la tabla. Con `/lab clothes pants` ves los pantalones, y con `/lab clothes pants 12` te pones el 12. En un script, `ScarlettGetClothes()` da las categorías, `ScarlettGetClothes('pants')` sus prendas y `ScarlettGetClothes('worn')` lo que llevas.

`setr scarlett_clothes off` en la consola lo apaga en todo el servidor, y `setr scarlett_clothes short` usa una lista corta de prendas conocidas en vez de las del juego. Todavía no lo ha probado nadie en una partida.

## Cambiar el sitio: piezas del mapa, objetos y fuego

Lo que pide un recurso de cliente cambia el juego de ese jugador, así que pídelo en el de todos los que tengan que verlo:

```lua
local thing = GetGamePool('CObject')[1]                          -- something that is close
local at = GetEntityCoords(thing)
CreateModelHide(at.x, at.y, at.z, 1.0, GetEntityModel(thing), true)
RequestIpl('int_ufo_1')                                          -- a part of the map that only comes out in a mission
local fire = StartScriptFire(at.x + 3.0, at.y, at.z, 5, false)    -- and RemoveScriptFire(fire)
local found, spot = GetSafeCoordForPed(at.x, at.y, at.z, true, 0) -- where somebody can stand, close to here
```

Al parar el recurso vuelve todo a su sitio y se apagan sus fuegos. Los nombres son los de GTA VI: los `RequestIpl` de GTA V no hacen nada y el registro lo dice. Límites por recurso: 256 objetos ocultos y 64 fuegos.

`RemoveWeaponFromPed` y `RemoveAllPedWeapons` quitan las armas que lleva encima un jugador, también desde el servidor. Tardan alrededor de un segundo.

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

## Un modelo tuyo

Algo que el juego no tiene: un cartel, una flecha, un monumento. Hazlo en [Blender](https://www.blender.org), guárdalo con Archivo > Exportar > glTF 2.0 (.glb) y escribe una orden en la consola del servidor:

```
/model add C:\blender\arrow.glb
```

```
scarlett-map 1
object arrow 105.5 -220 30.2 heading 90
```

```lua
-- client.lua
RequestModel('arrow')
while not HasModelLoaded('arrow') do Wait(50) end
local thing = CreateObject('arrow', 105.5, -220.0, 30.2, false, false, false)
```

El modelo se llama como su archivo y se usa como cualquiera del juego: en un mapa, con `CreateObject` y con `ScarlettPlaceObject`. Va al recurso `my-models`, que arranca solo, y cada jugador lo recibe al entrar. `/model list` dice cuáles hay y `/model remove arrow` borra uno.

| En Blender | En el juego |
|---|---|
| Una unidad | Un metro, hasta 128 de lado y 64 de alto |
| El origen de la escena | El punto por el que se coloca el objeto. Si la escena está lejos de él, el centro de su base |
| Todos los objetos de la escena | Un solo modelo. Oculta los que no quieras y marca Visible Objects al exportar |
| El color o la imagen de Base Color | Lo mismo. Las imágenes tienen que ser PNG, y todas juntas van en una de hasta 512 puntos de lado |
| Un objeto cuyo nombre empieza por `col_` | No se ve: es una caja que para a quien choca con ella. Sin ninguno, las cajas salen de la forma, hasta 64 |
| Un objeto cuyo nombre empieza por `solid_` | Tampoco se ve, y se toca tal como es, cara a cara. Duplica el objeto, cambia el nombre a la copia y quítale detalle: caben 4.096 caras |
| Modificadores | Marca Apply Modifiers al exportar. Si hay demasiadas caras, Decimate quita algunas |

- Una rampa, una torre redonda o una cueva no están hechas de cajas. Escribe `/model add C:\blender\ramp.glb solid` y se toca tal como se ve. Si tiene más de 4.096 caras, usa un objeto `solid_`.
- Una superficie solo se ve por fuera: dale algo de grosor a una lámina (Solidify). No hay cristal, ni luz, ni movimiento.
- Caben unas 30.000 caras en cada modelo y 64 modelos en cada recurso. Cada jugador tiene hasta 128 distintos hasta que cierra el juego, con un millón de esquinas entre todos.
- También lo puede usar un mapa o un script de otro recurso, si ese recurso arranca después del que trae el modelo.
- `setr scarlett_models off` en la consola los apaga todos a la vez, y `on` los devuelve. Cada jugador tiene `/models`, que dice cómo va cada uno, `/models off` y `/models on`.

Lo que escribe la orden es un archivo de texto, y se puede escribir a mano o con otro programa:

```
scarlett-model 1
# A sign of one metre, seen from the south. Its picture is sign.png, next to this file.
picture sign.png
piece
corner -0.5 0 0  0 -1 0  0 1
corner 0.5 0 0  0 -1 0  1 1
corner 0.5 0 1  0 -1 0  1 0
corner -0.5 0 1  0 -1 0  0 0
face 1 2 3
face 1 3 4
box -0.5 -0.05 0 0.5 0.05 1
```

```lua
-- fxmanifest.lua
fx_version 'cerulean'
game 'gta6'
scarlett_models { 'models/*.model' }
```

| Lo que escribes | Lo que hace |
|---|---|
| `picture` archivo, o `color` rojo verde azul | Lo que lo cubre: un PNG con lados de 16, 32, 64, 128, 256 o 512 puntos que está al lado del modelo, o un color con números de 0 a 255 |
| `piece` | Empieza una parte de hasta 126 esquinas y 76 caras. Un modelo lleva hasta 512 |
| `corner` x y z, normal, u v | Una esquina en metros, la dirección a la que mira ahí la superficie y su lugar en la imagen: 0 0 es arriba a la izquierda y 1 1 abajo a la derecha |
| `face` a b c | Tres esquinas de esa parte, contadas desde 1, en el sentido contrario al de un reloj vistas desde fuera |
| `box` x y z x y z | Una caja de la colisión, desde su esquina más baja hasta la más alta |
| `solid` | Lo que se ve es lo que se toca, cara a cara |
| `piece solid` | Empieza una parte que no se ve y se toca tal como es. Sus esquinas son solo `corner` x y z |

Sin `box` y sin `solid`, todos lo atraviesan. Las cajas le cuestan menos al juego, así que úsalas para lo que tiene forma de caja. Para una cuesta, algo redondo o un hueco, `solid`: hasta 4.096 caras entre todas. Al juego se le dice qué caras están juntas y cuánto gira ahí la superficie, para que un coche no note las juntas de un suelo liso. `solid` necesita Scarlett Launcher 2.22: uno anterior deja fuera ese modelo y lo dice en su registro.

El servidor lo lee al arrancar el recurso y dice qué línea está mal. Media forma no sirve de nada, así que un modelo con algo mal no se envía.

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
| `ScarlettGetSounds([recurso])` | En el servidor: los sonidos de un recurso, o los tuyos, con lo que dura cada uno: `{ { file = 'sounds/bell.ogg', seconds = 1.5 }, ... }` |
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

## Códigos postales

Todos los servidores tienen el recurso `scarlett-postals`: un código de cuatro cifras para cada trozo de ciudad de 256 metros. Las dos primeras son la columna y las dos últimas la fila, así que el vecino del este es 100 más y el del norte 1 más. Solo hay código donde el juego tiene calles cerca, y es el mismo para todos los jugadores.

Tu recurso puede pedirlos. En el cliente se llaman igual, y `NearestPostal()` sin nada es el del jugador.

```lua
-- server.lua
local near = exports['scarlett-postals']:NearestPostal(GetEntityCoords(GetPlayerPed(player)))
if near then print(near.code, near.metres, near.x, near.y) end
local place = exports['scarlett-postals']:FindPostal('5640')
if place then print(place.x, place.y) end
```

- `NearestPostal(sitio)` da `{ code, x, y, metres }`, y `FindPostal(código)` da `{ code, x, y }`, el centro. Los dos dan `nil` si no hay, o si están apagados.
- **Con tus propios códigos.** Un recurso con su archivo los cambia por los suyos, mientras esté en marcha:

```lua
-- my-codes/fxmanifest.lua
fx_version 'cerulean'
game 'gta6'
file 'postals.json'
postal_file 'postals.json'
```

```json
[ { "x": 120.5, "y": -340.0, "code": "512" }, { "x": 410.0, "y": -335.0, "code": "513" } ]
```

- Un código tiene hasta 5 letras sin acento, cifras o guiones, y caben 10000. La consola dice cuántos ha leído y cuántos no valen.
- **Un script escrito para `nearest-postal` funciona sin instalarlo.** En el cliente, `getPostal`, `getDistance` y `getNearest`; en el servidor, `getPostalServer`. El formato del archivo también es el suyo, pero el que trae ese recurso es de Los Santos: aquí no vale.
- `setr scarlett_postals off` los apaga en todo el servidor, y `/base postals off` quita el recurso.

`ScarlettMapPlates` sirve para cualquier otra cosa que tenga cientos de sitios con un nombre corto:

```lua
-- client.lua
ScarlettMapPlates({ { 120.5, -340.0, 'A-1' }, { 410.0, -335.0, 'A-2' } }, { label = 'Plot', apart = 1024 })
```

- Se dice la lista entera, una vez. Otra lista la cambia, y sin lista se quitan.
- Solo están en el juego mientras el mapa grande está abierto, y nunca más de 200: las más cercanas a lo que se mira. `apart` son los metros que hay como mínimo entre dos con el mapa lejos. Al acercarse es la mitad cada vez, y con `apart = 0` salen siempre todas.
- No ocupan el sitio de los 10 dibujos del mapa, y dejan libres tres de cada cuatro marcas que le queden al juego.
- Devuelve `false` si en este juego no puede ser, y el registro del jugador dice por qué. `setr scarlett_plates off` las apaga para todos.

`ScarlettGetStreetGrid(x, y, lado, columnas, filas)` da una letra por celda, por filas desde la esquina suroeste: `1` pasa una calle para coches, `.` no pasa pero su cuadro de 512 metros tiene calles, `?` ese cuadro tiene calles y no está cargado, y `0` no las tiene. Qué es `0` se sabe de todo el mapa y es igual para todos. Hasta 16384 celdas, de 16 metros o más. `nil` mientras el juego no lo sabe.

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
3. **Pon un límite.** El garaje no atiende dos veces en un cuarto de segundo. `SetNetEventLimit('mi-tienda:comprar', 2, 4)` lo hace antes de que tu script se entere: dos por segundo, y cuatro de golpe como mucho.
4. **Recoge al parar**, con `onResourceStop`: los coches que creaste, las marcas del mapa, el teclado.
5. **Funciona sin los demás.** Pregunta con `GetResourceState` antes de usar otro recurso. Si no puedes pasar sin él, decláralo con `dependency`.
6. **Di qué ha fallado y qué hacer.** "Guarda el que tienes fuera antes de sacar este" ayuda; "Error" no.

## Encontrar un fallo

- La consola del servidor enseña los errores del servidor con su archivo y su línea, y también los scripts que no cargan en el juego de un jugador.
- Lo que escriben `print` y la página (`console.log`) en el lado del jugador va al archivo `scarlett_net.log` de ese jugador.
- `/resource usage` dice cuánto tiempo y memoria gasta cada recurso en el servidor, primero el que más trabaja. `GetResourceUsage(nombre)` se lo dice a un script.
- `ScarlettServer.Headless --validate-resources resources` revisa los manifiestos sin abrir el servidor.

El código de esta guía se ejecuta en los tests del servidor (`GuideTests`), así que no es solo un ejemplo.
