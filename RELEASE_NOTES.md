# Scarlett Server v2.5.24

Funciona con Scarlett Launcher v2.5.20 y posteriores. Lo nuevo necesita el launcher v2.5.28 en cada jugador; uno con una versión anterior sigue entrando y juega como hasta ahora.

## Sincronización total: `/fullsync on|off`

**Viene apagada.** Se enciende y se apaga desde la consola, con gente dentro, y se guarda en la configuración. Con ella encendida, todos ven lo mismo:

- **Jugadores:** saltar, trepar, escaleras de mano, caer, nadar, bucear, paracaídas, cubrirse, agacharse, recargar, pelear cuerpo a cuerpo, asomarse por la ventanilla y disparar, tocar el claxon, usar escenarios del juego y mirar a un sitio.
- **Policía y otros personajes:** a quién apuntan, cuándo disparan y qué golpes dan. Pueden herir a un jugador de otro PC. La policía de cada jugador buscado le sigue a cualquier zona.
- **Mundo:** explosiones, fuego, granadas y cohetes en el aire, y farolas, vallas y otros objetos rotos.
- **Vehículos:** puertas, ventanillas, intermitentes, luces, techo, suciedad, depósito, fuego y coche destrozado. Quien llega más tarde recibe el estado actual.

La policía, los peatones y el tráfico necesitan `/entities all`; los vehículos, `/entities vehicles` o más. El resto funciona siempre.

El daño lo decide una sola partida, la de quien ataca, y el servidor comprueba distancia, dueño y límites en el que causan los personajes.

**No se sincronizan todavía:** la forma exacta de las abolladuras, las armas en el suelo y los gestos por animación.

## Probar sin compañía: `/bot double [metros]`

- Un bot que repite lo que haces, a unos metros: es tu personaje visto como lo verían los demás. Para las peleas, `/bot double 1.3`.

## Estado

| Comprobación | Resultado |
|---|---|
| Compilado | Sí |
| Tests automáticos | Sí, 394 de 394 |
| Cliente nativo y servidor reales, sin el juego | Sí, con pérdida y retardo, también encendiendo y apagando la opción con todos dentro |
| Lo nuevo de esta versión en partida | Pendiente |
