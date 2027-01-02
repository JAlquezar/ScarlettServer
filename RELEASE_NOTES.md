# Scarlett Server v2.33.0

Quien entra por primera vez crea su personaje en un menú nuevo, y una detención de la policía ya no se repite sin parar. Úsalo con Scarlett Launcher v2.27.0. La red no cambia: los launchers anteriores también entran, pero con ellos Jason y Lucia salen como una copia, sin su ropa del juego.

## Nuevo

- **Crear el personaje.** Tiene el mismo aspecto que los demás menús. Se elige a Jason, a Lucia o a una persona de la calle, con buscador, y se cambian cara, ropa y complementos viéndolo al momento. Con el ratón se gira y se acerca, y hay un botón para vestirse al azar. Funciona con teclado, ratón y mando.
- **Nadie se queda atrapado al entrar.** El menú no mueve al jugador hasta que se ve en su pantalla. Si no llega a verse, el jugador entra al servidor con su aspecto normal.
- **`/character`** lo abre otra vez. `/creator on`, `/creator off` y `/creator <jugador>` deciden desde la consola quién pasa por él.

## Arreglado

- **Detenciones en bucle** con los recursos de rol. La multa se cobra una vez, las estrellas se van, el jugador aparece suelto en la calle de la comisaría más cercana y los agentes lo dejan tranquilo 30 segundos.
- **Correr en el sitio.** Cuando un recurso sujeta a un jugador, también le quita los controles de andar.

## Para quien administra un servidor

- El menú es el recurso de serie `character`. `/base character off` lo apaga, y vuelve el menú del launcher.
- `setr scarlett_character_edit off` deja elegir el personaje solo la primera vez.
- En `scarlett-roleplay`: `arrest_fine` (200), `arrest_quiet` (30 segundos) y `arrest_cuffs` (0), los minutos que el detenido pasa esposado en la comisaría.

## English

- New players make their character in a new menu with the look of the others: Jason, Lucia or somebody from the street, with face, clothes and accessories seen at once.
- Nobody is left on a rooftop without a menu: the player is not moved until the menu is on the screen.
- `/character` opens it again. `/base character off` brings back the one of the launcher.
- An arrest happens once: one fine, no stars, free in the street by the nearest police station, and half a minute of calm.
- A player who is held by a resource no longer runs on the spot.
- Not played in GTA VI yet. Use it with Scarlett Launcher v2.27.0.

## Estado

| Comprobación | Resultado |
|---|---|
| Compilado | Sí |
| Tests automáticos | 1687 de 1687 en Windows |
| El menú en el mismo motor de páginas que usa el juego | Sí |
| Validado en partida | Pendiente |
