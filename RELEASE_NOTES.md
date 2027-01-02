# Scarlett Server v2.32.0

El tráfico vuelve a ser el mismo para todos los que están juntos. Úsalo con Scarlett Launcher v2.24.0, que quita además un parón del juego cada cinco segundos. La red no cambia: la v2.23.1 también entra.

## Arreglado

- **Coches que uno ve y el otro no.** El juego admite cien coches copiados, y el servidor dejaba a cada jugador crear más de los que cabían en la pantalla de al lado. Sobraban coches, y a veces el que faltaba era el más cercano. Ahora quien crea la calle crea solo los que los demás pueden ver, y los más cercanos van primero.
- **Coches que tardaban en aparecer** en la pantalla del otro cuando la calle estaba llena. Ya no esperan a que se vaya uno lejano.
- **Coches que se iban y volvían a los cinco segundos.** Cuando el juego retira por su cuenta uno de los suyos que otro tiene delante, vuelve en segundo y medio.
- **Expulsar a alguien justo cuando entraba** podía dejarlo dentro para los recursos, sin que nadie dijera que se había ido, o dar su identificador en vez de su nombre.

Con varios jugadores juntos, cada juego comparte menos coches lejanos que antes. `/trafficlimit` sigue siendo el máximo de cada uno.

## English

- Players who are together see the same traffic again: a game now makes only the cars that the players beside it can show, nearest first.
- Near cars no longer wait for far ones to leave before they appear on the other screen.
- A car that the game removes by itself while somebody else is looking at it comes back in a second and a half instead of five.
- With several players together, each game shares fewer distant cars. `/trafficlimit` is still the maximum for each one.
- A player who is kicked at the very moment of coming in no longer stays inside for the resources.
- Not played in GTA VI yet. Use it with Scarlett Launcher v2.24.0.

## Estado

| Comprobación | Resultado |
|---|---|
| Compilado | Sí |
| Tests automáticos | 1679 de 1679 en Windows |
| Calculado con los registros de una partida entre dos | Sí: la misma calle hasta unos 130 metros; aquella noche faltaba algún coche a partir de unos 50 |
| Validado en partida | Pendiente |
