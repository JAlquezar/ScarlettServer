# Scarlett Server v2.18.0

Chat nuevo, con historial y ayuda al escribir órdenes, y un móvil sin las aplicaciones del juego que chocan con las tuyas. Úsalo con Scarlett Launcher v2.13.0.

## El chat

- **Se puede releer.** Guarda las 200 últimas líneas con su hora. Ábrelo con la tecla de siempre (Y) y sube con RePág o la rueda.
- **Te ayuda con las órdenes.** Al escribir `/` salen las que puedes usar y qué hace cada una. Tab completa, las flechas eligen, y después salen los argumentos: jugadores, coches, opciones. Si algo no vale, te lo dice antes de enviarlo.
- **Cada jugador lo pone a su gusto:** `/chat window` lo mete en un recuadro y `/chat transparent` lo deja sobre el juego. También `/chat large`, `/chat time 30` y `/chat show always`. Se guarda.
- Las flechas recuperan lo que enviaste antes, y Escape no borra lo que tenías a medias.
- Las muertes, entradas y salidas ya no ocupan el chat: van arriba a la derecha.

## El móvil del juego

- **Ya no salen las aplicaciones que chocan.** El Banco, los Contactos y los Mensajes de Scarlett ocupan el sitio de BuckMe, Contactos y WhatUp. Se quitan también las casas, el taxi y el patinete, que gastan el dinero de la historia, y el servidor no lo conoce.
- Si paras un recurso nuestro, vuelve la aplicación del juego que sustituía.
- Las tiendas del juego y el dinero que se recoge por la calle siguen como estaban.

## Para quien crea recursos

- `chat:describe` explica una orden y sus argumentos, en varios idiomas. Solo la ve quien puede usarla.
- `replaces = 'bank'` en `AddApp` pone tu aplicación en el lugar de una del juego.
- Todo está en [docs/RECURSOS.md](https://github.com/JAlquezar/ScarlettServer/blob/main/docs/RECURSOS.md).

## Arreglado

- **Con ESX o QBCore instalado se veía su pantalla de carga y no la del servidor.** Ahora se ve la tuya y, si no tienes, la de Scarlett. `setr scarlett_loadscreen <recurso>` elige una por su nombre.

## Si algo falla

| Para | Haz, en la consola del servidor |
|---|---|
| Volver al chat de antes | `setr scarlett_chat native` |
| Poner otra vez el nuevo | `setr scarlett_chat page` |
| Que vuelvan todas las aplicaciones del juego | `setr scarlett_phone_game all` |

Se nota al momento, sin reiniciar. Quien tenga un launcher anterior sigue con el chat de antes, y en él las órdenes salen sin explicación.

## English

- New chat: scroll back through the last 200 lines, and press Tab or the arrows to complete an order with its arguments.
- Each player chooses how it looks: `/chat window`, `/chat transparent`, `/chat large`, `/chat time 30`.
- The phone of the game no longer shows the applications that clash with those of the server: bank, contacts, messages, houses, taxi and scooter.
- With ESX or QBCore, the loading screen is the one of your server.
- `setr scarlett_chat native` and `setr scarlett_phone_game all` bring back what there was before.
- It has not been played in GTA VI yet.

## Estado

| Comprobación | Resultado |
|---|---|
| Compilado | Sí |
| Tests automáticos | Sí, 802 de 802, y 14 de la página del chat |
| Jugado en GTA VI | Pendiente |
