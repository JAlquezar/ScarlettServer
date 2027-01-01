# Scarlett Server v2.21.0

Un servidor más seguro y más fácil de llevar: los archivos no se pierden, los avisos dicen qué está mal y el clima y el reloj hacen lo que pides. Úsalo con Scarlett Launcher v2.16.0.

## Nuevo

- **Bans con tiempo:** `/ban <jugador> 2h motivo`, también desde el juego. `/bans` los lista con su número y `/unban` los quita.
- **Copias de seguridad en uso:** la copia incluye las bases de datos enteras aunque el servidor esté abierto, y se puede restaurar sin cerrarlo.
- **`/db import` entra entero o no entra.** Si algo está mal en el archivo, dice qué y en qué línea.
- **`--check-config`** mira los ajustes sin arrancar. Un ajuste con una letra mal ya no se calla: el servidor lo dice al empezar.
- **`/test_ace <jugador> <permiso>`** dice si alguien puede hacer algo y qué regla lo decide.
- **`/web allow <sitio>`**: eliges a qué equipos de tu propia red pueden preguntar los recursos.
- **Guía con todas las órdenes y ajustes**, en `docs/SERVIDOR.md`.
- **Aviso de cierres:** si a un jugador se le cierra el juego, la consola dice dónde cuando vuelve a entrar.
- **Los recursos leen la hora y la fecha del juego** también en el servidor.

## Cambia

- **Un día dura dos horas** en los servidores nuevos. El tuyo se queda como estaba.
- **El clima tiene diez nombres que el juego conoce** y acepta los de GTA V, como `extrasunny`.
- Los recursos ya no llegan a los equipos de tu red si no lo permites. Si uno lo necesita, la consola dice qué escribir.
- Las versiones se podrán firmar. De momento no cambia nada.

## Arreglado

- El reloj iba más lento de lo que decía el ajuste.
- Si un archivo de listas se dañaba (bans, permisos), se sobrescribía vacío. Ahora se guarda con `.bad` y se avisa.
- El umbral del anticheat que no hacía nada ya no está.

## Si algo falla

| Para | Haz, en la consola del servidor |
|---|---|
| Que un recurso pregunte a un equipo de tu red | `/web allow nas.lan:8080` |
| Cambiar lo que dura un día | El ajuste `TimeScale`: con 12 dura dos horas, con 30 dura 48 minutos |
| Recuperar una lista dañada | Mira el archivo `.bad` que está a su lado |

## English

- Bans can have a time, like `/ban <player> 2h`, also from inside of the game.
- Backups hold the whole databases while the server is open, and `/db import` takes all of a file or nothing of it.
- The server says which settings are wrong when it starts, and `--check-config` checks them without starting.
- The weather uses names that GTA VI knows, and the ones of GTA V are good too. A day takes two hours on new servers.
- If the game of a player closes by itself, the console says where once they come back.
- None of this has been played in GTA VI yet.

## Estado

| Comprobación | Resultado |
|---|---|
| Compilado | Sí |
| Tests automáticos | Sí, 1040 de 1040, y las comprobaciones en un juego simulado |
| Jugado en GTA VI | Pendiente |
