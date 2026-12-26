# Scarlett Server v2.5.30

Al iniciar un servidor, todo viene encendido. No hay que escribir nada en la consola.

## Cambios

- **Todo encendido desde el arranque:** registro de vehículos, tráfico y peatones, sincronización total, recursos con scripts, reparto por turnos, menús sin pausa y el registro del antitrampas, que solo apunta.
- **También en un servidor que ya tenías.** Su archivo de configuración guardaba estas opciones apagadas. La primera vez que abra esta versión las enciende, y la consola dice cuáles. Lo que apagues después se queda apagado.
- **Los scripts `.js` de servidor funcionan en el motor nuevo**, y comparten eventos, exports y funciones con los de Lua. `source` dice quién mandó el evento, y un evento de un jugador solo entra si el recurso lo abrió con `onNet`.
- **Corregido:** un script `.js` podía fallar al cargar sin tener ningún error.

## Si algo falla

Cada sistema se apaga desde la consola, con la gente dentro, y no vuelve a encenderse solo:

| Sistema | Orden |
|---|---|
| Vehículos, tráfico y peatones compartidos | `/entities off` |
| Sincronización total | `/fullsync off` |
| Recursos en el motor nuevo y en el juego | `/clientscripts off` |
| Reparto por turnos | `/netbatch off` |
| Menús sin pausa | `/livemenus off` |
| Registro del antitrampas | `/anticheat off` |

## English

Use it with Scarlett Launcher v2.5.34. Tested with simulated clients and the real native client, not yet in a group session.

- Everything is on when a server starts: shared vehicles, traffic and pedestrians, full synchronization, client scripts and menus that do not pause the world.
- A server that you already had turns them on once, and its console says which ones. What you turn off later stays off.
- Each system has its own command to turn it off without a restart, for example `/fullsync off`.
- Server scripts in JavaScript run in the new engine and share events and exports with the ones in Lua.
- Fixed: a JavaScript file with nothing wrong in it could fail to load.

## Estado

| Comprobación | Resultado |
|---|---|
| Compilado | Sí |
| Tests automáticos | Sí, 427 de 427 |
| Carga con todo encendido | Sí: 64 jugadores juntos y 128 repartidos, dentro del presupuesto, con clientes simulados |
| Cliente nativo y servidor reales, sin el juego | Sí, con pérdida y retardo |
| Todo encendido a la vez en partida | Pendiente |
