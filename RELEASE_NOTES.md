# Scarlett Server v2.13.0

Al tocar un icono de un recurso en el móvil del juego, su página se abre en la pantalla de ese móvil, y no en una esquina. Necesita Scarlett Launcher v2.8.0.

## Nuevo

- **La página va dentro del móvil.** El garaje, la tienda y "Más" llenan la pantalla del móvil que lleva el personaje. El ratón se queda dentro, con un punto como cursor. La raya de abajo o Escape vuelven a los iconos.
- **Dibujos distintos.** Garaje, Grupo y Carreras usan otros que tiene el juego, en vez del engranaje de Ajustes. "Más" lo sigue llevando.
- **Para quien hace recursos:** no hay que cambiar nada. Tu página recibe dónde dibujar, como hasta ahora. La guía cuenta las medidas y la función nueva, `ScarlettPhoneGlass`.

## Cambios

- Si el personaje guarda el móvil con una página abierta, la página se cierra.
- Grupo y Carreras siguen escribiendo su orden en el chat: todavía no tienen página.
- Los mandos no mueven el cursor de una página. Hace falta el ratón.

## Si algo falla

| Para | Haz, en la consola del servidor |
|---|---|
| Que las páginas se abran en la esquina, como en la v2.12.0 | `setr scarlett_phone icons` |
| Dejar el móvil del juego como el original | `setr scarlett_phone off` |

Si el launcher no encuentra la pantalla del móvil, la página se abre sola en la esquina. El registro del jugador dice por qué, en las líneas `[phone]`.

## English

- Touch an icon of a resource in the phone of the game, and its page opens in the screen of that phone, not on a corner.
- The mouse stays in the phone while a page is there. Escape goes back to the icons.
- The garage, the group and the races have drawings of their own now, not the one of the settings.
- It needs Scarlett Launcher v2.8.0. It has not been checked in a game yet: `setr scarlett_phone icons` brings the corner back.

## Estado

| Comprobación | Resultado |
|---|---|
| Compilado | Sí |
| Tests automáticos | Sí, 682 de 682 |
| Los iconos de los recursos en el móvil del juego | Sí, en partida |
| La página dentro de ese móvil | Pendiente |
