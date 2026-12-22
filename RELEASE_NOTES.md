# Scarlett Server v2.5.15

**Actualiza también el launcher a v2.5.20.** Los launchers anteriores no pueden entrar en este servidor.

## Cambios

- La conexión de juego queda ligada a la entrada en el servidor y a la identidad de cada jugador.
- Expulsar o banear corta también la conexión de juego.
- El servidor decide el autor de cada mensaje, la instancia y las bajas.
- Límites de tráfico por dirección y por jugador.
- El protocolo antiguo sin cifrar queda desactivado por defecto.
- Nuevo comando `/resetkey <playerId>` para un jugador que haya perdido su identidad.

La primera vez que cada jugador entre, el servidor guardará su identidad. Tras reiniciar el servidor hay que volver a entrar desde el launcher.

## Estado

| Comprobación | Resultado |
|---|---|
| Compilado | Sí |
| Tests automáticos | Sí, 107 de 107 |
| Validado en partida | Pendiente |
