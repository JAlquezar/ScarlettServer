# Scarlett Server v2.16.1

Los recursos se pueden escribir también en JavaScript, y el servidor crea uno por ti para empezar. Úsalo con Scarlett Launcher v2.11.1.

## Nuevo

- **Crea tu recurso con una orden.** `/resource new page mi-tienda` hace la carpeta, la arranca y te dice cómo abrirla en el juego. Hay tres plantillas: `empty`, lo mínimo; `page`, una página con su tecla; y `phone`, una aplicación del móvil. Al guardar un archivo, el recurso se reinicia solo.
- **JavaScript en los recursos**, en el servidor y en el juego de cada jugador. Un recurso puede tener archivos en Lua y en JavaScript a la vez. Añade `js` al final de la orden para crear la plantilla en JavaScript: `/resource new page mi-tienda js`.
- **La guía para crear recursos** explica las plantillas y las diferencias entre los dos lenguajes: [docs/RECURSOS.md](https://github.com/JAlquezar/ScarlettServer/blob/main/docs/RECURSOS.md).

## Arreglado

- Con el PC muy ocupado, el servidor podía cortar un recurso que no tenía la culpa, y una página se quedaba sin su respuesta. Ahora cuenta lo que trabaja el recurso, no lo que tarda el PC, con un margen corto.
- Un recurso colgado hacía esperar a quien quería entrar hasta que el servidor lo paraba, y un launcher antiguo se quedaba fuera. Ahora se atiende a quien espera entre corte y corte.
- Un bot de prueba que fallaba al empezar se quedaba parado sin decirlo. Ahora el registro dice por qué, y lo vuelve a intentar.

## Lo que tienes que saber

- No es Node.js: un recurso que necesite módulos de npm, archivos del disco o abrir conexiones por su cuenta no funciona, y el registro lo dice.
- Un jugador con un launcher anterior a la v2.11.0 no puede ejecutar los archivos `.js` de su lado. El resto del recurso le funciona, y la consola del servidor avisa.

## Si algo falla

| Para | Haz, en la consola del servidor |
|---|---|
| Apagar JavaScript en todo el servidor | `/js off` |
| Volver a encenderlo | `/js on` |
| Parar un solo recurso | `/resource stop <nombre>` |

## English

- `/resource new page my-shop` makes a resource that already works: an empty one, one with a page, or an application of the phone. Saving a file starts it again by itself.
- Resources may be written in JavaScript too, on the server and in the game of each player, and may mix it with Lua.
- It is not Node.js: there are no npm modules, and no access to the disk or the network. `/js off` turns it off.
- The guide to make resources explains the templates and the differences between the two languages.
- Players need Scarlett Launcher v2.11.1 for the JavaScript of their side. It has not been played in GTA VI yet.

## Estado

| Comprobación | Resultado |
|---|---|
| Compilado | Sí |
| Tests automáticos | Sí, 798 de 798 |
| ESX y QBCore otra vez con el motor nuevo | Sí, 18 pasos de 18 en cada uno, instalados desde GitHub, con el servidor real y un juego simulado |
| Jugado en GTA VI | Pendiente |
