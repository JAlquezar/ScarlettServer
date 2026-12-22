# Scarlett Server v2.5.17

Funciona con Scarlett Launcher v2.5.20 y posteriores. Las novedades de entidades necesitan el launcher v2.5.22.

## Cambios

- **Registro de entidades, apagado por defecto.** El servidor decide quién mueve cada coche compartido, y cada coche tiene un solo dueño. Se enciende y se apaga sin reiniciar, desde la consola: `/entities off`, `/entities vehicles`, `/entities traffic` o `/entities all`. Con la opción apagada, los vehículos y el tráfico funcionan como en la v2.5.16.
- **Bots para probar sin más personas:** `/bot convoy` te sigue conduciendo, `/bot handoff` te deja un coche aparcado, `/bot mirror` muestra a tu lado lo que ven los demás, `/bot medic` te reanima, `/bot patient` se desploma para que lo reanimes y `/bot clear` los retira.
- **Reanimar** solo se acepta durante los 4 segundos en los que el juego puede responder, a menos de 15 metros y con el rescatador vivo.
- Pruebas para administradores en la versión de consola: `--load-test` mide el servidor por red real y `--entity-sim` simula jugadores con pérdida y retardo.
- El test de estrés cuenta los paquetes que llegan de verdad.
- Los mensajes que no pueden perderse ya no se atascan cuando hay muchos en espera.

## Estado

| Comprobación | Resultado |
|---|---|
| Compilado | Sí |
| Tests automáticos | Sí, 197 de 197 |
| Simulador con pérdida, retardo y desorden | Sí |
| Cliente real y servidor real, sin el juego | Sí |
| Registro de entidades, bots y reanimación en partida | Pendiente |

Límite medido en nuestro PC de pruebas con `/entities vehicles`: 48 jugadores sin pérdida. Con 64, el servidor satura un núcleo y pierde paquetes.
