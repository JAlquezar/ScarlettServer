# Privacidad: qué envía el servidor y qué guarda

In English: [PRIVACY.md](PRIVACY.md)

Esta página es para quien monta un servidor de Scarlett. La de los jugadores está [en el launcher](https://github.com/JAlquezar/ScarlettLauncher/blob/main/docs/PRIVACIDAD.md).

No hay estadísticas de uso. Lo que hacen tus jugadores se queda en tu servidor, y cuidarlo es cosa tuya.

## Qué envía el servidor

| A quién | Para qué | Qué | Cómo se apaga |
|---|---|---|---|
| `github.com` y sus direcciones (`api.github.com`, `raw.githubusercontent.com`), y el hub de Scarlett (`scarlett-api.jalquezar.com`) | Buscar versiones nuevas al abrir y cada 30 minutos | El nombre y la versión del programa | "Actualizar al abrir y buscar versiones nuevas cada 30 minutos" |
| El hub de Scarlett | Salir en la lista pública. Solo si el servidor es **público**: viene como privado | Nombre, descripción, dirección, puertos, normas, enlaces, mods obligatorios, versión, la mitad pública de su clave, y cuántos jugadores hay y ha habido. Nunca quiénes son. La lista es pública, y la dirección también | Visibilidad: "Privado (IP + contraseña)" |
| El hub de Scarlett | Probar desde fuera si se puede entrar. Con un servidor público en cada aviso, y siempre que lo pidas con `/ports check` | La dirección y los dos puertos del servidor, y su identificador | Igual que la fila de arriba, y no pedirlo |
| El hub de Scarlett | Que tus amigos entren con un código, también en un servidor **privado** | El nombre, la mitad pública de la clave, y las direcciones y el puerto del servidor: la de Internet y las de tu casa. Solo se dan a quien trae el código, las de tu casa solo a quien está en ella, y se olvidan al cerrar el servidor. No sale en ninguna lista | `/invite off`, o `InviteCode` a `false` en `server-config.json` |
| `stun.cloudflare.com` y `stun.l.google.com` | Saber la dirección del servidor en Internet, para el código, cada 20 segundos | Una pregunta sin datos. Ven la dirección de la que sale, como cualquier página que visitas | `/invite off`, u otros en `StunServers` |
| Tu router | Pedirle que deje pasar los dos puertos del servidor, y retirarlo al cerrar el servidor | Los puertos, la dirección de este PC en tu red y el identificador del servidor | `/ports off`, u `OpenPorts` a `false` en `server-config.json` |
| Discord | Avisos en tu canal. Solo si escribes la dirección de un webhook | El nombre de quien entra. En avisos, expulsiones y vetos, el jugador, el motivo y quién lo hizo | Quita la dirección, o las dos casillas que tiene al lado |
| Quien pregunte en tu red local | Que los launchers de tu casa encuentren el servidor | Lo mismo que en la lista pública | `EnableLanDiscovery` a `false` en `server-config.json` |

El botón que instala ESX o QBCore los descarga de `github.com`. Los recursos que añades son programas de otros y pueden enviar cosas a otros sitios: míralos antes de fiarte.

## Qué guarda el servidor

Todo está en la carpeta del servidor:

- `data/players.json`: de cada jugador, nombre, identificador, clave pública, las direcciones IP desde las que ha venido, primera y última visita, tiempo jugado, y su dinero, su personaje y sus cosas.
- `data/bans.json`: quién está vetado y por qué, con la dirección IP si vetas por dirección.
- La base de datos de los recursos, si usas alguno que la tenga.
- `logs`: lo que pasa en el servidor, chat incluido. No se borran solos, salvo los del mundo (`world-*.jsonl`), de los que quedan los 8 últimos. Esos se apagan con `worldlog off`.
- Las copias de seguridad, que llevan una copia de todo `data`.

La voz va de un jugador a los demás a través del servidor, y no se graba.

"Exportar Logs" crea un ZIP sin claves ni contraseñas, pero con nombres y con el chat. No se envía a ningún sitio.

## Si un jugador te pide que borres lo que tienes suyo

Para el servidor, quita su entrada de `data/players.json` y haz lo mismo en la base de datos de tus recursos. Después borra los registros y copias antiguos, o espera a que se sustituyan. Según dónde vivas, la ley puede obligarte a hacerlo, y a contar a tus jugadores qué guardas.
