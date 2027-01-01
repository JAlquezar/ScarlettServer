# Scarlett Server v2.27.0

Los objetos que haces tú se tocan tal como son: se puede subir una rampa, entrar en una cueva y apoyarse en una torre redonda. Úsalo con Scarlett Launcher v2.22.0, que se actualiza a la vez.

## Nuevo

- **Rampas, cuevas y torres redondas.** Hasta ahora un modelo tuyo solo paraba a la gente con cajas. Escribe `solid` al final de la orden, `/model add C:\blender\rampa.glb solid`, y se toca tal como se ve, hasta 4.096 caras.
- **Si tu modelo tiene mucho detalle,** en Blender duplica el objeto, dale a la copia un nombre que empiece por `solid_` y simplifícala. La copia no se ve: solo se toca.
- **Los coches no notan las juntas de un suelo liso.** El juego recibe qué caras están juntas y cuánto gira ahí la superficie.
- **Para escribirlo a mano,** el archivo del modelo admite las líneas `solid` y `piece solid`. Está en la guía de recursos.
- **`/lab start model`** (recurso `scarlett-lab`) pone además una rampa de seis metros para probarlo.

## Si algo falla

`setr scarlett_models off` en la consola quita a la vez todos los modelos propios. Sin la palabra `solid`, un modelo sigue con cajas, como antes. Un launcher anterior al v2.22.0 deja fuera los modelos con `solid` y lo dice en su registro.

## English

- The models that you make can be touched just as they are: go up a ramp, into a cave or around a round tower. Write `/model add C:\blender\ramp.glb solid`.
- With a lot of detail, duplicate the object in Blender, give the copy a name that begins with `solid_` and make it simpler. It is not seen, only touched.
- Cars do not feel the joints of a flat floor.
- None of this has been played in GTA VI yet. `setr scarlett_models off` takes all the models away. Use it with Scarlett Launcher v2.22.0.

## Estado

| Comprobación | Resultado |
|---|---|
| Compilado | Sí |
| Tests automáticos | 1604 de 1604, y las comprobaciones en un juego simulado |
| Jugado en GTA VI | Pendiente |
