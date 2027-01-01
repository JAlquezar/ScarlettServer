# Scripts oficiales de Scarlett

Se instalan desde la página "Recursos" del servidor, o con `/bazaar install <nombre>`. No hace falta copiar nada a mano. `scarlett-phone`, `scarlett-bank`, `scarlett-contacts` y `scarlett-loadscreen` ya vienen con el servidor.

Desde Scarlett Server v2.12.0, al actualizar el servidor se actualizan solos los que hayas instalado desde ahí.

| Nombre | Qué hace | En el chat |
|---|---|---|
| `scarlett-lab` | Te lleva por lo que hay que mirar dentro del juego y escribe un informe | `/lab start` |
| `scarlett-races` | Grabas un circuito conduciendo y se corre en él, con parrilla de salida, vueltas, puestos y récords. Cada carrera va en un mundo sin tráfico ni gente, los corredores no chocan entre ellos y puede haber varias a la vez | `/race`, y F4 para volver al último punto |
| `scarlett-garage` | Coches que se compran con el dinero del servidor, se guardan con su combustible y su matrícula, y se cierran con llave. Con página en pantalla y en el móvil | `/garage` |
| `scarlett-phone` | Pone los iconos de los recursos en el móvil del juego. Cualquier recurso puede añadir el suyo | Se saca el móvil como siempre |
| `scarlett-bank` | Tu dinero en el móvil: enviarlo, ingresarlo y ver los movimientos | |
| `scarlett-contacts` | Los contactos, los mensajes y las llamadas del móvil | |
| `scarlett-loadscreen` | Lo que se ve mientras se entra: el nombre del servidor, por dónde va y consejos | |
| `scarlett-gestures` | Más de cien gestos que ven los demás: sentarse, fumar, bailar, hacer deporte, trabajar. Ya viene con el servidor | `/e` o F3 |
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

## Cambiar la pantalla de carga

1. Copia la carpeta `base-resources/scarlett-loadscreen`, que está junto al servidor, a `resources`. Tu copia ocupa el lugar de la nuestra.
2. Abre `html/index.html` con el navegador para verla, y edita `config.js`: título, texto, logo, imágenes, color, consejos y enlaces.
3. Una imagen tuya va en `html/`. Escribe su nombre en `images`, en `config.js`, y también en `files`, en `fxmanifest.lua`. Con varias, pasan de la primera a la última según avanza la entrada, o cada tantos segundos con `seconds`.
4. `/resource reload` en la consola. La ven quienes entren desde entonces.

Si prefieres otra, instálala: la nuestra se aparta sola. Solo la que viene dentro de ESX o de QBCore espera a que la pidas, con `setr scarlett_loadscreen qb-loading` o `esx_loadingscreen` en `server.cfg`. Con esa misma orden eliges entre varias tuyas. Para no tener ninguna, `/base scarlett-loadscreen off`.

## English

The official scripts of Scarlett: a guided check of the game with a report, races on tracks that you record (several at a time, each one in a world without traffic, with places at the start, cars that pass through each other, and F4 to go back to the last point), a garage with its page, the icons of the resources in the phone of the game and groups of friends.
Install them from the Resources page of the server; the phone, the bank, the contacts and the loading screen come with it. Since Scarlett Server v2.12.0, updating the server updates the ones that you installed. Each one has a `config.lua` that is kept when it is updated.
To make your own, read [docs/RESOURCES.md](../docs/RESOURCES.md).
To change the loading screen, copy `base-resources/scarlett-loadscreen` to `resources` and edit its `config.js`: your copy takes the place of ours. If you install another one, ours gives way. Only the one that comes inside of ESX or QBCore waits until you ask for it, with `setr scarlett_loadscreen qb-loading` or `esx_loadingscreen` in `server.cfg`. `/base scarlett-loadscreen off` removes it.
