# Scarlett Server v2.5.23

Funciona con Scarlett Launcher v2.5.20 y posteriores. Las opciones nuevas necesitan el launcher v2.5.27; un jugador con uno anterior sigue entrando y juega como hasta ahora.

**Todo lo nuevo viene apagado.** Se enciende y se apaga desde la consola, con gente dentro, y se guarda en la configuración. Sin valor, cada comando muestra el estado.

## Seguridad: actualiza si usas recursos con parte de servidor

- El servidor ya solo entrega a los jugadores los archivos que un recurso declara para el cliente.

## Scripts en el juego: `/clientscripts on|off`

- **Un recurso puede tener parte de cliente.** El jugador no instala nada: al entrar descarga los scripts, comprueba su huella y los ejecuta en una caja cerrada, sin acceso a su disco, a sus programas ni a la red.
- Eventos de red, `exports`, hilos, comandos, convars, KVP y state bags, con los nombres de FiveM.
- Un recurso puede crear vehículos y personajes que ven todos. Hace falta `/entities vehicles` o más, y desaparecen al parar el recurso.
- Un recurso que se bloquea se para solo, sin parar el juego ni el servidor.
- **`scarlett-demo`** viene incluido para probarlo: `/clientscripts on`, `/resource start scarlett-demo` y, en el chat del juego, `/demo`.
- Hoy sirve para escribir recursos propios. Casi ningún recurso de FiveM funciona todavía en el cliente sin cambios: falta la interfaz web y parte de las funciones del juego.

## Más jugadores juntos: `/netbatch on|off` y `/cipher chacha|aes`

- `/netbatch on` agrupa los envíos y actualiza con menos frecuencia a los jugadores lejanos.
- `/cipher aes` cambia al cifrado AES-GCM. Se negocia con cada jugador sin desconectarlo. Ahorra CPU cuando el reparto está apagado; con él encendido no se nota.
- Medido con clientes simulados en un i7-14700K, con `/netbatch on`:

| Jugadores | CPU de un núcleo, antes | Ahora | Retraso p95, antes | Ahora |
|---|---|---|---|---|
| 64 juntos | 99 % | 26 % | 390 ms | 21 ms |
| 128 repartidos | 40 % | 30 % | 50 ms | 19 ms |

- Con todo apagado, 64 jugadores juntos siguen saturando el servidor.

## Anti-cheat que solo observa: `/anticheat off|record`

- Escribe en el registro velocidades, teletransportes, cadencias y daños que no parecen posibles. **No expulsa, no corrige y no sanciona.** Sirve para medir falsos positivos antes de decidir nada.

## Estado

| Comprobación | Resultado |
|---|---|
| Compilado | Sí |
| Tests automáticos | Sí, 376 de 376 |
| Cliente nativo y servidor reales, sin el juego | Sí, con pérdida y retardo, también cambiando las opciones con todos dentro |
| Carga con clientes simulados, en un solo PC | Sí |
| Lo nuevo de esta versión en partida | Pendiente |
