# Scarlett Server v2.22.0

Cada jugador se ve como se mueve de verdad, el servidor abre sus puertos solo y los coches se quedan donde los dejas. Cambia el protocolo de red: úsalo con Scarlett Launcher v2.17.0, que se actualiza a la vez.

## Nuevo

- **La postura real de cada jugador** llega a quien está cerca: saltos, puñetazos, caídas y gestos, tal como los hace.
- **Abre los puertos solo.** El servidor se lo pide al router y dice en palabras normales si se puede entrar desde Internet. `/ports` lo muestra.
- **Los coches se quedan donde los dejó su jugador**, un día entero, también si reinicias el servidor. Con sus daños, su combustible y su matrícula.
- **Voz:** susurrar, hablar o gritar con F9, radio con canales (`/radio 25`), volumen de cada persona (`/volume ana 50`) y llamadas dentro del móvil. La policía y las ambulancias tienen su propio canal.
- **El mapa tiene nombres, iconos, colores y rutas.** Los sitios que pones con `/place`, tu coche, las carreras, tu grupo y los avisos de la policía.
- **Los recursos pueden avisar con el aspecto del juego** (`ScarlettGameNotice`) y poner puntos de carrera con luz (`CreateCheckpoint`).
- **Combustible, matrícula y cierre con llave** para los recursos, y coches aparcados que solo existen si hay alguien cerca.
- **Motivo claro** cuando alguien no puede entrar o sale: `/kick <jugador> <motivo>` lo enseña en su launcher.

## Cambia

- **Los movimientos ocupan un tercio** y se adaptan a la línea de cada jugador.
- **Las descargas siguen donde se cortaron** y dejan sitio a quien está jugando. `/downloads` elige la velocidad.
- **Tu servidor tiene una clave propia**, `data/server_identity.key`. Es como lo reconocen los launchers: si cambias de PC, llévate la carpeta `data`.
- Los recursos oficiales se actualizan solos al iniciar.

## Si algo falla

| Para | Haz, en la consola del servidor |
|---|---|
| Que los personajes se muevan como antes | `/fullsync posture off` |
| Que no se mueva la boca de quien habla | `/fullsync faces off` |
| Que la gente suba a los coches como antes | `/fullsync boarding off` |
| Que los choques entre jugadores vayan como antes | `/fullsync contact off` |
| Que volante, ventanillas y sirenas vayan como antes | `/fullsync cabin off` |
| Que combustible, matrículas o llaves no hagan nada | `/fullsync fuel off` y `/fullsync papers off` |
| Que aviones y barcos vayan como antes | `/fullsync craft off` |
| Que las marcas del suelo se dibujen como antes | `setr scarlett_markers drawn` |
| Que los coches desaparezcan al irse la gente | `/keepcars off` |
| Que los movimientos se envíen como antes | `/netsave off` |
| Que no toque tu router | `/ports off` |
| Que las descargas no tengan límite | `/downloads off` |

## English

- You see how each player really moves: jumps, punches, falls and gestures.
- The server opens its ports on the router by itself and says whether people can join from the Internet.
- Cars stay where their player left them for a day, even if the server restarts, with their damage, fuel and plate.
- Voice has whisper and shout, radio channels, a volume for each person and calls inside the phone.
- The map shows names, icons, colours and routes for places, your car, races and your group.
- None of this has been played in GTA VI yet. Use it with Scarlett Launcher v2.17.0.

## Estado

| Comprobación | Resultado |
|---|---|
| Compilado | Sí |
| Tests automáticos | Sí, 1209 de 1209, y las comprobaciones en un juego simulado |
| Jugado en GTA VI | Pendiente |
