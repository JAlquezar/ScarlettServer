# Scarlett Server v2.5.20

Funciona con Scarlett Launcher v2.5.20 y posteriores. El registro de entidades necesita el launcher v2.5.22 o posterior; se recomienda la v2.5.24.

## Cambios

- **Con el registro de entidades apagado, la red funciona igual que en la v2.5.16.** El servidor solo lo ofrece a los jugadores cuando se enciende con `/entities`, y las mejoras de red que necesita solo se usan entonces.
- **Con el registro encendido y mala red, un mensaje atrasado ya no baja a nadie del coche.** Podía dejar sin conductor un vehículo por el que competían dos jugadores.

El registro sigue apagado por defecto.

## Estado

| Comprobación | Resultado |
|---|---|
| Compilado | Sí |
| Tests automáticos | Sí, 205 de 205 |
| Tests de la v2.5.16, sin cambios, con el registro apagado | Sí, 109 de 109 |
| Simulador con un 15 % de pérdida y 120 ms de retardo, 60 sesiones por modo | Sí |
| Registro de entidades, bots y reanimación en partida | Pendiente |
