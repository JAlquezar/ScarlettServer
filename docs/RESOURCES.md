# Make a resource for Scarlett

A resource is a folder with scripts, and a page if it needs one. The server sends the players what they need when they come in: nobody installs anything.
It is written in Lua, or in JavaScript, with the names of FiveM. Whoever comes from there will find most of what they know.

This guide makes a small resource from nothing, and then takes apart a bigger one that you can install: the garage.
Versión en español: [RECURSOS.md](RECURSOS.md).

## The first one: a gift each day

`/gift` opens a page with a button. The server gives $250, once a day. Make the folder `my-gift` inside of `resources`, next to the server, with these four files.

**What there is in the folder.** What is not in this list does not reach the players.

```lua
-- my-gift/fxmanifest.lua
fx_version 'cerulean'
game 'gta6'
scarlett_dialect 'fivem'

name 'my-gift'
version '1.0.0'

server_script 'server.lua'
client_script 'client.lua'

ui_page 'html/index.html'
files { 'html/index.html' }
```

`scarlett_dialect 'fivem'` makes angles go in degrees, as in FiveM. Without that line, `game 'gta6'` means the units of GTA VI: radians, and health from 0 to 1.

**The server decides.** It knows who asks, whether they already had it, and it moves the money.

```lua
-- my-gift/server.lua
local AMOUNT = 250

local function gift(player)
    local key = 'last:' .. (GetPlayerIdentifierByType(player, 'license') or GetPlayerIdentifier(player, 0))
    local today = os.date('%Y-%m-%d')
    if GetResourceKvpString(key) == today then
        return TriggerClientEvent('my-gift:say', player, 'Come back tomorrow')
    end
    SetResourceKvp(key, today)
    GivePlayerMoney(player, AMOUNT, 'daily gift')
    TriggerClientEvent('my-gift:say', player, ('Here is your $%d'):format(AMOUNT))
end

RegisterNetEvent('my-gift:take', function() gift(source) end)
```

**The side of the player** opens the page and carries the messages.

```lua
-- my-gift/client.lua
local function page(open)
    SendNUIMessage({ open = open, text = 'One gift each day' })
    SetNuiFocus(open, open)
end

RegisterCommand('gift', function() page(true) end, false)
RegisterKeyMapping('gift', 'Open the daily gift', 'keyboard', 'F6')

RegisterNUICallback('take', function(_, cb) cb(true) TriggerServerEvent('my-gift:take') end)
RegisterNUICallback('close', function(_, cb) cb(true) page(false) end)

RegisterNetEvent('my-gift:say', function(text) SendNUIMessage({ open = true, text = text }) end)

AddEventHandler('scarlett:focusTaken', function(name)
    if name == GetCurrentResourceName() then page(false) end
end)
```

**The page** is HTML like any other.

```html
<!-- my-gift/html/index.html -->
<!doctype html>
<meta charset="utf-8">
<style>
  body { margin: 0; height: 100vh; display: grid; place-items: center; background: transparent; font: 2vh sans-serif; }
  main { padding: 4vh; background: #fff; border-radius: 1vh; }
</style>
<main hidden><p></p><button id="take">Take it</button> <button id="close">Close</button></main>
<script>
  const box = document.querySelector('main'), words = document.querySelector('p');
  const tell = name => fetch(`https://${GetParentResourceName()}/${name}`, { method: 'POST', body: '{}' });
  addEventListener('message', ({ data }) => {
    box.hidden = !data.open;
    if (data.text) words.textContent = data.text;
  });
  for (const button of document.querySelectorAll('button')) button.onclick = () => tell(button.id);
  addEventListener('keydown', e => { if (e.key === 'Escape') tell('close'); });
</script>
```

Write `/resource reload` and `/resource start my-gift` in the console of the server. Inside of the game, `/gift` or F6. From then on, saving a file restarts the resource by itself.

## Start from a template

Write one of these in the console of the server. It makes the folder, starts it, and tells you how to open it in the game.

```
/resource new page my-shop
/resource new page my-shop js
```

| Template | What it brings | Languages |
|---|---|---|
| `empty` | A command that asks the server and answers in the chat. The least that a resource needs | Lua, JavaScript |
| `page` | A page with a key, F9: a counter that everybody shares and that is kept | Lua, JavaScript |
| `phone` | An application of the phone: notes of each player. It uses the same kit as the bank | Lua |

The name has from 2 to 40 lower case letters, numbers, `-` or `_`. It never writes over a folder that is there.
Open the `html/index.html` of `page` or `phone` in a browser to see it with sample data, without the game. `?lang=es` changes the language.

## Try your resource without the game

`/resource test my-shop` tries a resource in the server, on its own: with players that do not exist, with a copy of its files, and without touching what is saved. Whoever is playing does not notice. In some seconds it says:

- the functions that your resource calls and do not exist, or do nothing, with the file and the line;
- the files that are missing and the Lua that is badly written, also on the side of the player;
- what fails when it starts, when a player comes in, when they leave and when it stops;
- whether your tests pass.

The tests are Lua files that you name in the manifest with `scarlett_test 'tests/*.lua'`. The templates `empty` and `page` already bring one. Each test begins with a player inside:

```lua
test('the shop takes the money', function(player)
    player:says('/shop bread')
    equal(player:hears('my-shop:bought'), 'bread')
end)
```

| For | Write |
|---|---|
| Somebody writes an order | `player:says('/shop bread')` |
| Their game sends an event | `player:emits('my-shop:buy', 'bread')` |
| Waiting for what reaches them, or checking that it does not | `player:hears(event)`, `player:hearsNothing(event)` |
| What their game answers to `TriggerClientCallback`, and what it gets when it is the one that asks | `player:answers('name', function(...) return 1 end)`, `player:asks('name', ...)` |
| Putting them in a place, or in a car | `player:goes(x, y, z)`, `player:sits(vehicle)` |
| Somebody else comes in, also with a role | `join('Leo')`, `join('Eva', 'admin')` |
| They leave | `player:leaves()` |
| An hour passes | `skip(3600000)` |
| Opening a page of your resource (`SetHttpHandler`) | `local status, body = visit('my-shop/list')` |
| Comparing | `equal(got, want)` |

Inside a test you can also call any function of the server. The number of a player is `player.number`. There are examples of all of them in [REFERENCE-SERVER.md](compat/REFERENCE-SERVER.md).

What it does not do: the side of the player is read and does not run, because it needs the game. And nothing is asked to the internet. To use it in your repository, without opening a server: `ScarlettServer.Headless --test-resource my-shop`. It ends with 0 if nothing is wrong, and with 1 if something is.

## Trying a function

Install `scarlett-try` from the bazaar, and as an admin write in the chat:

- `/try GetEntityCoords(me)` runs it in your game and says what it answers. `me` is you, `car` the one you are in and `at` where you are.
- `/tryserver GetPlayers()` runs it in the server. It also works in the console.
- `/tryat 2 GetEntityHealth(me)` runs it in the game of player 2.

What a line leaves is there for the next one: `/try mine = CreateVehicle(...)` and then `/try DeleteEntity(mine)`. Everything is written in the log too. Whoever may use these orders may do anything, so give them to nobody else: they are `command.try`, `command.tryserver` and `command.tryat`.

## With an assistant

`ScarlettServer.exe --mcp` lets an assistant like Claude work with your server: it starts and closes it, writes in its console, reads what it says, makes a resource from a template, tests it, and looks in these guides and in the list of functions. It speaks the Model Context Protocol, and nothing more has to be installed. In Linux it is `ScarlettServer.Headless --mcp`. In the settings of your assistant:

```json
{ "mcpServers": { "scarlett": {
    "command": "C:\\Scarlett\\ScarlettServer.exe",
    "args": ["--mcp", "--profile", "tests"]
} } }
```

In Claude Code it is one line: `claude mcp add scarlett -- C:\Scarlett\ScarlettServer.exe --mcp --profile tests`.

- `--profile tests` gives it a server of its own, with its folder in `profiles/tests`. Use one like this, and not the one where your players are: whoever uses the assistant has the whole console.
- With `--start-server` the server starts at once. Without it, the assistant starts it when it needs it. It closes with the assistant.
- It opens no door to the network. The keys of your settings are hidden in what it reads.

## Who does what

| | Server | Player |
|---|---|---|
| Runs in | The computer of the server, once | The game of each player |
| Good for | Money, permissions, what is kept, who has what | The page, the keys, the map, what is seen |
| Files | `server_script`, `server_scripts` | `client_script`, `client_scripts`, `ui_page`, `files` |
| Can anybody read or change it? | No | Yes. Never trust what comes from here |

`shared_scripts` run on both sides. It is the place for the settings and the texts. A password never goes there.

## What Scarlett gives you

| For | Functions | Side |
|---|---|---|
| Orders | `RegisterCommand`, `ExecuteCommand`, `RegisterKeyMapping` | Both; the keys, only the player |
| Talking between the sides | `RegisterNetEvent`, `TriggerServerEvent`, `TriggerClientEvent` | Both |
| Money, the same of the panel | `GetPlayerMoney`, `TakePlayerMoney`, `GivePlayerMoney` | Server |
| Money from one player to another, and between their cash and their bank | `SendPlayerMoney`, `DepositPlayerMoney`, `WithdrawPlayerMoney` | Server |
| Keeping things | `SetResourceKvp`, `GetResourceKvpString`, `DeleteResourceKvp` | Both, each one its own |
| Tables of a database | `MySQL.query.await`, `MySQL.insert.await` and the others of oxmysql, with `server_script '@oxmysql/lib/MySQL.lua'` | Server |
| Files in the folder of the resource | `LoadResourceFile`, `SaveResourceFile`, `ListResourceFiles`, `RenameResourceFile`, `DeleteResourceFile` | Server; reading, both |
| Splitting the code in files | `require 'folder.file'`; for those of another resource, `require '@other/file'` | Both |
| Who is who | `GetPlayers`, `GetPlayerName`, `GetPlayerIdentifierByType` | Server |
| Permissions | `IsPlayerAceAllowed`, and `true` as the last value of `RegisterCommand` | Server |
| State that everybody sees | `GlobalState`, `Player(id).state`, `Entity(id).state` | Both |
| What only one player may know | `Player(id).private` on the server, `LocalPlayer.private` in their game | Written by the server |
| How often an event may arrive | `SetNetEventLimit(event, perSecond, burst, bytes)` | Server |
| A word that nobody guesses | `GetRandomToken(length)` | Server |
| The weather, the hour and the street | `SetServerWeather`, `SetServerTime`, `SetServerTraffic`, `SetServerPeds`, `SetServerCops`, `GetServerWorld` | Server |
| Cars that everybody sees | `CreateVehicle`, `DeleteEntity`, `SetVehicleNumberPlateText` | Server |
| The paint and the parts of a car | `ScarlettGetVehicleLook(car)` gives a text to keep, or nil if it is as the game makes it. `ScarlettSetVehicleLook(car, text)` puts it on again | Server |
| Lock a car with keys | `ScarlettLockVehicle(car, true)`, `ScarlettGiveVehicleKey(car, player)`, `ScarlettTakeVehicleKey`, `ScarlettHasVehicleKey` | Server |
| Parked cars that only exist while somebody is near | `ScarlettParkVehicle(model, x, y, z, heading, options)`, `ScarlettUnparkVehicle(place)`, `ScarlettGetParkedVehicle(place)` | Server |
| Objects and people that stay where they are | `ScarlettPlaceObject(model, x, y, z, heading, options)`, `ScarlettPlacePed(model, x, y, z, heading, options)`, `ScarlettMovePlaced(number, x, y, z, heading)`, `ScarlettActPlaced(number, { scenario = 'name' })`, `ScarlettGetPlaced(number)`, `ScarlettRemovePlaced(number)` | Server |
| Characters that walk, drive and fight | `CreatePed(type, model, x, y, z, heading)`, `ScarlettPedTasks(character, steps, options)`, `ScarlettGetPedTask(character)`, and the ones of FiveM: `TaskGoToCoordAnyMeans`, `TaskEnterVehicle`, `TaskVehicleDriveToCoord`, `TaskCombatPed`, `ClearPedTasks`... | Server |
| The cars of the street, those of nobody | `ScarlettGetStreetCars(x, y, z[, metres])`, `ScarlettStopStreetCar(car)`, `ScarlettFreeStreetCar(car)`, `ScarlettWatchStreet(on)`, `GetEntityPopulationType(entity)` | Server |
| An object in the hand of somebody or on a vehicle | `ScarlettAttachObject(who, model, bone, x, y, z, pitch, roll, yaw)` | Server |
| A fire that everybody sees | `ScarlettStartFire(x, y, z, reach, options)` | Server |
| To carry a player | `ScarlettAttachPlayer(player, who, bone, x, y, z, pitch, roll, yaw)`, `ScarlettDetachPlayer(player)`, `ScarlettGetPlayerCarrier(player)` | Server |
| Fuel, from 0 to 100 | `GetVehicleFuelLevel`, `SetVehicleFuelLevel` | Both |
| Wanted stars, from 0 to 6 | `GetPlayerWantedLevel(player)`, `SetPlayerWantedLevel(player, stars, false)`, `ClearPlayerWantedLevel(player)` | Both |
| How many stars there may be | `ScarlettSetMaxStars(player, stars)`, `ScarlettAddPoliceArea(x, y, z, metres, stars)`, `ScarlettRemovePoliceArea(area)` | Server |
| The shops of the game | `ScarlettCloseGameShops(player, true)`, `ScarlettSetShopPrice(thing, dollars)` | Server |
| The systems of the story | `ScarlettSetWorldSystem(player, 'ATMs', false)` | Server |
| The character that the server keeps | `ScarlettGetCharacter(player)`, `ScarlettSaveCharacter(player, body, model, pieces)`, `ScarlettCreatorSettings()` | Server |
| The doors of the buildings | `ScarlettLockDoors(player, x, y, z, metres, true)` | Server |
| The streets of a dimension | `ScarlettSetPopulation(dimension, traffic, people, police)` | Server |
| A square or a street with another amount | `ScarlettAddPopulationArea(x, y, z, metres, traffic, people[, dimension])`, `ScarlettRemovePopulationArea(number)` | Server |
| The nearest street, its way and its name | `GetClosestVehicleNodeWithHeading(x, y, z)`, `ScarlettGetStreet(x, y, z)`, `ScarlettFindStreetSpot(x, y, z[, least, most])` | Client |
| The benches, the chairs and the places to lean that the city has | `ScarlettFindSeat(place, metres, what)`, `ScarlettUseSeat(place, what)`, `ScarlettLeaveSeat(quick)` | Client |
| Nobody sees a player | `ScarlettHidePlayer(player, true)`, `ScarlettIsPlayerHidden(player)` | Server |
| Who killed whom | `AddEventHandler('scarlett:playerKilled', function(victim, killer) end)`. Without a second one when it was not a player | Server |
| Nobody hurts a player, nor does that player hurt anybody | `ScarlettSetPlayerSafe(player, true)`, `ScarlettIsPlayerSafe(player)` | Server |
| The weather of everybody | `ScarlettSetWeather('rain', seconds)`, `ScarlettGetWeather()` | Server |
| The time of everybody | `ScarlettSetTime(hour, minute, scale)`, `GetClockHours()` | Server |
| Map | `AddBlipForCoord`, `AddBlipForEntity`, `AddBlipForRadius`, `RemoveBlip` | Player |
| What a mark looks like | `SetBlipSprite`, `SetBlipColour`, `BeginTextCommandSetBlipName`, `EndTextCommandSetBlipName`, `SetBlipAsShortRange`, `SetBlipFlashes` | Player |
| Many plates with letters on the big map | `ScarlettMapPlates(list, options)` | Client |
| In which parts of the map there are streets | `ScarlettGetStreetGrid(x, y, side, columns, rows)` | Client |
| Destination and route | `SetNewWaypoint`, `SetWaypointOff`, `SetBlipRoute` | Player |
| A mark on the ground | `DrawMarker` in every frame; `CreateCheckpoint` and `DeleteCheckpoint` for a point of a race with its light | Player |
| Painting a car and changing its parts | `SetVehicleColours`, `SetVehicleCustomPrimaryColour`, `SetVehicleMod`, `SetVehicleLivery`; what it takes, `GetVehicleSlots` and `GetVehicleSlotParts` | Player; painting, the server too |
| The radio of a car, that whoever is near hears | `SetVehRadioStation`, `IsVehicleRadioOn`, `GetVehicleRadioStation` | Player |
| Pages | `SendNUIMessage`, `RegisterNUICallback`, `SetNuiFocus`, `SetNuiZindex` | Player |
| The web | `PerformHttpRequest`, `SetHttpHandler` | Server |
| Language of the player | `GetPlayerLanguage` | Player |
| Time | `CreateThread`, `Wait`, `SetTimeout`, `SetInterval`, `ClearInterval`, `GetGameTimer` | Both |
| The date and the time outside the game | `os.time`, `os.date`, `GetCloudTimeAsInt`, `GetLocalTime` | Both, each one its own clock |
| The time in the game | `GetClockHours`, `GetClockMinutes`, `GetClockSeconds` | Both |
| Other resources | `exports`, `GetResourceState`, `GetInvokingResource` | Both |

`TakePlayerMoney` returns whether there was enough, and takes it all at once: it needs no check before. `SendPlayerMoney(from, to, amount, why)` goes from bank to bank, whole or not at all.
Each movement made by a resource fires the event of server `scarlett:moneyMoved`, with the player, what changed in the cash, what changed in the bank, why, the resource and the other player if there is one.
`ScarlettParkVehicle` leaves a car in a place. It appears when a player is within 300 metres and goes when nobody is within 400, so you can have hundreds: up to 1024 for each resource. The options are `{ plate = 'ABC 123', fuel = 60, locked = true, refill = 600 }`, where `refill` is how many seconds pass until there is another one once somebody takes it (0, never). The one that is taken belongs to the player, and the event of server `scarlett:parkedVehicleTaken` says the place, the car and the player.
`ScarlettPlaceObject` and `ScarlettPlacePed` put something for everybody, also for whoever comes later, and give its number. Each game makes it when its player comes near (120 metres for an object, 80 for a person), so you can have hundreds: up to 1024 for each resource. The options of both are `{ bucket = 5, sight = 60 }`, the dimension and from how many metres it is seen, up to 250. An object also takes `pitch`, `roll` and `solid = false`, to walk through it; a person, `scenario = 'name'` or `clip = { 'dictionary', 'clip' }`, which starts again. The scene may be the number of one of this game, `'0x087CD49C'`, or `'hands'`, with the hands up; `ScarlettActPlaced` changes it without making the person again, and with nothing else it ends. The `z` of a person is the one that `GetEntityCoords` gives for a player who stands there. They do not move, nothing happens to those people, and they go when your resource stops. To choose them by looking at them, `Scarlett.target('stall', { placed = number, label = 'Buy', use = ... })`. In the scripts of the player, `ScarlettPlacedEntity(number)` gives what it is in their game, or 0 if it is far.
`ScarlettPedTasks` tells a character of `CreatePed` what to do, step by step: `ScarlettPedTasks(character, { { go = vector3(10.0, 20.0, 5.0), run = true }, { enter = car, seat = -1 }, { drive = vector3(900.0, 40.0, 6.0), car = car, speed = 20.0 }, { leave = true } })`. It returns `true`, or `false` and why not. The list stays on the server: the game that has the character near does it, another one goes on where it was if that one leaves, and with nobody near it waits. Each step says one thing:
- To a place (`vector3`) or to somebody (a player with `GetPlayerPed`, or a character): `go` on foot, with `run` or `sprint`; `drive` in a car, with `car` and `speed` in metres per second; `look`; and `flee`, that runs away.
- With somebody: `follow` goes behind, `protect` also fights whoever attacks them, and `attack` attacks them. With `ride = true`, the first two also get in their car.
- With a car: `enter`, with `seat` (-1 the driver; without it, the first free one) and `warp = true` to appear sitting there; `cruise`, that drives around; `pull`, that goes to the side of the street and stops; and `leave`.
- On the spot: `stay`, `hands`, `cower` and `wander`, with `true` or the milliseconds; `scenario = 'name'`; and `clip = { 'dictionary', 'clip' }`, with `loop = true` to repeat it.
`near` is the metres from where it has arrived, how near it stays, or from where it is safe. `ms` is how long something lasts that does not end by itself, and for the rest, how long it may take. The options are `{ loop = true }`, that begins again at the end, and `{ reacts = true }`, that lets it be frightened by itself. An empty list or `ClearPedTasks` stops it. There are 32 steps at most.
The server says how it goes with the event `scarlett:task`: the character, `'step'`, `'done'`, `'failed'` or `'dead'`, the number of the step, its word and, if it failed, why: `'gone'` (that car or person is not there any more), `'time'`, `'blocked'`, `'seat'`, `'scenario'` or `'clip'`. `ScarlettGetPedTask` gives the word, the step and how many there are. The functions of FiveM give a list of only one step. Their numbers for the way of driving are the ones of GTA V and are not used: here they drive as the traffic does. A character of a resource stays where you put it until you tell it something, and the weapon of `GiveWeaponToPed` goes with it from one game to another. See `scarlett-escort`, in the Bazaar.

The cars of the traffic can be told things too. `ScarlettGetStreetCars(x, y, z, 45)` gives the ones that somebody of the street drives, the nearest first and up to 16: `{ { car, driver, at, distance, busy }, ... }`. `ScarlettStopStreetCar(car)` makes one go to the side of the street, stop and wait, and returns `true` and its driver, or `false` and why. From there on the driver is a character like any other: `ScarlettPedTasks(driver, { { drive = place, car = car, speed = 12.0 } })` sends it to a place, and `{ { leave = true }, { hands = true } }` takes them out with their hands up. `ScarlettFreeStreetCar(car)` ends it: who got out gets in again, and it is traffic like the rest. Anybody of the street takes a list in the same way. Nobody takes them away while you have them, and the order goes on if the game that moves them changes. A resource has up to 24 at a time, each one of only one resource, and lets them go when it stops, after 30 seconds with nobody near and after ten minutes with nothing new to do. The police that goes after a player does not listen.
The street of a player who is alone is not registered, because nobody else would see it. `ScarlettGetStreetCars` asks for it until the resource stops, and so does `ScarlettWatchStreet(true)`, which you need if you start from a character of the street and not from a car. `GetEntityPopulationType(entity)` is 5 for what the street has by itself and 7 for what a resource made. The order `/fullsync tasks off` switches all this off while the server runs.

`ScarlettAttachObject` hangs an object from a player (`GetPlayerPed(player)`) or a vehicle, and everybody sees it. The bone is its number of FiveM (57005, the right hand) or, on a vehicle, its name. Up to eight on each one, within 5 metres. What a script of the player hangs from its own body with `CreateObject(model, x, y, z, true)` and `AttachEntityToEntity`, as in FiveM, is seen by the others too: up to six.
`ScarlettStartFire` lights a fire that goes on until you take it away with `ScarlettRemovePlaced` or the seconds pass: `{ gas = true, seconds = 60, bucket = 5 }`. The reach goes from 0 to 25, and there are 64 fires at most among all the resources.

`ScarlettAttachPlayer` hangs a player from another one (`GetPlayerPed(other)`) or from a vehicle, and everybody sees it. It answers `true`, or `false` and why. Each player carries one, a vehicle four, and nobody who sits in a vehicle. They have to be within 10 metres, in the same dimension. It ends with `ScarlettDetachPlayer`, and also by itself if one of them leaves, gets in a vehicle, changes dimension or ends up far away: the server then fires `scarlett:playerDetached` (player, who carried them, why). Ask the other player before: `scarlett-roleplay` has it done, with `/carry`. What a script of the player does to its own body with `AttachEntityToEntity`, as in FiveM, is seen by the others too.

`SetPedToRagdoll` and `SetPedToRagdollWithFall` make a player fall, from the server or from their own game, up to ten seconds. The others see it. Nobody falls inside of a vehicle.
In `ScarlettSetMaxStars`, the player -1 is everybody, and without stars it takes away what your resource had put. An area without stars has no police. The lowest number always wins, and when your resource stops what it put goes away.
The server fires `scarlett:starsChanged` (player, stars, the ones before) and `scarlett:playerArrested` (player, the stars that they had) when the police of the game arrests them: the game lets them go without stars, and your resource decides what it costs. The same stars count only once, even if the game says the arrest again. `scarlett-roleplay` fines them and takes them to the street of a police station.
`ScarlettCloseGameShops` closes every shop of the game, and the pumps of its petrol stations with them, for a player or for everybody (-1). It opens them again with `false`, or when your resource stops; whoever is at the door has to go away and come back. To change one price, look at it in the shop and ask, in a script of the player, for what costs that with `ScarlettFindShopItems(45)`: the numbers that it gives are the ones for `ScarlettSetShopPrice('1a2b3c4d', 150)`. Without the dollars it costs what the game says. The armouries also have a list of their own, which does not change.
Each bite and each sip of the food of the game fires `scarlett:itemConsumed`: in the server with the player, `'food'`, `'drink'` or `'alcohol'`, and the number of the thing; in the game without the player. It comes from the game of that player, so use it for hunger and not to give money. `scarlett-roleplay` counts it for hunger and thirst.
In a server no mission of the story begins. What the story leaves in the streets is turned off and on with `ScarlettSetWorldSystem`, for a player or for everybody (-1), and it comes back without the last value or when your resource stops. The names are `ATMs`, `Rentals`, `Shops`, `PlayerVehicles`, `FenceContact`, `RealEstate`, `Collectibles`, `ActivityLocations`, `Basketball`, `Stunts`, `PhotoOps`, `Enterprises`, `AmbientMisc` and `EntityInteractions`: they are the ones that the game uses, and what each one takes away has not been looked at one by one yet.
`ScarlettSetPopulation` says how much traffic and how many people there are in a dimension, from 0 to 1.5, and whether there is police. With `nil` it is what the server says, and with the three in `nil`, or when your resource stops, it is as before. For an interior or a race, send the player to a dimension of its own with `SetPlayerRoutingBucket(player, 5)` and leave it empty with `ScarlettSetPopulation(5, 0, 0, false)`: the street of the rest stays as full as it was. Without police there are no stars either. `SetRoutingBucketPopulationEnabled(5, false)`, of FiveM, takes away the traffic and the people.

`ScarlettAddPopulationArea` does the same in one place only, like the square of a concert or a street that is closed, and gives a number to take it away with `ScarlettRemovePopulationArea`. With `nil` in the traffic or in the people, that stays as it is around. With 0 nothing appears inside, and what there was of the street is taken away. The amounts in between are noticed only in places of more than 60 metres, because the game spreads its traffic around each player. There are 64 places for each resource and 128 in all, of up to 5000 metres, and they go with your resource. In the client, `AddPopMultiplierSphere` and `AddPopMultiplierArea`, of FiveM, do it for that player only.

In the client, `GetClosestVehicleNode`, `GetClosestVehicleNodeWithHeading`, `GetNthClosestVehicleNode`, `GetNthClosestVehicleNodeWithHeading` and `GetRandomVehicleNode` look for points of the streets that are loaded, up to 300 metres, with the way of the traffic and the lanes. `GetPointOnRoadSide` gives the kerb. `ScarlettGetStreet(x, y, z)` returns the name of the street and of the one that crosses it, in the language of the player. To make a car appear near without being seen, `local spot, heading, hidden = ScarlettFindStreetSpot(x, y, z, 55, 115)` gives a free point of a street at that distance, better if the player does not see it, or `nil` if there is none.
`ScarlettSetPlayerSafe` protects a player from the other players until you say `false`, they go or your resource stops. Whoever has just hurt somebody is not protected until a minute goes by. It does not protect from the police, from the people of the street or from a fall.
`ScarlettSetWeather` changes the weather for everybody, little by little in the seconds that you say (10 if you say nothing, 0 at once). With `'cycle'` it changes by itself, and without a name, or when your resource stops, the one of the owner comes back. `ScarlettGetWeather` gives two values: the weather that there is or that is coming, and whether it changes by itself. Each change is told to the server with `scarlett:weatherChanged` (now, before). The scale of `ScarlettSetTime` is how many minutes of the game there are in a real one, from 0 to 60. For only one player, use the functions of FiveM in the scripts of the player: while one of them says the weather (`SetWeatherTypeNowPersist`) or the time (`NetworkOverrideClockTime`), what the server says waits.
`ScarlettLockDoors` shuts the doors of the buildings around a place and locks them, for everybody (-1) or for a player. What you say of a player counts more: lock a police station for everybody, and unlock it for each officer with `false`. Without the last value, or when your resource stops, they are as the game had them. A door that a player opens is open for the rest, and when somebody breaks one the server gets `scarlett:doorForced` with (player, x, y, z). In the scripts of the player, `ScarlettGetDoors(metres)` gives the doors around with their `id`, `x`, `y`, `z`, `distance`, `locked` and `open`. `AddDoorToSystem`, `DoorSystemSetDoorState` and the rest of the door functions of FiveM work over the door of this game that is less than 1.5 metres from the place that you give, so the places of a resource made for GTA V have to be changed.
`DrawMarker` with a circle (type 1) or an arrow (2, 20, 21 and 22) is an object of the game, with its light and hidden by walls, if its colour is close to red, blue, green, yellow or white and it stays where it is. The others are drawn over the picture, as before. With `setr scarlett_markers drawn` in `server.cfg`, all of them are.
`ScarlettGameNotice(kind, title, line, seconds)` says something with the look of the game. The kind is `'big'`, `'band'`, `'card'`, `'tip'` or `'line'`, and it returns `false` if the game does not take it: say it another way then. One every half a second for each resource.
`ScarlettPrompt('Knock')` puts a button of the game itself in the corner with your words, up to 60 letters, and returns its number. With a place behind, `ScarlettPrompt('Open', vector3(x, y, z))`, the button stands there and is only seen from near. With a number of a control of FiveM, or the name of one of this game, it uses another key, only in the corner. `ScarlettPromptPressed(number)` says whether it was pressed since the last time, and `ScarlettRemovePrompt(number)` takes it away. There are 8 at the same time for each resource, and they go with it. It returns `false` if the game does not take it: say it with `BeginTextCommandDisplayHelp` then.
`ScarlettGameList({'Water', 'Bread'}, 1)` opens the list of the game itself, the one of the shelves, with 1 to 12 rows and one chosen. With a place behind, it stands there. The player moves it with their buttons, and `ScarlettGameListAnswer()` returns the row that they take, `false` when there is no list any more because they went back or another resource opened it, and `nil` if nothing happened. It stays open until you call `ScarlettGameList()` without rows. The game has only one. It returns `false` if it cannot be: use a menu of your own then.
`TaskPlayAnim` plays the animation if it is one of this game. The ones of GTA V are not here: the best known (hands up, drinking, eating, the phone, kneeling, dancing…) become a scene of this game that looks like them, with its object in the hand, and the others are not seen, but your code goes on as if they were. The same with `TaskStartScenarioInPlace` and the names `WORLD_HUMAN_…`. The other players see it.
`ScarlettFindMapModel(models, metres)`, in the scripts of the player, looks for a piece of the map that is near: one model or up to 16, and up to 50 metres, 2 if it is not said. It returns the first one that is there, as you wrote it, or nothing. It is how `scarlett-bank` knows that there is a cash machine in front.

`ScarlettHideHud('minimap', 'money', true)`, in the scripts of the player, hides panels of the game one by one, and with `false` at the end they come back. They are `minimap`, `compass`, `clock`, `health`, `stamina`, `focus`, `money`, `weapon`, `ammo`, `stars`, `vehicle`, `profile` and `parachute`, and `'all'` is every one of them. It is asked once, not in each frame. A panel that two resources hide comes back when both let it go, and everything comes back when the resource stops. It returns `false` if the game is another build, and then `ScarlettGetHudParts()` is an empty list. The ones of FiveM work too: `DisplayRadar`, `DisplayHud`, `HideHudAndRadarThisFrame`, `IsRadarHidden`, and `HideHudComponentThisFrame` with 1 (stars), 2 (weapon), 3, 4 and 13 (money), 6 and 8 (vehicle).

`ScarlettScreenEffect('hurt')` splashes the screen with red for about three seconds. It also takes the number of an effect of this game, and without anything it ends. `ScarlettScreenFilter(name, strength, seconds)` changes the colours until `ScarlettScreenFilter()`: `MKU_drugtrip_intro`, `POSTFX_DRUG_cokeGOOD`, `Drug_Mandy_Spangled` and `timelapse_sleep`, which makes the clouds run. The strength goes from 0 to 1, and it is 0.5 if it is not said. Both return `false` for what is not known to work. `StartScreenEffect` and `AnimpostfxPlay` of FiveM use them for the effects of drugs and of dying; the log says which other names have nothing like them here.

`ScarlettGetCameraOwner()` tells the resource whose camera is on (`RenderScriptCams`), `character` while the player makes their character, or nothing. Look at it before you put yours.
`ScarlettPlayClip(person, dictionary, clip, options)` plays a clip of this game. The options are `{ ms = 4000, flags = 49, speed = 1.0, only = 'upper' }`, and it returns `false` if the dictionary is not loaded. For a gesture of the menu, `exports['scarlett-gestures']:play('sit')`, and `:stop()` to end it.

A movement that is made outside of the game goes in a `.bvh` file, the format that Blender and nearly every animation program export, and it is listed in `files` as any other. In the scripts of the player, `ScarlettMotion('motions/saludo.bvh')` reads it: it gives `nil` meanwhile, `false` if it is no good, with the reason in the log, and then `{ length, frames, x, y, heading }`. `ScarlettPlayMotion(persona, 'motions/saludo.bvh', { ms = 4000, speed = 1.0, only = 'upper' })` does it, and returns `false` if it cannot yet. It also takes `again = true` to repeat it, `stays = true` to stay in the last posture, `from` to begin at another second, `fade` with the milliseconds that it takes to come and go, `only = 'arms'`, and `inplace = true` not to move from the place. `ScarlettMotionNow(persona)` tells which one it does and where it is, and `ScarlettStopMotion(persona)` stops it. It is for the player and for the people that your resource creates, and the others see it because they already receive the posture of each one. It is over when they die, fall or get in a vehicle.
The bones are known by their English name (`Hips`, `Spine`, `LeftArm`, `LeftForeArm`, `LeftUpLeg`…), also with the ones of Mixamo and of Blender. The file can have up to 24 MB and 15 minutes. For two people, save a file of each one in the same place: `x`, `y` and `heading` tell where each one begins. The gestures for two of `scarlett-gestures` are made like that, and you can add yours in its `config.lua`. Use only movements that are yours or whose license lets you share them: not the ones of other games.

The city already has places to sit and to lean. `ScarlettFindSeat(place, metres, what)` gives the nearest free one as `{ at, heading, scene, distance }`, or `nil`: without a place, around the player; 6 metres if you do not say it, and 15 at most. `what` is `'sit'` (without it, that one), `'lean'`, or the numbers of the scenes that you look for. `ScarlettUseSeat(seat)` sends the character of the player there, and returns the seat, or `false` and why: `'none'`, `'far'`, `'vehicle'` or `'dead'`. The server says whose each one is, so that two players do not sit in the same one. The event `scarlett:seat`, in the scripts of the player, tells how it goes, with the word, the place and why: `'using'`, `'failed'` (`'taken'`, `'off'`, `'time'`...) or `'left'`. They stay there until `ScarlettLeaveSeat()`: what gets them up is up to you. The gestures have it done, with `/e seat` and `/e rest`. `set scarlett_seats off` switches it off while the server runs, and whoever is sitting gets up.
Changing with the functions `SetServer…` the weather, the hour or the street of everybody, and `ScarlettSetTime`, needs the leave of the owner, in `server.cfg`: `add_ace resource.my-storm command.weather allow`, and the same with `time`, `traffic`, `peds` and `cops`. It lasts until the server closes; the settings of the owner are not touched. `ScarlettSetWeather` and `ScarlettSetPopulation` do not need it: they are borrowed, and what the owner had comes back when your resource stops.
The database is written in MySQL. Without a MySQL of the owner, the server keeps it in a file of its own and translates: changing a column, the functions of dates, texts and JSON, `SHOW` and `DESCRIBE` work too. What it leaves out, because that file cannot do it: a `FOREIGN KEY` or a `CHECK` that is added to a table that already exists, and the place of a column (`FIRST`, `AFTER`).
All the names are in [functions-server.txt](compat/functions-server.txt) and [functions-client.txt](compat/functions-client.txt). A name that is there exists; some do less than in FiveM, and say so in the log the first time. How each one is used, with an example that is tried, is in [REFERENCE-SERVER.md](compat/REFERENCE-SERVER.md); the ones of the player, with what they take and what they answer, in [REFERENCE-CLIENT.md](compat/REFERENCE-CLIENT.md). What somebody has really seen working in the game, function by function, is in [FUNCTIONS.md](compat/FUNCTIONS.md). To help to fill it, install `scarlett-lab` and write `/lab functions` in the game.
When a resource of FiveM takes the character more than 30 metres away, Scarlett leaves it on the ground of that place, or brings it back if there is no ground. Not with `scarlett_dialect 'gta6'`: there the places are yours.

## The list of players

F2 shows who is in the server. Your resource can write something next to a name, from the server: `Player(player).state:set('badge', 'Police', true)`. `nil` removes it. If you want another list, a resource of yours called `playerlist` takes its place.

## The core: menus, money, bag and places

Since Scarlett Server v2.19.0, the resource `scarlett` comes turned on and does for you what nearly every resource writes again. Two files are a whole shop: a place on the map, its menu, the payment, a thing that is kept in the bag, and an order with help in the chat.

```lua
-- my-bakery/fxmanifest.lua
fx_version 'cerulean'
game 'gta6'

dependency 'scarlett'
shared_script '@scarlett/lib.lua'
server_script 'server.lua'
```

```lua
-- my-bakery/server.lua
local PRICE = 12

Scarlett.item('bread', { label = { en = 'Bread', es = 'Pan' }, most = 5, use = function(player)
    Scarlett.notify(player, { en = 'Still warm', es = 'Todavía está caliente' }, 'good')
    TriggerEvent('scarlett:consumed', player, { food = 30 })  -- for the hunger of roleplay
end })

local function buy(player)
    if not Scarlett.money.take(player, PRICE, 'bakery') then
        Scarlett.notify(player, { en = 'You have no money', es = 'No tienes dinero' }, 'bad')
    elseif not Scarlett.bag.give(player, 'bread', 1) then
        Scarlett.money.give(player, PRICE, 'bakery')
        Scarlett.notify(player, { en = 'It does not fit', es = 'No te cabe' }, 'bad')
    end
end

Scarlett.place('bakery', { label = { en = 'Bakery', es = 'Panadería' }, use = function(player)
    return { title = { en = 'Bakery', es = 'Panadería' }, options = {
        { label = { en = 'Bread', es = 'Pan' }, value = Scarlett.cash(PRICE), action = buy },
    } }
end })

Scarlett.command('bread', {
    help = { en = 'Gives bread to somebody', es = 'Da pan a alguien' }, admin = true,
    args = { { name = 'loaves', type = 'number', min = 1, max = 5 }, { name = 'player', type = 'player', optional = true } },
}, function(player, loaves, other)
    Scarlett.bag.give(other or player, 'bread', loaves)
end)
```

Start the server, join with the game, go where you want the shop and write `/place bakery`. Whoever passes by sees a circle, and opens it with **E**.

| Function | What it does | Side |
|---|---|---|
| `Scarlett.menu(player, menu)` | Opens a menu that looks like the ones of the server | Both |
| `Scarlett.ask(player, question, answer)` | Asks for one thing: a number or a text | Both |
| `Scarlett.notify(player, text, tone)` | A notice. The tone is `'good'`, `'bad'` or nothing | Both |
| `Scarlett.bar(id, bar)` | A bar that fills and empties, like the one of hunger. With `line = true`, only the words, that stay | Player |
| `Scarlett.money.get`, `.take`, `.give` | The money of the player: the one of Scarlett, or of ESX or QBCore if there is one | Server |
| `Scarlett.data.get`, `.set` | What you keep of each player | Server |
| `Scarlett.item(id, item)` | Declares a thing for the bag | Server |
| `Scarlett.bag.count`, `.give`, `.take`, `.all` | What each one carries | Server |
| `Scarlett.place(kind, place)` | Declares a kind of place, that the owner puts with `/place`. `exports.scarlett:GetPlaces(kind)` gives them, `{ { id, at, heading } }`, with the way that the owner was looking, and the event `scarlett:placesChanged` says when they change. With `colour = { 90, 215, 110 }` and `icon = 52` (the number of an icon of the map of GTA V) you choose how it looks on the map | Server |
| `Scarlett.target(id, target)` | Something that is chosen by looking at it, with **Alt** held | Both |
| `Scarlett.command(name, about, act)` | An order that the chat explains, and that arrives already checked | Server |
| `Scarlett.hold(player, on)` | Keeps a player still and with their hands tied, or lets them go | Server |
| `Scarlett.t(key, ...)` | A text of your files `locales/en.json`, `locales/es.json`... | Both |
| `Scarlett.near(player, metres)`, `.find`, `.where`, `.name`, `.owner` | Who is near, and who is who | Server |

On the side of the player, `player` is not written: there is only one.

**The options of a menu.** `label` is what is read, `note` a second line and `value` what goes on the right. Choosing it calls `action`. What it returns decides what comes next: a menu opens on top, `false` closes everything, and anything else draws the same one again. With `choices` one of several values is chosen with the arrows to the sides, `ask` asks for a number or a text, `danger = true` has to be pressed twice, and `off = true` leaves it in sight without letting anybody choose it.

**A menu that changes** is a function that returns it: it is called each time that it is drawn. That way the money and the stock are always as they are now.

**Look and choose.** With **Alt** held there is a point in the middle of the screen, and next to it what can be done with what is under it. The wheel goes from one to another, and a click does it.

```lua
Scarlett.target('oven', { at = vector3(100.0, 20.0, 5.0), label = Scarlett.text('Oven', 'Horno'), use = function(player, what)
    return { title = 'Oven', options = { { label = 'Bake', action = function() Scarlett.bag.give(player, 'bread', 1) end } } }
end })
Scarlett.target('bins', { model = 'prop_bin_01a', label = 'Search', use = function(player, what) end })
Scarlett.target('people', { kind = 'player', reach = 3.0, options = {
    { label = 'Give a hand', use = function(player, what) Scarlett.notify(what.player, 'Hello') end },
} })
```

It is for a place (`at`, and `size` in metres), for one thing (`entity`), for what `ScarlettPlaceObject` or `ScarlettPlacePed` puts (`placed`), for all the ones of a model (`model`, one or several) or for a kind: `'player'`, `'vehicle'`, `'ped'` or `'object'`. `reach` is from how near, 2 metres if it is not said, and `dead = true`, with a kind, only those who are dead. What `use` returns opens as a menu, and `Scarlett.target(id)` takes it away. Put on the server, it is the server that looks again at who uses it: that the thing exists and is the one that it says, that it is near, that the player is alive and free, and that it is not too often. Only the things of the map, that are not on the network, are where the game of the player says.

A resource that uses `ox_target`, `qtarget` or `qb-target` needs none of them: their names answer here, with zones, models, entities, `canInteract`, jobs and items. The icons are not drawn. If the owner installs one of those, theirs answers. `/base target off` turns ours off.

**The texts in files.** With `files { 'locales/*.json' }` in the manifest, and one file for each language, whoever translates your resource does not touch its code. Each player reads theirs, and English where a text is missing:

```json
{ "found": "You found %s", "apples": { "one": "%d apple", "other": "%d apples" }, "shop": { "title": "Shop" } }
```

`Scarlett.t('shop.title')` goes wherever a text goes, `Scarlett.t('apples', 3)` chooses between `one` and `other`, and a text may go inside another: `Scarlett.t('found', Scarlett.t('apples', 3))`.

**More languages without touching the calls.** `Scarlett.text('It costs %s', 'Cuesta %s')` and `{ en = 'Water', es = 'Agua' }` are in two languages. For any other one, put `files { 'words/*.json' }` in the manifest and one file with its code, by the English text:

```json
{ "It costs %s": "Custa %s", "Water": "Água" }
```

That is `words/pt.json`. The `%s` and `%d` go in the same order. What is not in the file is read in English, and the texts of `lib.lua` itself are already in Portuguese. All the resources that come with the server work like this.

**Zones that the owner puts.** With `server_scripts { '@scarlett/zones.lua', 'server.lua' }` and `client_script '@scarlett/zones_client.lua'`, your resource has an order that puts circles on the map, and knows who is inside of each one:

```lua
-- server.lua. In the game, Scarlett.zones('park') is enough
local parks = Scarlett.zones('park', {
    help = Scarlett.text('The parks', 'Los parques'),
    enter = function(player, zone) Scarlett.notify(player, zone.name) end,
    leave = function(player, zone) end,
})
```

The owner goes to the place and writes `/park add centre 60`; there are `/park remove centre` and `/park list` too. They are kept by themselves. `parks.of(player)` is the zone of a player, `parks.inside(zone)` who is in it, `parks.all` all of them, and `parks.save()` keeps what you have written in one. With `look = function(zone) return name, colour end` you say how it is on the map.

- The menus live on the server. What comes from the game is only "option 2 of the menu that you have just shown me", so nobody can choose what is not in front of them.
- Check again in `action` what may have changed while the menu was open. In a place of the map it is already checked that the player is still there.
- The names of `Scarlett.data` and of the things are shared by all the resources: put yours in front, like `bakery:visits`.
- If the core is turned off (`/base menus off`), our city and our roleplay stop with it. Your resource goes on: without the core `Scarlett.menu` says that it is missing, and the money answers that it could not be done.
- `Scarlett.hold(player, true)` keeps a player still, and without using, giving or buying anything, as handcuffs do. It ends with `false`, and also when your resource stops.

## In JavaScript

A file that ends in `.js` runs as JavaScript, on the server and in the game of the player. A resource may have files in both languages: they share events, exports and everything else. This is the server of the gift, and its manifest says `server_script 'server.js'`:

```js
// my-gift/server.js
const AMOUNT = 250;

onNet('my-gift:take', () => {
  const player = source;
  const key = `last:${GetPlayerIdentifierByType(player, 'license') ?? GetPlayerIdentifier(player, 0)}`;
  const today = new Date().toISOString().slice(0, 10);
  if (GetResourceKvpString(key) === today) return emitNet('my-gift:say', player, 'Come back tomorrow');
  SetResourceKvp(key, today);
  GivePlayerMoney(player, AMOUNT, 'daily gift');
  emitNet('my-gift:say', player, `Here is your $${AMOUNT}`);
});
```

| In Lua | In JavaScript |
|---|---|
| `AddEventHandler`, `RegisterNetEvent` | `on`, `onNet`, or the same names |
| `TriggerEvent`, `TriggerServerEvent`, `TriggerClientEvent` | `emit`, `emitNet`, or the same names. In the server, the player goes after the name of the event |
| `CreateThread` with `Wait` in a loop | `setTick`, `setInterval`, or `await Wait(500)` in an `async` function |
| `exports('buy', fn)`, `exports.shop:buy(1)` | `exports('buy', fn)`, `exports.shop.buy(1)`. If the other one answers later, it is a promise |
| `GlobalState.x`, `Player(id).state`, `Entity(car).state` | The same |
| `vector3(1, 2, 3)` | `vector3(1, 2, 3)`. It is a list that also has `x`, `y` and `z` |

The functions of the game and of Scarlett have the same name in both.

**What there is not.** This is not Node.js: `require('./other.js')` opens the files of your resource, and its `.json` ones, but there are no modules of Node, no `fs`, no `process`, no npm. A resource of FiveM that comes packed in one file without those does work.
JavaScript is on. `/js off` turns it off for the whole server, and the resources that use it start again without their `.js` files; `/js on` brings them back. The players need the launcher `v2.11.0` or later for the scripts of their side.

## Let the chat explain your orders

From Scarlett Server v2.18.0 on, the chat shows the orders while they are written, with what goes after them. The ones of your resource appear by themselves, with their name. To say what they do, describe them. This is how, for an order registered in the server, and only those who may use it see it:

```lua
local function explain()
    TriggerEvent('chat:describe', 'shop', { en = 'What there is today', es = 'Lo que hay hoy' })
    TriggerEvent('chat:describe', 'shop give', { en = 'Gives money to somebody', es = 'Da dinero a alguien' }, {
        { name = { en = 'player', es = 'jugador' }, type = 'player' },
        { name = { en = 'amount', es = 'cantidad' }, type = 'number', min = 1, max = 250, optional = true },
    })
end
AddEventHandler('chat:ready', explain)  -- the chat may start after this one
explain()
```

- Each text is one for everybody, or one for each language, with `en` and `es`.
- `type` is `player` (it offers the players), `choice` (it offers `options`, which are texts or `{ value, help }`) or `number`, with `min` and `max`. Without it, any text.
- `optional = true` is what may be left out.
- A fourth value in `chat:describe` is the permission that this form of the order needs, if it is not the one of the order.
- An order registered on the side of the player, as `/gift`, is described there, with the same texts: `TriggerEvent('chat:addSuggestion', '/gift', { en = 'Your gift of today', es = 'Tu regalo de hoy' })`. What goes after it, in a third value. It is the event of FiveM.

The help warns, but it stops nothing: your order still has to check what it receives.

To write to one person, `/w Ana hello`, and `/r` answers the last one. The log of the server does not have those lines, and who has the chat silenced cannot write them.

Each player chooses how the chat looks: `/chat window` or `/chat transparent`, `/chat size`, `/chat time` and `/chat show`. `/chat hide` and a word covers it in what others write, and `/chat unhide` shows it again. The owner can go back to the chat that the launcher draws with `setr scarlett_chat native`, and to the one of the page with `setr scarlett_chat page`.

Each player also chooses which panels of the game they see: `/hidehud` opens the list, and what they hide stays hidden in their PC.

When somebody enters, a camera comes down from the sky to them as the loading screen goes away. Walking or jumping cuts it short, and `/sky` shows it again. It does not show for who is making their character, or if another resource shows a camera of its own. `setr scarlett_sky off` leaves it out, also with the server running.

### The character of each player

Who enters for the first time chooses their body, their face and their clothes in a page, with the character in front. The resource `character`, that every server has, does it. They are alone while they choose, and nobody is moved until the page is on the screen. Later, each one changes with `/character` wherever they are.

- **Turning it off.** `/creator off` in the console: nobody has to make their character. `setr scarlett_character_edit off`: nobody changes later with `/character`. `/base character off`: the menu that the launcher drew comes back.
- **Knowing that somebody made it.** The server fires `scarlett:characterMade` (player, `'jason'`, `'lucia'` or `'ped'`, and whether it is the first time).
- **Making your own.** Turn ours off and keep it with `ScarlettSaveCharacter`: the server remembers it, puts it on each time that player enters and shows it to the others. `pieces` is a list of numbers of clothes, up to 32, and `model` is only needed with `'ped'`. It answers whether it was kept. `ScarlettGetCharacter` gives what is kept, or nothing, and `ScarlettCreatorSettings` gives whether the owner asks for a character, the place where it is made and the place where players appear.

## Pages

- The background is transparent: what you do not paint is the game. Do not put `color-scheme` on `html`; if you want dark controls, put it on `body`.
- Measure in `vh`. The page has the size of the screen, and so it looks the same at 1080p and at 4K.
- Some people ask for bigger letters in F1. Your page knows it by `--scarlett-text`, from 1 to 1.3: `font-size: calc(2vh * var(--scarlett-text, 1))`. Let the long texts go to another line.
- `SetNuiFocus(true, true)` gives the page the keyboard and the mouse. Give them back when you close it.
- **Shift+Escape** takes the control back from any page. Listen to `scarlett:focusTaken` and close yours.
- Every `RegisterNUICallback` calls `cb`, even with nothing to say.
- Write with `textContent`, not with `innerHTML`: the name of a player may have anything in it.
- A page reads the files of its resource, and only calls its resource.
- A page may ask the internet for things. Say whom in the manifest: `page_hosts { 'cdn.example.com', '*.example.org' }`. What is not there works all the same, and it is written once in the `scarlett_net.log` of the player.
- A page does not reach the home network of the player or their PC, even by name. The exception is your server when it is there, and only on the port of its web. To ask a server that is not on the same PC, the browser demands `https`. While you write your page with the server on your PC, `ui_page 'http://localhost:5173'` works too.
- Calls between browsers (WebRTC) only go out through a TURN server over TCP.
- With a controller: the left stick moves the pointer and A clicks. The directional pad is the arrow keys, and after it A is Enter. The right stick is the wheel and B is Escape. View and Menu, held for a second, take the control back from any page. Your page gets keys and clicks like any others: if it works with the keyboard, it works like this. To write, the player needs a keyboard.
- A player may have the pages off (`/nui off` does it for everybody). `page.lua` of the garage waits three seconds for its page to say that it is there. If it does not, it gives the keyboard back and uses the chat.

You do not need the game to design. The pages of the garage and of the phone have sample data for when there is no game: open [index.html](../bazaar/scarlett-garage/html/index.html) in a browser, or `index.html?phone=1`.

- A page of which nothing is seen stops painting after three seconds, so that having it open costs nothing. Its clocks, its sound and its messages go on, and any message or change brings it back. `requestAnimationFrame` is not called meanwhile: do not count time with it.
- If a page has the control and nothing of it is seen for five seconds, the player gets the keys back, and your script hears `scarlett:focusTaken`. With `SetNuiFocusKeepInput(true)` it does not happen. `setr scarlett_pages_rest off` turns both things off.

## An icon in the phone

`scarlett-phone` comes inside the server since v2.12.0, turned on. `/base scarlett-phone off` turns it off. It draws the phone and the icons; what each icon does belongs to the resource that adds it.

```lua
local function addIcon()
    if GetResourceState('scarlett-phone') ~= 'started' then return end
    exports['scarlett-phone']:AddApp({
        id = 'gift', label = 'Gift', icon = 'money', color = '#8A6A1F', event = 'my-gift:phone',
    })
end
AddEventHandler('scarlett-phone:ready', addIcon)  -- the phone started after this resource
addIcon()                                         -- it was already there
```

`icon` is a name of the list in its `app.js` (`car`, `flag`, `people`, `group`, `money`, `chat`, `map`, `house`, `sun`, `news`, `camera`, `photos`, `sport`, `gear`) or the path of an SVG of 24 x 24. With `order`, the lower ones go first: the ones of the server have from 1 to 3, and without it yours is 100.

When somebody touches it, the phone lets go of the keyboard and tells your event where to draw. Your page goes in that place, in hundredths of the height of the screen. `round` is how round its lower corners are:

```lua
AddEventHandler('my-gift:phone', function(place)
    SetNuiZindex(10)  -- over the page of the phone
    SendNUIMessage({ open = true, place = place })
    SetNuiFocus(true, true)
end)
```

```js
for (const [name, size] of Object.entries(data.place)) if (typeof size === 'number') document.documentElement.style.setProperty('--' + name, size + 'vh');
```

```css
main { position: fixed; right: var(--right); bottom: var(--bottom); width: var(--width); height: var(--height); border-radius: 0 0 var(--round) var(--round); }
```

| To | Use |
|---|---|
| Go back to the icons | `exports['scarlett-phone']:Back()`, after closing your page |
| Put the phone away | `exports['scarlett-phone']:Close()` |
| Take your icon off | `exports['scarlett-phone']:RemoveApp('gift')`. If your resource stops, it goes by itself |
| Know that the phone went away | The event `scarlett-phone:closed`, with the `id` of the application |
| Paint the bar of the clock | `bar = '#123139'` in `AddApp` |
| Using it while they walk, in the phone of the game | `keys = true` in `AddApp`. It is explained [below](#walking-with-your-application-open) |
| Take the place of one of the game | `replaces = 'bank'` in `AddApp`. It is explained [below](#the-phone-of-the-game) |
| Say that there is something new | `exports['scarlett-phone']:Dot('gift', 3)`. With 0 it goes away |
| Open another application | `exports['scarlett-phone']:Open('messages')`. It returns whether it is there |

An icon that only writes an order needs no code. The owner of the server adds it in `shortcuts`, in the `config.lua` of the phone.

## The phone of the game

From Scarlett Launcher v2.7.0 on, the icon of `AddApp` is also in the phone that the character takes out, after the icons of the game. You change nothing.

From v2.8.0 on, when it is touched there your page is seen **in the screen of that phone**. You receive a place as always and draw in it: the launcher cuts it out and copies it to the phone, and it is seen nowhere else. The mouse stays in it, with a dot as its cursor. `Back()` or closing it goes back to the icons of the game, and if the character puts the phone away, your resource receives `scarlett-phone:closed`.

This part is new and has not been checked in many games yet. In the console of the server, with no restart (from v2.15.0 on; to keep it when the server opens again, write it in `server.cfg`):

| Order | What it does |
|---|---|
| `setr scarlett_phone icons` | Only the icons: the pages open on a corner of the screen |
| `setr scarlett_phone off` | That phone, as the game made it |
| `setr scarlett_phone on` | As it comes |
| `setr scarlett_phone whole` | Our icons are what is seen as soon as it is taken out, with room for all of them. Back from them are the ones of the game. Since v2.26.0 |
| `setr scarlett_phone_game all` | All the applications of the game are back, also the ones that we take away |
| `setr scarlett_phone_walk off` | The pages of the phone use the mouse and the player stands still, as before v2.17.0 |

- **Size.** In that phone your page is 34 wide and about 57 high. Use letters of 1.6vh or more: the phone looks small in the hand.
- **When it cannot be.** With an older launcher, or if the game does not show that screen, the page opens on the corner. The log of the player says why.
- **Room.** The phone has 16 places and the game usually takes 14. If there are more icons than room, one of them is "Apps", which opens in the same screen the phone of `scarlett-phone`, with all of them.
- **No key of its own.** The phone is taken out as always in the game. Only when the one of the game cannot have icons (an old launcher), or with `both = true` in `game`, F6 and `/phone` open another one that is drawn on the screen. Until 1.11 it was M, which in this game is the one of the map and pauses it.
- **Make room.** In `game`, in the `config.lua` of `scarlett-phone`, the owner writes which icons of the game go away (`hide`) and which stay but do nothing (`lock`). They are `settings`, `social`, `houses`, `weather`, `news`, `snapmatic`, `gallery`, `fitness`, `bank`, `camera`, `contacts`, `taxi`, `scooter` and `messages`; any other, by its number. To have your own `config.lua`, copy the folder `base-resources/scarlett-phone` to `resources`: the copy takes its place, and from then on you update it.
- **What the game has that gets in the way.** From v2.18.0 on, the houses, the taxi and the scooter are not there: they spend the money of the story, that the server knows nothing about. If your application does the same as one of the game, say it with `replaces` in `AddApp`: a name of the list above, a number or several. The one of the game goes away while yours is there, and comes back if your resource stops. The bank, the contacts and the messages do it.
- **When.** A new icon appears the next time that the phone is taken out. Taking one away is immediate.
- **Drawing.** With `picture` in `AddApp`, a PNG of your resource (`picture = 'img/taxi.png'`, see [your own drawings](#your-own-drawings)) or one of those that the game has: the number that `ScarlettPhoneIcons()` gives. Without it, each name of the list of `icon` has the one of the game that goes with it, and the rest the one of the settings.

The phone that a player takes out is also in the hand of that player in the games of the others, up to 40 metres away and on foot: they see the phone, and not what is on it. The resource `heldphones`, that every server has, does it, and `/base heldphones off` in the console turns it off. A script reads it in `Player(number).state.scarlettPhone`: 9 while it is looked at, 13 with its camera, 0 and 4 in a call, and `nil` without one.

### Walking with your application open

From Scarlett Launcher v2.12.0 on, the player can walk, jump and look around with an application open in the phone of the game, as with the ones of the game. Say it in `AddApp` with `keys = true`. The ones that use the kit already say it.

- **The keys are the ones of the phone.** The arrows or the cross move, Enter or A chooses, and R or B goes back. Your page always receives them as `ArrowUp`, `ArrowDown`, `ArrowLeft`, `ArrowRight`, `Enter` and `Escape`, also with a gamepad and if the player changed them in the runner. It receives no other.
- **There is no cursor.** Have always something chosen, and let it be seen. Without `keys = true`, your page has its cursor and the player stands still.
- **Writing.** While the text cursor is in a field, all the keyboard is of the page and the player stops. So do not put the focus in a field when you open: wait until they choose it with Enter, and take it away with Enter or Escape.
- **What they are called.** The place that your event receives brings `keys = { back = 'R', pick = 'ENTER' }`, with the keys of that player, to write them at the bottom. If it is not there, there is a mouse.

If you do not want to depend on `scarlett-phone`, these are the functions, all of them of the player. They begin with `Scarlett` because they are new and may still change:

| Function | What it does |
|---|---|
| `ScarlettPhoneAdd(id, name, event, picture, dot)` | An icon. The name has up to 40 bytes, without `~`, `<` or `>`. `picture` is a PNG of your resource or one of the game. `picture` and `dot` can be missing. Returns `true`, or `false` and why. With the same `id`, it changes it |
| `ScarlettPhoneRemove(id)` | Takes it away. If your resource stops, it goes by itself |
| `ScarlettPhoneDot(id, on)` | The dot of something new |
| `ScarlettPhoneIcons()` | The icons of the game: `{ id, name, picture }`. Empty until the phone has been out once |
| `ScarlettPhoneHide(id, on)`, `ScarlettPhoneLock(id, on)` | An icon of the game goes away, or stays and does nothing |
| `ScarlettPhoneGlass(right, bottom, width, height, walk)` | What your pages draw in that place, in vh, is seen in the screen of the phone. With `walk` as `true`, it is used with the keys of the phone and without a cursor. With nothing it ends, and it also ends by itself when the phone is put away. Returns `true`, or `false` and why. The shape of that screen is 9 x 16 |
| `ScarlettPhoneKeys()` | What the keys to go back and to choose of that player are called |
| `ScarlettPhoneState()` | Whether it can be used, whether it is out, how many icons of the resources fit (`nil` until it has been out once), and all of it in one line for the log |

```lua
ScarlettPhoneAdd('bank', 'Bank', 'my-bank:touched')
AddEventHandler('my-bank:touched', function(id) print(id .. ' was touched') end)
AddEventHandler('scarlett:gamePhone', function(out) print(out and 'the phone is out' or 'the phone is away') end)
```

A server that brings a phone of its own, with its own first page, can put it there from the moment that the player takes it out. It needs an icon of its own, even if nobody touches it, and `scarlett-phone` off or without `whole`. The screen takes a moment to be there, so it is tried several times:

```lua
ScarlettPhoneAdd('home', 'My phone', 'my-phone:touched')
AddEventHandler('scarlett:gamePhone', function(out)
    if not out then return SendNUIMessage({ shown = false }) end
    for _ = 1, 60 do
        if GetMobilePhoneStateForPed(PlayerPedId()) == 9 and ScarlettPhoneGlass(4, 4, 34, 60, true) then
            SendNUIMessage({ shown = true })
            return SetNuiFocus(true, true)
        end
        Wait(50)
    end
end)
```

When several resources add icons, the first one of each goes before the second one of any.

## An application like the ones of the server

The bank, the contacts, the messages, the group and the races are made with the same five files. Copy them from [bazaar/scarlett-bank](../bazaar/scarlett-bank) to your resource, and you have the icon, the opening and closing, the orders to the server and the pieces to draw with.

| File | What it does |
|---|---|
| `kit.lua` | The side of the player. `PhoneApp({ id, label, icon, color, words })` makes the icon and carries what goes between the page and the server |
| `kit_server.lua` | The side of the server. `PhoneOrders(orders, { state })`: a function for each thing that can be asked, and one that says how everything is for a player |
| `html/kit.js` | The page. `views.home = state => ({ title, body, foot })` is what is seen, and `order('buy', { model: 'bmx' })` asks the server |
| `html/kit.css` | The sizes and the pieces: rows, buttons, fields. In your own file you put `--tint`, the color behind the title, `--ground`, the one of the rest, and `--accent`, the one that stands out |
| `html/kit.woff2` | The letters: Roboto, with its open license (SIL OFL) |

At the top of each one there is what it gives. The kit takes care of what is easy to forget: a request that arrives twice is done once, there is a pause between two orders of the same player, nothing is written as HTML, and it can be used with the arrows, the mouse and the controller.

These are the pieces that save the most work: some faces to choose from, a graph, some numbers, a list by days with a drawing for each thing, and an order that asks twice.

```js
views.home = s => ({
  title: say('app'),
  action: press(say('add'), () => go('add'), { icon: 'plus', bare: true }),
  body: [
    strip(s.friends.map(f => ({ name: f.name, here: f.here, press: () => go('friend', f) }))),
    chart(s.prices, { tall: 8 }),
    stats([say('today'), dollars(s.today)], [say('sold'), s.sold]),
    part(dayOf(s.when), dollars(s.total)),
    s.things.map(t => row({ title: t.name, sub: when(t.t), icon: 'car', side: dollars(t.price), press: () => go('thing', t) })),
    row({ title: say('remove'), icon: 'trash', bad: true, sure: say('remove_sure'), press: () => order('remove') }),
  ].flat(),
});
```

The names of the drawings are in `GLYPHS`, in `kit.js`, and the path of an SVG of 24 x 24 works too. While the server has not answered, the page shows the shape of a list by itself.

So that yours does not look like the others, change the colors in your `style.css`: they are explained at the top of `kit.css`. A light application is made in the same way, with `--ink` and `--quiet` dark, and `--chosen` dark too, because what is chosen has to be seen from far. Put the color of `--tint` in the `bar` of `PhoneApp`: over a light one the clock is written dark.

Open `html/index.html` of the bank in a browser to see it with sample data. `?lang=es`, `?view=pay` and the others are at the top of its `preview.js`.

### Who has the phone, and their money

Ask `scarlett-phone`, from the server, and your application works the same whatever keeps the characters of that server:

```lua
local phone = exports['scarlett-phone']
print(phone:GetNumber(source), phone:GetName(source))
```

| Export of the server | What it gives |
|---|---|
| `GetOwner(player)` | Whose phone it is. Keep things with this, not with the number of the player, that changes each time. `nil` if they are not in yet |
| `GetNumber(player)`, `GetPlayerByNumber(number)`, `HasOwner(number)` | The number, always the same. The second gives the player that has it, if they are playing |
| `GetName(player)`, `GetPeople(player)`, `SeesEverybody()` | The name to show, and who can be seen without knowing their number: `{ { name, number, near } }` |
| `GetMoney(player)` | `{ cash, bank }` |
| `SendMoney(from, to, amount, why)`, `DepositMoney(player, amount, why)`, `WithdrawMoney(player, amount, why)` | From bank to bank, from the cash to the bank, and back. They return whether it was done |

With [ESX or QBCore](ROLEPLAY.md) running, all of that is of the character and of its money: it moves with the functions of the framework. Without them it is the one of Scarlett. The owner can fix it with `setr scarlett_phone_money scarlett` (or `esx`, `qbcore`; `auto` as it comes).

Two events of the server, so that nobody has to keep asking:

```lua
AddEventHandler('scarlett-phone:moneyMoved', function(player, cash, bank, why, resource) end)  -- how much each one changed
AddEventHandler('scarlett-phone:character', function(player) end)                              -- somebody chose a character: ask again whose phone it is
```

## The garage, from the inside

![The shop on the screen](img/garage.png) ![The same page in the phone](img/garage-phone.png)

Install it from the page "Resources" of the server, or read it in [bazaar/scarlett-garage](../bazaar/scarlett-garage).

| File | What to look at |
|---|---|
| `config.lua` | The settings. The owner keeps their file when the resource is updated, so a new setting must work when it is missing: `Config.page == false`, not `not Config.page` |
| `server.lua` | `orders`: one function for each thing that can be done. The chat and the page end in the same ones |
| `page.lua` | Opening, closing, what the page asks for, and the icon in the phone |
| `client.lua` | The doors of a locked car, with the state of the entity |
| `html/app.js` | The page: it shows what the server says, and never decides a price |
| `html/preview.js` | The sample data for the browser. It is not in the manifest, so it does not reach the players |

This is what happens when somebody buys a car:

```
app.js      order('buy', 'sultan')            the button is off until there is an answer
page.lua    RegisterNUICallback('order')      passes it on, decides nothing
server.lua  scarlett-garage:order             is it one of the orders? is it text? too soon?
            orders.buy                        is it in the shop? is there room? TakePlayerMoney
            scarlett-garage:tell, :state      what happened, and how the garage is now
page.lua    SendNUIMessage                    to the page if it is open; if not, to the chat
app.js      told.notice, told.state           draws it again
```

## Painting a car and changing its parts

The functions of FiveM work as they are with `scarlett_dialect 'fivem'`:

```lua
local car = GetVehiclePedIsIn(PlayerPedId(), false)
SetVehicleColours(car, 27, 0)                       -- red and black, with the numbers of GTA V
SetVehicleCustomPrimaryColour(car, 30, 90, 200)     -- or a colour of your own
SetVehicleEnginePowerMultiplier(car, 20.0)          -- a fifth more power
```

Each car of GTA VI takes some paints and some parts, its own. Scarlett puts on the paint that looks most like the colour you ask for, so the shade can change a little. The parts go in slots of the car, and each model has its own: `GetNumVehicleMods` gives 0 when the car does not have that slot, or when we do not know its name yet.

To see what a car takes, from any resource:

```lua
for _, slot in ipairs(GetVehicleSlots(car)) do
    print(('0x%08X'):format(slot & 0xFFFFFFFF), #GetVehicleSlotParts(car, slot))
end
SetVehiclePart(car, GetVehicleSlotParts(car, 'livery')[1])   -- one of them, put on the car
```

Do it in the game of whoever drives: that is how the others see it. The power goes from half to three times, and only for cars and motorcycles.

## Clothes by number

The clothes menus of FiveM, like `skinchanger`, `qb-clothing` or `illenium-appearance`, ask for each piece with a number. With `scarlett_dialect 'fivem'` they work as they are, with the clothes of GTA VI:

```lua
local me = PlayerPedId()
SetPedComponentVariation(me, 4, 12, 0, 0)        -- trousers number 12
SetPedPropIndex(me, 0, 3, 0, true)               -- hat number 3
print(GetNumberOfPedDrawableVariations(me, 4))   -- how many trousers there are
```

- **Where the numbers come from.** The game says which pieces it has of each kind, and for which body. Each one gets a number, always in the same order while the version of the game does not change. They are not the pieces of GTA V: the trousers 12 of there do not look like the 12 of here.
- **0 is nothing** in the components and in the glasses. In the other props, nothing is -1. Nobody is left without clothes on the torso, the legs or the feet: if you ask for 0, they keep what they had.
- **What there is not.** The face, the hair and the arms (components 0, 2 and 3) have no pieces, and the socks, the gloves and the rings have no place in FiveM. The log of the player says it when they load, with how many pieces there are of each kind.
- **Only your character.** On somebody else they do nothing, and the log says why. That is why the character that `qb-multicharacter` shows while you choose has other clothes. The other players see you with the new clothes, and they are kept when you leave, as with `SetPlayerOutfit`.
- **Only once.** All that you ask for in the same frame is one change of clothes. If the game does not take it, it is tried four times and the log says so.

If your server wants its own numbers, one resource says them and they are for all the others. What is not in the table stays as it was:

```lua
ScarlettSetClothesNumbers({
    components = {
        [4] = {
            [1] = 0x1A2B3C4D,                            -- trousers number 1
            [2] = { [0] = 0x2B3C4D5E, [1] = 0x3C4D5E6F } -- number 2, with two textures
        },
        [8] = { [15] = false }                           -- number 15 is nothing
    },
    props = { [0] = { [5] = { item = 0x4D5E6F70, variant = 0x5E6F7081 } } },
    male = { components = { [11] = { [15] = 0x6F708192 } } },
    female = { components = { [11] = { [15] = 0x708192A3 } } }
})
```

`components` and `props` are for both bodies, and what you put inside of `male` or `female` counts more. Up to 8192 pieces fit. If something is wrong, the error says where, and nothing of that table is used. Another table takes the place of the one before, and `ScarlettSetClothesNumbers(nil)` takes it away.

To know which piece is which, install `scarlett-lab` and write `/lab clothes` in the game: it says what you wear, already written as it goes in the table. With `/lab clothes pants` you see the trousers, and with `/lab clothes pants 12` you put number 12 on. In a script, `ScarlettGetClothes()` gives the categories, `ScarlettGetClothes('pants')` its pieces and `ScarlettGetClothes('worn')` what you wear.

`setr scarlett_clothes off` in the console turns it off for the whole server, and `setr scarlett_clothes short` uses a short list of known pieces instead of the ones of the game. Nobody has tried it in a real game yet.

## Changing the place: parts of the map, things and fire

What a client resource asks for changes the game of that player, so ask for it in the game of everybody who has to see it:

```lua
local thing = GetGamePool('CObject')[1]                          -- something that is close
local at = GetEntityCoords(thing)
CreateModelHide(at.x, at.y, at.z, 1.0, GetEntityModel(thing), true)
RequestIpl('int_ufo_1')                                          -- a part of the map that only comes out in a mission
local fire = StartScriptFire(at.x + 3.0, at.y, at.z, 5, false)    -- and RemoveScriptFire(fire)
local found, spot = GetSafeCoordForPed(at.x, at.y, at.z, true, 0) -- where somebody can stand, close to here
```

When the resource stops, everything goes back to its place and its fires go out. The names are the ones of GTA VI: the `RequestIpl` of GTA V do nothing, and the log says so. Limits for each resource: 256 hidden things and 64 fires.

`RemoveWeaponFromPed` and `RemoveAllPedWeapons` take away the weapons that a player carries, also from the server. It takes about a second.

## The loading screen

Every server brings one: [bazaar/scarlett-loadscreen](../bazaar/scarlett-loadscreen). How to change it is in [bazaar/README.md](../bazaar/README.md). If you make yours, ours gives way by itself. With several, `setr scarlett_loadscreen <resource>` chooses.

```lua
-- fxmanifest.lua
loadscreen 'html/index.html'
files { 'html/*' }
```

| What you have | What it is |
|---|---|
| `window.nuiHandoverData` | The data of the server, from the first moment |
| Message with `eventName: 'loadProgress'` | `loadFraction`, from 0 to 1 |
| `loadscreen_manual_shutdown 'yes'` | You close it, with `ShutdownLoadingScreenNui()` in a client script. After 3 minutes it closes by itself |
| `loadscreen_cursor 'yes'` | Shows the mouse, in case there are links |

Without `loadscreen_manual_shutdown`, it goes away when the player is already in the world.

## A map of objects

Benches, barriers, a ramp, a market: things that the game already has, where you want them. It is a file of text. It needs no script, and it travels with the resource as any other file.

```lua
-- fxmanifest.lua
fx_version 'cerulean'
game 'gta6'
scarlett_maps { 'maps/*.map' }
```

```
scarlett-map 1
# A bench, a table that is turned and two things that are only seen. Then, two lights.
object prop_am_bench_01a 105.5 -220 30.2 heading 90
object prop_am_table_picnic_01a 108 -220 30.2 turn 0 0 45
object prop_am_flagpole_01a 110 -218 30.2 solid no distance 250
object 0xE35F4C932B2E9C3F 112 -218 30.2 solid no
light 105.5 -221 33
light 108 -221 33 color 255 120 80 range 15 power 8 distance 120
# A piece of the city that is in the way, and a part that the game keeps hidden.
hide 0x3505FBFE0F42198F 112.4 -221 30.6 radius 0.5
show int_ufo_1
```

| What you write | What it does |
|---|---|
| `object` model x y z | One thing. The model is its name, or its number as `0x` and 16 digits |
| `heading` degrees, or `turn` x y z | How it is turned, from -360 to 360 |
| `solid no` | It is seen, and everybody walks through it |
| `distance` metres | From how far it is there: 150 if you do not say it, and up to 300 |
| `light` x y z | A light. `color` has three numbers from 0 to 255; `range` goes up to 50 metres, `power` up to 20 and `distance` up to 200 |
| `hide` model x y z | The pieces of the city with that model that touch the place are not seen nor touched. `radius` goes from 0.1 to 25 metres: 1 if you do not say it |
| `show` name | A part of the city that the game has and keeps out of sight |
| `#` | The rest of the line is for you |

- The server reads the map when the resource starts and says in its console which line is wrong and why. That line is left out and the others stay. A name that the game does not have is told by the first player who enters.
- Each player only has the things that are near, up to 300, and the 32 nearest lights. They come a few in each frame, and they wait when the game has no room: `/limits` shows it.
- `/piece` in the chat says which piece of the city is in front of you and the line that hides it: it also goes to the log of the launcher, from where it can be copied. `/piece int_ufo_1` says whether the game has a part with that name.
- When the resource stops, the city is again as it was.
- A file has up to 4096 objects, 1024 lights, 256 pieces hidden, 64 parts and 1 MB. Things stay still: they do not fall and nobody pushes them.
- `setr scarlett_maps off` in the console turns all the maps off at once, and `on` brings them back. Each player has `/maps`, `/maps off` and `/maps on`.

To make one without writing numbers, be an admin and use `/build prop_am_bench_01a` inside the game: the thing goes in front of you, `B` puts it and everybody sees it. `/build light 255 120 80` puts a light, `/build hide` takes the piece of the city that you look at out of sight, `/build remove` takes away the nearest one and `/build save market` writes the file for your resource. `/base builder off` removes it.

A script can also put a map while it runs, for an event or for the house of one player:

```lua
-- client.lua
local ok, why = ScarlettMapPut('stand', [[
scarlett-map 1
object prop_am_table_plastic_01a 105.5 -220 30.2
light 105.5 -220 33
]])
if why then print(why) end
```

| Function | What it does |
|---|---|
| `ScarlettMapPut(name, text)` | Puts a map. With the same name, it takes the place of the one before, and what is the same in both does not move. Returns `true`, or `false` and why. If only some lines are wrong it returns `true` and which ones |
| `ScarlettMapRemove(name)` | Takes it away. When the resource stops, they all go |
| `ScarlettMapState()` | How many objects are there now and how many there are in all the maps, and the same for the lights |
| `ScarlettPieceInFront(metres)` | The piece of the city that this player looks at: its model as a map writes it, its centre, its size, how far it is and how many screens its model has. `nil` if there is none |
| `CreateModelHide(x, y, z, radius, model, false)` | Hides pieces of the city until `RemoveModelHide` with the same values, or until the resource stops |
| `RequestIpl(name)` | Shows a part of the city, as in FiveM. `RemoveIpl` hides it and `IsIplActive` says whether it is in sight. The names of GTA V do not work here |

## A model of your own

Something that the game does not have: a sign, an arrow, a monument. Make it in [Blender](https://www.blender.org), save it with File > Export > glTF 2.0 (.glb), and write one order in the console of the server:

```
/model add C:\blender\arrow.glb
```

```
scarlett-map 1
object arrow 105.5 -220 30.2 heading 90
```

```lua
-- client.lua
RequestModel('arrow')
while not HasModelLoaded('arrow') do Wait(50) end
local thing = CreateObject('arrow', 105.5, -220.0, 30.2, false, false, false)
```

The model is called as its file, and it is used as any other of the game: in a map, with `CreateObject` and with `ScarlettPlaceObject`. It goes to the resource `my-models`, which starts by itself, and each player receives it when they enter. `/model list` says which ones there are and `/model remove arrow` deletes one.

| In Blender | In the game |
|---|---|
| One unit | One metre, up to 128 on each side and 64 tall |
| The origin of the scene | The point by which the object is put. If the scene is far from it, the middle of its base |
| All the objects of the scene | One single model. Hide the ones that you do not want, and tick Visible Objects when you export |
| The colour or the picture of Base Color | The same. The pictures have to be PNG, and all together go in one of up to 512 points each side |
| An object whose name begins with `col_` | It is not seen: it is a box that stops who walks into it. Without any, the boxes are made from the shape, up to 64 |
| An object whose name begins with `solid_` | It is not seen either, and it is touched as it is, face by face. Duplicate the object, rename the copy and take detail away from it: there is room for 4,096 faces |
| Modifiers | Tick Apply Modifiers when you export. With too many faces, Decimate takes some away |

- A ramp, a round tower or a cave is not made of boxes. Write `/model add C:\blender\ramp.glb solid` and it is touched just as it is seen. If it has more than 4,096 faces, use an object `solid_`.
- A surface is only seen from its outside: give some thickness to a sheet (Solidify). There is no glass, light or movement.
- There is room for about 30,000 faces in each model, and for 64 models in each resource. Each player has up to 128 different ones until the game closes, with a million corners between all of them.
- A map or a script of another resource can use it too, if that resource starts after the one that brings the model.
- `setr scarlett_models off` in the console turns them all off at once, and `on` brings them back. Each player has `/models`, which says how each one is doing, `/models off` and `/models on`.

What the order writes is a file of text, and it can be written by hand or by another program:

```
scarlett-model 1
# A sign of one metre, seen from the south. Its picture is sign.png, next to this file.
picture sign.png
piece
corner -0.5 0 0  0 -1 0  0 1
corner 0.5 0 0  0 -1 0  1 1
corner 0.5 0 1  0 -1 0  1 0
corner -0.5 0 1  0 -1 0  0 0
face 1 2 3
face 1 3 4
box -0.5 -0.05 0 0.5 0.05 1
```

```lua
-- fxmanifest.lua
fx_version 'cerulean'
game 'gta6'
scarlett_models { 'models/*.model' }
```

| What you write | What it does |
|---|---|
| `picture` file, or `color` red green blue | What covers it: a PNG with sides of 16, 32, 64, 128, 256 or 512 points that is next to the model, or a colour with numbers from 0 to 255 |
| `piece` | Begins a part of up to 126 corners and 76 faces. A model has up to 512 |
| `corner` x y z, normal, u v | A corner in metres, the direction to which the surface looks there, and its place in the picture: 0 0 is the top left and 1 1 the bottom right |
| `face` a b c | Three corners of that piece, counted from 1, in the opposite way to a clock when it is seen from outside |
| `box` x y z x y z | A box of the collision, from its lowest corner to its highest one |
| `solid` | What is seen is what is touched, face by face |
| `piece solid` | Begins a part that is not seen and is touched as it is. Its corners are only `corner` x y z |

Without `box` and without `solid`, everybody walks through it. Boxes cost the game less, so use them for what has the shape of a box. For a slope, something round or a hole, `solid`: up to 4,096 faces between all of them. The game is told which faces are together and how much the surface turns there, so that a car does not feel the joints of a flat floor. `solid` needs Scarlett Launcher 2.22: an older one leaves that model out and says so in its log.

The server reads it when the resource starts and says which line is wrong. Half a shape is of no use, so a model with something wrong is not sent.

## Sounds

A bell on a door, the music of a bar, an alarm that is heard from the street. The sound is a file of your resource, and each player hears it from where it is, softer when they go away. They come out of the same speakers as the voice.

```lua
-- fxmanifest.lua
fx_version 'cerulean'
game 'gta6'
client_script 'client.lua'
scarlett_sounds { 'sounds/*.ogg' }
```

```lua
-- client.lua
local music = ScarlettPlaySound('sounds/song.ogg', { at = vector3(105.5, -220.0, 30.2), range = 25.0, volume = 0.6, loop = true })
Wait(60000)
ScarlettStopSound(music, 2000)
```

The files are WAV of 16 bits or Opus. An mp3 or an old `.ogg` (Vorbis) is changed with [ffmpeg](https://ffmpeg.org), and the server tells you in its console when one is not right:

```
ffmpeg -i song.mp3 -c:a libopus -b:a 96k song.ogg
```

| What you ask for | What it does |
|---|---|
| `at` | Where it is, as a `vector3`. Without it, it is heard the same from anywhere |
| `entity` | It goes with that car, person or thing, and ends with it |
| `range` | From how many metres it is no longer heard: from 1 to 300, and 30 if you do not say it |
| `volume` | From 0 to 1 |
| `loop` | When it ends, it begins again |
| `from` | In which second it begins. So whoever comes later hears the same part as the others |
| `fade` | How many milliseconds it takes to come, and to go when it is paused |
| `paused` | `true` leaves it waiting where it is |

| Function | What it does |
|---|---|
| `ScarlettPlaySound(file, options)` | Begins a sound, and gives its number. `@bar/sounds/song.ogg` is the one of the resource `bar`. `nil` if it is not there |
| `ScarlettChangeSound(number, options)` | Changes what you say of a sound that is on, and the rest stays |
| `ScarlettStopSound(number, ms)` | Ends it, slowly if you say in how many milliseconds |
| `ScarlettSoundState(number)` | Its `state` (loading, playing or paused), `seconds`, `length`, `volume`, and whether it is `heard` from here. `nil` once it is over |
| `ScarlettGetSounds([resource])` | On the server: the sounds of a resource, or yours, with how long each one is: `{ { file = 'sounds/bell.ogg', seconds = 1.5 }, ... }` |
| `ScarlettFindSound(name)` | Which resource has a sound with that name, without its folder nor its ending |

- So that everybody hears it, the server sends an event to all of them and each game plays it.
- A file has up to 8 MB and 15 minutes. Each resource may have 32 sounds on, and of all of them the 8 that are heard the most are played.
- Each player has `/sounds`, with a number from 0 to 100, over what the resources say: 0 turns them off. `setr scarlett_sounds off` in the console turns off the ones of the whole server.
- A script of FiveM that uses `xsound` or `interact-sound` works without installing them: the resource `sounds`, that every server has, answers in their place with the files of your resources. It looks for `bell` in `sounds/bell.ogg` or `sounds/bell.wav` of any of them. Addresses of the internet are not heard; if you need them, put the original one in `resources` and it is used instead. `/base sounds off` removes it.

## Your own drawings

A PNG of your resource can be the icon of your application in the phone of the game, and a mark of the map.

```lua
-- fxmanifest.lua
fx_version 'cerulean'
game 'gta6'
client_script 'client.lua'
scarlett_pictures { 'img/*.png' }
```

```lua
-- client.lua
ScarlettPhoneAdd('taxi', 'Taxi', 'my-taxi:open', 'img/taxi.png')
local stop = AddBlipForCoord(105.5, -220.0, 30.2)
SetBlipSprite(stop, 'img/taxi.png')
SetBlipColour(stop, 5)
```

- **How it has to be.** Better if it is square, from 8 to 512 points each side and up to 512 KB. For an icon, 256 x 256 is plenty. The server tells you in its console when one is not right. If you save it interlaced, save it again without that.
- **On the map only the shape counts.** What is clear is not seen and the rest has the colour of the mark, as with the icons of the game. So the background has to be clear: without that, a full square is seen.
- **How many.** 32 different ones in the phone since the game was opened, and 10 at the same time on the map, among all the resources. The ones of the map take the place of icons that the game has and does not use, and those come back when your resource stops.
- If a drawing cannot be used, the icon has the usual one and the mark stays as it was. The log of the player says why.
- `@taxis/img/taxi.png` is the one of the resource `taxis`.
- `setr scarlett_pictures off` in the console turns them off for everybody, also with the server on.

## Postal codes

Every server has the resource `scarlett-postals`: a code of four digits for each piece of the city, 256 metres wide. The first two are the column and the last two the row, so the next one to the east is 100 more and the next one to the north 1 more. There is a code only where the game has streets near, and it is the same for every player.

Your resource can ask for them. In the client they have the same names, and `NearestPostal()` with nothing is the one of the player.

```lua
-- server.lua
local near = exports['scarlett-postals']:NearestPostal(GetEntityCoords(GetPlayerPed(player)))
if near then print(near.code, near.metres, near.x, near.y) end
local place = exports['scarlett-postals']:FindPostal('5640')
if place then print(place.x, place.y) end
```

- `NearestPostal(place)` gives `{ code, x, y, metres }`, and `FindPostal(code)` gives `{ code, x, y }`, its middle. Both give `nil` if there is none, or if they are off.
- **With your own codes.** A resource with their file puts them in the place of these ones, while it is running:

```lua
-- my-codes/fxmanifest.lua
fx_version 'cerulean'
game 'gta6'
file 'postals.json'
postal_file 'postals.json'
```

```json
[ { "x": 120.5, "y": -340.0, "code": "512" }, { "x": 410.0, "y": -335.0, "code": "513" } ]
```

- A code has up to 5 letters without accents, digits or dashes, and there is room for 10000. The console says how many it read and how many are not right.
- **A script written for `nearest-postal` works without installing it.** In the client, `getPostal`, `getDistance` and `getNearest`; in the server, `getPostalServer`. The format of the file is also its own, but the one that comes with that resource is of Los Santos: it is no good here.
- `setr scarlett_postals off` turns them off in the whole server, and `/base postals off` takes the resource away.

`ScarlettMapPlates` is good for anything else that has hundreds of places with a short name:

```lua
-- client.lua
ScarlettMapPlates({ { 120.5, -340.0, 'A-1' }, { 410.0, -335.0, 'A-2' } }, { label = 'Plot', apart = 1024 })
```

- The whole list is said, once. Another list takes its place, and without a list they go away.
- They are in the game only while the big map is open, and never more than 200: the nearest ones to what is looked at. `apart` is how many metres there are at least between two with the map far away. Each time that it comes nearer it is half of that, and with `apart = 0` all of them are always there.
- They do not take the place of the 10 drawings of the map, and they leave free three of each four marks that the game has left.
- It gives `false` if it cannot be in this game, and the log of the player says why. `setr scarlett_plates off` turns them off for everybody.

`ScarlettGetStreetGrid(x, y, side, columns, rows)` gives one letter for each cell, by rows from the corner of the south west: `1` a street for cars goes through it, `.` none does but its square of 512 metres has streets, `?` that square has streets and is not loaded, and `0` it has none. What is `0` is known of the whole map and is the same for everybody. Up to 16384 cells, of 16 metres or more. `nil` while the game does not know it.

## Photos of the game

A resource can take a photo of what the player sees: for the camera of a phone, a report or an advert. Only the game is in it, never a page, the chat or anything else of the computer.

```lua
-- client.lua
local number, why = ScarlettTakePhoto({ width = 1280, quality = 0.8 })
if not number then return print(why) end
local photo
repeat Wait(0) photo = ScarlettPhoto(number, 'uri') until photo
if photo.data then SendNUIMessage({ picture = photo.data }) else print(photo.why) end
```

| Function | What it does |
|---|---|
| `ScarlettTakePhoto(options)` | Asks for one. `width` goes from 64 to 1920 points and `quality` from 0.1 to 1. Returns its number, or `nil` and why |
| `ScarlettPhoto(number, form)` | `nil` while it is not done. Then, once, its `data`, `width` and `height`, or `why` it could not be. With `'uri'`, `data` is ready for the `src` of an image in your page, and without it, it is the JPEG file |

- Each resource may take one each second. Four that nobody picks up are the limit of the game, and one that is not picked up in 20 seconds is thrown away.
- An event carries up to 60 KB, and a photo is bigger. To have one in the server, ask for it from there: `exports['screenshot-basic']:requestClientScreenshot(player, {}, function(err, data) end)`. The resource `photos`, that every server has, answers in the place of `screenshot-basic`, and brings it in pieces. It is always a JPEG, of 240 KB at most once it is in letters.
- `requestScreenshotUpload` does nothing, because the game of a player does not send files to the internet. Ask for it from the server and send it from there.
- The player has `/photos`, that says which resources took photos, and `/photos off`, that does not let any. `setr scarlett_photos off` in the console turns them off for the whole server, and `/base photos off` only the resource.

## A page on an object

A page can be on the screen of an object of the world: a television of a bar, the computer of a shop, a phone on a table. The functions are the ones that FiveM calls DUI, and one of Scarlett says on which object it goes.

```lua
local tv = CreateObject(model, x, y, z, false, false, false)
local page = CreateDui('html/tv.html', 1280, 720)

CreateThread(function()
    local on, why
    repeat Wait(200) on, why = ScarlettDuiOnObject(page, tv) until on or not DoesEntityExist(tv)
    if not on then return print(why) end
    SendDuiMessage(page, json.encode({ channel = 3 }))
end)

AddEventHandler('onResourceStop', function(name)
    if name == GetCurrentResourceName() then DestroyDui(page) DeleteEntity(tv) end
end)
```

| Function | What it does |
|---|---|
| `CreateDui(address, width, height)` | A page of 16 to 4096 points each side. `address` is a file of your resource, that goes in `files`, or an `https` address. Returns its number. Nothing is opened until it is on an object |
| `ScarlettDuiOnObject(page, object, which)` | Puts it on the screen of an object. Returns `true`, or `false` and why. `which` is for the models that have several, from 0. The same page can be on several objects |
| `ScarlettDuiOffObject(page, object)` | Takes it off that object, or off all of them if you do not say which |
| `ScarlettDuiState(page)` | How it goes: on how many objects it is (`on`), whether the player is near one (`near`), and whether it is `loaded`. `drawn` goes up while the game draws it |
| `SendDuiMessage(page, text)` | The page hears it as `message`, like the ones of `SendNUIMessage`. What you say before it is open waits for it |
| `SetDuiUrl(page, address)` | Another address in the same page |
| `SendDuiMouseMove(page, x, y)` | Moves its mouse, in points of the page. It is not the one of the player |
| `SendDuiMouseDown(page, button)` | Presses `'left'`, `'right'` or `'middle'`. `SendDuiMouseUp` lets go, and `SendDuiMouseWheel(page, 120)` moves the wheel one step up |
| `DestroyDui(page)` | Ends it. It also ends with your resource |

- **The model needs a screen.** Look at a thing of the city and write `/piece`: it says whether its model has one. `GetRenderTargetHashOfEntity(object)` says it for an object that you already have, and it is 0 if there is none.
- The page calls your script with `fetch`, like a `ui_page`, and your resource does not need one.
- Up to 4 pages are on objects at once, among all the resources, and up to 16 objects have one. From 80 metres on, a page is not drawn.
- The picture has up to 1022 x 766 points, and a bigger page is made smaller. It changes up to 30 times each second.
- An object keeps its screen, black, when its page goes: delete the object too. That is why the page goes first.
- Changing a texture of the city by its name (`AddReplaceTexture`) is not possible: `CreateRuntimeTxd` and the ones that go with it do nothing.
- The player has `/screens`, that says which resources have pages on objects, and `/screens off`, that does not draw any. `setr scarlett_screens off` in the console turns them off for the whole server.

## Asking the web

`PerformHttpRequest(url, function(status, body, headers, problem) end, 'GET')` asks any site of the internet, and `SetHttpHandler` answers at `http://<server>:<port>/<your resource>/`. When something goes wrong, `status` is 0 or the error, and `problem` says what.

A resource can also ask **its own server**, with `http://localhost:<port of the server>/<resource>/`. Nothing has to be changed for that.

Any other program of your computer or of your network, such as a bot, a panel or a NAS, is closed until the owner of the server opens it. The console says it the first time, with the order to write:

```
/web allow localhost:3000
/web allow 192.168.1.20
/web allow 192.168.1.0/24
/web forget localhost:3000
```

It takes a name, an address or a range, with a port or without it. `/web` shows the ones that are open, and `/web allow *` opens everything. They are kept in `WebAllow`, in `server-config.json`. The database of the server has nothing to do with this: a MySQL at home needs no permission.

## Before you share it

1. **Check in the server everything that comes from a player.** Any event can come with anything inside. Take who sent it from `source`, and never from the message.
2. **Do not send prices or amounts from the page.** Send what they want, and let the server look for the price.
3. **Put a limit.** The garage does not listen twice in a quarter of a second. `SetNetEventLimit('my-shop:buy', 2, 4)` does it before your script hears of it: two each second, and four at once at most.
4. **Tidy up when it stops**, with `onResourceStop`: the cars that you made, the marks on the map, the keyboard.
5. **Work without the others.** Ask with `GetResourceState` before using another resource. If you cannot do without it, declare it with `dependency`.
6. **Say what went wrong and what to do.** "Put away the one outside before you take this one" helps; "Error" does not.

## Finding what is wrong

- The console of the server shows the errors of the server with their file and line, and also the scripts that do not load in the game of a player.
- What `print` and the page (`console.log`) write on the side of the player goes to the file `scarlett_net.log` of that player.
- `/resource usage` says how much time and memory each resource spends on the server, the one that works most first. `GetResourceUsage(name)` says it to a script.
- `ScarlettServer.Headless --validate-resources resources` checks the manifests without opening the server.

The code of this guide runs in the tests of the server (`GuideTests`), so it is not only an example.
