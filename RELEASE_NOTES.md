# Scarlett Server v2.26.0

Códigos postales en el mapa, emisoras de radio tuyas, bots que repiten lo que grabas, el móvil entero para tu servidor y castigos del antitrampas a tu elección. Úsalo con Scarlett Launcher v2.21.0, que se actualiza a la vez.

## Nuevo

**Para jugar**

- **Códigos postales.** Cada trozo de ciudad tiene un código de cuatro cifras, igual para todos. Sale en placas en el mapa grande, y el de donde estás, en una esquina. `/postal 5640` te lleva hasta allí, y los avisos a la policía lo dicen.
- **Emisoras tuyas.** El recurso `scarlett-radio`, del Bazar, pone tus canciones en los coches y en altavoces. Todos oyen lo mismo a la vez. Se instala aparte, y las canciones las pones tú.

**Para llevar el servidor**

- **Graba un salto, una pelea o una curva y míralo desde fuera.** `/bot record`, `/bot save` y `/bot play`: un bot repite lo que hiciste, y no hace falta nadie más.
- **Castigos del antitrampas, regla por regla.** `/anticheat teleport kick` o `/anticheat speed ban 1d` se aplican a la tercera en diez minutos, nunca a quien puede expulsar. De fábrica no se castiga a nadie.
- **El móvil entero para tu servidor:** con `setr scarlett_phone whole`, lo primero que se ve al sacarlo son los iconos de tus recursos.

**Para construir y programar**

- **`ScarlettMapPlates`** pone placas con texto en el mapa grande, y **`ScarlettGetStreetGrid`** dice en qué partes hay calles. Un script hecho para `nearest-postal` funciona sin instalarlo.
- **`ScarlettGetSounds`** da los sonidos de un recurso y cuánto duran.

## Arreglos

- Un recurso que parabas justo mientras se releían las carpetas volvía a encenderse solo.

## Si algo falla

Todo sale encendido, menos los castigos, el móvil entero y las emisoras, que los pones tú. Se apaga en la consola del servidor:

| Para | Haz |
|---|---|
| Que no haya códigos postales | `setr scarlett_postals off` |
| Quitar solo las placas del mapa | `setr scarlett_plates off` |
| Que una regla no castigue | `/anticheat teleport off`, con el nombre de la regla |
| Que vuelva el móvil de siempre | `setr scarlett_phone on` |

## English

- Postal codes: each piece of the city has a code, in plates on the big map and in a corner of the screen. `/postal 5640` takes you there, and the calls to the police say it.
- Your own radio stations: the `scarlett-radio` resource of the Bazaar plays your songs in cars and speakers, the same second for everybody.
- Record a jump, a fight or a bend with `/bot record` and see a bot do it again with `/bot play`. You need nobody else.
- Anti-cheat penalties that you choose, rule by rule, such as `/anticheat teleport kick`. From the start nobody is punished.
- None of this has been played in GTA VI yet. Use it with Scarlett Launcher v2.21.0.

## Estado

| Comprobación | Resultado |
|---|---|
| Compilado | Sí |
| Tests automáticos | 1588 de 1588, y las comprobaciones en un juego simulado |
| Jugado en GTA VI | Pendiente |
