# Scarlett Server v2.28.0

Tu coche se queda con el tuneo que le pongas, está siempre en tu mapa, y el dinero del juego es de verdad el del servidor. Úsalo con Scarlett Launcher v2.23.0, que se actualiza a la vez.

## Arreglado

- **El tuneo se guarda.** La pintura y las piezas que le pones a un coche del garaje siguen ahí al guardarlo, al salir del juego y si queda destrozado. Un coche que tuneaste con una versión anterior sale de fábrica la primera vez: hay que tunearlo otra vez.
- **El dinero del juego.** Los talleres y las tiendas del juego cobran del dinero del servidor. Antes, con una partida avanzada, podían cobrar de un dinero que el servidor no veía.
- **Nada se cobra mientras el juego carga.** Lo que el propio juego cambia en los primeros segundos ya no cuenta como una compra.
- **El dinero en pantalla va más abajo,** para no taparse con el arma y la munición. `setr scarlett_money_top 17` cambia la altura.
- **El móvil no usa la M,** que en este juego es la del mapa y lo pone en pausa. Nuestras aplicaciones están en el móvil del juego.

## Nuevo

- **Tu coche está siempre en el mapa** mientras lo tengas fuera, aunque esté lejos. `/garage find` dibuja además el camino durante un minuto.
- **Para quien hace recursos:** `ScarlettGetVehicleLook(coche)` y `ScarlettSetVehicleLook(coche, texto)` leen y ponen la pintura y las piezas de un coche.

## Si algo falla

`setr scarlett_game_money off` en la consola deja el juego con su propio dinero, y `setr scarlett_money_hud off` quita el de la pantalla.

## English

- The paint and the parts that you put on a car of the garage stay with it: when you store it, when you leave and if it is wrecked. A car from before this version comes out as new once.
- The workshops and the shops of the game charge the money of the server, also with a finished story.
- Your car is on your map all the time while it is outside. `/garage find` draws the way.
- The money on the screen is lower, under the weapon and the ammunition.
- The phone does not use the M key any more: our applications are in the phone of the game.
- Not played in GTA VI yet. Use it with Scarlett Launcher v2.23.0.

## Estado

| Comprobación | Resultado |
|---|---|
| Compilado | Sí |
| Tests automáticos | 1608 de 1608, y las comprobaciones en un juego simulado |
| Jugado en GTA VI | Pendiente |
