# La consola y los ajustes del servidor

Todo lo que se puede escribir en la consola, cada ajuste de `server-config.json` y cómo arrancar el servidor sin ventana. In English: [SERVER.md](SERVER.md). Em português: [SERVIDOR_PT.md](SERVIDOR_PT.md).

Para hacer recursos, mira [RECURSOS.md](RECURSOS.md). Para roleplay, [ROL.md](ROL.md).

## La consola

Se escriben en la consola del panel, en la del servidor sin ventana o por RCON. Tab las completa, y `/help ban` explica una con todas sus palabras. Lo que va entre `[ ]` se puede omitir, y `a|b` es una cosa o la otra.

Hacen efecto al momento. Las que cambian un ajuste además lo guardan para la próxima vez, salvo que digan otra cosa.

Las órdenes de los recursos se escriben en el mismo sitio, y también los permisos de FiveM: `add_ace group.mod command.kick allow`, `add_principal`, `remove_ace` y `remove_principal`. Para que duren, ponlos en `server.cfg`.

### Jugadores

| Orden | Qué hace |
|---|---|
| `/players` | Dice quién está jugando y dónde, con el número que piden las órdenes de los recursos |
| `/kick <jugador> [motivo]` | Expulsa a un jugador del servidor |
| `/ban <jugador> [tiempo: 30m, 2h, 7d] [motivo]` | Echa a un jugador, que no puede volver. Con un tiempo antes del motivo (30m, 2h, 7d) vuelve cuando pase |
| `/unban <ban>` | Deja volver a un jugador baneado: por el número del ban, el id del jugador o la dirección |
| `/bans` | Lista los bans con sus números |
| `/warn <jugador> [motivo]` | Envía un aviso a un jugador |
| `/mute <jugador>` | Silencia la voz de un jugador |
| `/unmute <jugador>` | Devuelve la voz a un jugador |
| `/tp <jugador> <x> <y> <z>` | Lleva a un jugador a unas coordenadas |
| `/bring <jugador>` | Lleva a un jugador al punto de aparición |
| `/god <jugador> [on\|off]` | A ese jugador nada le hace daño, hasta que escribas off |
| `/heal <jugador>` | Cura del todo a un jugador |
| `/nopolice <jugador> [on\|off]` | La policía del juego no busca a ese jugador, hasta que escribas off |
| `/wanted <jugador> <estrellas: 0..6>` | Pone estrellas de búsqueda a ese jugador, de 0 a 6 |
| `/fix <jugador>` | Repara el vehículo donde va un jugador |
| `/car <jugador> <modelo de vehículo>` | Da un vehículo a un jugador, con él dentro |
| `/give <jugador> <objeto> [cantidad: 1..9999]` | Da a un jugador un arma, munición, un botiquín o un chaleco |
| `/bucket <jugador> <número de mundo: 0..2147483647>` | Pasa a un jugador a un mundo aparte |
| `/creator <on\|off>`<br>`/creator <jugador>` | Abre el creador de personaje a un jugador, o lo hace obligatorio |
| `/resetkey <jugador>` | Olvida la clave de identidad de un jugador |

### El mundo y sus reglas

| Orden | Qué hace |
|---|---|
| `/announce <mensaje>` | Muestra un mensaje a todos |
| `/weather <clima> [segundos: 0..600]` | Cambia el clima. Con cycle cambia solo |
| `/time <hora: 0..23> [minuto: 0..59]` | Cambia la hora del juego |
| `/mode <freeroam\|roleplay\|deathmatch\|race>` | Cambia el modo de juego |
| `/preset <freeroam\|rp-starter\|sandbox>` | Aplica un conjunto de reglas del mundo |
| `/ff <on\|off>` | Daño entre jugadores |
| `/pvp [on\|opt-in\|teams\|off]` | Quién puede hacer daño a quién. Sin valor, muestra el estado |
| `/keepcars [on\|off]`<br>`/keepcars <minutos: 0..43200>` | Cuántos minutos se queda un coche donde lo dejó su jugador, también al cerrar y abrir el servidor. Con off, se van al momento de no haber nadie cerca. Sin valor, muestra el estado |
| `/carsteal [on\|off]` | Mantener la tecla de subir junto al coche de otro jugador lo saca y se lo quita. Sin PvP nadie puede. Sin valor, muestra el estado |
| `/traffic <0..1.5\|off\|low\|normal>` | Cantidad de coches en la calle |
| `/peds <0..1.5\|off\|low\|normal>` | Cantidad de peatones |
| `/cops <on\|off>` | Patrullas de policía del juego |
| `/sharedtraffic <on\|off>` | Todos ven el mismo tráfico |
| `/livemenus [on\|off]` | Abrir el menú del juego no detiene el mundo, y nada lo ralentiza. Sin valor, muestra el estado |
| `/voice <on\|off>` | Chat de voz del servidor |

### Recursos

| Orden | Qué hace |
|---|---|
| `/resource [reload]`<br>`/resource start <recurso>`<br>`/resource restart <recurso>`<br>`/resource stop <recurso>`<br>`/resource test <recurso>`<br>`/resource usage`<br>`/resource new <empty\|page\|phone> <nombre> [js]` | Recarga, inicia o detiene recursos |
| `/bazaar [find] [texto]`<br>`/bazaar info <recurso del bazar>`<br>`/bazaar install <recurso del bazar>`<br>`/bazaar update <recurso del bazar>`<br>`/bazaar remove <recurso del bazar>`<br>`/bazaar trust` | Recursos revisados del hub: se instalan aquí y los jugadores los reciben al entrar |
| `/model [list]`<br>`/model add <archivo.glb>`<br>`/model remove <modelo>` | Convierte una escena de Blender en un modelo que usan los scripts y los mapas |
| `/base [on\|off]`<br>`/base <recurso> <on\|off\|copy>` | Los recursos que vienen con el servidor, como la base de datos o el chat. Con 'off' funciona sin ellos |
| `/import <carpeta>` | Lee la carpeta de un servidor de FiveM o VI-MP y dice qué funcionaría aquí. No ejecuta nada |
| `/clientscripts [on\|off]` | Ejecuta los recursos en el motor nuevo, también en el juego de cada jugador. Sin valor, muestra el estado |
| `/js [on\|off]` | Permite scripts en JavaScript en los recursos, aquí y en los jugadores |
| `/nui [on\|window\|off]` | Páginas de los recursos (NUI) en el juego de cada jugador. Sin valor, muestra el estado |
| `/web [on\|off]`<br>`/web allow <sitio, como nas.lan:8080>`<br>`/web forget <sitio, como nas.lan:8080>` | Web de los recursos: preguntan a otros sitios y contestan en la dirección del servidor |
| `/db [on\|off]`<br>`/db import <archivo.sql>`<br>`/db tables [on\|off]` | La base de datos de los recursos: cuál es y cuántas consultas lleva |
| `/frameworks [on\|off]` | Da a ESX y QBCore los permisos que necesitan al arrancar |
| `/natives [all\|checked]`<br>`/natives <on\|off> <función>` | Funciones del juego que pueden usar los recursos. Con 'off' y un nombre cierra una, por ejemplo si cuelga el juego. 'off fivem' cierra las que imitan a FiveM |
| `/dialect [fivem\|gta6\|auto]`<br>`/dialect <recurso> <fivem\|gta6\|auto>` | Unidades en las que hablan los recursos. Sin valor, muestra la de cada uno |
| `/test_ace <jugador> <permiso, como command.kick>` | Dice si un jugador puede hacer algo en los recursos, y qué regla lo decide |
| `/set <ajuste> [valor]` | Lee o cambia un ajuste de los recursos hasta cerrar el servidor |
| `/setr <ajuste> [valor]` | Igual que /set, y además lo saben los jugadores: es el que usan los recursos que lo leen en el juego |
| `/kvp <recurso> <clave o clave=valor>` | Lee o guarda un valor de un recurso |
| `/statebag <estado> <clave o clave=valor>` | Lee o guarda un estado compartido |

### Lo que se cuentan los juegos

| Orden | Qué hace |
|---|---|
| `/fullsync [on\|off]`<br>`/fullsync <parte> <on\|off>` | Todos ven los mismos saltos, peleas, policía, explosiones y estado de los vehículos. Sin valor, muestra el estado |
| `/entities [off\|vehicles\|traffic\|all]` | Qué entidades registra el servidor. Sin valor, muestra el estado |
| `/synchz [low\|normal\|high\|max]`<br>`/synchz <foot\|cars\|traffic> <veces por segundo: 5..60>` | Cuántas veces por segundo cuenta cada juego cómo va. Más es más fluido y gasta más red; nunca pasa de los FPS de cada jugador. Sin valor, muestra el estado |
| `/trafficlimit [coches: 16..110]` | Cuántos coches del tráfico comparte cada juego, de 16 a 110. Con menos se gastan menos FPS. Sin valor, muestra el estado |
| `/netbatch [on\|off]` | Agrupa los movimientos por turnos, primero los cercanos. Sin valor, muestra el estado |
| `/netsave [on\|off]` | Envía los movimientos en un tercio de los bytes, y tanto como aguante la línea de cada jugador. Sin valor, muestra el estado |
| `/cipher [chacha\|aes]` | Cifrado de los datos del juego. Sin valor, muestra el estado |
| `/netstats` | Estado del protocolo de red |
| `/areahost` | Quién se ocupa de cada zona |
| `/worldlog [on\|off]` | Escribe lo que aparece, cambia de dueño y desaparece en logs/world-*.jsonl. Sin valor, muestra el estado y el archivo |
| `/oldlaunchers [on\|off]` | Deja entrar a los launchers que firman la entrada a la manera de antes. Con off, a quien tenga uno se le pide que lo actualice. Sin valor, muestra el estado |
| `/names [on\|off]`<br>`/names block <palabra>`<br>`/names allow <palabra>` | Nadie tiene el nombre de otro que está dentro: al segundo se le pone un número detrás. Sin valor, muestra el estado |
| `/anticheat [off\|record]`<br>`/anticheat <speed\|teleport\|cadence\|damage> <off\|kick\|ban> [tiempo: 30m, 2h, 7d]` | Antitrampas. Sin valor, muestra el estado y lo último que anotó. Con una regla, qué se hace con quien la incumple tres veces en diez minutos: de fábrica, nada |
| `/bot <tipo> [modelo de vehículo]`<br>`/bot double [metros: 1..20]`<br>`/bot squad`<br>`/bot record <nombre de la grabación> [jugador]`<br>`/bot save`<br>`/bot play <nombre de la grabación> [once]`<br>`/bot routes`<br>`/bot forget <nombre de la grabación>`<br>`/bot clear` | Añade un bot de prueba junto al jugador |
| `/ports [on\|off]`<br>`/ports check` | Abre los puertos en el router y dice si se puede entrar desde Internet |
| `/invite [on\|off]` | El código con el que entran tus amigos, sin dirección y sin abrir puertos. Sin valor lo enseña y dice si funciona |
| `/oneport [on\|off]` | Entrar y descargar también por el puerto de la partida, cifrado, para que no haga falta abrir otro. Sin valor enseña el estado |
| `/downloads [on\|off]`<br>`/downloads <Mbps entre todos: 1..10000> [Mbps cada uno: 1..10000]` | A qué velocidad descargan los jugadores los recursos, en megabits por segundo: entre todos, y cada uno. Con gente jugando es menos. Sin valor enseña el estado |
| `/netcut [segundos: 1..120]` | Simula un corte de red durante unos segundos |

### El propio servidor

| Orden | Qué hace |
|---|---|
| `/help [comando]` | Lista los comandos o explica uno |
| `/webhooks` | Estado de los avisos a Discord |
| `/staffshift [jugador] [rol] [minutos: 1..1440]`<br>`/staffshift end <jugador>` | Turnos del equipo. Sin jugador, los cuenta |
| `/approve <solicitud> [nota o reject]` | Resuelve una solicitud pendiente |
| `/clear` | Vacía esta consola |
| `/restart [segundos: 0..86400]`<br>`/restart now`<br>`/restart cancel`<br>`/restart every <minutos: 0..1440>` | Reinicia el servidor y avisa a los jugadores, que vuelven a entrar solos. Sin valor, dice cuándo es el próximo |
| `/stop` | Detiene el servidor |

## Los ajustes

Están en `server-config.json`, junto al servidor. Casi todos están en el panel o tienen una orden, y es mejor cambiarlos ahí. Para cambiar el archivo, cierra antes el servidor: mientras está abierto lo vuelve a escribir.

Un nombre con una letra mal no hace nada. El servidor lo dice al arrancar, con el que seguramente querías poner. `--check-config` mira el archivo sin arrancar nada.

### Lo que se ve desde fuera

| Ajuste | De fábrica | Qué es |
|---|---|---|
| `ServerName` | `"My Scarlett Server"` | Nombre del servidor. |
| `Description` | `"Dedicated server hosted with Scarlett Server."` | De qué va, en la lista de servidores. |
| `Motd` | `"Welcome! Enjoy the server."` | Saludo para quien entra. |
| `Region` | `"EU"` | Dónde está, para quien elige servidor. |
| `Tags` | `"scarlett,freeroam,coop"` | Palabras para encontrarlo, separadas por comas. |
| `BannerUrl` | `""` | Dirección de una imagen para su ficha. |
| `DiscordUrl` | `""` | Enlace a tu Discord. |
| `WebsiteUrl` | `""` | Enlace a tu web. |
| `Visibility` | `"private"` | `public`: sale en la lista de servidores. `private`: solo con su dirección. |
| `Language` | `"auto"` | Idioma del servidor y de su consola: `auto`, `en`, `es`, `pt`, o el código de otro paquete de `locales`. |

### Quién puede entrar

| Ajuste | De fábrica | Qué es |
|---|---|---|
| `MaxPlayers` | `32` | Plazas: 1 o más. |
| `EnableQueue` | `true` | Con el servidor lleno, quien llega espera sitio. Sin esto, se le dice que está lleno. |
| `EnableWhitelist` | `false` | Solo entran los de la lista. Los demás pueden pedirlo en el launcher. |
| `RateLimitPerMinute` | `15` | Veces que una dirección puede intentar entrar cada minuto. 0 para no limitar. |
| `RulesText` | `""` | Las normas del servidor. |
| `RequireRulesAcceptance` | `false` | Nadie entra sin aceptar las normas. |
| `EnforceRequiredMods` | `false` | Nadie entra sin los mods de `RequiredMods`. |
| `RequiredMods` | `[]` | Los mods, tal como los escribe la página Mods. |
| `UseGlobalBanlist` | `false` | Deja fuera también a quien está en la lista compartida del hub. |
| `RequireHubVerifiedIdentity` | `false` | Solo quien tiene una identidad firmada por el hub. Necesita `HubPublicKeyHex`. |
| `HubPublicKeyHex` | `""` | Clave del hub que las firma. |
| `AllowLegacyTextProtocol` | `false` | Clientes antiguos, sin cifrar y sin demostrar quiénes son. Solo para pruebas privadas. |
| `AllowOldLaunchers` | `true` | Deja entrar a los launchers que firman la entrada a la manera de antes. Ver `/oldlaunchers`. |
| `UniqueNames` | `true` | Dos personas que están dentro nunca tienen el mismo nombre. Ver `/names`. |
| `BlockedNameWords` | `[]` | Palabras que ningún nombre puede llevar. Ver `/names`. |

### El mundo

| Ajuste | De fábrica | Qué es |
|---|---|---|
| `GameMode` | `"freeroam"` | `freeroam`, `roleplay`, `deathmatch` o `race`. Ver `/mode`. |
| `Weather` | `"cycle"` | `cycle`, que cambia solo cada 5 a 20 minutos, o uno que se queda: `clear`, `clouds`, `rain`, `thunder`, `fog`, `sunset`, `sunny`, `overcast`, `drizzle` o `hurricane`. También valen los nombres de GTA V. Ver `/weather`. |
| `GameHour` | `12` | Hora del juego al arrancar el servidor, de 0 a 23. Ver `/time`. |
| `GameMinute` | `0` | Su minuto, de 0 a 59. |
| `TimeScale` | `12` | Minutos del juego en cada minuto real, de 0 a 60. Con 1 un día dura 24 horas, con 12 dos horas, con 30 dura 48 minutos, y con 0 la hora no pasa. |
| `FriendlyFire` | `true` | Daño entre jugadores. Ver `/ff`. |
| `Pvp` | `"on"` | Quién puede hacer daño a quién: `on`, `opt-in`, `teams` u `off`. Ver `/pvp`. |
| `KeepCarsMinutes` | `1440` | Minutos que se queda un coche donde lo dejó su jugador, también con el servidor cerrado, de 0 a 43200. 0 lo apaga. Ver `/keepcars`. |
| `CarTheft` | `true` | Quitarle el coche a otro jugador. Ver `/carsteal`. |
| `TrafficDensity` | `1` | Cantidad de coches, de 0 a 1.5. Ver `/traffic`. |
| `PedDensity` | `1` | Cantidad de peatones, de 0 a 1.5. Ver `/peds`. |
| `RandomCopsEnabled` | `true` | Patrullas de policía del juego. Ver `/cops`. |
| `LiveMenus` | `true` | Los menús del juego no detienen el mundo. Ver `/livemenus`. |
| `VoiceEnabled` | `true` | Chat de voz. Ver `/voice`. |
| `VoiceProximityMeters` | `35` | Hasta dónde se oye una voz, de 10 a 120 metros. |
| `RequireInitialCharacterCreator` | `true` | Quien entra por primera vez crea su personaje. Ver `/creator`. |
| `CreatorSpawnX` | `-822` | Sitio del creador de personaje. |
| `CreatorSpawnY` | `-676` | Lo mismo. |
| `CreatorSpawnZ` | `82.26` | Lo mismo. |
| `CreatorSpawnHeading` | `3.14159` | Hacia dónde mira, en radianes. |
| `WorldSpawnX` | `1124.5` | Punto donde aparecen los jugadores, y adonde los lleva `/bring`. |
| `WorldSpawnY` | `-1480.2` | Lo mismo. |
| `WorldSpawnZ` | `4.2` | Lo mismo. |
| `WorldSpawnHeading` | `0` | Hacia dónde miran, en radianes. |

### Lo que se cuentan los juegos

| Ajuste | De fábrica | Qué es |
|---|---|---|
| `FullSync` | `true` | La sincronización completa. Ver `/fullsync`. |
| `FullSyncWithout` | `""` | Las partes que están apagadas, separadas por comas. |
| `EntityAuthority` | `"all"` | De qué lleva la cuenta el servidor: `off`, `vehicles`, `traffic` o `all`. Ver `/entities`. |
| `SharedAmbientSync` | `true` | Todos ven el mismo tráfico. Ver `/sharedtraffic`. |
| `ScopeRadiusMeters` | `350` | Hasta dónde se ven los jugadores, de 50 a 5000 metros. 0 para no limitar. |
| `SyncHzFoot` | `40` | Veces por segundo de quien va a pie, de 5 a 60. 0 para las normales. Ver `/synchz`. |
| `SyncHzCars` | `20` | Lo mismo para los coches, de 5 a 60. |
| `SyncHzTraffic` | `10` | Lo mismo para el tráfico, de 5 a 30. |
| `TrafficLimit` | `90` | Máximo de coches del tráfico que comparte cada juego, de 16 a 110. Con jugadores juntos, cada juego comparte solo los que los demás pueden mostrar, unos 76 en total. Ver `/trafficlimit`. |
| `NetBatching` | `true` | Movimientos que salen juntos. Ver `/netbatch`. |
| `NetSaving` | `true` | Movimientos en menos bytes, y tantos como aguante la línea de cada jugador. Ver `/netsave`. |
| `Cipher` | `"chacha"` | `chacha` o `aes`. Ver `/cipher`. |
| `WorldLog` | `true` | El registro de lo que aparece y desaparece. Ver `/worldlog`. |
| `AntiCheat` | `"record"` | `record` anota lo sospechoso; `off` no mira nada. Ver `/anticheat`. |
| `AntiCheatPenalties` | `""` | Qué se hace a la tercera en diez minutos, como `teleport=kick,speed=ban:1d`. Vacío, nada. No se aplica a quien puede expulsar. |

### Recursos

| Ajuste | De fábrica | Qué es |
|---|---|---|
| `ClientScripts` | `true` | Los recursos, también en el juego de cada jugador. Ver `/clientscripts`. |
| `BaseResources` | `""` | Los que vienen con el servidor: vacío para todos, `off` para ninguno, o los que están apagados, como `-chat,-pvp`. Ver `/base`. |
| `CopiedResources` | `""` | Los que copiaste con `/base` para cambiarlos. Lo escribe el servidor. |
| `StoppedResources` | `""` | Los que paraste, que siguen parados. Ver `/resource`. |
| `JavaScript` | `true` | Scripts en JavaScript. Ver `/js`. |
| `Nui` | `"on"` | Páginas de los recursos: `on`, `window` u `off`. Ver `/nui`. |
| `ResourceWeb` | `true` | Los recursos usan la web. Ver `/web`. |
| `WebAllow` | `""` | Sitios de tu propia red a los que pueden preguntar, separados por comas. Ver `/web allow` y [Preguntar a la web](RECURSOS.md#preguntar-a-la-web). |
| `Database` | `true` | La base de datos de los recursos. Ver `/db`. |
| `DatabaseTables` | `true` | Crea solo las tablas que traen. Ver `/db tables`. |
| `Frameworks` | `true` | Permisos de ESX y QBCore al arrancar. Ver `/frameworks`. |
| `Natives` | `"all"` | Funciones del juego para los recursos: `all` o `checked`. Ver `/natives`. |
| `NativesOff` | `""` | Las que están cerradas por su nombre, separadas por comas. |
| `Dialects` | `""` | Unidades de cada recurso, como `*=fivem,police=gta6`. Ver `/dialect`. |

### Avisos, copias y actualizaciones

| Ajuste | De fábrica | Qué es |
|---|---|---|
| `AutoAnnounceEnabled` | `false` | Muestra por turnos los mensajes de `AutoAnnounceMessages`. |
| `AutoAnnounceIntervalMinutes` | `15` | Cada cuántos minutos, de 1 a 240. |
| `AutoAnnounceMessages` | `[]` | Los mensajes. |
| `ScheduledRestartMinutes` | `0` | El servidor se reinicia cada tantos minutos, desde que se abre o desde que lo cambias. Los jugadores se enteran 10 minutos antes, y otra vez a los 5 minutos, 1 minuto, 30 y 10 segundos. 0 para no hacerlo nunca. Ver `/restart`. |
| `DiscordWebhookUrl` | `""` | Adónde van los avisos a Discord. Es un secreto. Ver `/webhooks`. |
| `WebhookOnJoin` | `true` | Avisa de quién entra. |
| `WebhookOnModeration` | `true` | Avisa de las expulsiones y los bans. |
| `AutoBackupEnabled` | `true` | Copias automáticas. Ver [Copias de seguridad](#copias-de-seguridad). |
| `AutoBackupIntervalMinutes` | `60` | Cada cuántos minutos, de 5 a 1440. |
| `BackupRetentionCount` | `14` | Cuántas se guardan: 1 o más. |
| `AutoCheckUpdates` | `true` | Avisa cuando hay una versión nueva. No instala nada por su cuenta. |

### Red y claves

| Ajuste | De fábrica | Qué es |
|---|---|---|
| `PublicHost` | `""` | Dirección que se da a los jugadores. Vacía, la que cada uno escribió para llegar. |
| `InfoPort` | `27020` | Puerto TCP de la web del servidor, de 1 a 65535. |
| `RelayPort` | `27019` | Puerto UDP del juego, de 1 a 65535. |
| `OpenPorts` | `true` | Pide al router que deje pasar esos dos puertos (UPnP), y lo retira al cerrar el servidor. Ver `/ports`. |
| `OnePort` | `true` | Entrar y descargar también por el puerto UDP, cifrado: el TCP puede estar cerrado. Ver `/oneport`. |
| `InviteCode` | `true` | Entrar con un código, sin la dirección y sin abrir puertos. Ver [Tus amigos entran con un código](#tus-amigos-entran-con-un-código). |
| `StunServers` | `"stun.cloudflare.com:3478, stun.l.google.com:19302"` | Quién le dice al servidor su propia dirección en Internet, para el código. |
| `DownloadTotalMbps` | `200` | Megabits por segundo para las descargas de todos los jugadores juntos, de 0 a 10000. `0` es sin límite. Ver `/downloads`. |
| `DownloadClientMbps` | `80` | Lo mismo para cada jugador, de 0 a 10000. `0` es sin límite. |
| `DownloadPlayingPercent` | `25` | Cuánto queda de los dos mientras alguien juega, de 5 a 100. Las descargas y la partida comparten la línea. |
| `TransportMode` | `"native-udp"` | `native-udp`, el de Scarlett, o `external-relay`, otro programa. |
| `RelayExePath` | `""` | Ese programa. |
| `EnableLanDiscovery` | `true` | Los launchers de la misma red lo encuentran solos. |
| `LanDiscoveryPort` | `27029` | Puerto UDP para eso, de 1 a 65535. |
| `EnableMasterDirectory` | `true` | Este servidor lleva además una lista de servidores, para quien quiera una propia. |
| `MasterServerUrl` | `""` | El hub. Vacío para el de Scarlett. |
| `AdminApiKey` | `""` | Clave de `/admin` y de `/api/admin`. Vacía, están cerrados. Es un secreto. |
| `RconEnabled` | `false` | Consola remota (RCON). |
| `RconBindAddress` | `"127.0.0.1"` | Dirección en la que escucha. De fábrica, solo desde el mismo PC. |
| `RconPort` | `27021` | Su puerto TCP, de 1024 a 65535. |
| `RconPassword` | `""` | Su contraseña. Es un secreto. |

### Lo que escribe el propio servidor

| Ajuste | De fábrica | Qué es |
|---|---|---|
| `ServerId` | se crea solo | Quién es para el hub y los launchers. |
| `RoomCode` | se crea solo | Código de la sala. |
| `PasswordSalt` | `""` | La contraseña para entrar, que se pone en el panel. No se guarda: solo lo necesario para comprobarla. |
| `PasswordHash` | `""` | Lo mismo. |
| `DefaultsVersion` | `0` | Qué valores de fábrica tiene ya este archivo. |
| `ModeChosen` | `false` | Ya elegiste entre libre y roleplay. |
| `UiEssentialsMode` | `false` | El panel enseña solo lo esencial. |
| `OnboardingTourCompleted` | `false` | Ya viste el recorrido del panel. |
| `OnboardingTourVersion` | `0` | Cuál de ellos. |

## Tus amigos entran con un código

El servidor tiene un código como `K2YB-RHVP-ECR9`, y `/invite` lo enseña. Tus amigos lo escriben donde el launcher pide la dirección, y entran. No hace falta abrir puertos ni dar tu dirección, y sirve también con servidores privados.

- Es siempre el mismo, porque sale de la clave del servidor. Si contestara otro servidor en su lugar, el launcher lo notaría.
- No es una contraseña. Quien lo tiene puede llamar a la puerta: para elegir quién entra, usa la contraseña o la lista blanca.
- Al entrar, los dos preguntan al hub de Scarlett, que le dice a cada uno dónde está el otro. Lo que juegas no pasa por él.
- Con IPv6 entra también quien comparte su dirección con otros clientes de su operadora, si los dos lo tenéis. No hay que elegirlo: se prueba a la vez que lo demás. También vale escribir la dirección, entre corchetes: `[2001:db8::5]:27020`.
- Algunos routers, sobre todo en oficinas y con datos móviles, no dejan que esto funcione. Si es el tuyo, `/invite` lo dice. Entonces abre el puerto UDP, el 27019 si no lo has cambiado: no hace falta ninguno más.

El launcher de cada jugador tiene que seguir abierto mientras juega en un servidor en el que entró así.

## Sin ventana

`ScarlettServer.Headless` es el mismo servidor sin el panel, para Windows y Linux. Lo que se escribe aquí manda sobre el archivo, y la opción manda sobre la variable. La variable `SCARLETT_VISIBILITY`, como `Visibility`, no tiene opción.

`--analyze <carpeta>` lee la carpeta de un servidor de FiveM o VI-MP y dice qué funcionaría, igual que `/import`.

| Opción | Variable | Qué hace |
|---|---|---|
| `--config <file>` | `SCARLETT_CONFIG` | El archivo de ajustes. |
| `--profile <name>` | `SCARLETT_PROFILE` | Un servidor con su propia carpeta en `profiles`: varios en el mismo PC. |
| `--mode <mode>` | `SCARLETT_MODE` | Modo de juego, como `GameMode`. |
| `--preset <name>` | `SCARLETT_PRESET` | `freeroam`, `rp-starter` o `sandbox`. Ver `/preset`. |
| `--server-name <name>` | `SCARLETT_SERVER_NAME` | Como `ServerName`. |
| `--public-host <host>` | `SCARLETT_PUBLIC_HOST` | Como `PublicHost`. |
| `--http-port <port>` | `SCARLETT_HTTP_PORT` | Como `InfoPort`. |
| `--udp-port <port>` | `SCARLETT_UDP_PORT` | Como `RelayPort`. |
| `--admin-key <key>` | `SCARLETT_ADMIN_KEY` | Como `AdminApiKey`. |
| `--rcon-port <port>` | `SCARLETT_RCON_PORT` | Como `RconPort`. |
| `--rcon-password <password>` | `SCARLETT_RCON_PASSWORD` | Como `RconPassword`. |
| `--with-bot` |  | Arranca con un bot de prueba. |
| `--check-config [file]` |  | Dice qué está mal en los ajustes, y responde 0 o 1. No arranca ni escribe nada. |
| `--validate-resources [folder]`, `--conflicts [folder]` |  | Repasa los recursos, y responde 0 o 1. |
| `--check-update` |  | Dice si hay una versión nueva. No instala nada. |
| `--stress-test [players]` |  | Prueba de la red en memoria. No mide lo que aguanta tu PC. |
| `--mcp` |  | Para un asistente como Claude: la consola, el registro, las pruebas y las guías, por la entrada y la salida del programa. Está en [RECURSOS.md](RECURSOS.md#con-un-asistente). |
| `--version`, `--help` |  | La versión, y esta lista. |
| `--start-server`, `--tour`, `--auto-update`, `--wait-pid` |  | Las usa el panel consigo mismo: arrancar ya, enseñar el recorrido y actualizarse. |

`/restart` y `ScheduledRestartMinutes` cierran el servidor y lo abren otra vez dentro del mismo programa. Cuando algo vuelve a abrir el programa cada vez que termina, como systemd, Docker o el script que crea el panel, es mejor terminarlo: con la variable `SCARLETT_SUPERVISED` en `1` termina con el código 75. Los archivos de este repositorio ya lo dicen. `/stop` termina con 0.

Desde otro programa, o desde un panel tuyo, todo se pide por HTTP con la clave: [ADMIN_API.md](ADMIN_API.md), en inglés. Quien aloja servidores de otros tiene ahí `SCARLETT_HOSTED` y `SCARLETT_MAINTENANCE`.

En Linux viene de dos formas, para x64: una imagen de Docker, `ghcr.io/jalquezar/scarlett-server`, y un paquete con todo dentro en cada versión publicada. Los pasos están en [deploy/README.md](../deploy/README.md).

El registro de cada día está en `logs/server-<día>.log`. Se guardan 30 días, y nunca más de 256 MB: los más antiguos se borran primero. Lo que hacen los administradores está en `logs/audit.log`.

## La voz

Cada jugador habla con V y usa la radio con B, las teclas de su launcher. Con un mando, manteniendo RB (R1) y abajo en la cruceta. Con el recurso `voice`, que viene con el servidor:

- F9 cambia entre susurrar, hablar y gritar. Hablar llega a `VoiceProximityMeters` metros, o a los de `setr voice_range 20` en `server.cfg`. Un susurro es la cuarta parte y un grito el doble.
- `/radio 25` cambia de canal, del 1 al 899, y `/radio off` la apaga. Quien no está en un canal no recibe lo que se dice en él. Al entrar están todos en el 1; con `set voice_radio 0` en `server.cfg`, en ninguno.
- `/volume ana 50` baja a una persona, solo para quien lo escribe. Se recuerda.
- `/mic` elige micrófono y `/clean off` deja de quitarle el ruido. `/pad` dice qué mando de PlayStation o Switch se está leyendo, y `/pad off` lo deja solo para el juego. `/wheel` hace lo mismo con un volante: `/wheel off` lo apaga y `/wheel force 30` cambia cuánto empuja. Estas cuatro funcionan en cualquier servidor.

Cada jugador decide también cómo ve los nombres sobre las cabezas: `/names off`, `/names 40` (metros) o `/names walls off`, que vuelve a enseñarlos a través de las paredes. Se guarda de un día para otro.

Un recurso pone a alguien en un canal con `SetPlayerRadio(jugador, canal[, { otros que oye }])`, también del 900 en adelante, donde nadie entra con `/radio`. `scarlett-roleplay` lo hace con la policía y las ambulancias mientras están de servicio. `SetPlayerCall(jugador, número)` une a los que tengan el mismo número, y 0 cuelga: así llaman los contactos del móvil. `GetPlayerRadio` y `GetPlayerCall` dicen cómo está cada uno.

Con mucha gente junta, cada uno oye las ocho voces más cercanas; la radio y las llamadas van antes. Si instalas `pma-voice` u otro recurso de voz, el nuestro se aparta.

## Grabar lo que haces y verlo desde fuera

Para probar un salto, una pelea o una curva no hace falta nadie más:

1. `/bot record salto` empieza a grabar al primer jugador. Con más gente, escribe de quién: `/bot record salto Ana`.
2. Haz lo que quieras ver, a pie o en coche.
3. `/bot save` lo guarda en `data/routes/salto.route`.
4. `/bot play salto` pone un bot que lo repite en el mismo sitio, con tu postura, tus golpes, tus disparos y tu coche, hasta que escribas `/bot clear`. Con `once` lo hace una vez y se va.

Los golpes del bot no hacen daño a nadie. Una grabación dura diez minutos como mucho, no guarda tu nombre ni lo que escribes, y se puede pasar a otra persona copiando el archivo. Los personajes de la calle y los demás jugadores no salen en ella.

## Códigos postales

Vienen encendidos. Cada trozo de ciudad tiene un código de cuatro cifras, igual para todos: "voy al 5640". Sale en placas pequeñas en el mapa grande, más cuanto más te acercas, y el de donde estás, en una esquina de la pantalla.

- `/postal` dice dónde estás, `/postal 5640` pone la ruta hasta allí y `/postal off` la quita.
- `/postal hide` quita el de la esquina, solo para quien lo escribe, y `/postal show` lo devuelve.
- En el modo Rol, los avisos a la policía y a los demás servicios dicen el código.
- **Con tus códigos.** Pon en `resources` un recurso con un archivo de ellos: [cómo se hace](RECURSOS.md#códigos-postales).
- **Apagarlo.** `setr scarlett_postals off` lo apaga todo en el momento, y `setr scarlett_plates off` solo las placas del mapa. `/base postals off` quita el recurso.

El servidor no trae los códigos: salen de dónde tiene calles el juego de tus jugadores. Hasta que entra el primero, `/postal` dice que todavía no se saben. Después se guardan.

## Copias de seguridad

Son archivos `.zip` en la carpeta `backups`, con todo lo que hay en `data`, los ajustes, `server.cfg` y las carpetas `resources` y `server-mods`. Si una de estas dos pasa de 256 MB se queda fuera, y la consola lo dice. El servidor hace una cada hora, y el panel hace una cuando se la pides.

- Las bases de datos se copian enteras aunque los recursos estén escribiendo, y la copia se comprueba. Si una está dañada, la consola lo dice con un ERROR y no se borran las copias antiguas.
- Para restaurar una, pulsa "Restaurar" en la página Seguridad del panel. Se puede hacer con el servidor abierto, y antes se guarda cómo estaba todo. Una base de datos que esté dañada dentro de la copia no se restaura: se queda la de ahora.
- Una base de datos MySQL tuya no va en ellas: tiene sus propios programas para eso.
- `data/server_identity.key` es la clave por la que el launcher y el juego de cada jugador conocen tu servidor. Si lo cambias de PC o lo instalas de nuevo, llévate la carpeta `data` o restaura una copia: sin ese archivo es otro servidor para ellos, y el launcher pregunta a cada jugador antes de entrar. No le des ese archivo a nadie.

Una lista que no se puede leer, como `bans.json`, se guarda a su lado con `.bad` al final, y la consola lo dice. Para recuperarla, cierra el servidor, corrige ese archivo y devuélvele su nombre.

## Importar un archivo de SQL

`/db import install.sql` ejecuta un archivo que esté en la carpeta del servidor, como los que traen muchos recursos. Entra entero o no entra: si algo está mal, la consola dice qué y dónde, y la base de datos se queda como estaba.

Con una base de datos MySQL tuya hay un límite que pone MySQL: lo que cambia en tablas que ya estaban no se puede deshacer. Las tablas que creó el archivo se quitan, y la consola dice qué ha quedado.
