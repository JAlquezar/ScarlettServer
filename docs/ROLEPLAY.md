# A roleplay server

There are two ways, and you choose one:

- **The roleplay of Scarlett.** It comes inside of the server, made for GTA VI. It is turned on with an answer or an order, and there is nothing to download.
- **ESX or QBCore.** They are the bases of FiveM. They suit you if you already have resources made for one of them.

Versión en español: [ROL.md](ROL.md).

## The roleplay of Scarlett

Since Scarlett Server v2.19.0. The first time that a new server is opened, the panel asks whether it is **Free** or **Roleplay**. It can be changed whenever you want, also with people inside:

| I want to | How |
|---|---|
| Change to roleplay, or back to free | `/mode roleplay`, `/mode freeroam`, or "Game mode" in the World page |
| Start a server without a window in roleplay | `--mode roleplay`, or the variable `SCARLETT_MODE=roleplay` |

**What was checked.** Jobs, gangs, money, fines, hunger and wounds pass automatic tests on a simulated game. **Nobody has played it in GTA VI yet.**

### Setting up the city

The map starts empty: you decide where each thing goes. Join with the game as an administrator, go to the place and write the order.

| Order | What it puts where you are |
|---|---|
| `/place food`, `/place pharmacy`, `/place weapons` | Food shop, pharmacy and gun shop |
| `/place clothes` | Clothes shop, with the clothes of the game |
| `/place dealer`, `/place garage` | Car dealer, and a garage to keep the cars and take them out |
| `/place atm` | Cash machine, with the page of the bank |
| `/place register` | A shop that can be robbed. Stand where the one behind the counter will be, looking at the customers |
| `/place remove` | Removes the nearest one |

`/place` alone opens a menu with all of them. The players use them with **E**, or with `/use`.

### Jobs and gangs

- `/job` opens your job. Without one, it shows those that anybody may take: mechanic and taxi.
- `/duty` starts and stops working. Only who is working gets the pay and the calls. The others receive a small help.
- `/call police there is a robbery` tells who is working, with the place on their map and its postal code. With that code, `/postal 5640` puts the way there.
- `/gang` opens your gang.
- `/setjob ana police 4` and `/setgang ana tide` are for the owner: they put the first boss. From there on, the boss hires, promotes, fires and runs the fund from their menu.

| Job | What it can do to who is near |
|---|---|
| Police | Fine, put in handcuffs, and search or lead by the arm who is in them |
| Ambulance | Heal, and send the bill |
| Mechanic | Repair the vehicle, and send the bill |
| Taxi | Charge for the ride |

A bill is accepted by who pays it. A fine is taken at once.

Anybody can carry somebody else: with `/carry`, or by looking at them and choosing **Carry**. The other one says yes or no; who is dead is not asked. `/carry` again puts them down, and who is carried gets down in the same way. Where the body goes is changed in `config.lua`: `carry` and `lead`.

Who works as police stops the cars of the street: with `/pullover` the one in front, up to 40 metres, or by looking at it with **Alt**. It goes to the side of the street and waits. Beside it, `/pullover` opens what can be done: out of the car, hands up, on the ground, search, and let them go. Going more than 120 metres away lets it go.

Anybody can search who is dead in the street, or who gave up when the police told them to: near them, with `/search` or by looking at them. It takes four seconds, each one is searched only once, and there is little: up to $60, and sometimes water, food or a bandage. Each player gets $250 and eight searches every twenty minutes at most. It is changed in `config.lua`: `stops` and `bodies`.

When the police of the game arrests somebody, they lose their stars, pay a fine to the fund of the police, $200 for each star, and come out free in the street of the nearest police station. For half a minute the agents of the game do not look at them. Who works as police is told, and the police of the game does not look for them. It is changed in `config.lua`: `arrest_fine`, `arrest_quiet` (seconds of calm), `arrest_cuffs` (minutes in handcuffs for each star; none from the factory), `stations` (the police stations) and `police_safe`.

### The money of the game is the one of the server

Since Scarlett Server v2.20.0 and Scarlett Launcher v2.14.0 there are not two moneys. The game always has what the server says, also with ESX or QBCore:

- What a shop or a workshop of the game charges comes out of the money of the server. If there is not enough, it takes what there is.
- A cash machine of the map opens the page of your bank, with **E**: take out, put in, send and see what moved. It is only used in front of it.
- What the game gives, as the loot of a robbery, **does not count**: each game decides it by itself and the server cannot check it. With `set scarlett_loot 500` it counts, up to that much each minute.
- When you leave the server, the game gets back the money that it had.

The money is always on the screen, at the top right. This was tried on a simulated game: **it has not been seen in GTA VI yet.**

### Robberies and dead bodies

`/place register` puts somebody behind a counter. Who comes near with a weapon in their hand robs them by looking at them and choosing **Rob the shop**, or with **E**:

- The money comes out little by little, while they stay within 8 metres, alive and with the weapon. Going away ends it, and they keep what they have.
- They get two stars, and who is working as police is told where it is.
- It goes in a bag on their back, that everybody sees. It is money when they have been 150 metres away and two minutes have gone by.
- If they die or leave, the bag falls and somebody else can pick it up. Who works as police takes it back, for a reward.
- The same shop rests 15 minutes, and the same player waits 5.

It is there in every mode of the server: with no `/place register` there is nothing to rob. In roleplay, looking at a dead player offers **Search the body**: half of the cash, up to $1,000, and two things of their bag. Each player, once every ten minutes. The dead of the street are searched in another way: see [Jobs and gangs](#jobs-and-gangs).

Everything is changed in the `config.lua` that `/base heists copy` leaves you. It passes automatic tests: **nobody has played it in GTA VI yet**, and where the bag goes on the back may need changing (`bag.at` and `bag.turn`).

### Hunger, thirst and wounds

Hunger and thirst begin when there is a food shop on the map. What is eaten and drunk in the shops of the game counts too, bite by bite (`bite` and `sip` in `config.lua`). A hard hit makes the player bleed until they use a bandage or find a doctor. None of the three kills: they take health away up to a point and stay there.

### Making it yours

Write `/base roleplay copy`. It leaves a copy in your folder `resources`, and from then on the server uses yours. Its `config.lua` has the jobs, the ranks, the pay, the gangs and the fines. The shops and the prices are in `/base city copy`. Your copy is no longer updated with the server: to go back to ours, delete its folder.

Another resource can add its own without touching those files:

```lua
exports['scarlett-roleplay']:AddJob('baker', { label = 'Baker', open = true, ranks = {
    { label = 'Helper', pay = 90 }, { label = 'Baker', pay = 130, boss = true },
} })
```

`GetJob(player)`, `GetGang(player)`, `GetWorking(job)`, `GetFund('job', id)`, `MoveFund('job', id, amount)`, `IsCuffed(player)`, `IsPolice(player)` and `CountPolice()` tell how everything is, `CallPolice(text, at)` tells who is working as police, and the events `scarlett:job` and `scarlett:gang` tell each change. `SearchBody(player, character)` searches somebody of the street: `true`, or `false` and why (`'who'`, `'far'`, `'searched'`, `'enough'`, `'busy'` or `'off'`), and at the end the server fires `scarlett:bodySearched` (player, character, cash, things). How a resource is made is in [RESOURCES.md](RESOURCES.md).

### Turning a part off

| What | Order |
|---|---|
| All the roleplay | `/mode freeroam`, or `/base roleplay off` |
| Shops, clothes and garage | `/base city off` |
| Robberies and searching the dead | `/base heists off` |
| The page of the bank in the cash machines | `machines = false` in the `config.lua` of `/base scarlett-bank copy` |
| The police stopping cars of the street | `set scarlett_street_stops off` |
| Searching the dead of the street | `set scarlett_street_bodies off` |
| Hunger and thirst | `set scarlett_needs off`. With `on` they are always there |
| Wounds | `setr scarlett_injuries off` |
| The circles and the points of the map | `setr scarlett_places off` |
| The game using the money of the server | `setr scarlett_game_money off` |
| The money on the screen | `setr scarlett_money_hud off`. With `moves` it is seen only when it changes, and with `left`, at the left |
| How high it is | `setr scarlett_money_top 17`, in hundredths of the height of the screen. As it comes, it is under the weapon and the ammunition of the game |
| Coming in without pressing anything in the title of the game | `set scarlett_autostart off` |

The shop of F11, that had a money apart, is no longer there: people buy in the ones of the map. If you install ESX or QBCore, that base has the jobs, and the ones of Scarlett step aside by themselves.

## With ESX or QBCore

ESX and QBCore are bases made for FiveM: they give each player a character with a name, money, a job and an inventory. Most roleplay resources ask for one of them. Scarlett installs them for you.

**What was checked.** Both start with nothing changed in them, and two players make their characters, get paid, pay each other, change jobs, use an item, leave and come back, and everything is still there after a restart. It is an automatic test on a simulated game. **Nobody has played it in GTA VI yet.**

### Which one

| | ESX | QBCore |
|---|---|---|
| Resources it brings | 18 | 33 |
| Download | 3 MB | 80 MB |
| Already made | Characters, money, jobs, inventory | The same, and police, doctors, shops, houses, a garage and a phone |
| Better if | You want to start small and add things | You want to see many things from the first day |

Choose one. Each has its own characters and its own money, and both at once get in the way of each other: Scarlett does not install the second one.

### Installing it

1. Open Scarlett Server and go to **Resources**, and there to **Bazaar**.
2. Press **Install** in ESX or in QBCore.
3. Wait until it says that it is running. There is nothing to restart.
4. Join the server with the game and make your character.

In a server without a window it is one order of the console: `/bazaar install esx` or `/bazaar install qbcore`.

They are downloaded from their official repositories on GitHub, in the version that was tried. Scarlett does not change them or keep copies. Their license is GPL-3.0.

### What is done alone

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

### The first orders

They are written in the console of the server. The number is the one of the player: `/players` shows it.

| To | ESX | QBCore |
|---|---|---|
| Change the job | `/setjob 1 police 1` | `/setjob 1 police 1` |
| Give money | `/giveaccountmoney 1 bank 500` | `/givemoney 1 bank 500` |
| Give an item | `/giveitem 1 bread 3` | `/giveitem 1 sandwich 3` |

### What will not look the same

They are made for GTA V, and GTA VI is another game. Installing more things does not fix it:

- **Places.** Police stations, shops and garages are at coordinates of Los Santos, and here they fall anywhere. They are changed in the configuration of each resource.
- **Clothes and faces.** The clothes menus put on pieces of GTA VI, not the ones of GTA V: a uniform that was kept with the numbers of there looks different. [A table of your own](RESOURCES.md#clothes-by-number) fixes it. The face and the hair do not change: your character is Jason or Lucia.
- **Animations, interiors, doors and drawings** of GTA V are not here. The resource goes on without them.
- **Vehicles and people.** A vehicle of GTA V does not appear. A person is changed for one of this game.
- **The snow.** This game has none. Each weather of GTA V is changed for the one of here that looks most like it.

When a resource asks for something that does nothing here, the log says it once, with the reason. To know it before installing any resource of FiveM, write `/import <folder>` in the console: it reads it without running it and leaves a report.

### The places where you appear

A place of Los Santos can be the air, the underground or the sea here. When a resource of FiveM moves you more than 30 metres, Scarlett waits until the street is loaded and leaves you on the ground. If there is no ground there, it takes you back to where you were and tells you in the chat.

To choose where the new characters appear:

1. Go to that place in the game and write `/players` in the console of the server: it says where each one is.
2. Write those three numbers here and restart the resource:

| Framework | File | Line |
|---|---|---|
| ESX | `es_extended/shared/config/main.lua` | `Config.DefaultSpawns` |
| QBCore | `qb-core/config.lua` | `QBCore.Config.DefaultSpawn` |

A resource that lets you go in the air on purpose, as a parachute jump, needs `setr scarlett_landing off`.

### The phone

- The bank, the contacts and the messages of Scarlett use the character and the money of ESX or QBCore.
- QBCore brings its own phone, that also opens with `/phone`. Then the one of Scarlett opens with F6 or with `/apps`.
- The garage and the races of Scarlett use the money of ESX or QBCore too.

### Changing something, stopping it or taking it away

- Its files are in `resources/[bazaar]/esx` or `resources/[bazaar]/qbcore`. An update keeps the ones that you changed, and leaves the new one beside, ending in `.new`.
- In **Resources**, **Stop** stops the whole set and **Remove** keeps it in a copy. The characters stay in the database.

### If you already have it

Copy its folders into `resources` and open the server again. For ESX copy the `[SQL]` folder too: it brings the jobs and the items. Do not have it copied and installed from the bazaar at once.

### If something fails

| You see | Do |
|---|---|
| A resource does not start | Look at the log of the server: it says which file and which line |
| "this server already has..." | There is another framework. Take it away first in **Resources** |
| ESX does not change a job or give an item | The `[SQL]` folder is missing: copy it beside `[core]` and restart |
| A roleplay resource asks for another that is not there | `/import resources` says what each one is missing |
