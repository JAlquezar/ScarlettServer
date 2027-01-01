# O console e as configurações do servidor

Tudo o que se pode escrever no console, cada configuração de `server-config.json` e como ligar o servidor sem janela. En español: [SERVIDOR.md](SERVIDOR.md). In English: [SERVER.md](SERVER.md).

Para fazer recursos, veja [RESOURCES.md](RESOURCES.md), em inglês, ou [RECURSOS.md](RECURSOS.md), em espanhol. Para roleplay, [ROLEPLAY.md](ROLEPLAY.md) ou [ROL.md](ROL.md).

## O console

São escritos no console do painel, no do servidor sem janela ou por RCON. Tab os completa, e `/help ban` explica um com todas as palavras. O que vai entre `[ ]` pode ficar de fora, e `a|b` é uma coisa ou a outra.

Fazem efeito na hora. Os que mudam uma configuração também a salvam para a próxima vez, a não ser que digam outra coisa.

Os comandos dos recursos são escritos no mesmo lugar, e também as permissões de FiveM: `add_ace group.mod command.kick allow`, `add_principal`, `remove_ace` e `remove_principal`. Para que durem, coloque-os em `server.cfg`.

### Jogadores

| Comando | O que faz |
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

### O mundo e suas regras

| Comando | O que faz |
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

| Comando | O que faz |
|---|---|
| `/resource [reload]`<br>`/resource start <recurso>`<br>`/resource restart <recurso>`<br>`/resource stop <recurso>`<br>`/resource test <recurso>`<br>`/resource usage`<br>`/resource new <empty\|page\|phone> <nombre> [js]` | Recarga, inicia o detiene recursos |
| `/bazaar [find] [texto]`<br>`/bazaar info <recurso del bazar>`<br>`/bazaar install <recurso del bazar>`<br>`/bazaar update <recurso del bazar>`<br>`/bazaar remove <recurso del bazar>`<br>`/bazaar trust` | Recursos revisados del hub: se instalan aquí y los jugadores los reciben al entrar |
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

### O que os jogos contam uns aos outros

| Comando | O que faz |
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
| `/anticheat [off\|record]` | Antitrampas. Sin valor, muestra el estado y lo último que anotó |
| `/bot <tipo> [modelo de vehículo]`<br>`/bot double [metros: 1..20]`<br>`/bot squad`<br>`/bot clear` | Añade un bot de prueba junto al jugador |
| `/ports [on\|off]`<br>`/ports check` | Abre los puertos en el router y dice si se puede entrar desde Internet |
| `/invite [on\|off]` | El código con el que entran tus amigos, sin dirección y sin abrir puertos. Sin valor lo enseña y dice si funciona |
| `/oneport [on\|off]` | Entrar y descargar también por el puerto de la partida, cifrado, para que no haga falta abrir otro. Sin valor enseña el estado |
| `/downloads [on\|off]`<br>`/downloads <Mbps entre todos: 1..10000> [Mbps cada uno: 1..10000]` | A qué velocidad descargan los jugadores los recursos, en megabits por segundo: entre todos, y cada uno. Con gente jugando es menos. Sin valor enseña el estado |
| `/netcut [segundos: 1..120]` | Simula un corte de red durante unos segundos |

### O próprio servidor

| Comando | O que faz |
|---|---|
| `/help [comando]` | Lista los comandos o explica uno |
| `/webhooks` | Estado de los avisos a Discord |
| `/staffshift [jugador] [rol] [minutos: 1..1440]`<br>`/staffshift end <jugador>` | Turnos del equipo. Sin jugador, los cuenta |
| `/approve <solicitud> [nota o reject]` | Resuelve una solicitud pendiente |
| `/clear` | Vacía esta consola |
| `/restart [segundos: 0..86400]`<br>`/restart now`<br>`/restart cancel`<br>`/restart every <minutos: 0..1440>` | Reinicia el servidor y avisa a los jugadores, que vuelven a entrar solos. Sin valor, dice cuándo es el próximo |
| `/stop` | Detiene el servidor |

## As configurações

Estão em `server-config.json`, junto do servidor. Quase todas estão no painel ou têm um comando, e é melhor mudá-las por ali. Para mudar o arquivo, feche antes o servidor: enquanto está aberto, ele o escreve de novo.

Um nome com uma letra errada não faz nada. O servidor avisa ao ligar, com o nome que você provavelmente queria. `--check-config` olha o arquivo sem ligar nada.

### O que se vê de fora

| Configuração | De fábrica | O que é |
|---|---|---|
| `ServerName` | `"Mi Servidor Scarlett"` | Nome do servidor. |
| `Description` | `"Servidor dedicado alojado con Scarlett Server."` | Do que se trata, na lista de servidores. |
| `Motd` | `"¡Bienvenidos! Disfruta del servidor."` | Saudação para quem entra. |
| `Region` | `"EU"` | Onde ele fica, para quem escolhe um servidor. |
| `Tags` | `"scarlett,freeroam,coop"` | Palavras para encontrá-lo, separadas por vírgulas. |
| `BannerUrl` | `""` | Endereço de uma imagem para a ficha dele. |
| `DiscordUrl` | `""` | Link do seu Discord. |
| `WebsiteUrl` | `""` | Link do seu site. |
| `Visibility` | `"private"` | `public`: aparece na lista de servidores. `private`: só com o endereço. |
| `Language` | `"auto"` | Idioma do servidor e do console dele: `auto`, `en`, `es`, `pt`, ou o código de outro pacote de `locales`. |

### Quem pode entrar

| Configuração | De fábrica | O que é |
|---|---|---|
| `MaxPlayers` | `32` | Vagas: 1 ou mais. |
| `EnableQueue` | `true` | Com o servidor cheio, quem chega espera uma vaga. Sem isto, é avisado de que está cheio. |
| `EnableWhitelist` | `false` | Só entram os da lista. Os outros podem pedir no launcher. |
| `RateLimitPerMinute` | `15` | Vezes que um endereço pode tentar entrar a cada minuto. 0 para não limitar. |
| `RulesText` | `""` | As regras do servidor. |
| `RequireRulesAcceptance` | `false` | Ninguém entra sem aceitar as regras. |
| `EnforceRequiredMods` | `false` | Ninguém entra sem os mods de `RequiredMods`. |
| `RequiredMods` | `[]` | Os mods, do jeito que a página Mods escreve. |
| `UseGlobalBanlist` | `false` | Deixa de fora também quem está na lista compartilhada do hub. |
| `RequireHubVerifiedIdentity` | `false` | Só quem tem uma identidade assinada pelo hub. Precisa de `HubPublicKeyHex`. |
| `HubPublicKeyHex` | `""` | Chave do hub que as assina. |
| `AllowLegacyTextProtocol` | `false` | Clientes antigos, sem criptografia e sem provar quem são. Só para testes privados. |
| `AllowOldLaunchers` | `true` | Deixa entrar os launchers que assinam a entrada do jeito antigo. Veja `/oldlaunchers`. |

### O mundo

| Configuração | De fábrica | O que é |
|---|---|---|
| `GameMode` | `"freeroam"` | `freeroam`, `roleplay`, `deathmatch` ou `race`. Veja `/mode`. |
| `Weather` | `"cycle"` | `cycle`, que muda sozinho a cada 5 a 20 minutos, ou um que fica: `clear`, `clouds`, `rain`, `thunder`, `fog`, `sunset`, `sunny`, `overcast`, `drizzle` ou `hurricane`. Os nomes de GTA V também servem. Veja `/weather`. |
| `GameHour` | `12` | Hora do jogo ao ligar o servidor, de 0 a 23. Veja `/time`. |
| `GameMinute` | `0` | O minuto, de 0 a 59. |
| `TimeScale` | `12` | Minutos do jogo em cada minuto real, de 0 a 60. Com 1 um dia dura 24 horas, com 12 duas horas, com 30 dura 48 minutos, e com 0 a hora não passa. |
| `FriendlyFire` | `true` | Dano entre jogadores. Veja `/ff`. |
| `Pvp` | `"on"` | Quem pode machucar quem: `on`, `opt-in`, `teams` ou `off`. Veja `/pvp`. |
| `KeepCarsMinutes` | `1440` | Minutos que um carro fica onde o jogador o deixou, também com o servidor fechado, de 0 a 43200. 0 desliga. Veja `/keepcars`. |
| `CarTheft` | `true` | Tirar o carro de outro jogador. Veja `/carsteal`. |
| `TrafficDensity` | `1` | Quantidade de carros, de 0 a 1.5. Veja `/traffic`. |
| `PedDensity` | `1` | Quantidade de pedestres, de 0 a 1.5. Veja `/peds`. |
| `RandomCopsEnabled` | `true` | Patrulhas de polícia do jogo. Veja `/cops`. |
| `LiveMenus` | `true` | Os menus do jogo não param o mundo. Veja `/livemenus`. |
| `VoiceEnabled` | `true` | Chat de voz. Veja `/voice`. |
| `VoiceProximityMeters` | `35` | Até onde uma voz é ouvida, de 10 a 120 metros. |
| `RequireInitialCharacterCreator` | `true` | Quem entra pela primeira vez cria seu personagem. Veja `/creator`. |
| `CreatorSpawnX` | `-822` | Lugar do criador de personagem. |
| `CreatorSpawnY` | `-676` | O mesmo. |
| `CreatorSpawnZ` | `82.26` | O mesmo. |
| `CreatorSpawnHeading` | `3.14159` | Para onde olha, em radianos. |
| `WorldSpawnX` | `1124.5` | Ponto onde os jogadores aparecem, e para onde `/bring` os leva. |
| `WorldSpawnY` | `-1480.2` | O mesmo. |
| `WorldSpawnZ` | `4.2` | O mesmo. |
| `WorldSpawnHeading` | `0` | Para onde olham, em radianos. |

### O que os jogos contam uns aos outros

| Configuração | De fábrica | O que é |
|---|---|---|
| `FullSync` | `true` | A sincronização completa. Veja `/fullsync`. |
| `FullSyncWithout` | `""` | As partes que estão desligadas, separadas por vírgulas. |
| `EntityAuthority` | `"all"` | O que o servidor acompanha: `off`, `vehicles`, `traffic` ou `all`. Veja `/entities`. |
| `SharedAmbientSync` | `true` | Todos veem o mesmo trânsito. Veja `/sharedtraffic`. |
| `ScopeRadiusMeters` | `350` | Até onde os jogadores se veem, de 50 a 5000 metros. 0 para não limitar. |
| `SyncHzFoot` | `40` | Vezes por segundo de quem está a pé, de 5 a 60. 0 para as normais. Veja `/synchz`. |
| `SyncHzCars` | `20` | O mesmo para os carros, de 5 a 60. |
| `SyncHzTraffic` | `10` | O mesmo para o trânsito, de 5 a 30. |
| `TrafficLimit` | `90` | Carros do trânsito que cada jogo compartilha, de 16 a 110. Veja `/trafficlimit`. |
| `NetBatching` | `true` | Movimentos que saem juntos. Veja `/netbatch`. |
| `NetSaving` | `true` | Movimentos em menos bytes, e tantos quantos a conexão de cada jogador aguentar. Veja `/netsave`. |
| `Cipher` | `"chacha"` | `chacha` ou `aes`. Veja `/cipher`. |
| `WorldLog` | `true` | O registro do que aparece e desaparece. Veja `/worldlog`. |
| `AntiCheat` | `"record"` | `record` ou `off`. Só anota. Veja `/anticheat`. |

### Recursos

| Configuração | De fábrica | O que é |
|---|---|---|
| `ClientScripts` | `true` | Os recursos, também no jogo de cada jogador. Veja `/clientscripts`. |
| `BaseResources` | `""` | Os que vêm com o servidor: vazio para todos, `off` para nenhum, ou os que estão desligados, como `-chat,-pvp`. Veja `/base`. |
| `CopiedResources` | `""` | Os que você copiou com `/base` para mudar. Quem escreve é o servidor. |
| `StoppedResources` | `""` | Os que você parou, que continuam parados. Veja `/resource`. |
| `JavaScript` | `true` | Scripts em JavaScript. Veja `/js`. |
| `Nui` | `"on"` | Páginas dos recursos: `on`, `window` ou `off`. Veja `/nui`. |
| `ResourceWeb` | `true` | Os recursos usam a web. Veja `/web`. |
| `WebAllow` | `""` | Lugares da sua própria rede aos quais eles podem perguntar, separados por vírgulas. Veja `/web allow` e [Preguntar a la web](RECURSOS.md#preguntar-a-la-web), em espanhol. |
| `Database` | `true` | O banco de dados dos recursos. Veja `/db`. |
| `DatabaseTables` | `true` | Cria sozinho as tabelas que eles trazem. Veja `/db tables`. |
| `Frameworks` | `true` | Permissões de ESX e QBCore ao ligar. Veja `/frameworks`. |
| `Natives` | `"all"` | Funções do jogo para os recursos: `all` ou `checked`. Veja `/natives`. |
| `NativesOff` | `""` | As que estão fechadas pelo nome, separadas por vírgulas. |
| `Dialects` | `""` | Unidades de cada recurso, como `*=fivem,police=gta6`. Veja `/dialect`. |

### Avisos, backups e atualizações

| Configuração | De fábrica | O que é |
|---|---|---|
| `AutoAnnounceEnabled` | `false` | Mostra em rodízio as mensagens de `AutoAnnounceMessages`. |
| `AutoAnnounceIntervalMinutes` | `15` | A cada quantos minutos, de 1 a 240. |
| `AutoAnnounceMessages` | `[]` | As mensagens. |
| `ScheduledRestartMinutes` | `0` | O servidor reinicia a cada tantos minutos, desde que abre ou desde que você muda isto. Os jogadores são avisados 10 minutos antes, e de novo faltando 5 minutos, 1 minuto, 30 e 10 segundos. 0 para nunca fazer isso. Veja `/restart`. |
| `DiscordWebhookUrl` | `""` | Para onde vão os avisos do Discord. É um segredo. Veja `/webhooks`. |
| `WebhookOnJoin` | `true` | Avisa quem entra. |
| `WebhookOnModeration` | `true` | Avisa as expulsões e os banimentos. |
| `AutoBackupEnabled` | `true` | Backups automáticos. Veja [Backups](#backups). |
| `AutoBackupIntervalMinutes` | `60` | A cada quantos minutos, de 5 a 1440. |
| `BackupRetentionCount` | `14` | Quantos são guardados: 1 ou mais. |
| `AutoCheckUpdates` | `true` | Avisa quando há uma versão nova. Não instala nada por conta própria. |

### Rede e chaves

| Configuração | De fábrica | O que é |
|---|---|---|
| `PublicHost` | `""` | Endereço que é dado aos jogadores. Vazio, o que cada um escreveu para chegar. |
| `InfoPort` | `27020` | Porta TCP da web do servidor, de 1 a 65535. |
| `RelayPort` | `27019` | Porta UDP do jogo, de 1 a 65535. |
| `OpenPorts` | `true` | Pede ao roteador que deixe passar essas duas portas (UPnP), e desfaz isso ao fechar o servidor. Veja `/ports`. |
| `OnePort` | `true` | Entrar e baixar também pela porta UDP, com criptografia: a TCP pode estar fechada. Veja `/oneport`. |
| `InviteCode` | `true` | Entrar com um código, sem o endereço e sem abrir portas. Veja [Seus amigos entram com um código](#seus-amigos-entram-com-um-código). |
| `StunServers` | `"stun.cloudflare.com:3478, stun.l.google.com:19302"` | Quem diz ao servidor qual é o endereço dele na Internet, para o código. |
| `DownloadTotalMbps` | `200` | Megabits por segundo para os downloads de todos os jogadores juntos, de 0 a 10000. `0` é sem limite. Veja `/downloads`. |
| `DownloadClientMbps` | `80` | O mesmo para cada jogador, de 0 a 10000. `0` é sem limite. |
| `DownloadPlayingPercent` | `25` | Quanto sobra dos dois enquanto alguém joga, de 5 a 100. Os downloads e a partida dividem a conexão. |
| `TransportMode` | `"native-udp"` | `native-udp`, o da Scarlett, ou `external-relay`, outro programa. |
| `RelayExePath` | `""` | Esse programa. |
| `EnableLanDiscovery` | `true` | Os launchers da mesma rede o encontram sozinhos. |
| `LanDiscoveryPort` | `27029` | Porta UDP para isso, de 1 a 65535. |
| `EnableMasterDirectory` | `true` | Este servidor também mantém uma lista de servidores, para quem quiser uma própria. |
| `MasterServerUrl` | `""` | O hub. Vazio para o da Scarlett. |
| `AdminApiKey` | `""` | Chave de `/admin` e de `/api/admin`. Vazia, eles ficam fechados. É um segredo. |
| `RconEnabled` | `false` | Console remoto (RCON). |
| `RconBindAddress` | `"127.0.0.1"` | Endereço em que ele escuta. De fábrica, só do mesmo PC. |
| `RconPort` | `27021` | A porta TCP dele, de 1024 a 65535. |
| `RconPassword` | `""` | A senha dele. É um segredo. |

### O que o próprio servidor escreve

| Configuração | De fábrica | O que é |
|---|---|---|
| `ServerId` | se cria sozinho | Quem ele é para o hub e os launchers. |
| `RoomCode` | se cria sozinho | Código da sala. |
| `PasswordSalt` | `""` | A senha para entrar, que se define no painel. Ela não é guardada: só o necessário para conferi-la. |
| `PasswordHash` | `""` | O mesmo. |
| `DefaultsVersion` | `0` | Quais valores de fábrica este arquivo já tem. |
| `ModeChosen` | `false` | Você já escolheu entre livre e roleplay. |
| `UiEssentialsMode` | `false` | O painel mostra só o essencial. |
| `OnboardingTourCompleted` | `false` | Você já viu o tour do painel. |
| `OnboardingTourVersion` | `0` | Qual deles. |

## Seus amigos entram com um código

O servidor tem um código como `K2YB-RHVP-ECR9`, e `/invite` o mostra. Seus amigos o escrevem onde o launcher pede o endereço, e entram. Não é preciso abrir portas nem dar o seu endereço, e serve também para servidores privados.

- É sempre o mesmo, porque sai da chave do servidor. Se outro servidor respondesse no lugar dele, o launcher perceberia.
- Não é uma senha. Quem o tem pode bater na porta: para escolher quem entra, use a senha ou a whitelist.
- Ao entrar, os dois perguntam ao hub da Scarlett, que diz a cada um onde está o outro. O que você joga não passa por ele.
- Alguns roteadores, principalmente em escritórios e com dados móveis, não deixam isto funcionar. Se for o seu caso, `/invite` avisa. Então abra a porta UDP, a 27019 se você não a mudou: não é preciso nenhuma outra.

O launcher de cada jogador precisa continuar aberto enquanto ele joga em um servidor em que entrou assim.

## Sem janela

`ScarlettServer.Headless` é o mesmo servidor sem o painel, para Windows e Linux. O que se escreve aqui vale mais que o arquivo, e a opção vale mais que a variável. A variável `SCARLETT_VISIBILITY`, como `Visibility`, não tem opção.

`--analyze <pasta>` lê a pasta de um servidor de FiveM ou VI-MP e diz o que funcionaria, igual a `/import`.

| Opção | Variável | O que faz |
|---|---|---|
| `--config <file>` | `SCARLETT_CONFIG` | O arquivo de configurações. |
| `--profile <name>` | `SCARLETT_PROFILE` | Um servidor com sua própria pasta em `profiles`: vários no mesmo PC. |
| `--mode <mode>` | `SCARLETT_MODE` | Modo de jogo, como `GameMode`. |
| `--preset <name>` | `SCARLETT_PRESET` | `freeroam`, `rp-starter` ou `sandbox`. Veja `/preset`. |
| `--server-name <name>` | `SCARLETT_SERVER_NAME` | Como `ServerName`. |
| `--public-host <host>` | `SCARLETT_PUBLIC_HOST` | Como `PublicHost`. |
| `--http-port <port>` | `SCARLETT_HTTP_PORT` | Como `InfoPort`. |
| `--udp-port <port>` | `SCARLETT_UDP_PORT` | Como `RelayPort`. |
| `--admin-key <key>` | `SCARLETT_ADMIN_KEY` | Como `AdminApiKey`. |
| `--rcon-port <port>` | `SCARLETT_RCON_PORT` | Como `RconPort`. |
| `--rcon-password <password>` | `SCARLETT_RCON_PASSWORD` | Como `RconPassword`. |
| `--with-bot` |  | Liga com um bot de teste. |
| `--check-config [file]` |  | Diz o que está errado nas configurações, e responde 0 ou 1. Não liga nem escreve nada. |
| `--validate-resources [folder]`, `--conflicts [folder]` |  | Confere os recursos, e responde 0 ou 1. |
| `--check-update` |  | Diz se há uma versão nova. Não instala nada. |
| `--stress-test [players]` |  | Teste da rede na memória. Não mede o que o seu PC aguenta. |
| `--version`, `--help` |  | A versão, e esta lista. |
| `--start-server`, `--tour`, `--auto-update`, `--wait-pid` |  | O painel as usa consigo mesmo: ligar já, mostrar o tour e se atualizar. |

`/restart` e `ScheduledRestartMinutes` fecham o servidor e o abrem de novo dentro do mesmo programa. Quando algo abre o programa outra vez sempre que ele termina, como systemd, Docker ou o script que o painel cria, é melhor terminá-lo: com a variável `SCARLETT_SUPERVISED` em `1` ele termina com o código 75. Os arquivos deste repositório já dizem isso. `/stop` termina com 0.

## A voz

Cada jogador fala com V e usa o rádio com B, as teclas do launcher dele. Com um controle, segurando RB (R1) e para baixo no direcional. Com o recurso `voice`, que vem com o servidor:

- F9 muda entre sussurrar, falar e gritar. Falar chega a `VoiceProximityMeters` metros, ou aos de `setr voice_range 20` em `server.cfg`. Um sussurro é a quarta parte e um grito o dobro.
- `/radio 25` muda de canal, do 1 ao 899, e `/radio off` o desliga. Quem não está em um canal não recebe o que se fala nele. Ao entrar todos estão no 1; com `set voice_radio 0` em `server.cfg`, em nenhum.
- `/volume ana 50` abaixa uma pessoa, só para quem o escreve. Fica lembrado.
- `/mic` escolhe o microfone e `/clean off` deixa de tirar o ruído dele. `/pad` diz que controle de PlayStation ou Switch está sendo lido, e `/pad off` o deixa só para o jogo. Estes três funcionam em qualquer servidor.

Cada jogador também decide como vê os nomes sobre as cabeças: `/names off`, `/names 40` (metros) ou `/names walls off`, que volta a mostrá-los através das paredes. Fica salvo de um dia para o outro.

Um recurso coloca alguém em um canal com `SetPlayerRadio(jogador, canal[, { outros que ele ouve }])`, também do 900 em diante, onde ninguém entra com `/radio`. `scarlett-roleplay` faz isso com a polícia e as ambulâncias enquanto estão de serviço. `SetPlayerCall(jogador, número)` junta os que têm o mesmo número, e 0 desliga: é assim que os contatos do celular ligam. `GetPlayerRadio` e `GetPlayerCall` dizem como está cada um.

Com muita gente junta, cada um ouve as oito vozes mais próximas; o rádio e as ligações vêm antes. Se você instalar `pma-voice` ou outro recurso de voz, o nosso sai da frente.

## Backups

São arquivos `.zip` na pasta `backups`, com tudo o que há em `data` e as configurações. O servidor faz um a cada hora, e o painel faz um quando você pede.

- Os bancos de dados são copiados inteiros mesmo que os recursos estejam escrevendo, e a cópia é conferida. Se algum estiver danificado, o console avisa com um ERROR e os backups antigos não são apagados.
- Para restaurar um, clique em "Restaurar" na página Segurança do painel. Dá para fazer com o servidor aberto, e antes é salvo como tudo estava. Um banco de dados que esteja danificado dentro do backup não é restaurado: fica o de agora.
- Um banco de dados MySQL seu não vai neles: ele tem seus próprios programas para isso.
- `data/server_identity.key` é a chave pela qual o launcher e o jogo de cada jogador conhecem o seu servidor. Se você mudar de PC ou instalar de novo, leve a pasta `data` ou restaure um backup: sem esse arquivo ele é outro servidor para eles, e o launcher pergunta a cada jogador antes de entrar. Não dê esse arquivo a ninguém.

Uma lista que não pode ser lida, como `bans.json`, é guardada ao lado com `.bad` no final, e o console avisa. Para recuperá-la, feche o servidor, corrija esse arquivo e devolva o nome a ele.

## Importar um arquivo de SQL

`/db import install.sql` executa um arquivo que esteja na pasta do servidor, como os que muitos recursos trazem. Ele entra inteiro ou não entra: se algo estiver errado, o console diz o quê e onde, e o banco de dados fica como estava.

Com um banco de dados MySQL seu há um limite que o MySQL coloca: o que muda em tabelas que já existiam não pode ser desfeito. As tabelas que o arquivo criou são removidas, e o console diz o que ficou.
