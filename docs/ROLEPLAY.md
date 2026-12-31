# A roleplay server with ESX or QBCore

ESX and QBCore are bases made for FiveM: they give each player a character with a name, money, a job and an inventory. Most roleplay resources ask for one of them. Scarlett installs them for you.

Versión en español: [ROL.md](ROL.md).

**What was checked.** Both start with nothing changed in them, and two players make their characters, get paid, pay each other, change jobs, use an item, leave and come back, and everything is still there after a restart. It is an automatic test on a simulated game. **Nobody has played it in GTA VI yet.**

## Which one

| | ESX | QBCore |
|---|---|---|
| Resources it brings | 18 | 33 |
| Download | 3 MB | 80 MB |
| Already made | Characters, money, jobs, inventory | The same, and police, doctors, shops, houses, a garage and a phone |
| Better if | You want to start small and add things | You want to see many things from the first day |

Choose one. Each has its own characters and its own money, and both at once get in the way of each other: Scarlett does not install the second one.

## Installing it

1. Open Scarlett Server and go to **Resources**, and there to **Bazaar**.
2. Press **Install** in ESX or in QBCore.
3. Wait until it says that it is running. There is nothing to restart.
4. Join the server with the game and make your character.

In a server without a window it is one order of the console: `/bazaar install esx` or `/bazaar install qbcore`.

They are downloaded from their official repositories on GitHub, in the version that was tried. Scarlett does not change them or keep copies. Their license is GPL-3.0.

## What is done alone

In FiveM somebody writes these by hand. Not here:

| What | How to turn it off |
|---|---|
| Making their tables in the database. It only adds what is missing: it never changes or deletes | `/db tables off` |
| Giving them the permissions that their commands need. In QBCore, your admins are admins there too | `/frameworks off` |
| Starting them in the right order | Write yours with `ensure` in `server.cfg` |
| Putting them in the language of the server | `setr esx:locale "en"` or `setr qb_locale "en"` in `server.cfg` |
| Using their money and their names in the bank, the contacts and the messages of Scarlett | `setr scarlett_phone_money scarlett` in `server.cfg` |
| Showing your loading screen, or the one of Scarlett, instead of the one that they bring | `setr scarlett_loadscreen qb-loading`, or `esx_loadingscreen`, to see theirs |
| Leaving you on the ground when a resource takes you to a place of GTA V | `setr scarlett_landing off` in the console or in `server.cfg` |

## The first orders

They are written in the console of the server. The number is the one of the player: `/players` shows it.

| To | ESX | QBCore |
|---|---|---|
| Change the job | `/setjob 1 police 1` | `/setjob 1 police 1` |
| Give money | `/giveaccountmoney 1 bank 500` | `/givemoney 1 bank 500` |
| Give an item | `/giveitem 1 bread 3` | `/giveitem 1 sandwich 3` |

## What will not look the same

They are made for GTA V, and GTA VI is another game. Installing more things does not fix it:

- **Places.** Police stations, shops and garages are at coordinates of Los Santos, and here they fall anywhere. They are changed in the configuration of each resource.
- **Clothes and faces.** The menus show, but the clothes of GTA V do not exist here. Your character is Jason or Lucia.
- **Animations, interiors, doors and drawings** of GTA V are not here. The resource goes on without them.
- **Vehicles and people.** A vehicle of GTA V does not appear. A person is changed for one of this game.
- **The weather.** The game decides it.

When a resource asks for something that does nothing here, the log says it once, with the reason. To know it before installing any resource of FiveM, write `/import <folder>` in the console: it reads it without running it and leaves a report.

## The places where you appear

A place of Los Santos can be the air, the underground or the sea here. When a resource of FiveM moves you more than 30 metres, Scarlett waits until the street is loaded and leaves you on the ground. If there is no ground there, it takes you back to where you were and tells you in the chat.

To choose where the new characters appear:

1. Go to that place in the game and write `/players` in the console of the server: it says where each one is.
2. Write those three numbers here and restart the resource:

| Framework | File | Line |
|---|---|---|
| ESX | `es_extended/shared/config/main.lua` | `Config.DefaultSpawns` |
| QBCore | `qb-core/config.lua` | `QBCore.Config.DefaultSpawn` |

A resource that lets you go in the air on purpose, as a parachute jump, needs `setr scarlett_landing off`.

## The phone

- The bank, the contacts and the messages of Scarlett use the character and the money of ESX or QBCore.
- QBCore brings its own phone, that also opens with M. Then the one of Scarlett opens with F6 or with `/apps`.
- The garage, the races and the groups of Scarlett still use the money of Scarlett.

## Changing something, stopping it or taking it away

- Its files are in `resources/[bazaar]/esx` or `resources/[bazaar]/qbcore`. An update keeps the ones that you changed, and leaves the new one beside, ending in `.new`.
- In **Resources**, **Stop** stops the whole set and **Remove** keeps it in a copy. The characters stay in the database.

## If you already have it

Copy its folders into `resources` and open the server again. For ESX copy the `[SQL]` folder too: it brings the jobs and the items. Do not have it copied and installed from the bazaar at once.

## If something fails

| You see | Do |
|---|---|
| A resource does not start | Look at the log of the server: it says which file and which line |
| "this server already has..." | There is another framework. Take it away first in **Resources** |
| ESX does not change a job or give an item | The `[SQL]` folder is missing: copy it beside `[core]` and restart |
| A roleplay resource asks for another that is not there | `/import resources` says what each one is missing |
