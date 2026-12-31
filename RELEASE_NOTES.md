# Scarlett Server v2.20.0

Un solo dinero, el del servidor, siempre en pantalla. Y arreglos de lo que falló en la primera prueba de la base. Úsalo con Scarlett Launcher v2.14.0.

## Nuevo

- **El dinero del servidor es también el del juego.** Lo que cobra una tienda, un taller o un cajero de GTA VI sale del dinero de tu servidor, también con ESX o QBCore. Lo que el juego regala no cuenta, salvo que lo permitas.
- **El dinero está siempre en pantalla**, arriba a la derecha, y enseña cada cobro.
- **F4 abre la administración**, además de `/admin`.
- **Más órdenes de administrador:** `/nopolice` para que la policía te deje en paz, `/wanted` para poner o quitar estrellas, `/tpm` para ir a la marca del mapa, `/back` para volver y `/clearcars` para quitar los coches vacíos.
- **Las aplicaciones del móvil tienen otro diseño:** el banco con gráfica y recibos, mensajes con mapas y respuestas rápidas, el grupo con radar, las carreras con el trazado y el garaje con cada coche donde está.
- **La pantalla de carga avanza poco a poco** y dice en qué paso va.

## Arreglado

- **F2 no enseñaba la lista de jugadores.** Ahora es una página propia: mantén la tecla o púlsala una vez.
- **Las armas no se daban** con `/give` ni en la armería: el juego las llama de otra forma.
- Quien se iba esposado volvía sin esposas.
- `/base roleplay`, sin decir `on` ni `off`, apagaba todo lo que viene con el servidor. Ahora solo enseña cómo está.

## Si algo falla

| Para | Haz, en la consola del servidor |
|---|---|
| Que el juego vuelva a usar su propio dinero | `setr scarlett_game_money off` |
| Quitar el dinero de la pantalla | `setr scarlett_money_hud off`. Con `moves` sale solo cuando cambia |
| Que cuente lo que se gana en el juego | `set scarlett_loot 500`, hasta esa cantidad por minuto |
| Que el juego espere al jugador en su título | `set scarlett_autostart off` |
| Quitar la lista de F2 | `/base playerlist off` |

## English

- One money: what the shops, the workshops and the cash machines of GTA VI charge now comes out of the money of the server, also with ESX or QBCore. It is always on the screen.
- F2 shows the list of players again, with a new page.
- F4 opens the administration, and there are new orders: `/nopolice`, `/wanted`, `/tpm`, `/back` and `/clearcars`.
- `/give` and the gun shop now give the weapons.
- The applications of the phone have a new design.
- None of this has been played in GTA VI yet.

## Estado

| Comprobación | Resultado |
|---|---|
| Compilado | Sí |
| Tests automáticos | Sí, 856 de 856, y las comprobaciones en un juego simulado |
| Jugado en GTA VI | Pendiente |
