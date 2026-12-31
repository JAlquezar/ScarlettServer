# Scarlett Server v2.15.0

ESX y QBCore, las dos bases de rol de FiveM, se instalan con un botón y arrancan sin cambiarles nada. Úsalo con Scarlett Launcher v2.10.0.

## Nuevo

- **ESX y QBCore en el Bazar.** Pulsa **Instalar** en **Recursos**, o escribe `/bazaar install esx`. Se descargan de sus repositorios oficiales, con sus tablas, sus permisos y su orden de arranque. La guía es [docs/ROL.md](https://github.com/JAlquezar/ScarlettServer/blob/main/docs/ROL.md).
- **El Banco, los Contactos y los Mensajes** usan el personaje y el dinero de ESX o de QBCore cuando están en marcha.
- **Más recursos de FiveM funcionan sin tocarlos:** controles por número, textos, avisos, fundidos, marcas en el suelo, vehículos por su nombre y órdenes del servidor sobre un jugador. Lo que no se puede hacer aquí responde y dice por qué en el registro, una vez.
- **`/import <carpeta>`** lee un recurso de FiveM sin ejecutarlo y dice qué le falta.
- **`/players`** dice quién juega, con su número y dónde está. **`/set`** y **`/setr`** cambian un ajuste sin reiniciar.

## Arreglado

- `setr scarlett_phone ...` en la consola no hacía nada antes de esta versión, aunque las notas anteriores lo decían. Ya funciona.
- Un recurso no sabía la salud, el blindaje, el arma ni el rumbo de un jugador, ni dónde estaba en el momento de irse. Un marco de rol lo guardaba mal, y al volver aparecía en otro sitio.
- Un script se cortaba por lento cuando el lento era el PC, ocupado con otra cosa.

## Lo que no vas a ver igual

Son recursos hechos para GTA V: sus tiendas y comisarías caen en otro sitio, y su ropa, sus animaciones y sus interiores no existen en GTA VI. La guía explica qué se puede cambiar.

## Si algo falla

| Para | Haz, en la consola del servidor |
|---|---|
| Que no se creen las tablas que faltan | `/db tables off` |
| Que un marco no reciba permisos solo | `/frameworks off` |
| Apagar las funciones de FiveM que hace Scarlett | `/natives off fivem`, o el nombre de una |
| Que un recurso use las unidades de GTA VI | `/dialect <recurso> gta6` |
| Que el móvil use el dinero de Scarlett | `setr scarlett_phone_money scarlett` |
| Que un recurso pueda dejarte en el aire | `setr scarlett_landing off` |

## English

- ESX and QBCore install with one button, from their official repositories, and run without any change.
- The bank, the contacts and the messages of the phone use the character and the money of ESX or QBCore.
- Many more FiveM resources run as they come. What cannot be done in this game says why in the log.
- `/import <folder>` reads a FiveM resource without running it and says what it is missing.
- A player who comes back to a roleplay server appears where they left, with the same health.
- It has not been played in GTA VI yet: the tests use the real server and a simulated game.

## Estado

| Comprobación | Resultado |
|---|---|
| Compilado | Sí |
| Tests automáticos | Sí, 734 de 734 |
| ESX y QBCore, dos jugadores: personaje, sueldo, pago, trabajo, objeto, móvil, salir, volver y reiniciar | Sí, 17 pasos de 17 en cada uno, con el servidor real y un juego simulado |
| Jugado en GTA VI | Pendiente |
