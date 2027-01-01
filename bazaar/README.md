# Scripts oficiales de Scarlett

Se instalan desde la página "Recursos" del servidor, o con `/bazaar install <nombre>`. No hace falta copiar nada a mano. Todos menos `scarlett-lab`, `scarlett-try`, `scarlett-escort`, `scarlett-daily` y `scarlett-radio` ya vienen con el servidor.

Desde Scarlett Server v2.12.0, al actualizar el servidor se actualizan solos los que hayas instalado desde ahí.

| Nombre | Qué hace | En el chat |
|---|---|---|
| `scarlett-lab` | Te lleva por lo que hay que mirar dentro del juego y escribe un informe. También recorre las funciones de los scripts una a una y apunta cuáles se ven bien, y dice qué ropa llevas con el código de cada prenda | `/lab start`, `/lab functions` y Av Pág o Re Pág para responder. `/lab clothes` para la ropa |
| `scarlett-races` | Grabas un circuito por carretera, por agua o por aire y se corre en él, con salida, vueltas, puestos y récords. Cada carrera va en un mundo sin tráfico ni gente, los corredores no chocan entre ellos y puede haber varias a la vez. También sprints hasta la marca de tu mapa, y alguien en la salida de cada circuito que enseña sus carreras | `/race`, `/race sprint`, y F4 para volver al último punto |
| `scarlett-garage` | Coches que se compran con el dinero del servidor, se guardan con su combustible y su matrícula, y se cierran con llave. Con página en pantalla y en el móvil | `/garage` |
| `scarlett-phone` | Pone los iconos de los recursos en el móvil del juego. Cualquier recurso puede añadir el suyo | Se saca el móvil como siempre |
| `scarlett-bank` | Tu dinero en el móvil: enviarlo, ingresarlo y ver los movimientos | |
| `scarlett-contacts` | Los contactos, los mensajes y las llamadas del móvil | |
| `scarlett-loadscreen` | Lo que se ve mientras se entra: el nombre del servidor, por dónde va y consejos | |
| `scarlett-gestures` | Más de cien gestos que ven los demás: sentarse, también en los bancos de la ciudad, fumar, bailar, hacer deporte, trabajar. Y seis para dos: chocar los cinco, darse la mano, abrazarse, bailar juntos. Ya viene con el servidor | `/e` o F3 |
| `scarlett-heists` | Tiendas que se pueden robar donde tú las pongas, con una bolsa que se cae si cae quien la lleva. En el modo Rol, registrar a los muertos. Ya viene con el servidor | `/place register` |
| `scarlett-postals` | Códigos postales para toda la ciudad, iguales para todos: una placa con el número en el mapa grande, la ruta hasta cualquiera y el de donde estás en una esquina. También con tus propios códigos, en un archivo. Ya viene con el servidor | `/postal`, `/postal 4512`, `/postal off` |
| `scarlett-builder` | Pones bancos, vallas, luces y otras cosas del juego en la ciudad, para todos, y las guardas en un archivo para tu recurso. Solo para administradores | `/build` |
| `scarlett-safezones` | Sitios donde los jugadores no se hacen daño. Ya viene con el servidor, y no hace nada hasta que pones uno | `/safezone add plaza 50` |
| `scarlett-territories` | Calles que toman las bandas (las del rol, las de QBCore o un grupo de amigos) y que pagan a quien las tiene. Ya viene con el servidor, y no hace nada hasta que pones una | `/territory add puerto 80`, `/territories` |
| `scarlett-events` | Cada media hora, algo que hacer: estar en un sitio, llegar el primero o una carrera, con premio. Ya viene con el servidor, y no hace nada hasta que pones un sitio | `/event add plaza`, `/event now`, `/events` |
| `scarlett-try` | Escribes una línea de Lua y ves al momento lo que contesta, en tu juego o en el servidor. Para mirar una función antes de ponerla en un recurso. Solo para administradores: se instala | `/try GetEntityCoords(me)`, `/tryserver` y `/tryat` |
| `scarlett-escort` | Alguien que va contigo por la ciudad, sube a tu coche y pelea con quien te ataque. Es un ejemplo de personajes con tareas: se instala | `/escort` |
| `scarlett-daily` | Tres cosas que hacer cada día, con premio. Como da dinero, no viene encendido: se instala | `/daily` |
| `scarlett-radio` | Las emisoras de tu servidor: dejas canciones en una carpeta y todos oyen la misma, en el mismo segundo. En el coche, alrededor de él y en los altavoces que pongas. Se instala | `/radio` o F10 en el coche, `/speaker add plaza` |
| `scarlett-groups` | Grupos con invitación, chat propio, mapa y sin daño entre compañeros | `/group` y `/g` |

Cada uno tiene un `config.lua` (`config.js` en la pantalla de carga). Si lo cambias, tu archivo se queda al actualizar.

Hace falta Scarlett Server v2.9.0. Licencia: Apache-2.0.

¿Quieres hacer el tuyo? [docs/RECURSOS.md](../docs/RECURSOS.md) lo explica desde cero, con el garaje como ejemplo.

## Carreras

1. Súbete a un coche, ponte en la salida y escribe `/race record puerto`. Conduce el recorrido: los puntos se ponen solos. Al terminar, `/race save`.
2. `/race start puerto 3` abre una carrera de tres vueltas. Los demás tienen 30 segundos para apuntarse con `/race join`.
3. Al salir, cada coche va a su sitio de la parrilla, por orden de llegada. Un circuito grabado antes de la versión 2.0 no tiene parrilla: se corre igual, y para tenerla hay que grabarlo otra vez.
4. F4 o `/race back` te devuelve al último punto con el coche arreglado. `/race leave` te saca de la carrera.

Los puntos cuentan en el vehículo con el que sales, en orden y si llegas a ellos por tu cuenta. Lo mira el servidor.

### Por agua y por aire

Se graban igual, en una lancha, un avión o un helicóptero: `/race record bahia`, y a recorrerlo. Como allí no se puede parar a escribir, la vuelta se cierra sola al pasar otra vez por la salida. Después escribes `/race save` con calma. Si es solo de ida, guárdalo al final. Por aire, escribe la orden cuando ya estés volando: la salida queda a esa altura.

- Por agua la parrilla deja más sitio entre las lanchas.
- Por aire los puntos tienen su altura, y se pasan por dentro de un aro que se ve en el cielo. A nadie se le coloca, se le para ni se le sujeta: un avión parado se cae, y dos en fila chocan. Cada uno espera volando a menos de un kilómetro de la salida. Después del "¡Ya!" la salida es el primer aro, y el tiempo de cada uno empieza al cruzarlo. El puesto es por orden de llegada.
- F4 en el aire te deja en el último punto, nivelado y con velocidad.
- Cada circuito es de una clase: con un avión no se entra en una carrera de coches.

### Sprint

Pon una marca en tu mapa, de 300 metros a 10 kilómetros, y escribe `/race sprint`. Los que estén a menos de 80 metros tienen 20 segundos para entrar con `/race join`. Hay cuenta atrás y gana el primero que llega a la marca. Es en la ciudad, con todos: no hay mundo aparte, ni vuelta atrás, ni récords, ni premio.

### Alguien en la salida

A pie, cerca de la salida, `/race host puerto` deja a alguien donde estás, mirando a donde miras, con su bandera en el mapa de todos. En un circuito por aire puede ir donde quieras, por ejemplo en el aeródromo. Cerca de él, la tecla E abre un menú; también mirándolo con Alt. Enseña las carreras de ese circuito, sus mejores tiempos, quién corre y los demás circuitos. Desde ahí se abre una carrera o se entra en ella, también a pie: hay hasta la salida para traer el vehículo. Se guarda, y se quita con `/race host puerto off`. Solo lo ponen los administradores y quien tenga `command.racetracks`. Sin el recurso `scarlett` responde en el chat.

### Apagar cada cosa

En `config.lua`: `grid` la parrilla, `world` el mundo aparte, `ghosts` los coches que se atraviesan, `water` y `air` los circuitos por agua y por aire, `sprint` los sprints y `hosts` quien está en las salidas. Se ponen a `false`. Si tu `config.lua` es de antes de la versión 2.2, añade esas líneas: sin ellas está todo encendido.

Para otros recursos: `exports['scarlett-races']:GetTracks('air')` da los circuitos de una clase (`road`, `water` o `air`; sin decirla, todos) y `OpenRace(circuito, vueltas, segundos, quién)` abre una carrera. En el servidor se oyen `scarlett-races:finished` (jugador, circuito, puesto, milisegundos) y `scarlett-races:sprinted` (jugador, puesto, milisegundos, metros).

## Zonas, territorios y eventos

Ve al sitio y escribe la orden: el círculo queda a tu alrededor y sale en el mapa de todos.

- `/safezone add plaza 50`: dentro, el servidor rechaza los golpes entre jugadores. Quien acaba de herir a alguien tarda un minuto en estar protegido. No protege de la policía ni de la gente del juego.
- `/territory add puerto 80`: la banda que esté allí un minuto sin nadie de otra se lo queda. Mientras juegue alguien de la banda, paga cada 15 minutos: al fondo de la banda en el rol de Scarlett, y repartido entre los que juegan en lo demás.
- `/event add plaza`: desde el primer sitio hay un evento cada media hora si juegan dos o más. `/event now` empieza uno ya, y `/event stop` lo termina.

`remove` y el nombre quita uno, y `list` los enseña. Los premios, los tiempos y los metros están en el `config.lua` de cada uno. `/base zones off` apaga los tres; `/base scarlett-events off`, solo uno.

## Tu emisora

1. Instala `scarlett-radio` y deja tus canciones en su carpeta `songs`, en `.ogg` (Opus) o WAV. Un mp3 se cambia con `ffmpeg -i song.mp3 -c:a libopus -b:a 64k "Artista - Canción.ogg"`. Usa música que puedas emitir.
2. Cada carpeta dentro de `songs` es otra emisora: `songs/rock`. Su nombre se pone en `config.lua`.
3. Escribe `restart scarlett-radio` en la consola.

Delante, en el coche, F10 o `/radio` abre la lista, y `/radio off` la quita. La oyen todos los que van dentro, y quien pasa cerca, más floja. Si el conductor pone la radio del juego, se queda la del juego.

`/speaker add plaza` deja un altavoz donde estás, `/speaker next plaza` le cambia la emisora, `/speaker remove plaza` lo quita y `/speaker list` los enseña. Solo los ponen los administradores.

Entre todas las canciones caben 64 MB, más de hora y media. Cada jugador las baja una vez, al entrar.

Para otros recursos, en el servidor: `exports['scarlett-radio']:Stations()` da las emisoras, y `Tune(coche, emisora)` pone una en un coche. En el juego, `Now()` dice lo que suena en el tuyo.

## Cambiar la pantalla de carga

1. Copia la carpeta `base-resources/scarlett-loadscreen`, que está junto al servidor, a `resources`. Tu copia ocupa el lugar de la nuestra.
2. Abre `html/index.html` con el navegador para verla, y edita `config.js`: título, texto, logo, imágenes, color, consejos y enlaces.
3. Una imagen tuya va en `html/`. Escribe su nombre en `images`, en `config.js`, y también en `files`, en `fxmanifest.lua`. Con varias, pasan de la primera a la última según avanza la entrada, o cada tantos segundos con `seconds`.
4. `/resource reload` en la consola. La ven quienes entren desde entonces.

Si prefieres otra, instálala: la nuestra se aparta sola. Solo la que viene dentro de ESX o de QBCore espera a que la pidas, con `setr scarlett_loadscreen qb-loading` o `esx_loadingscreen` en `server.cfg`. Con esa misma orden eliges entre varias tuyas. Para no tener ninguna, `/base scarlett-loadscreen off`.

## English

The official scripts of Scarlett: a guided check of the game with a report, races on tracks that you record by road, on the water or in the air (several at a time, each one in a world without traffic, with places at the start, cars that pass through each other, and F4 to go back to the last point; in the air nobody is moved or stopped, and the start is the first ring, that is passed after the "Go!"), sprints to the mark of your map with `/race sprint`, somebody at the start of each track with `/race host <track>` who opens its races, a garage with its page, the icons of the resources in the phone of the game and groups of friends.
Install them from the Resources page of the server; all but `scarlett-lab`, `scarlett-try`, `scarlett-escort` and `scarlett-daily` come with it. `/try GetEntityCoords(me)` runs a line of Lua in your game and says what it answers, and `/tryserver` does it in the server: only for admins. `/lab clothes` says what you wear, with the code of each piece. `/escort` calls somebody who goes with you and protects you. There are safe zones (`/safezone add square 50`), territories for the gangs (`/territory add port 80`), events every half an hour (`/event add square`) and three things to do each day (`/daily`, that you install because it gives money). The first three do nothing until you put a place, and `/base zones off` turns them off. Since Scarlett Server v2.12.0, updating the server updates the ones that you installed. Each one has a `config.lua` that is kept when it is updated.
To make your own, read [docs/RESOURCES.md](../docs/RESOURCES.md).
To change the loading screen, copy `base-resources/scarlett-loadscreen` to `resources` and edit its `config.js`: your copy takes the place of ours. If you install another one, ours gives way. Only the one that comes inside of ESX or QBCore waits until you ask for it, with `setr scarlett_loadscreen qb-loading` or `esx_loadingscreen` in `server.cfg`. `/base scarlett-loadscreen off` removes it.
