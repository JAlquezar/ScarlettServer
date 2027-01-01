# Scarlett Server v2.24.0

Personajes que hacen lo que les dices, objetos tuyos hechos en Blender, mensajes privados y todo en portugués. Úsalo con Scarlett Launcher v2.19.0, que se actualiza a la vez.

## Nuevo

**Para jugar**

- **Mensajes privados:** `/w Ana hola` escribe solo a Ana, y `/r` contesta a la última persona.
- **Palabras que no quieres leer:** `/chat hide` y la palabra. Solo cambia lo que ves tú.
- **Una escolta** que va contigo, sube a tu coche y pelea con quien te ataque: instala `scarlett-escort` desde el Bazar y escribe `/escort`.
- **Portugués de Brasil** en el servidor, su consola, sus recursos y su guía.

**Para llevar el servidor**

- **Dos personas con el mismo nombre ya no se confunden:** a la segunda se le pone un número detrás.
- **Palabras prohibidas en los nombres:** `/names block` y la palabra. También la reconoce escrita con números u otras letras.

**Para construir y programar**

- **Objetos tuyos.** `/model add silla.glb` convierte una escena de Blender en un objeto sólido y con su imagen, para tus mapas y recursos.
- **Personajes con tareas.** Un recurso les dice qué hacer, una cosa tras otra: ir, seguir, conducir, proteger, atacar, huir, sentarse. Siguen con ello aunque se vaya quien los movía.
- **Las calles.** Los recursos encuentran la calle más cercana, su sentido, su nombre y un hueco libre para un coche.
- **Zonas con menos tráfico o menos gente** dentro de la ciudad, sin cambiar el resto.
- **Probar una función al momento:** instala `scarlett-try` y escribe `/try GetEntityCoords(me)`.
- **Un asistente como Claude puede trabajar con tu servidor** (`--mcp`): crea recursos, los prueba y lee el registro. Está en `docs/RECURSOS.md`, en "Con un asistente".

## Si algo falla

Todo sale encendido. Se apaga en la consola del servidor:

| Para | Haz |
|---|---|
| Que los personajes de los recursos no hagan tareas | `/fullsync tasks off` |
| Que no se vean los objetos hechos en Blender | `setr scarlett_models off` |
| Que dos personas puedan llamarse igual | `/names off` |
| Que una función de los recursos no haga nada | `/natives off <nombre>` |

## English

- Private messages: `/w Ana hello` writes only to Ana, and `/r` answers. `/chat hide` covers a word that you do not want to read.
- Bring your own objects: `/model add chair.glb` turns a Blender scene into a solid object for your maps and scripts.
- Characters with tasks: follow, drive, protect, attack, flee. They go on when the player who moved them leaves.
- Two people inside never have the same name, and you can forbid words in names.
- Everything speaks Brazilian Portuguese too, and an assistant like Claude can work with your server (`--mcp`).
- None of this has been played in GTA VI yet. Use it with Scarlett Launcher v2.19.0.

## Estado

| Comprobación | Resultado |
|---|---|
| Compilado | Sí |
| Tests automáticos | 1530 de 1530, y las comprobaciones en un juego simulado |
| Jugado en GTA VI | Pendiente |
