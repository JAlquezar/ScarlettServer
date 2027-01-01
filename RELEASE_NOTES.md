# Scarlett Server v2.25.0

Gestos para dos, los bancos de la ciudad, parar coches de la calle, carreras por aire y por agua, y la ropa de los menús de ESX y QBCore. Úsalo con Scarlett Launcher v2.20.0, que se actualiza a la vez.

## Nuevo

**Para jugar**

- **Gestos para dos:** chocar los cinco, chocar los puños, darse la mano, abrazarse, bailar juntos y tirar a alguien al suelo. Con `/e abrazo` se lo propones a quien tienes al lado, y se hace solo si contesta `/e si` o pulsa la Y.
- **Sentarse en los bancos de la ciudad:** `/e asiento` va al más cercano que esté libre, y `/e apoyo` a una pared o una barandilla. Dos personas no se sientan en el mismo sitio.
- **Carreras por el aire y por el agua**, sprints hasta la marca de tu mapa con `/race sprint`, y alguien en la salida de un circuito con `/race host`.
- **La policía para coches de la calle** con `/pullover`, y cualquiera registra una vez a los muertos de la calle con `/search`.

**Para llevar el servidor**

- **Se entra también por IPv6**, sin elegir nada. Ayuda a quien comparte su dirección con otros clientes de su operadora.
- **El juego de tus jugadores debería cerrarse menos:** 23 sitios más donde el propio juego fallaba están protegidos.

**Para construir y programar**

- **Movimientos tuyos.** `ScarlettPlayMotion` hace con el personaje lo que hay en un archivo `.bvh`, el que exporta Blender, y los demás lo ven.
- **Los menús de ropa de ESX y QBCore** ponen prendas de GTA VI. `/lab clothes` dice lo que llevas, y `ScarlettSetClothesNumbers` fija qué prenda es cada número.
- **Botones y listas del propio juego** con tus palabras: `ScarlettPrompt` y `ScarlettGameList`.
- **Los scripts de cada recurso tienen más memoria:** 64 MB en el juego y 256 MB en el servidor.

## A tener en cuenta

- Un personaje nuevo de ESX pide de fábrica prendas de GTA V por su número. Aquí esos números son otras prendas, así que puede empezar vestido de forma rara. Se arregla con una tabla tuya: está en `docs/RECURSOS.md`, en "La ropa por números".

## Si algo falla

Todo sale encendido. Se apaga en la consola del servidor:

| Para | Haz |
|---|---|
| Que nadie use los bancos de la ciudad | `set scarlett_seats off` |
| Que no haya gestos para dos | `together = false` en el `config.lua` de `scarlett-gestures` |
| Que la policía no pare coches de la calle | `set scarlett_street_stops off` |
| Que no se registre a los muertos de la calle | `set scarlett_street_bodies off` |
| Que la ropa por números no haga nada | `setr scarlett_clothes off` |
| Que vuelva la cámara de los choques | `/fullsync crashcam off` |

## English

- Gestures for two: high five, handshake, hug, dance and more. `/e hug` asks whoever is beside you, and it only happens if they say `/e yes`.
- Sit in the benches of the city with `/e seat`. Races in the air and on the water, and sprints to the mark of your map.
- Roleplay: the police stops cars of the street with `/pullover`, and its dead can be searched once.
- Bring your own movements: a script plays a `.bvh` file from Blender on a character, and everybody sees it.
- The clothes menus of ESX and QBCore put on clothes of GTA VI, and players can join by IPv6.
- None of this has been played in GTA VI yet. Use it with Scarlett Launcher v2.20.0.

## Estado

| Comprobación | Resultado |
|---|---|
| Compilado | Sí |
| Tests automáticos | 1558 de 1558, y las comprobaciones en un juego simulado |
| Jugado en GTA VI | Pendiente |
