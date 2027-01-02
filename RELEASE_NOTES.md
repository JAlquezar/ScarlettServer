# Scarlett Server v2.30.0

El servidor se puede gestionar entero desde otro programa, no solo desde su ventana. Es la base del panel web. Úsalo con Scarlett Launcher v2.23.1 o posterior: no hay cambios en la red.

## Nuevo

- **Administración completa por HTTP**, con tu clave: ajustes, jugadores, bots, objetos, lugares, bazar, recursos, mods, archivos, copias y registro en vivo. Cada ajuste cambia con la gente dentro, salvo los que avisan de que necesitan reiniciar. La guía está en `docs/ADMIN_API.md`, en inglés.
- **Modo para alojar servidores de otras personas** (`SCARLETT_HOSTED=1`): quien lo usa lo gestiona todo, pero no toca los puertos ni la red del PC, y no ve la IP de los jugadores aunque puede bloquearla.
- **Modo mantenimiento** (`SCARLETT_MAINTENANCE=1`): abre la administración sin abrir el juego, para arreglar archivos o ajustes.

## Cambiado

- **Las copias de seguridad llevan también `resources`, `server-mods` y `server.cfg`.** Si una de esas dos carpetas pasa de 256 MB se queda fuera, y la consola lo dice. Ocupan más que antes: si tienes poco disco, baja `BackupRetentionCount`.
- Cinco claves de administración equivocadas seguidas bloquean esa dirección durante un minuto.
- Los datos de un jugador y el estado compartido solo se entregan con su sesión. Si tienes un programa tuyo que los leía sin ella, usa la administración.

## Arreglado

- La administración entregaba más datos de las sesiones de los que hacían falta.
- Una petición demasiado grande o mal escrita recibe ahora una respuesta clara.
- `--load-test` funciona también dentro de la imagen de Docker.

## English

- Everything the server window does can now be done over HTTP with your admin key: settings, players, bazaar, resources, mods, files, backups and the live log. See `docs/ADMIN_API.md`.
- New hosted mode, `SCARLETT_HOSTED=1`, for people who run servers for others: the owner manages everything but cannot touch the ports, the network or see the IP of a player.
- Backups now include `resources`, `server-mods` and `server.cfg`, so they take more space. Folders over 256 MB stay out, and the console says so.
- Five wrong admin keys in a row lock that address for a minute, and player data is only given with a session.
- Nothing here has been tried in GTA VI yet. The network did not change: use it with Scarlett Launcher v2.23.1 or later.

## Estado

| Comprobación | Resultado |
|---|---|
| Compilado | Sí, en Windows y en Linux |
| Tests automáticos | 1669 de 1669 en Windows; 1667 de 1668 en Linux, y el que falta solo tiene sentido en Windows |
| Imagen de Docker | Arranca como la usaría un hosting y en mantenimiento, respeta sus topes, hace su copia, se reinicia y conserva sus datos |
| Jugado en GTA VI | Pendiente |
