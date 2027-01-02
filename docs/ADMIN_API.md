# The administration, from another program

All that the window of the server does can be asked over HTTP: it is what a panel on the web uses. It is closed until the server has a key, `AdminApiKey` in `server-config.json` or the variable `SCARLETT_ADMIN_KEY`.

- Each request carries the key in the header `X-Admin-Key`. Five wrong keys from the same address close it for that address for a minute, with the answer 429.
- `X-Admin-Actor` is optional: the name of who asks, for `logs/audit.log`.
- What is sent and what is answered is JSON, up to 256 KB. The answers have `ok`, and when something goes wrong `message` says what, in the language of the server.
- 400 is a wrong request, 401 a wrong key, 404 something that is not there, 409 something that cannot be done now, 413 too much.
- Use it in your own PC or behind HTTPS. By plain HTTP anybody on the way can read the key.

```bash
curl -H "X-Admin-Key: $KEY" http://127.0.0.1:27020/api/admin/status
curl -H "X-Admin-Key: $KEY" -d '{"changes":{"Weather":"rain","MaxPlayers":24}}' http://127.0.0.1:27020/api/admin/config
```

## The server

| Route | What it does |
|---|---|
| `GET /api/admin/status` | How it is: players inside, bots, memory, and the restart that is planned |
| `GET /api/admin/config` | Each setting with its type, its limits, its words and its value. Of a secret it only says whether it is set |
| `POST /api/admin/config` | `{changes: {name: value}, password}`. All of them or none. `restart` in the answer: some need one |
| `POST /api/admin/restart` | `{seconds}` plans a restart and tells the players. `{cancel: true}` takes it back |
| `POST /api/admin/rcon` | `{command}`: an order of the console |
| `POST /api/admin/console/complete` | `{text, caret}`: how an order that is half written can go on |
| `GET /api/admin/logs/live` | `?after=&wait=&max=`: the lines after the number `after`. With `wait`, up to 25 seconds, it answers when there is a new one |
| `GET /api/admin/logs`, `GET /api/admin/logs/export` | The last lines, and all the files in a ZIP |
| `GET /api/admin/audit` | `?lines=`: who did what |
| `POST /api/admin/world`, `POST /api/admin/announce`, `GET` and `POST /api/admin/chat` | The weather and the clock, a notice, and the chat |
| `GET /api/admin/presets`, `POST /api/admin/preset` | The ready-made modes |
| `GET /api/admin/webhooks`, `POST /api/admin/webhooks/test` | What was sent to Discord, and a test |

## The players

| Route | What it does |
|---|---|
| `GET /api/admin/players` | `?search=&online=1&offset=&limit=`: everybody who has been here |
| `GET /api/admin/players/card` | `?id=`: one of them, with their money, bans and warnings |
| `POST /api/admin/players/stats` | `{playerId, money, bank, level, ...}`: only what is sent changes |
| `POST /api/admin/players/action` | `{playerId, type, payload}`: heal, teleport, give a weapon and the others of the window |
| `POST /api/admin/players/resetkey` | `{playerId}`: for somebody who changed of PC and lost their identity |
| `GET /api/admin/roles`, `POST /api/admin/role`, `/api/admin/ace` | Who is administrator, and the permissions |
| `GET` and `POST /api/admin/whitelist`, `GET /api/admin/whitelist/requests`, `POST /api/admin/whitelist/requests/resolve` | Who can join, and who asks to |
| `POST /api/admin/kick`, `/api/admin/ban`, `/api/admin/unban`, `/api/admin/warn`, `/api/admin/mute`, `GET /api/admin/bans` | Moderation |
| `/api/admin/anticheat`, `/api/admin/staff/approvals`, `/api/admin/staff/shifts` | The anti-cheat, and the staff |

## The world

| Route | What it does |
|---|---|
| `GET` and `POST /api/admin/bots`, `POST /api/admin/bots/stop`, `POST /api/admin/bots/event`, `POST /api/admin/bot` | The test bots |
| `GET` and `POST /api/admin/items`, `POST /api/admin/items/remove` | The catalog of items |
| `GET` and `POST /api/admin/waypoints`, `POST /api/admin/waypoints/remove`, `POST /api/admin/waypoints/teleport` | The saved places. Without `playerId` everybody goes |
| `/api/admin/statebags`, `/api/admin/creator` | The shared state, and what was built with the creator |

## Resources, mods and files

| Route | What it does |
|---|---|
| `GET /api/admin/bazaar` | `?language=`: what can be installed, and the frameworks |
| `POST /api/admin/bazaar` | `{action, id}`: `install`, `update`, `remove`. It answers 202 with `work` |
| `GET /api/admin/bazaar/work` | `?id=`: how that work goes |
| `POST /api/admin/bazaar/trust`, `POST /api/admin/bazaar/framework` | Accept the key of another hub, and start or stop a framework |
| `GET` and `POST /api/admin/modules` | The built-in resources: `{id, on}` or `{id, copy: true}` |
| `GET /api/admin/resources`, `POST /api/admin/resources/new`, `/api/admin/resources/state`, `/api/admin/resources/restart`, `/api/admin/resources/reload`, `/api/admin/resources/validate`, `GET /api/admin/scripts/stats` | The resources of the server |
| `GET /api/admin/mods`, `POST /api/admin/mods/add`, `/api/admin/mods/change`, `/api/admin/mods/remove`, `/api/admin/mods/scan`, `/api/admin/mods/catalog`, `/api/admin/mods/template/clear` | The mods that the players download |
| `POST /api/admin/mods/upload?name=`, `POST /api/admin/mods/template?name=` | The body is the file |
| `GET /api/admin/files` | `?path=`: a folder. Only `resources`, `logs` and `server.cfg` can be seen |
| `GET` and `POST /api/admin/files/text` | `{path, text, version}`. With the `version` that was read, it does not write over what another person changed |
| `POST /api/admin/files/folder`, `/api/admin/files/rename`, `/api/admin/files/delete` | `{path, to}` |
| `POST /api/admin/files/upload` | `?path=&name=&unpack=1&replace=1`, and the body is the file |
| `GET /api/admin/files/download` | `?path=`: a file, or a folder in a ZIP |
| `GET /api/admin/backups`, `POST /api/admin/backup`, `POST /api/admin/backups/restore`, `/api/admin/backups/delete` | The backups: `{file}` |
| `GET /api/admin/backups/download?file=`, `POST /api/admin/backups/upload` | Take one away, and bring one |

## A server in the computer of somebody else

For who runs servers for others, each one in its container. `SCARLETT_HOSTED=1` keeps its owner inside of it:

- The settings that touch the computer or its network do not change: ports, transport, relay, RCON, hub, private network and key. `GET /api/admin/config` says which ones are `locked`.
- The players, the backups and the speed of the downloads have a ceiling: `SCARLETT_HOSTED_PLAYERS`, `SCARLETT_HOSTED_BACKUPS` and `SCARLETT_HOSTED_MBPS`.
- The port of the game does not reach the administration, even with the key. Publish the web port only to the program that manages the servers.
- The owner never sees the address of a player, but can ban it: another one that is made up, and always the same, takes its place. `SCARLETT_HOSTED_VEIL` is the secret that it comes from.
- Players receive no programs from it, as `.asi` or `.dll`, and the notices only go to Discord.

`SCARLETT_HOSTED_HUB` is the hub where it is announced. `SCARLETT_HOSTED_PASS` goes with each notice, for a hub that knows who runs the servers and has to tell them from others that come from the same address. With `SCARLETT_MAINTENANCE=1` the server opens only its administration, without the game: for its files, its settings and its backups.

These variables keep the settings and the orders inside. The scripts of a resource are limited by the container: give each server its own, without privileges, with its own network and with ceilings of memory, processor and disk.
