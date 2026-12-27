# Scarlett Server v2.9.0

Cuatro scripts oficiales de Scarlett, que se instalan desde el bazar. Úsalo con Scarlett Launcher v2.6.2 o v2.6.3: la partida no cambia.

## Nuevo

- **Laboratorio** (`/lab start`): te pone delante, una a una, las cosas que hay que mirar dentro del juego, y guarda un informe con lo que respondes. Solo para administradores.
- **Carreras** (`/race`): graba un circuito conduciéndolo y compite en él, con vueltas, puestos, cuenta atrás y los diez mejores tiempos.
- **Garaje** (`/garage`): compra coches con el dinero del servidor, sácalos, guárdalos, ciérralos y véndelos.
- **Grupos** (`/group` y `/g`): invita a tus amigos, habla solo con ellos, míralos en el mapa y no os hagáis daño.
- **Para quien escribe scripts:** `GetPlayerMoney`, `TakePlayerMoney` y `GivePlayerMoney`, con motivo y registro, e `IsPlayerChatMuted`. Las variables `scarlett_pvp` y `scarlett_version` ya dicen la verdad desde el arranque.

## Qué conviene saber

- Los cuatro están en español y en inglés, y cada jugador los ve en su idioma. Cada uno tiene un `config.lua`, que se conserva al actualizar.
- Aparecen en el bazar si tu hub tiene Scarlett Backend v0.9.0.
- Grabar o borrar circuitos es cosa de los administradores. Para alguien más: `add_ace group.mod command.racetracks allow`, o `anybody_records = true` en su `config.lua`.
- Grupos evita el daño entre compañeros en los ocho primeros grupos, y solo si el PvP del servidor está encendido.
- El dibujo en pantalla, las marcas del mapa y la página del Laboratorio aún no se han visto en el juego real. Todo se puede usar también desde el chat.

## Si algo falla

Para el script en su ficha de "Recursos", o con `/resource stop <nombre>`. Al pararse se lleva sus coches y sus marcas.

## English

- New: four official scripts, ready to install from the bazaar: Lab, Races, Garage and Groups.
- New: Races records a track while you drive it, with laps, places and best times.
- New: Garage sells cars for the money of the server, and keeps, locks and calls them back.
- New: Groups has invitations, a chat of its own, friends on the map and no damage between them.
- New: Lab takes an admin through what has to be checked inside of the game, and writes a report.
- They need a hub with Scarlett Backend v0.9.0. They have not been tested in game yet.

## Estado

| Comprobación | Resultado |
|---|---|
| Compilado | Sí |
| Tests automáticos | Sí, 663 de 663 |
| Los cuatro scripts con un servidor y un cliente reales, y un juego inventado | Sí, sin fallos |
| Validado en partida | Pendiente |
