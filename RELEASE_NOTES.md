# Scarlett Server v2.6.1

Arreglos tras la cuarta partida entre dos (25 de diciembre) y un registro nuevo de todo lo que aparece y desaparece. Úsalo con Scarlett Launcher v2.6.1 en todos los PCs.

## Arreglado

- **Tráfico en autopista:** el servidor tiene en cuenta hacia dónde va cada jugador. Lo que viene de frente se avisa antes, y lo que se queda atrás deja su sitio. Simulado a 200 km/h con el cupo lleno: los coches que llegan a tiempo a la otra pantalla pasan del 59 % al 100 %.
- **Coches sin conductor en la pantalla del otro:** el conductor viaja aunque haya muchos coches a la vez.
- **Zonas de tráfico:** a velocidad se reparten antes de llegar, así cada juego no pone coches que luego hay que quitar.

## Nuevo

- **Registro del mundo**, en `logs/world-*.jsonl`: quién pidió cada coche o NPC, qué se contestó, a quién se avisó y a qué distancia, cambios de dueño, por qué desapareció, y las acciones de los jugadores. Lleva la misma hora y los mismos nombres que el registro de cada juego. Va en el ZIP de logs.
- Como mucho ocupa 48 MB por archivo, y se guardan 8. Con 64 jugadores simulados, el servidor sigue dentro de su presupuesto (13 % de un núcleo).

## Si algo falla

| Sistema | Orden |
|---|---|
| Registro del mundo | `/worldlog off` |
| Tráfico y NPC compartidos | `/entities vehicles`, u `off` |
| Sincronización total | `/fullsync off` |

## English

Use it with Scarlett Launcher v2.6.1 on every PC. Tested without the game: a simulated highway, and the real client against the real server on a bad network.

- Fixed: traffic on highways. The server looks at where each player is going, so the cars ahead arrive in time and the ones left behind give up their place.
- Fixed: many cars had no driver on the other player's screen when the road was full.
- New: a log of everything that appears, changes hands or disappears, with exact times and distances, to compare it with the one of each game.
- `/worldlog off` turns the log off.

## Estado

| Comprobación | Resultado |
|---|---|
| Compilado | Sí |
| Tests automáticos | Sí, 558 de 558 |
| Cliente real y servidor real, sin el juego | Sí, 12 ensayos con pérdida y retraso |
| Validado en partida | Pendiente |
