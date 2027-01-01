# Scarlett Server v2.23.0

Tus amigos entran con un código y sin que abras puertos, la ciudad es la misma para todos y los recursos pueden hacer mucho más. Úsalo con Scarlett Launcher v2.18.0, que se actualiza a la vez.

## Nuevo

**Entrar**

- **Código de invitación.** El servidor tiene uno propio, siempre el mismo. Lo ves en el panel y con `/invite`, y tus amigos lo escriben en su launcher. No hace falta tocar el router.
- **Un solo puerto.** Entrar y descargar van por el puerto de la partida, cifrado. Ya no hace falta abrir el 27020.
- **Reinicios de verdad.** `/restart 60` avisa, cierra y vuelve a abrir, y los jugadores vuelven solos. `/restart every 360` lo repite.

**La ciudad**

- **Semáforos, clima, puertas de edificios y radio de los coches** iguales para todos. El clima cambia solo, poco a poco.
- **Las misiones de la historia no empiezan** dentro de un servidor.
- **Atascos que se deshacen solos** cuando no hay nadie cerca.
- **La gente de la calle** se ve sentada, apoyada o huyendo, igual en todos los juegos.

**Para jugar**

- **Gestos:** más de cien, con F3 o `/e`.
- **Llevar a alguien** a cuestas o del brazo, si acepta (`/carry`).
- **Carreras** con parrilla, mundo propio y coches que se atraviesan. F4 vuelve al último punto.
- **Zonas seguras, territorios y eventos** con premio. No hacen nada hasta que pones un sitio: `/safezone add`, `/territory add`, `/event add`.
- **Robos a tiendas** donde tú las pongas, y cajeros que abren el banco.
- **Cámara de quien te derriba**, y `/spectate` para administradores.

**Para construir y programar**

- **`/build`:** pones bancos, vallas y luces en la ciudad para todos, sin programar.
- **Objetos, personajes y fuegos** puestos por el servidor, sonidos con posición, dibujos propios, fotos y páginas en pantallas de la calle.
- **Mirar una cosa y elegir** qué hacer con ella (Alt), también con `ox_target` y `qb-target`.
- **`ox_lib`, `ox_inventory` y `pma-voice`** arrancan como los publican sus autores.
- **`/resource test`** prueba un recurso sin el juego, y hay una referencia de cada función en `docs/compat`.

## Cambia

- **El clima de fábrica pasa a cambiar solo.** Si prefieres el de siempre: `/weather clear`.
- **`DisplayRadar(false)`** de un recurso de FiveM ahora sí esconde el mapa. Antes no hacía nada.
- **Con mala línea** lo importante ya no espera a lo que se perdió.
- **Los circuitos grabados antes** no tienen parrilla. Para tenerla, grábalos otra vez.

## Si algo falla

Todo sale encendido. Se apaga en la consola del servidor:

| Para | Haz |
|---|---|
| Entrar y descargar como antes, por dos puertos | `/oneport off` |
| Que no haya código de invitación | `/invite off` |
| Semáforos, clima gradual, puertas o atascos como antes | `/fullsync lights off`, `sky off`, `doors off`, `jams off` |
| Policía, tiendas, historia o calles sin cambios de los recursos | `/fullsync police off`, `shops off`, `story off`, `population off` |
| Que cada uno oiga su radio | `/fullsync radio off` |
| La gente de la calle como antes | `/fullsync people off` |
| Que no se vean objetos puestos, gente a cuestas o armas guardadas | `/fullsync placed off`, `ties off`, `arms off` |
| Sin gestos, robos, zonas, carreras o cámara de la muerte | `/base gestures off`, `heists off`, `zones off`, `activities off`, `killcam off` |
| Sin constructor ni mapas de objetos | `/base builder off`, `setr scarlett_maps off` |
| Sin sonidos, dibujos, fotos o pantallas | `setr scarlett_sounds off`, `scarlett_pictures off`, `scarlett_photos off`, `scarlett_screens off` |
| Que una función de los recursos no haga nada | `/natives off <nombre>` |

## English

- Friends join with a code. You do not open ports, and everything goes encrypted through the port of the game.
- Traffic lights, weather, building doors and car radios are the same for everybody, and story missions no longer start in a server.
- New to play: gestures, carrying people, races with a starting grid, safe zones, territories, events and shop robberies.
- Build in the city with `/build`, without programming. Resources can place objects, people, sounds, pictures and pages on screens.
- `ox_lib`, `ox_inventory` and `pma-voice` start as their authors publish them, and `/resource test` tries a resource without the game.
- None of this has been played in GTA VI yet. Use it with Scarlett Launcher v2.18.0.

## Estado

| Comprobación | Resultado |
|---|---|
| Compilado | Sí |
| Tests automáticos | 1388 de 1388, y las comprobaciones en un juego simulado |
| Jugado en GTA VI | Pendiente |
