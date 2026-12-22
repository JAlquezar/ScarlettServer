# Scarlett Server v2.5.18

Funciona con Scarlett Launcher v2.5.20 y posteriores. Las novedades de entidades necesitan el launcher v2.5.22.

## Cambios

- `/netcut <segundos>` simula un corte de red: el servidor deja de oír y de responder a los jugadores durante ese tiempo, y los bots siguen. Sirve para probar la reconexión cuando el juego y el servidor están en el mismo PC. Sin número, dura 20 segundos; el máximo es 120.

- Con el registro de entidades encendido, quien ya tiene mucho tráfico propio sigue viendo el de los demás: al menos 16 coches y 16 peatones. Antes su propio tráfico podía llenar el cupo y faltaban peatones cercanos.
- Un vehículo que se queda sin dueño pasa en el acto al jugador que quede cerca, aunque ese jugador acabe de recuperar la conexión. Antes podía esperar hasta 10 segundos.

Lo demás es igual que en la v2.5.17: registro de entidades apagado por defecto (`/entities`), bots de prueba y reanimación limitada a 4 segundos.

## Estado

| Comprobación | Resultado |
|---|---|
| Compilado | Sí |
| Tests automáticos | Sí, 200 de 200 |
| Simulador con un 15 % de pérdida y 120 ms de retardo, 60 sesiones por modo | Sí |
| Reconexión del cliente real tras 17 segundos de corte, sin el juego | Sí |
| Registro de entidades, bots y reanimación en partida | Pendiente |
