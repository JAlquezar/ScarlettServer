# Privacy: what the server sends and what it keeps

En español: [PRIVACIDAD.md](PRIVACIDAD.md)

This page is for whoever hosts a Scarlett server. The one for players is [in the launcher](https://github.com/JAlquezar/ScarlettLauncher/blob/main/docs/PRIVACY.md).

There are no usage statistics. What your players do stays in your server, and looking after it is up to you.

## What the server sends

| To whom | What for | What | How to turn it off |
|---|---|---|---|
| `github.com` and its addresses (`api.github.com`, `raw.githubusercontent.com`), and the hub of Scarlett (`scarlett-api.jalquezar.com`) | To look for new versions when it opens and every 30 minutes | The name and version of the program | "Update on start and look for new versions every 30 minutes" |
| The hub of Scarlett | To be in the public list. Only if the server is **public**: it comes as private | Name, description, address, ports, rules, links, required mods, version, the public half of its key, and how many players there are and have been. Never who they are. The list is public, and so is the address | Visibility: "Private (IP + password)" |
| The hub of Scarlett | To try from outside whether people can enter. With a public server at each notice, and always when you ask for it with `/ports check` | The address and the two ports of the server, and its id | The same as the row above, and not asking for it |
| The hub of Scarlett | So that your friends enter with a code, also in a **private** server | The name, the public half of the key, and the addresses and port of the server: the ones of the Internet and of your house. They are given only to who brings the code, the ones of your house only to who is in it, and they are forgotten when the server closes. It is not in any list | `/invite off`, or `InviteCode` to `false` in `server-config.json` |
| `stun.cloudflare.com` and `stun.l.google.com` | To know the address of the server in the Internet, for the code, each 20 seconds | A question without data. They see the address that it comes from, as any page that you visit | `/invite off`, or others in `StunServers` |
| Your router | To ask it to let the two ports of the server in, and to take it back when the server closes | The ports, the address of this PC in your network and the id of the server | `/ports off`, or `OpenPorts` to `false` in `server-config.json` |
| Discord | Notices in your channel. Only if you write the address of a webhook | The name of whoever joins. In warnings, kicks and bans, the player, the reason and who did it | Take away the address, or the two boxes next to it |
| Whoever asks in your local network | So that the launchers of your home find the server | The same as in the public list | `EnableLanDiscovery` to `false` in `server-config.json` |

The button that installs ESX or QBCore downloads them from `github.com`. The resources that you add are programs by others, and can send things to other places: look at them before you trust them.

## What the server keeps

All of it is in the folder of the server:

- `data/players.json`: of each player, name, id, public key, the IP addresses that they came from, first and last visit, time played, and their money, character and things.
- `data/bans.json`: who is banned and why, with the IP address if you ban by address.
- The database of the resources, if you use one that has it.
- `logs`: what happens in the server, chat included. They are not deleted by themselves, except the ones of the world (`world-*.jsonl`), of which the last 8 stay. Those stop with `worldlog off`.
- The backups, which have a copy of all of `data`.

The voice goes from one player to the others through the server, and is not recorded.

"Export Logs" makes a ZIP without keys or passwords, but with names and with the chat. It is not sent anywhere.

## If a player asks you to delete what you have of them

Stop the server, take their entry out of `data/players.json`, and do the same in the database of your resources. Then delete the old logs and backups, or wait until you replace them. Depending on where you live, the law can make you do it, and tell your players what you keep.
