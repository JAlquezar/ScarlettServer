# Scarlett Server v2.5.21

Funciona con Scarlett Launcher v2.5.20 y posteriores. Para usar el registro de entidades se recomienda el launcher v2.5.25.

## Consola

- **Autocompletado de comandos y argumentos.** Escribe `/` y aparece la lista. Tab completa y pasa al siguiente, Mayús+Tab vuelve atrás, las flechas eligen y Esc cierra la lista. Sugiere jugadores conectados, recursos, climas, tipos de bot y el resto de opciones.
- **Se ve cómo se escribe cada comando**, con la palabra actual resaltada y un aviso si un valor no es válido.
- **Si te equivocas al escribir**, propone el comando correcto: `/entites` lleva a `/entities`.
- `/help <comando>` explica uno.
- Funciona igual en la consola del servidor sin ventana.

## Bots de prueba

- Los bots a pie caminan y corren con su propio movimiento. Antes copiaban la posición del jugador y parecían flotar.
- `/bot mirror` lleva su propio coche y ya no duplica el del jugador.
- `/bot drive` y `/bot pickup` solo circulan por calles que un jugador ya ha recorrido: antes atravesaban edificios. Conduce unos 50 metros antes de usarlos.
- Los coches de los bots usan otro modelo que el del jugador y se borran cuando el bot los pierde. Antes algunos quedaban abandonados.

El registro de entidades sigue apagado por defecto.

## Estado

| Comprobación | Resultado |
|---|---|
| Compilado | Sí |
| Tests automáticos | Sí, 260 de 260 |
| Tests de la v2.5.16, sin cambios, con el registro apagado | Sí, 109 de 109 |
| Simulador con un 15 % de pérdida y 120 ms de retardo, 60 sesiones por modo | Sí |
| Autocompletado en el panel y en una terminal de Windows | Sí |
| Cambios de los bots en partida | Pendiente |
