# Scarlett Server v2.6.0

Páginas en el juego y compatibilidad con recursos de FiveM y de VI-MP. Necesita Scarlett Launcher v2.6.0 en todos los PCs. Todo viene encendido.

## Nuevo

- **Páginas (NUI):** un recurso puede traer su interfaz web y su pantalla de carga, como en FiveM. Mayús+Escape devuelve siempre el control al jugador.
- **Recursos de FiveM y de VI-MP:** se leen sus manifiestos (`fxmanifest.lua`, `__resource.lua`), `server.cfg`, permisos y carpetas entre corchetes. Cada recurso habla en sus unidades: grados en los de FiveM, radianes en los de VI-MP (`game 'gta6'`).
- **Base de datos incluida:** `oxmysql` y `mysql-async` funcionan sin instalar nada. Para usar MySQL o MariaDB, pon `set mysql_connection_string` en `server.cfg`.
- **Recursos que vienen con el servidor:** chat, lista de jugadores, nombres, marcas en el mapa, voz, PvP, `spawnmanager`, `sessionmanager`, `hardcap` y administración. Si pones uno con el mismo nombre en `resources`, ocupa su lugar.
- **Cola y formularios al entrar:** `playerConnecting` puede hacer esperar, preguntar o rechazar a quien entra.
- **Unas 2.000 funciones del juego** para los scripts, antes 357, y unas 460 de FiveM y VI-MP.
- **`/import "<carpeta>"`** lee un servidor de FiveM o de VI-MP y deja un informe de lo que funcionaría aquí. No ejecuta nada de esa carpeta.
- **`scarlett-demo` ampliado:** `/demo copia`, `objeto`, `dibujo`, `ropa`, `datos` y `pantalla`. En la consola, `/demo puerta` enseña la cola y el formulario.

## Cambia

- Un recurso con `game 'gta6'` recibe ahora los ángulos en radianes. Si el tuyo esperaba grados: `/dialect <recurso> fivem`.
- Arrancan todos los recursos de la carpeta `resources`, salvo los que `server.cfg` pare con `stop`.
- **Con mala conexión, menos retrasos largos:** un mensaje que se pierde varias veces seguidas se repite antes. Medido sin el juego, con un 10 % de pérdida: el peor retraso baja de 3,5 a 1,4 segundos.

## Lo que no hay

- En el juego, los scripts solo pueden estar en Lua. En el servidor, en Lua o JavaScript, sin módulos de Node.js.
- No se cargan mapas ni modelos propios (`stream`), ni páginas sobre objetos del mundo.
- `SetPedBodyShape` y otras funciones que dependen de memoria del juego sin verificar. Al llamarlas, el error dice que no están.

## Si algo falla

Cada sistema se apaga desde la consola, con la gente dentro:

| Sistema | Orden |
|---|---|
| Páginas | `/nui off`, o `/nui window` si dentro del juego se ven mal |
| Funciones del juego sin repasar una a una | `/natives checked`, o `/natives off <Nombre>` |
| Base de datos | `/db off` |
| Recursos que vienen con el servidor | `/base off`, o `/base <nombre> off` |
| Web de los recursos | `/web off` |
| Unidades de los recursos | `/dialect fivem`, `/dialect gta6` o `/dialect auto` |
| PvP | `/pvp on`, `opt-in`, `teams` u `off` |
| Todos los scripts en el juego | `/clientscripts off` |

## English

Use it with Scarlett Launcher v2.6.0 on every PC. Tested with 53 public resources, a real server and the real script engine of the client, not yet inside the game.

- New: resources can bring web pages (NUI) and a loading screen. Shift+Escape always gives the control back to the player.
- New: resources made for FiveM or VI-MP are understood: manifests, server.cfg, permissions, events, exports and their units.
- New: a database is included. `oxmysql` and `mysql-async` work without installing anything, or with your own MySQL or MariaDB.
- New: chat, player list, names, map marks, voice, PvP and admin commands come with the server, and any of them can be replaced.
- New: `/import "<folder>"` reads a FiveM or VI-MP server and tells you what would work here, without running it.
- Not yet: custom maps and models, JavaScript or C# in the client, and Node.js modules.

## Estado

| Comprobación | Resultado |
|---|---|
| Compilado | Sí |
| Tests automáticos | Sí, 538 de 538 |
| Recursos ajenos, sin el juego | Sí, arrancan los 30 del catálogo de VI-MP y los 23 de `server-data` |
| Validado en partida | Pendiente |
