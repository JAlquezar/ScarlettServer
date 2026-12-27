# Scarlett Server v2.6.2

Arreglos tras la quinta partida entre dos (27 de diciembre) y ajustes nuevos para buscar el mejor ritmo de sincronización. Úsalo con Scarlett Launcher v2.6.2 en todos los PCs.

## Nuevo

- **Ritmo de sincronización a elegir**, en caliente y sin que nadie salga: `/synchz low`, `normal`, `high` o `max`. También por partes: `/synchz foot 50`, `/synchz cars 40`, `/synchz traffic 15`. Sin valor, dice cuál hay puesto.
- **Más tráfico compartido:** cada juego comparte hasta 90 coches; antes, 64. Se cambia con `/trafficlimit`, de 16 a 110.
- **Quitarle el coche a otro jugador:** quien mantiene la tecla de subir junto al coche lo saca y se pone al volante. El servidor lo decide: el coche tiene que ir despacio, el ladrón estar al lado y el PvP encendido. `/carsteal off` lo apaga.
- Los bots de `/bot pickup` y `/bot drive` se dejan robar, para poder probarlo a solas.

## Arreglado

- **Pantalla en negro o gris con la demostración de scripts:** su página se pintaba entera de un color opaco. Ahora deja ver el juego.
- **Coches que desaparecían tras un corte de otro jugador:** al que se quedaba se le pasaban todos los del otro, más de los que su juego admite. Ahora se respeta su cupo.
- **Volante bloqueado:** si quien conduce pierde la conexión, a los 5 segundos otro puede ponerse al volante. Antes lo devolvía al asiento de al lado.

## Si algo falla

| Sistema | Orden |
|---|---|
| Ritmo | `/synchz normal`, o `low` con mala conexión |
| Tráfico | `/trafficlimit 64`, como antes |
| Robar coches | `/carsteal off` |
| Páginas de los recursos | `/nui off` |

## English

Use it with Scarlett Launcher v2.6.2 on every PC. Tested without the game: simulated players, and the real client against the real server on a bad network.

- New: choose how often everything is synchronized, live, with `/synchz low`, `normal`, `high` or `max`.
- New: more shared traffic, up to 90 cars per game instead of 64. Change it with `/trafficlimit`.
- New: hold the key to get in beside another player's car to pull them out and take it. `/carsteal off` turns it off.
- Fixed: the screen turned black or grey while the script demo was running.
- Fixed: cars vanished when another player's connection dropped, and the wheel of their car stayed locked.

## Estado

| Comprobación | Resultado |
|---|---|
| Compilado | Sí |
| Tests automáticos | Sí, 577 de 577 |
| Cliente real y servidor real, sin el juego | Sí, 12 ensayos con pérdida y retraso |
| Validado en partida | Pendiente |
