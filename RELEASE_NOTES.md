# Scarlett Server v2.5.27

Va con Scarlett Launcher v2.5.31. Un launcher anterior entra y juega, pero sin la sincronización total: esa parte ha cambiado de versión y las dos puntas tienen que coincidir.

## Corregido

Todo dentro de `/entities` y `/fullsync`, que siguen apagados por defecto.

- **Tráfico que cambiaba de manos sin parar.** Un coche que un PC ya había soltado se le volvía a dar. Ahora no: pasa a otro o se quita. Con un jugador dentro nunca se quita.
- **Tráfico que aparecía tarde.** Los coches que se alejaban ocupaban sitio hasta estar muy lejos, y los que tenías delante esperaban. Ahora lo lejano deja su sitio a lo cercano, y nunca se quita nada que esté a menos de 100 m de alguien.
- **Más tráfico compartido.** Hasta 40 coches y 40 peatones por jugador, antes 24 y 32, y 16 de cada por zona del mapa, antes 8 y 10.
- **Nuevo interruptor:** `/fullsync running on|off`, para el ajuste de quien corre.
- **Golpes:** el mensaje de cada golpe lleva también sus animaciones, para que los encadenados se vean.

Con más tráfico hay más datos por la red: con mucha gente en la misma zona, vigila la subida del servidor.

## English

Use it with Scarlett Launcher v2.5.31. Older launchers can still join, without the full synchronization. Tested with simulated clients, not yet in a real session.

- Fixed: traffic kept changing hands between two players.
- Fixed: traffic appeared late, because cars that were far away kept the room of the near ones.
- Up to 40 cars and 40 pedestrians shared per player, instead of 24 and 32.
- Combos of punches carry their animations.

## Estado

| Comprobación | Resultado |
|---|---|
| Compilado | Sí |
| Tests automáticos | Sí, 408 de 408 |
| Cliente nativo y servidor reales, sin el juego | Sí, con clientes simulados, pérdida y retardo |
| Estos cambios en partida | Pendiente |
