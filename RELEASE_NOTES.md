# Scarlett Server v2.5.28

Revisión general antes de la siguiente partida. Va con Scarlett Launcher v2.5.32. El protocolo no cambia: también vale con la v2.5.31.

## Corregido

- **Tirones de red con el panel abierto.** Toda la red del servidor corría en el mismo hilo que la ventana, y cada línea del registro la paraba mientras se repintaba la consola. En la última partida se perdieron así hasta 2 segundos de cada 30, en ratos sueltos y para todos los jugadores a la vez. Ahora la red va aparte, y la consola se repinta como mucho cuatro veces por segundo y solo si se está viendo. La versión sin ventana no tenía este problema.
- **Parar y arrancar el servidor** desde el panel dejaba el tráfico y el coche de quien no volvía a entrar.
- **Copias de seguridad.** Fallaban con el servidor en marcha, porque la base de datos está abierta.
- **La hora del juego** volvía a la inicial al usar órdenes como `/weather`, `/traffic` o `/ff`. Ahora solo la cambia `/time`.
- **Opciones cambiadas desde la consola del panel:** se guardan al momento.
- **Archivo de configuración:** se guarda sin poder quedar a medias, y si está dañado se conserva una copia `.bad` en lugar de perderlo.
- **Teletransporte en un Windows en español:** la posición guardada perdía la coma decimal.
- El botón de iniciar y detener un recurso del panel ahora lo inicia y lo detiene de verdad.
- Un fallo aislado en la red ya no puede dejarla parada sin avisar.

## English

General review before the next session. Use it with Scarlett Launcher v2.5.32. Tested with simulated clients, not yet in a real session.

- Fixed: with the panel open, painting the console stopped the network of every player for a moment.
- Fixed: stopping and starting the server from the panel left traffic behind.
- Fixed: backups failed while the server was running.
- Fixed: commands like /weather or /traffic put the game clock back.
- Options changed from the console of the panel are saved at once, and a damaged settings file is kept aside.

## Estado

| Comprobación | Resultado |
|---|---|
| Compilado | Sí |
| Tests automáticos | Sí, 414 de 414 |
| Cliente nativo y servidor reales, sin el juego | Sí, con clientes simulados, pérdida y retardo |
| Estos cambios en partida | Pendiente |
