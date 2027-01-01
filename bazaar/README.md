# Scripts oficiales de Scarlett

Se instalan desde la página "Recursos" del servidor, o con `/bazaar install <nombre>`. No hace falta copiar nada a mano. Todos menos `scarlett-lab`, `scarlett-try`, `scarlett-escort` y `scarlett-daily` ya vienen con el servidor.

Desde Scarlett Server v2.12.0, al actualizar el servidor se actualizan solos los que hayas instalado desde ahí.

| Nombre | Qué hace | En el chat |
|---|---|---|
| `scarlett-lab` | Te lleva por lo que hay que mirar dentro del juego y escribe un informe. También recorre las funciones de los scripts una a una y apunta cuáles se ven bien, y dice qué ropa llevas con el código de cada prenda | `/lab start`, `/lab functions` y Av Pág o Re Pág para responder. `/lab clothes` para la ropa |
| `scarlett-races` | Grabas un circuito conduciendo y se corre en él, con parrilla de salida, vueltas, puestos y récords. Cada carrera va en un mundo sin tráfico ni gente, los corredores no chocan entre ellos y puede haber varias a la vez | `/race`, y F4 para volver al último punto |
| `scarlett-garage` | Coches que se compran con el dinero del servidor, se guardan con su combustible y su matrícula, y se cierran con llave. Con página en pantalla y en el móvil | `/garage` |
| `scarlett-phone` | Pone los iconos de los recursos en el móvil del juego. Cualquier recurso puede añadir el suyo | Se saca el móvil como siempre |
| `scarlett-bank` | Tu dinero en el móvil: enviarlo, ingresarlo y ver los movimientos | |
| `scarlett-contacts` | Los contactos, los mensajes y las llamadas del móvil | |
| `scarlett-loadscreen` | Lo que se ve mientras se entra: el nombre del servidor, por dónde va y consejos | |
| `scarlett-gestures` | Más de cien gestos que ven los demás: sentarse, fumar, bailar, hacer deporte, trabajar. Ya viene con el servidor | `/e` o F3 |
| `scarlett-heists` | Tiendas que se pueden robar donde tú las pongas, con una bolsa que se cae si cae quien la lleva. En el modo Rol, registrar a los muertos. Ya viene con el servidor | `/place register` |
| `scarlett-builder` | Pones bancos, vallas, luces y otras cosas del juego en la ciudad, para todos, y las guardas en un archivo para tu recurso. Solo para administradores | `/build` |
| `scarlett-safezones` | Sitios donde los jugadores no se hacen daño. Ya viene con el servidor, y no hace nada hasta que pones uno | `/safezone add plaza 50` |
| `scarlett-territories` | Calles que toman las bandas (las del rol, las de QBCore o un grupo de amigos) y que pagan a quien las tiene. Ya viene con el servidor, y no hace nada hasta que pones una | `/territory add puerto 80`, `/territories` |
| `scarlett-events` | Cada media hora, algo que hacer: estar en un sitio, llegar el primero o una carrera, con premio. Ya viene con el servidor, y no hace nada hasta que pones un sitio | `/event add plaza`, `/event now`, `/events` |
| `scarlett-try` | Escribes una línea de Lua y ves al momento lo que contesta, en tu juego o en el servidor. Para mirar una función antes de ponerla en un recurso. Solo para administradores: se instala | `/try GetEntityCoords(me)`, `/tryserver` y `/tryat` |
| `scarlett-escort` | Alguien que va contigo por la ciudad, sube a tu coche y pelea con quien te ataque. Es un ejemplo de personajes con tareas: se instala | `/escort` |
| `scarlett-daily` | Tres cosas que hacer cada día, con premio. Como da dinero, no viene encendido: se instala | `/daily` |
| `scarlett-groups` | Grupos con invitación, chat propio, mapa y sin daño entre compañeros | `/group` y `/g` |

Cada uno tiene un `config.lua` (`config.js` en la pantalla de carga). Si lo cambias, tu archivo se queda al actualizar.

Hace falta Scarlett Server v2.9.0. Licencia: Apache-2.0.

¿Quieres hacer el tuyo? [docs/RECURSOS.md](../docs/RECURSOS.md) lo explica desde cero, con el garaje como ejemplo.

## Carreras

1. Súbete a un coche, ponte en la salida y escribe `/race record puerto`. Conduce el recorrido: los puntos se ponen solos. Al terminar, `/race save`.
2. `/race start puerto 3` abre una carrera de tres vueltas. Los demás tienen 30 segundos para apuntarse con `/race join`.
3. Al salir, cada coche va a su sitio de la parrilla, por orden de llegada. Un circuito grabado antes de la versión 2.0 no tiene parrilla: se corre igual, y para tenerla hay que grabarlo otra vez.
4. F4 o `/race back` te devuelve al último punto con el coche arreglado. `/race leave` te saca de la carrera.

En `config.lua` se apaga cada cosa: `grid` la parrilla, `world` el mundo aparte y `ghosts` los coches que se atraviesan.

## Zonas, territorios y eventos

Ve al sitio y escribe la orden: el círculo queda a tu alrededor y sale en el mapa de todos.

- `/safezone add plaza 50`: dentro, el servidor rechaza los golpes entre jugadores. Quien acaba de herir a alguien tarda un minuto en estar protegido. No protege de la policía ni de la gente del juego.
- `/territory add puerto 80`: la banda que esté allí un minuto sin nadie de otra se lo queda. Mientras juegue alguien de la banda, paga cada 15 minutos: al fondo de la banda en el rol de Scarlett, y repartido entre los que juegan en lo demás.
- `/event add plaza`: desde el primer sitio hay un evento cada media hora si juegan dos o más. `/event now` empieza uno ya, y `/event stop` lo termina.

`remove` y el nombre quita uno, y `list` los enseña. Los premios, los tiempos y los metros están en el `config.lua` de cada uno. `/base zones off` apaga los tres; `/base scarlett-events off`, solo uno.

## Cambiar la pantalla de carga

1. Copia la carpeta `base-resources/scarlett-loadscreen`, que está junto al servidor, a `resources`. Tu copia ocupa el lugar de la nuestra.
2. Abre `html/index.html` con el navegador para verla, y edita `config.js`: título, texto, logo, imágenes, color, consejos y enlaces.
3. Una imagen tuya va en `html/`. Escribe su nombre en `images`, en `config.js`, y también en `files`, en `fxmanifest.lua`. Con varias, pasan de la primera a la última según avanza la entrada, o cada tantos segundos con `seconds`.
4. `/resource reload` en la consola. La ven quienes entren desde entonces.

Si prefieres otra, instálala: la nuestra se aparta sola. Solo la que viene dentro de ESX o de QBCore espera a que la pidas, con `setr scarlett_loadscreen qb-loading` o `esx_loadingscreen` en `server.cfg`. Con esa misma orden eliges entre varias tuyas. Para no tener ninguna, `/base scarlett-loadscreen off`.

## English

The official scripts of Scarlett: a guided check of the game with a report, races on tracks that you record (several at a time, each one in a world without traffic, with places at the start, cars that pass through each other, and F4 to go back to the last point), a garage with its page, the icons of the resources in the phone of the game and groups of friends.
Install them from the Resources page of the server; all but `scarlett-lab`, `scarlett-try`, `scarlett-escort` and `scarlett-daily` come with it. `/try GetEntityCoords(me)` runs a line of Lua in your game and says what it answers, and `/tryserver` does it in the server: only for admins. `/lab clothes` says what you wear, with the code of each piece. `/escort` calls somebody who goes with you and protects you. There are safe zones (`/safezone add square 50`), territories for the gangs (`/territory add port 80`), events every half an hour (`/event add square`) and three things to do each day (`/daily`, that you install because it gives money). The first three do nothing until you put a place, and `/base zones off` turns them off. Since Scarlett Server v2.12.0, updating the server updates the ones that you installed. Each one has a `config.lua` that is kept when it is updated.
To make your own, read [docs/RESOURCES.md](../docs/RESOURCES.md).
To change the loading screen, copy `base-resources/scarlett-loadscreen` to `resources` and edit its `config.js`: your copy takes the place of ours. If you install another one, ours gives way. Only the one that comes inside of ESX or QBCore waits until you ask for it, with `setr scarlett_loadscreen qb-loading` or `esx_loadingscreen` in `server.cfg`. `/base scarlett-loadscreen off` removes it.
