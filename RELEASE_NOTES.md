# Scarlett Server v2.17.0

El móvil se maneja como el del juego, con un aspecto nuevo, y todos los servidores tienen pantalla de carga. Úsalo con Scarlett Launcher v2.12.0.

## Nuevo

- **Puedes andar con nuestras aplicaciones abiertas.** También saltar y mover la cámara. Se usan con las teclas del móvil: flechas para moverte, Intro para elegir y R para volver, o la cruceta, A y B. Al pie pone qué hace cada una, con las teclas que tengas en el runner.
- **Aspecto nuevo** en Apps, Banco, Contactos, Mensajes, Grupo, Carreras y Garaje: la letra, los menús y la forma de marcar lo elegido siguen el estilo del juego. El fondo del móvil es la ciudad, con la luz de la hora que sea.
- **Enviar dinero es más corto:** hay botones para sumar 100, 1.000 y 10.000 sin escribir.
- **Pantalla de carga propia**, `scarlett-loadscreen`. Lleva el nombre y la descripción de tu servidor, cuántos juegan, por dónde va la entrada y consejos. Mientras el jugador entra, sobre la ciudad se hace de noche.

## Arreglado

- En Mensajes, algunas respuestas rápidas no se podían alcanzar.
- En el Banco, el sello de "Enviado" tapaba la cantidad.

## Lo que tienes que saber

- **Mientras escribes, el personaje se para**, porque todo el teclado es de la página. Con Intro o Escape dejas de escribir y vuelve a andar.
- Con un launcher anterior, el móvil sigue con el ratón.
- Si un recurso tuyo ya trae pantalla de carga, se usa la tuya. Para cambiar la nuestra, copia `base-resources/scarlett-loadscreen` a `resources` y edita su `config.js`: título, textos, imágenes, color, consejos y enlaces.
- Garaje, Grupo y Carreras se actualizan solos si los instalaste desde el Bazar.

## Para quien hace recursos

- `AddApp` acepta `keys = true`: tu página se usa con las flechas y el jugador puede andar. Sin eso, tiene su cursor como hasta ahora. Está en [docs/RECURSOS.md](https://github.com/JAlquezar/ScarlettServer/blob/main/docs/RECURSOS.md).
- El kit tiene un archivo más, `html/kit.woff2`, y tres colores principales: `--tint`, `--ground` y `--accent`.

## Si algo falla

| Para | Haz, en la consola del servidor |
|---|---|
| Volver al ratón dentro del móvil | `setr scarlett_phone_walk off` |
| Quitar la pantalla de carga | `/base scarlett-loadscreen off` |
| Abrir las aplicaciones en la esquina de la pantalla | `setr scarlett_phone icons` |

## English

- You can walk, jump and look around with our phone applications open, and use them with the keys of the phone: arrows, Enter, and R to go back.
- New look for Apps, Bank, Contacts, Messages, Group, Races and Garage, close to the menus of the game.
- Every server has a loading screen with its name, how far you are and some tips, while the night falls over the city. Yours is used instead if you have one.
- `setr scarlett_phone_walk off` goes back to the mouse, and `/base scarlett-loadscreen off` removes the loading screen.
- Players need Scarlett Launcher v2.12.0 to walk with an application open. It has not been played in GTA VI yet.

## Estado

| Comprobación | Resultado |
|---|---|
| Compilado | Sí |
| Tests automáticos | Sí, 799 de 799 |
| Teclas de cada aplicación, en un navegador | Sí, 42 comprobaciones |
| Jugado en GTA VI | Pendiente |
