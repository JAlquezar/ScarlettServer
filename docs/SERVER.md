# The console and the settings of the server

Everything that can be written in the console, each setting of `server-config.json` and how to start the server without a window. En español: [SERVIDOR.md](SERVIDOR.md). Em português: [SERVIDOR_PT.md](SERVIDOR_PT.md).

To make resources, see [RESOURCES.md](RESOURCES.md). For roleplay, [ROLEPLAY.md](ROLEPLAY.md).

## The console

Write them in the console of the panel, in the one of the server without a window, or by RCON. Tab completes them, and `/help ban` explains one with all its words. What goes between `[ ]` may be left out, and `a|b` is one or the other.

They take effect at once. The ones that change a setting also keep it for the next time, unless they say something else.

The orders of the resources are written in the same place, and so are the permissions of FiveM: `add_ace group.mod command.kick allow`, `add_principal`, `remove_ace` and `remove_principal`. To keep those, put them in `server.cfg`.

### Players

| Order | What it does |
|---|---|
| `/players` | Says who is playing and where, with the number that the commands of the resources ask for |
| `/kick <player> [reason]` | Removes a player from the server |
| `/ban <player> [time: 30m, 2h, 7d] [reason]` | Removes a player, who cannot come back. With a time before the reason (30m, 2h, 7d) they can after it |
| `/unban <ban>` | Lets a banned player come back: by the number of the ban, the id of the player or the address |
| `/bans` | Lists the bans with their numbers |
| `/warn <player> [reason]` | Sends a warning to a player |
| `/mute <player>` | Turns off the voice of a player |
| `/unmute <player>` | Turns on the voice of a player again |
| `/tp <player> <x> <y> <z>` | Moves a player to some coordinates |
| `/bring <player>` | Moves a player to the spawn point |
| `/god <player> [on\|off]` | Nothing hurts that player, until you write off |
| `/heal <player>` | Heals a player completely |
| `/nopolice <player> [on\|off]` | The police of the game does not look for that player, until you write off |
| `/wanted <player> <stars: 0..6>` | Gives that player wanted stars, from 0 to 6 |
| `/fix <player>` | Repairs the vehicle where a player is |
| `/car <player> <vehicle model>` | Gives a player a vehicle, already inside |
| `/give <player> <item> [quantity: 1..9999]` | Gives a player a weapon, ammunition, a first aid kit or a vest |
| `/bucket <player> <world number: 0..2147483647>` | Moves a player to a separate world |
| `/creator <on\|off>`<br>`/creator <player>` | Opens the character creator to a player, or makes it compulsory |
| `/resetkey <player>` | Forgets the identity key of a player |

### The world and its rules

| Order | What it does |
|---|---|
| `/announce <message>` | Shows a message to everybody |
| `/weather <weather> [seconds: 0..600]` | Changes the weather. With cycle it changes by itself |
| `/time <hour: 0..23> [minute: 0..59]` | Changes the time of day |
| `/mode <freeroam\|roleplay\|deathmatch\|race>` | Changes the game mode |
| `/preset <freeroam\|rp-starter\|sandbox>` | Applies a set of world rules |
| `/ff <on\|off>` | Damage between players |
| `/pvp [on\|opt-in\|teams\|off]` | Who may hurt whom. Without a value it shows the state |
| `/keepcars [on\|off]`<br>`/keepcars <minutes: 0..43200>` | How many minutes a car stays where its player left it, also when the server closes and opens. With off, they go a moment after nobody is near. Without a value it shows the state |
| `/carsteal [on\|off]` | Holding the key to get in beside the car of another player pulls them out and takes it. Without PvP nobody can. Without a value it shows the state |
| `/traffic <0..1.5\|off\|low\|normal>` | Amount of cars on the road |
| `/peds <0..1.5\|off\|low\|normal>` | Amount of people on the street |
| `/cops <on\|off>` | Police patrols of the game |
| `/sharedtraffic <on\|off>` | Everybody sees the same traffic |
| `/livemenus [on\|off]` | Opening the menu of the game does not stop the world, and nothing slows it down. Without a value it shows the state |
| `/voice <on\|off>` | Voice chat of the server |

### Resources

| Order | What it does |
|---|---|
| `/resource [reload]`<br>`/resource start <resource>`<br>`/resource restart <resource>`<br>`/resource stop <resource>`<br>`/resource test <resource>`<br>`/resource usage`<br>`/resource new <empty\|page\|phone> <name> [js]` | Reloads, starts or stops resources |
| `/bazaar [find] [text]`<br>`/bazaar info <resource of the bazaar>`<br>`/bazaar install <resource of the bazaar>`<br>`/bazaar update <resource of the bazaar>`<br>`/bazaar remove <resource of the bazaar>`<br>`/bazaar trust` | Reviewed resources of the hub: they are installed here and the players receive them when they join |
| `/model [list]`<br>`/model add <file.glb>`<br>`/model remove <model>` | Turns a scene of Blender into a model that scripts and maps can use |
| `/base [on\|off]`<br>`/base <resource> <on\|off\|copy>` | The resources that come with the server, as the database or the chat. With 'off' it runs without them |
| `/import <folder>` | Reads the folder of a FiveM or VI-MP server and says what would work here. It runs nothing |
| `/clientscripts [on\|off]` | Runs the resources in the new engine, also in the game of each player. Without a value it shows the state |
| `/js [on\|off]` | Lets the resources have scripts in JavaScript, here and in the players |
| `/nui [on\|window\|off]` | Pages of the resources (NUI) in the game of each player. Without a value it shows the state |
| `/web [on\|off]`<br>`/web allow <place, such as nas.lan:8080>`<br>`/web forget <place, such as nas.lan:8080>` | Resources that use the web: they ask other sites and answer at the address of the server |
| `/db [on\|off]`<br>`/db import <file.sql>`<br>`/db tables [on\|off]` | The database of the resources: which one it is and how many queries it had |
| `/frameworks [on\|off]` | Gives ESX and QBCore the permissions that they need when they start |
| `/natives [all\|checked]`<br>`/natives <on\|off> <function>` | Functions of the game that the resources can call. With 'off' and a name it closes one, for example if it hangs the game. 'off fivem' closes the ones that act like FiveM |
| `/dialect [fivem\|gta6\|auto]`<br>`/dialect <resource> <fivem\|gta6\|auto>` | Units in which the resources speak. Without a value it shows the one of each resource |
| `/test_ace <player> <permission, such as command.kick>` | Says whether a player may do something in the resources, and the rule that decides it |
| `/set <setting> [value]` | Reads or changes a setting of the resources until the server closes |
| `/setr <setting> [value]` | Like /set, and the players know it too: for the resources that read it in the game |
| `/kvp <resource> <key or key=value>` | Reads or stores a value of a resource |
| `/statebag <state> <key or key=value>` | Reads or stores a shared state |

### What the games tell each other

| Order | What it does |
|---|---|
| `/fullsync [on\|off]`<br>`/fullsync <part> <on\|off>` | Everyone sees the same jumps, fights, police, explosions and vehicle state. Without a value it shows the state |
| `/entities [off\|vehicles\|traffic\|all]` | Which entities the server keeps. Without a value it shows the state |
| `/synchz [low\|normal\|high\|max]`<br>`/synchz <foot\|cars\|traffic> <times per second: 5..60>` | How many times per second each game tells how it goes. More is smoother and uses more network; it never goes over the FPS of each player. Without a value it shows the state |
| `/trafficlimit [cars: 16..110]` | How many cars of the traffic each game shares, from 16 to 110. Fewer cost less FPS. Without a value it shows the state |
| `/netbatch [on\|off]` | Groups the movements by turns, near ones first. Without a value it shows the state |
| `/netsave [on\|off]` | Sends the movements in a third of the bytes, and as much as the line of each player takes. Without a value it shows the state |
| `/cipher [chacha\|aes]` | Encryption of the game data. Without a value it shows the state |
| `/netstats` | State of the network protocol |
| `/areahost` | Who takes care of each area |
| `/worldlog [on\|off]` | Writes what appears, changes hands and goes away in logs/world-*.jsonl. Without a value it shows the state and the file |
| `/oldlaunchers [on\|off]` | Lets in the launchers that sign the join in the way of before. With off, whoever has one is asked to update it. Without a value it shows the state |
| `/names [on\|off]`<br>`/names block <word>`<br>`/names allow <word>` | Nobody has the name of somebody who is inside: the second one gets a number behind. Without a value it shows the state |
| `/anticheat [off\|record]`<br>`/anticheat <speed\|teleport\|cadence\|damage> <off\|kick\|ban> [time: 30m, 2h, 7d]` | Anti-cheat. Without a value it shows the state and the last records. With a rule, what is done with whoever breaks it three times in ten minutes: from the start, nothing |
| `/bot <type> [vehicle model]`<br>`/bot double [meters: 1..20]`<br>`/bot squad`<br>`/bot record <name of the recording> [player]`<br>`/bot save`<br>`/bot play <name of the recording> [once]`<br>`/bot routes`<br>`/bot forget <name of the recording>`<br>`/bot clear` | Adds a test bot next to the player |
| `/ports [on\|off]`<br>`/ports check` | Opens the ports in the router, and says whether people can enter from the Internet |
| `/invite [on\|off]` | The code with which your friends enter, without the address and without opening ports. Without a value it shows it and says whether it works |
| `/oneport [on\|off]` | Joining and downloading by the port of the game too, encrypted, so that no other one has to be open. Without a value it shows the state |
| `/downloads [on\|off]`<br>`/downloads <Mbps in all: 1..10000> [Mbps each: 1..10000]` | How fast the players download the resources, in megabits each second: in all, and each one. While people play it is less. Without a value it shows the state |
| `/netcut [seconds: 1..120]` | Simulates that the network goes down for some seconds |

### The server itself

| Order | What it does |
|---|---|
| `/help [command]` | Lists the commands, or explains one |
| `/webhooks` | State of the messages to Discord |
| `/staffshift [player] [role] [minutes: 1..1440]`<br>`/staffshift end <player>` | Staff shifts. Without a player it counts them |
| `/approve <request> [note or reject]` | Resolves a pending request |
| `/clear` | Empties this console |
| `/restart [seconds: 0..86400]`<br>`/restart now`<br>`/restart cancel`<br>`/restart every <minutes: 0..1440>` | Restarts the server and warns the players, who go back in by themselves. Without a value it says when the next one is |
| `/stop` | Stops the server |

## The settings

They are in `server-config.json`, beside the server. Nearly all of them are in the panel or have an order, and it is better to change them there. To change the file, close the server first: when it is open it writes it again.

A name with a letter wrong does nothing. The server says so when it starts, with the one that you probably meant. `--check-config` looks at the file without starting anything.

### What is seen from outside

| Setting | Usual value | What it is |
|---|---|---|
| `ServerName` | `"My Scarlett Server"` | Name of the server. |
| `Description` | `"Dedicated server hosted with Scarlett Server."` | What it is about, in the list of servers. |
| `Motd` | `"Welcome! Enjoy the server."` | Greeting for who joins. |
| `Region` | `"EU"` | Where it is, for who chooses a server. |
| `Tags` | `"scarlett,freeroam,coop"` | Words to find it, separated by commas. |
| `BannerUrl` | `""` | Address of an image for its page. |
| `DiscordUrl` | `""` | Link to your Discord. |
| `WebsiteUrl` | `""` | Link to your website. |
| `Visibility` | `"private"` | `public`: in the list of servers. `private`: only with its address. |
| `Language` | `"auto"` | Language of the server and of its console: `auto`, `en`, `es`, `pt`, or the code of another pack in `locales`. |

### Who can join

| Setting | Usual value | What it is |
|---|---|---|
| `MaxPlayers` | `32` | Places: 1 or more. |
| `EnableQueue` | `true` | With the server full, who arrives waits for a place. Without it, they are told that it is full. |
| `EnableWhitelist` | `false` | Only the ones of the list join. The others can ask for it in the launcher. |
| `RateLimitPerMinute` | `15` | Times that one address can try to join each minute. 0 for no limit. |
| `RulesText` | `""` | The rules of the server. |
| `RequireRulesAcceptance` | `false` | Nobody joins without accepting the rules. |
| `EnforceRequiredMods` | `false` | Nobody joins without the mods of `RequiredMods`. |
| `RequiredMods` | `[]` | The mods, as the Mods page writes them. |
| `UseGlobalBanlist` | `false` | Also leaves out who is in the shared list of the hub. |
| `RequireHubVerifiedIdentity` | `false` | Only who has an identity signed by the hub. It needs `HubPublicKeyHex`. |
| `HubPublicKeyHex` | `""` | Key of the hub that signs them. |
| `AllowLegacyTextProtocol` | `false` | Old clients, without encryption and without proving who they are. Only for private tests. |
| `AllowOldLaunchers` | `true` | Lets in the launchers that sign the join in the way of before. See `/oldlaunchers`. |
| `UniqueNames` | `true` | Two people inside never have the same name. See `/names`. |
| `BlockedNameWords` | `[]` | Words that no name may have. See `/names`. |

### The world

| Setting | Usual value | What it is |
|---|---|---|
| `GameMode` | `"freeroam"` | `freeroam`, `roleplay`, `deathmatch` or `race`. See `/mode`. |
| `Weather` | `"cycle"` | `cycle`, which changes by itself every 5 to 20 minutes, or one that stays: `clear`, `clouds`, `rain`, `thunder`, `fog`, `sunset`, `sunny`, `overcast`, `drizzle` or `hurricane`. The names of GTA V are good too. See `/weather`. |
| `GameHour` | `12` | Hour of the game when the server starts, from 0 to 23. See `/time`. |
| `GameMinute` | `0` | Its minute, from 0 to 59. |
| `TimeScale` | `12` | Minutes of the game in each real minute, from 0 to 60. With 1 a day takes 24 hours, with 12 two hours, with 30 it takes 48 minutes, and with 0 the time stops. |
| `FriendlyFire` | `true` | Damage between players. See `/ff`. |
| `Pvp` | `"on"` | Who may hurt whom: `on`, `opt-in`, `teams` or `off`. See `/pvp`. |
| `KeepCarsMinutes` | `1440` | Minutes that a car stays where its player left it, also with the server closed, from 0 to 43200. 0 turns it off. See `/keepcars`. |
| `CarTheft` | `true` | Taking the car of another player. See `/carsteal`. |
| `TrafficDensity` | `1` | Amount of cars, from 0 to 1.5. See `/traffic`. |
| `PedDensity` | `1` | Amount of people, from 0 to 1.5. See `/peds`. |
| `RandomCopsEnabled` | `true` | Police patrols of the game. See `/cops`. |
| `LiveMenus` | `true` | The menus of the game do not stop the world. See `/livemenus`. |
| `VoiceEnabled` | `true` | Voice chat. See `/voice`. |
| `VoiceProximityMeters` | `35` | How far a voice is heard, from 10 to 120 meters. |
| `RequireInitialCharacterCreator` | `true` | Who joins for the first time makes their character. See `/creator`. |
| `CreatorSpawnX` | `-822` | Place of the character creator. |
| `CreatorSpawnY` | `-676` | The same. |
| `CreatorSpawnZ` | `82.26` | The same. |
| `CreatorSpawnHeading` | `3.14159` | Where they look, in radians. |
| `WorldSpawnX` | `1124.5` | Point where the players appear, and where `/bring` takes them. |
| `WorldSpawnY` | `-1480.2` | The same. |
| `WorldSpawnZ` | `4.2` | The same. |
| `WorldSpawnHeading` | `0` | Where they look, in radians. |

### What the games tell each other

| Setting | Usual value | What it is |
|---|---|---|
| `FullSync` | `true` | The whole synchronization. See `/fullsync`. |
| `FullSyncWithout` | `""` | Its parts that are off, separated by commas. |
| `EntityAuthority` | `"all"` | What the server keeps account of: `off`, `vehicles`, `traffic` or `all`. See `/entities`. |
| `SharedAmbientSync` | `true` | Everybody sees the same traffic. See `/sharedtraffic`. |
| `ScopeRadiusMeters` | `350` | How far the players see each other, from 50 to 5000 meters. 0 for no limit. |
| `SyncHzFoot` | `40` | Times per second of who goes on foot, from 5 to 60. 0 for the usual ones. See `/synchz`. |
| `SyncHzCars` | `20` | The same for the cars, from 5 to 60. |
| `SyncHzTraffic` | `10` | The same for the traffic, from 5 to 30. |
| `TrafficLimit` | `90` | The most cars of the traffic that each game shares, from 16 to 110. With players together, each game shares only the ones that the others can show, about 76 in all. See `/trafficlimit`. |
| `NetBatching` | `true` | Movements that leave together. See `/netbatch`. |
| `NetSaving` | `true` | Movements in fewer bytes, and as many as the line of each player takes. See `/netsave`. |
| `Cipher` | `"chacha"` | `chacha` or `aes`. See `/cipher`. |
| `WorldLog` | `true` | The log of what appears and goes away. See `/worldlog`. |
| `AntiCheat` | `"record"` | `record` writes down what looks suspicious; `off` looks at nothing. See `/anticheat`. |
| `AntiCheatPenalties` | `""` | What is done the third time in ten minutes, such as `teleport=kick,speed=ban:1d`. Empty, nothing. It is not for whoever may kick others. |

### Resources

| Setting | Usual value | What it is |
|---|---|---|
| `ClientScripts` | `true` | The resources, also in the game of each player. See `/clientscripts`. |
| `BaseResources` | `""` | The ones that come with the server: empty for all, `off` for none, or the ones that are off, as `-chat,-pvp`. See `/base`. |
| `CopiedResources` | `""` | The ones that you copied with `/base` to change them. The server writes it. |
| `StoppedResources` | `""` | The ones that you stopped, that stay so. See `/resource`. |
| `JavaScript` | `true` | Scripts in JavaScript. See `/js`. |
| `Nui` | `"on"` | Pages of the resources: `on`, `window` or `off`. See `/nui`. |
| `ResourceWeb` | `true` | The resources use the web. See `/web`. |
| `WebAllow` | `""` | Places of your own network that they may ask, separated by commas. See `/web allow` and [Asking the web](RESOURCES.md#asking-the-web). |
| `Database` | `true` | The database of the resources. See `/db`. |
| `DatabaseTables` | `true` | Makes alone the tables that they bring. See `/db tables`. |
| `Frameworks` | `true` | Permissions of ESX and QBCore when they start. See `/frameworks`. |
| `Natives` | `"all"` | Functions of the game for the resources: `all` or `checked`. See `/natives`. |
| `NativesOff` | `""` | The ones that are closed by their name, separated by commas. |
| `Dialects` | `""` | Units of each resource, as `*=fivem,police=gta6`. See `/dialect`. |

### Messages, backups and updates

| Setting | Usual value | What it is |
|---|---|---|
| `AutoAnnounceEnabled` | `false` | Shows the messages of `AutoAnnounceMessages` by turns. |
| `AutoAnnounceIntervalMinutes` | `15` | Each how many minutes, from 1 to 240. |
| `AutoAnnounceMessages` | `[]` | The messages. |
| `ScheduledRestartMinutes` | `0` | The server restarts each so many minutes, from when it opens or from when you change it. The players hear it 10 minutes before, and again at 5 minutes, 1 minute, 30 and 10 seconds. 0 to never do it. See `/restart`. |
| `DiscordWebhookUrl` | `""` | Where the messages to Discord go. It is a secret. See `/webhooks`. |
| `WebhookOnJoin` | `true` | Tells who joins. |
| `WebhookOnModeration` | `true` | Tells who is kicked or banned. |
| `AutoBackupEnabled` | `true` | Backups by themselves. See [Backups](#backups). |
| `AutoBackupIntervalMinutes` | `60` | Each how many minutes, from 5 to 1440. |
| `BackupRetentionCount` | `14` | How many are kept: 1 or more. |
| `AutoCheckUpdates` | `true` | Says when there is a new version. It installs nothing by itself. |

### Network and keys

| Setting | Usual value | What it is |
|---|---|---|
| `PublicHost` | `""` | Address that is given to the players. Empty, the one that each one wrote to arrive. |
| `InfoPort` | `27020` | TCP port of the web of the server, from 1 to 65535. |
| `RelayPort` | `27019` | UDP port of the game, from 1 to 65535. |
| `OpenPorts` | `true` | Asks the router to let those two ports in (UPnP), and takes it back when the server closes. See `/ports`. |
| `OnePort` | `true` | Joining and downloading by the UDP port too, encrypted: the TCP one may be closed. See `/oneport`. |
| `InviteCode` | `true` | Entering with a code, without the address and without opening ports. See [Your friends enter with a code](#your-friends-enter-with-a-code). |
| `StunServers` | `"stun.cloudflare.com:3478, stun.l.google.com:19302"` | Who tells the server its own address in the Internet, for the code. |
| `DownloadTotalMbps` | `200` | Megabits each second for the downloads of all the players together, from 0 to 10000. `0` is no limit. See `/downloads`. |
| `DownloadClientMbps` | `80` | The same for each player, from 0 to 10000. `0` is no limit. |
| `DownloadPlayingPercent` | `25` | How much of both is left while somebody plays, from 5 to 100. The downloads and the game share the line. |
| `TransportMode` | `"native-udp"` | `native-udp`, the one of Scarlett, or `external-relay`, another program. |
| `RelayExePath` | `""` | That program. |
| `EnableLanDiscovery` | `true` | The launchers of the same network find it alone. |
| `LanDiscoveryPort` | `27029` | UDP port for that, from 1 to 65535. |
| `EnableMasterDirectory` | `true` | This server also keeps a list of servers, for who wants one of their own. |
| `MasterServerUrl` | `""` | The hub. Empty for the one of Scarlett. |
| `AdminApiKey` | `""` | Key of `/admin` and of `/api/admin`. Empty, they are closed. It is a secret. |
| `RconEnabled` | `false` | Remote console (RCON). |
| `RconBindAddress` | `"127.0.0.1"` | Address where it listens. As it comes, only from the same PC. |
| `RconPort` | `27021` | Its TCP port, from 1024 to 65535. |
| `RconPassword` | `""` | Its password. It is a secret. |

### What the server writes by itself

| Setting | Usual value | What it is |
|---|---|---|
| `ServerId` | made alone | Who it is for the hub and the launchers. |
| `RoomCode` | made alone | Code of the room. |
| `PasswordSalt` | `""` | The password to join, that is put in the panel. It is not kept: only what is needed to check it. |
| `PasswordHash` | `""` | The same. |
| `DefaultsVersion` | `0` | Which usual values this file already has. |
| `ModeChosen` | `false` | You already chose between free and roleplay. |
| `UiEssentialsMode` | `false` | The panel shows only the essentials. |
| `OnboardingTourCompleted` | `false` | You already saw the tour of the panel. |
| `OnboardingTourVersion` | `0` | Which one. |

## Your friends enter with a code

The server has a code such as `K2YB-RHVP-ECR9`, and `/invite` shows it. Your friends write it where the launcher asks for the address, and enter. You do not have to open ports nor give your address, and it works with private servers too.

- It is always the same one, because it comes from the key of the server. If another server answered in its place, the launcher would notice.
- It is not a password. Whoever has it can call at the door: to choose who enters, use the password or the whitelist.
- The first time both launchers ask the hub of Scarlett, which tells each one where the other one is. What you play does not go by it.
- With IPv6, whoever shares their address with other customers of their provider also enters, if both of you have it. There is nothing to choose: it is tried together with the rest. Writing the address works too, in brackets: `[2001:db8::5]:27020`.
- Some routers, above all in offices and with mobile data, do not let this work. `/invite` says so if it is yours. Then open the UDP port, 27019 if you have not changed it: no other one is needed.

The launcher of each player has to stay open while they play in a server that they entered like this.

## Without a window

`ScarlettServer.Headless` is the same server without the panel, for Windows and Linux. What is written here wins over the file, and the option wins over the variable. The variable `SCARLETT_VISIBILITY`, as `Visibility`, has no option.

`--analyze <folder>` reads the folder of a server of FiveM or VI-MP and says what would work, as `/import`.

| Option | Variable | What it does |
|---|---|---|
| `--config <file>` | `SCARLETT_CONFIG` | The file of settings. |
| `--profile <name>` | `SCARLETT_PROFILE` | A server with its own folder in `profiles`: several in the same PC. |
| `--mode <mode>` | `SCARLETT_MODE` | Game mode, as `GameMode`. |
| `--preset <name>` | `SCARLETT_PRESET` | `freeroam`, `rp-starter` or `sandbox`. See `/preset`. |
| `--server-name <name>` | `SCARLETT_SERVER_NAME` | As `ServerName`. |
| `--public-host <host>` | `SCARLETT_PUBLIC_HOST` | As `PublicHost`. |
| `--http-port <port>` | `SCARLETT_HTTP_PORT` | As `InfoPort`. |
| `--udp-port <port>` | `SCARLETT_UDP_PORT` | As `RelayPort`. |
| `--admin-key <key>` | `SCARLETT_ADMIN_KEY` | As `AdminApiKey`. |
| `--rcon-port <port>` | `SCARLETT_RCON_PORT` | As `RconPort`. |
| `--rcon-password <password>` | `SCARLETT_RCON_PASSWORD` | As `RconPassword`. |
| `--with-bot` |  | Starts with a test bot. |
| `--check-config [file]` |  | Says what is wrong in the settings, and answers 0 or 1. It starts nothing and writes nothing. |
| `--validate-resources [folder]`, `--conflicts [folder]` |  | Goes over the resources, and answers 0 or 1. |
| `--check-update` |  | Says whether there is a new version. It installs nothing. |
| `--stress-test [players]` |  | Test of the network in memory. It does not measure what your PC can take. |
| `--mcp` |  | For an assistant like Claude: the console, the log, the tests and the guides, by the input and the output of the program. See [RESOURCES.md](RESOURCES.md#with-an-assistant). |
| `--version`, `--help` |  | The version, and this list. |
| `--start-server`, `--tour`, `--auto-update`, `--wait-pid` |  | The panel uses them with itself: start at once, show the tour, and update. |

`/restart` and `ScheduledRestartMinutes` close the server and open it again inside the same program. When something else opens the program each time that it ends, as systemd, Docker or the script that the panel makes, it is better to end it: with the variable `SCARLETT_SUPERVISED` at `1` it ends with code 75. The files of this repository already say it. `/stop` ends with 0.

From another program, or from a panel of your own, everything is asked by HTTP with the key: [ADMIN_API.md](ADMIN_API.md). Who runs servers for others has there `SCARLETT_HOSTED` and `SCARLETT_MAINTENANCE`.

In Linux it comes in two ways, for x64: an image of Docker, `ghcr.io/jalquezar/scarlett-server`, and a package with everything inside in each release. The steps are in [deploy/README.md](../deploy/README.md).

The log of each day is in `logs/server-<day>.log`. They are kept for 30 days, and never more than 256 MB of them: the oldest go first. What the administrators do is in `logs/audit.log`.

## The voice

Each player speaks with V and uses the radio with B, the keys of their launcher. With a gamepad, holding RB (R1) and down on the cross. With the resource `voice`, that comes with the server:

- F9 goes from a whisper to a normal voice and to a shout. A normal voice reaches `VoiceProximityMeters` metres, or the ones of `setr voice_range 20` in `server.cfg`. A whisper is a quarter and a shout the double.
- `/radio 25` changes the channel, from 1 to 899, and `/radio off` turns it off. Who is not in a channel does not receive what is said there. Everybody starts in 1; with `set voice_radio 0` in `server.cfg`, in none.
- `/volume ana 50` turns one person down, only for who writes it. It is remembered.
- `/mic` chooses the microphone and `/clean off` stops taking its noise away. `/pad` says which PlayStation or Switch gamepad is being read, and `/pad off` leaves it only for the game. `/wheel` does the same with a steering wheel: `/wheel off` turns it off and `/wheel force 30` changes how strong it pushes. These four work in any server.

Each player also decides how the names over the heads are: `/names off`, `/names 40` (metres) or `/names walls off`, which shows them through walls again. It stays from one day to the next.

A resource puts somebody in a channel with `SetPlayerRadio(player, channel[, { others that they hear }])`, also from 900 on, where nobody gets in with `/radio`. `scarlett-roleplay` does it with the police and the ambulances while they work. `SetPlayerCall(player, number)` joins the ones with the same number, and 0 hangs up: that is how the contacts of the phone call. `GetPlayerRadio` and `GetPlayerCall` say how each one is.

In a crowd each one hears the eight nearest voices; the radio and the calls go first. If you install `pma-voice` or another resource of voice, ours steps aside.

## Record what you do and see it from outside

To try a jump, a fight or a bend you need nobody else:

1. `/bot record salto` begins to record the first player. With more people, write whose: `/bot record salto Ana`.
2. Do what you want to see, on foot or in a car.
3. `/bot save` keeps it in `data/routes/salto.route`.
4. `/bot play salto` adds a bot that does it again in the same place, with your posture, your blows, your shots and your car, until you write `/bot clear`. With `once` it does it one time and leaves.

The blows of the bot hurt nobody. A recording lasts ten minutes at most, keeps neither your name nor what you write, and can be given to somebody else by copying the file. The characters of the street and the other players are not in it.

## Postal codes

They come turned on. Each piece of the city has a code of four digits, the same for everybody: "I am going to 5640". It is in small plates on the big map, more of them the nearer you come, and the one of where you are is in a corner of the screen.

- `/postal` says where you are, `/postal 5640` puts the way there and `/postal off` takes it away.
- `/postal hide` takes away the one of the corner, only for who writes it, and `/postal show` brings it back.
- In Roleplay mode, the calls to the police and to the other services say the code.
- **With your codes.** Put in `resources` a resource with a file of them: [how it is done](RESOURCES.md#postal-codes).
- **To turn it off.** `setr scarlett_postals off` turns off all of it at once, and `setr scarlett_plates off` only the plates of the map. `/base postals off` takes the resource away.

The server does not bring the codes: they come from where the game of your players has streets. Until the first one enters, `/postal` says that they are not known yet. After that they are kept.

## Backups

They are `.zip` files in the folder `backups`, with everything in `data`, the settings, `server.cfg`, and the folders `resources` and `server-mods`. A folder of these two that takes more than 256 MB stays out, and the console says so. The server makes one each hour, and the panel makes one when you ask.

- The databases are copied whole although the resources are writing, and the copy is checked. If one is damaged, the console says so with an ERROR and the old backups are not deleted.
- To restore one, press "Restore" in the Security page of the panel. It can be done with the server open, and before that it keeps how everything was. A database that is damaged inside the backup is not restored: the one of now stays.
- A MySQL database of your own is not in them: it has its own programs for that.
- `data/server_identity.key` is the key by which the launcher and the game of each player know your server. If you move the server to another PC or install it again, bring the folder `data` or restore a backup: without that file it is another server for them, and the launcher asks each player before joining. Do not give that file to anybody.

A list that cannot be read, as `bans.json`, is kept beside it with `.bad` at the end, and the console says it. To get it back, close the server, correct that file and give it its name again.

## Importing a file of SQL

`/db import install.sql` runs a file that is in the folder of the server, as the ones that many resources bring. It goes in whole or not at all: if something is wrong, the console says what and where, and the database stays as it was.

With a MySQL database of your own there is a limit that MySQL puts: what it changes in tables that were already there cannot be undone. The tables that the file made are removed, and the console says what is left.
