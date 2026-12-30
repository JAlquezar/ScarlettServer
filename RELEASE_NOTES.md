# Scarlett Server v2.12.0

Las aplicaciones de tus recursos salen en el móvil del juego sin instalar ni actualizar nada más que el servidor. Úsalo con Scarlett Launcher v2.7.0.

## Nuevo

- **Scarlett Phone viene dentro del servidor, encendido.** Al sacar el móvil de siempre, los iconos de los recursos están después de los del juego. Si aún no hay ninguno, sale uno, "Apps", que lo dice.
- **Los scripts oficiales se actualizan solos.** Si instalaste el garaje, las carreras, los grupos, el Laboratorio o el móvil desde "Recursos", al arrancar esta versión pasan a la que trae el servidor. Lo que cambiaste en su `config.lua` se queda, y la versión anterior se guarda en `resources/.bazaar/backup`.

## Cambios

- La tecla M ya no abre otro móvil si el del juego tiene los iconos: el chat dice dónde están. Con un launcher antiguo, sigue abriendo el de la pantalla. Para que lo abra siempre, `both = true` en su `config.lua`.
- El Laboratorio explica que el móvil de sus tres últimas pruebas es solo de la prueba y no se desbloquea.

## Si algo falla

| Para | Haz, en la consola del servidor |
|---|---|
| Dejar el móvil del juego como el original | `setr scarlett_phone off` |
| Apagar Scarlett Phone, si es el que viene con el servidor | `/base scarlett-phone off` |
| Pararlo, si lo instalaste desde "Recursos" | `/resource stop scarlett-phone` |

## English

- Scarlett Phone comes inside the server, turned on: the icons of the resources are in the phone of the game, with nothing to install.
- The official scripts that you installed update themselves when the new server starts. Your changes in `config.lua` stay.
- The M key does not open a second phone any more when the one of the game has the icons.
- It needs Scarlett Launcher v2.7.0. This part has not been checked in a game yet: `setr scarlett_phone off` leaves the phone of the game as it was.

## Estado

| Comprobación | Resultado |
|---|---|
| Compilado | Sí |
| Tests automáticos | Sí, 682 de 682 |
| El launcher lee el móvil del juego: 14 iconos y 2 huecos | Sí, en partida |
| Ver un icono de un recurso en ese móvil | Pendiente |
