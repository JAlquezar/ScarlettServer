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
| `/players` | Diz quem está jogando e onde, com o número que os comandos dos recursos pedem |
| `/kick <jogador> [motivo]` | Expulsa um jogador do servidor |
| `/ban <jogador> [tempo: 30m, 2h, 7d] [motivo]` | Bane um jogador, que não pode voltar. Com um tempo antes do motivo (30m, 2h, 7d) ele volta quando passar |
| `/unban <ban>` | Deixa voltar um jogador banido: pelo número do ban, pelo id do jogador ou pelo endereço |
| `/bans` | Lista os bans com os números |
| `/warn <jogador> [motivo]` | Envia um aviso a um jogador |
| `/mute <jogador>` | Silencia a voz de um jogador |
| `/unmute <jogador>` | Devolve a voz a um jogador |
| `/tp <jogador> <x> <y> <z>` | Leva um jogador a umas coordenadas |
| `/bring <jogador>` | Leva um jogador ao ponto de spawn |
| `/god <jogador> [on\|off]` | Nada machuca esse jogador, até você escrever off |
| `/heal <jogador>` | Cura um jogador por completo |
| `/nopolice <jogador> [on\|off]` | A polícia do jogo não procura esse jogador, até você escrever off |
| `/wanted <jogador> <estrelas: 0..6>` | Coloca estrelas de procurado nesse jogador, de 0 a 6 |
| `/fix <jogador>` | Conserta o veículo em que um jogador está |
| `/car <jogador> <modelo de veículo>` | Dá um veículo a um jogador, com ele dentro |
| `/give <jogador> <item> [quantidade: 1..9999]` | Dá a um jogador uma arma, munição, um kit médico ou um colete |
| `/bucket <jogador> <número do mundo: 0..2147483647>` | Passa um jogador para um mundo à parte |
| `/creator <on\|off>`<br>`/creator <jogador>` | Abre o criador de personagem para um jogador, ou o torna obrigatório |
| `/resetkey <jogador>` | Esquece a chave de identidade de um jogador |

### O mundo e suas regras

| Comando | O que faz |
|---|---|
| `/announce <mensagem>` | Mostra uma mensagem para todos |
| `/weather <clima> [segundos: 0..600]` | Muda o clima. Com cycle ele muda sozinho |
| `/time <hora: 0..23> [minuto: 0..59]` | Muda a hora do jogo |
| `/mode <freeroam\|roleplay\|deathmatch\|race>` | Muda o modo de jogo |
| `/preset <freeroam\|rp-starter\|sandbox>` | Aplica um conjunto de regras do mundo |
| `/ff <on\|off>` | Dano entre jogadores |
| `/pvp [on\|opt-in\|teams\|off]` | Quem pode machucar quem. Sem valor, mostra o estado |
| `/keepcars [on\|off]`<br>`/keepcars <minutos: 0..43200>` | Quantos minutos um carro fica onde o jogador o deixou, também ao fechar e abrir o servidor. Com off, some assim que não há ninguém perto. Sem valor, mostra o estado |
| `/carsteal [on\|off]` | Segurar a tecla de entrar junto ao carro de outro jogador tira a pessoa e fica com o carro. Sem PvP ninguém pode. Sem valor, mostra o estado |
| `/traffic <0..1.5\|off\|low\|normal>` | Quantidade de carros na rua |
| `/peds <0..1.5\|off\|low\|normal>` | Quantidade de pedestres |
| `/cops <on\|off>` | Patrulhas de polícia do jogo |
| `/sharedtraffic <on\|off>` | Todos veem o mesmo trânsito |
| `/livemenus [on\|off]` | Abrir o menu do jogo não para o mundo, e nada o deixa em câmera lenta. Sem valor, mostra o estado |
| `/voice <on\|off>` | Chat de voz do servidor |

### Recursos

| Comando | O que faz |
|---|---|
| `/resource [reload]`<br>`/resource start <recurso>`<br>`/resource restart <recurso>`<br>`/resource stop <recurso>`<br>`/resource test <recurso>`<br>`/resource usage`<br>`/resource new <empty\|page\|phone> <nome> [js]` | Recarrega, inicia ou para recursos |
| `/bazaar [find] [texto]`<br>`/bazaar info <recurso do bazar>`<br>`/bazaar install <recurso do bazar>`<br>`/bazaar update <recurso do bazar>`<br>`/bazaar remove <recurso do bazar>`<br>`/bazaar trust` | Recursos revisados do hub: são instalados aqui e os jogadores os recebem ao entrar |
| `/model [list]`<br>`/model add <arquivo.glb>`<br>`/model remove <modelo>` | Transforma uma cena do Blender em um modelo que os scripts e os mapas podem usar |
| `/base [on\|off]`<br>`/base <recurso> <on\|off\|copy>` | Os recursos que vêm com o servidor, como o banco de dados ou o chat. Com 'off' ele funciona sem eles |
| `/import <pasta>` | Lê a pasta de um servidor de FiveM ou VI-MP e diz o que funcionaria aqui. Não executa nada |
| `/clientscripts [on\|off]` | Executa os recursos no motor novo, também no jogo de cada jogador. Sem valor, mostra o estado |
| `/js [on\|off]` | Permite scripts em JavaScript nos recursos, aqui e nos jogadores |
| `/nui [on\|window\|off]` | Páginas dos recursos (NUI) no jogo de cada jogador. Sem valor, mostra o estado |
| `/web [on\|off]`<br>`/web allow <lugar, como nas.lan:8080>`<br>`/web forget <lugar, como nas.lan:8080>` | Web dos recursos: perguntam a outros sites e respondem no endereço do servidor |
| `/db [on\|off]`<br>`/db import <arquivo.sql>`<br>`/db tables [on\|off]` | O banco de dados dos recursos: qual é e quantas consultas já fez |
| `/frameworks [on\|off]` | Dá ao ESX e ao QBCore as permissões de que precisam ao iniciar |
| `/natives [all\|checked]`<br>`/natives <on\|off> <função>` | Funções do jogo que os recursos podem usar. Com 'off' e um nome fecha uma, por exemplo se ela trava o jogo. 'off fivem' fecha as que imitam o FiveM |
| `/dialect [fivem\|gta6\|auto]`<br>`/dialect <recurso> <fivem\|gta6\|auto>` | Unidades em que os recursos falam. Sem valor, mostra a de cada um |
| `/test_ace <jogador> <permissão, como command.kick>` | Diz se um jogador pode fazer algo nos recursos, e qual regra decide |
| `/set <ajuste> [valor]` | Lê ou muda um ajuste dos recursos até fechar o servidor |
| `/setr <ajuste> [valor]` | Igual a /set, e os jogadores também ficam sabendo: é o que usam os recursos que o leem no jogo |
| `/kvp <recurso> <chave ou chave=valor>` | Lê ou guarda um valor de um recurso |
| `/statebag <estado> <chave ou chave=valor>` | Lê ou guarda um estado compartilhado |

### O que os jogos contam uns aos outros

| Comando | O que faz |
|---|---|
| `/fullsync [on\|off]`<br>`/fullsync <parte> <on\|off>` | Todos veem os mesmos saltos, lutas, polícia, explosões e estado dos veículos. Sem valor, mostra o estado |
| `/entities [off\|vehicles\|traffic\|all]` | Quais entidades o servidor registra. Sem valor, mostra o estado |
| `/synchz [low\|normal\|high\|max]`<br>`/synchz <foot\|cars\|traffic> <vezes por segundo: 5..60>` | Quantas vezes por segundo cada jogo conta como está. Mais é mais fluido e gasta mais rede; nunca passa dos FPS de cada jogador. Sem valor, mostra o estado |
| `/trafficlimit [carros: 16..110]` | Quantos carros do trânsito cada jogo compartilha, de 16 a 110. Com menos se gastam menos FPS. Sem valor, mostra o estado |
| `/netbatch [on\|off]` | Agrupa os movimentos por turnos, primeiro os próximos. Sem valor, mostra o estado |
| `/netsave [on\|off]` | Envia os movimentos em um terço dos bytes, e tanto quanto a conexão de cada jogador aguentar. Sem valor, mostra o estado |
| `/cipher [chacha\|aes]` | Criptografia dos dados do jogo. Sem valor, mostra o estado |
| `/netstats` | Estado do protocolo de rede |
| `/areahost` | Quem cuida de cada zona |
| `/worldlog [on\|off]` | Escreve o que aparece, muda de dono e desaparece em logs/world-*.jsonl. Sem valor, mostra o estado e o arquivo |
| `/oldlaunchers [on\|off]` | Deixa entrar os launchers que assinam a entrada do jeito antigo. Com off, quem tiver um recebe o pedido de atualizar. Sem valor, mostra o estado |
| `/names [on\|off]`<br>`/names block <palavra>`<br>`/names allow <palavra>` | Ninguém tem o nome de outro que está dentro: o segundo recebe um número atrás. Sem valor, mostra o estado |
| `/anticheat [off\|record]`<br>`/anticheat <speed\|teleport\|cadence\|damage> <off\|kick\|ban> [tempo: 30m, 2h, 7d]` | Antitrapaça. Sem valor, mostra o estado e a última coisa que anotou. Com uma regra, o que se faz com quem a descumpre três vezes em dez minutos: de fábrica, nada |
| `/bot <tipo> [modelo de veículo]`<br>`/bot double [metros: 1..20]`<br>`/bot squad`<br>`/bot record <nome da gravação> [jogador]`<br>`/bot save`<br>`/bot play <nome da gravação> [once]`<br>`/bot routes`<br>`/bot forget <nome da gravação>`<br>`/bot clear` | Adiciona um bot de teste ao lado do jogador |
| `/ports [on\|off]`<br>`/ports check` | Abre as portas no roteador e diz se dá para entrar pela internet |
| `/invite [on\|off]` | O código com que os seus amigos entram, sem endereço e sem abrir portas. Sem valor mostra o código e diz se funciona |
| `/oneport [on\|off]` | Entrar e baixar também pela porta da partida, com criptografia, para não precisar abrir outra. Sem valor mostra o estado |
| `/downloads [on\|off]`<br>`/downloads <Mbps entre todos: 1..10000> [Mbps cada um: 1..10000]` | A que velocidade os jogadores baixam os recursos, em megabits por segundo: entre todos, e cada um. Com gente jogando é menos. Sem valor mostra o estado |
| `/netcut [segundos: 1..120]` | Simula uma queda de rede por alguns segundos |

### O próprio servidor

| Comando | O que faz |
|---|---|
| `/help [comando]` | Lista os comandos ou explica um |
| `/webhooks` | Estado dos avisos no Discord |
| `/staffshift [jogador] [cargo] [minutos: 1..1440]`<br>`/staffshift end <jogador>` | Turnos da equipe. Sem jogador, conta os turnos |
| `/approve <pedido> [nota ou reject]` | Resolve um pedido pendente |
| `/clear` | Limpa este console |
| `/restart [segundos: 0..86400]`<br>`/restart now`<br>`/restart cancel`<br>`/restart every <minutos: 0..1440>` | Reinicia o servidor e avisa os jogadores, que voltam a entrar sozinhos. Sem valor, diz quando é o próximo |
| `/stop` | Para o servidor |

## As configurações

Estão em `server-config.json`, junto do servidor. Quase todas estão no painel ou têm um comando, e é melhor mudá-las por ali. Para mudar o arquivo, feche antes o servidor: enquanto está aberto, ele o escreve de novo.

Um nome com uma letra errada não faz nada. O servidor avisa ao ligar, com o nome que você provavelmente queria. `--check-config` olha o arquivo sem ligar nada.

### O que se vê de fora

| Configuração | De fábrica | O que é |
|---|---|---|
| `ServerName` | `"My Scarlett Server"` | Nome do servidor. |
| `Description` | `"Dedicated server hosted with Scarlett Server."` | Do que se trata, na lista de servidores. |
| `Motd` | `"Welcome! Enjoy the server."` | Saudação para quem entra. |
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
| `UniqueNames` | `true` | Duas pessoas que estão dentro nunca têm o mesmo nome. Veja `/names`. |
| `BlockedNameWords` | `[]` | Palavras que nenhum nome pode ter. Veja `/names`. |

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
| `TrafficLimit` | `90` | Máximo de carros do trânsito que cada jogo compartilha, de 16 a 110. Com jogadores juntos, cada jogo compartilha só os que os outros podem mostrar, uns 76 no total. Veja `/trafficlimit`. |
| `NetBatching` | `true` | Movimentos que saem juntos. Veja `/netbatch`. |
| `NetSaving` | `true` | Movimentos em menos bytes, e tantos quantos a conexão de cada jogador aguentar. Veja `/netsave`. |
| `Cipher` | `"chacha"` | `chacha` ou `aes`. Veja `/cipher`. |
| `WorldLog` | `true` | O registro do que aparece e desaparece. Veja `/worldlog`. |
| `AntiCheat` | `"record"` | `record` anota o que é suspeito; `off` não olha nada. Veja `/anticheat`. |
| `AntiCheatPenalties` | `""` | O que se faz na terceira vez em dez minutos, como `teleport=kick,speed=ban:1d`. Vazio, nada. Não vale para quem pode expulsar. |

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
- Com IPv6 entra também quem divide o endereço com outros clientes da operadora, se os dois tiverem IPv6. Não é preciso escolher: é tentado junto com o resto. Também serve escrever o endereço, entre colchetes: `[2001:db8::5]:27020`.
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
| `--mcp` |  | Para um assistente como o Claude: o console, o registro, os testes e os guias, pela entrada e a saída do programa. Está em [RESOURCES.md](RESOURCES.md#with-an-assistant). |
| `--version`, `--help` |  | A versão, e esta lista. |
| `--start-server`, `--tour`, `--auto-update`, `--wait-pid` |  | O painel as usa consigo mesmo: ligar já, mostrar o tour e se atualizar. |

`/restart` e `ScheduledRestartMinutes` fecham o servidor e o abrem de novo dentro do mesmo programa. Quando algo abre o programa outra vez sempre que ele termina, como systemd, Docker ou o script que o painel cria, é melhor terminá-lo: com a variável `SCARLETT_SUPERVISED` em `1` ele termina com o código 75. Os arquivos deste repositório já dizem isso. `/stop` termina com 0.

De outro programa, ou de um painel seu, tudo se pede por HTTP com a chave: [ADMIN_API.md](ADMIN_API.md), em inglês. Quem hospeda servidores de outros tem ali `SCARLETT_HOSTED` e `SCARLETT_MAINTENANCE`.

No Linux ele vem de duas formas, para x64: uma imagem do Docker, `ghcr.io/jalquezar/scarlett-server`, e um pacote com tudo dentro em cada versão publicada. Os passos estão em [deploy/README.md](../deploy/README.md).

O registro de cada dia está em `logs/server-<dia>.log`. Eles são guardados por 30 dias, e nunca mais de 256 MB: os mais antigos são apagados primeiro. O que os administradores fazem está em `logs/audit.log`.

## A voz

Cada jogador fala com V e usa o rádio com B, as teclas do launcher dele. Com um controle, segurando RB (R1) e para baixo no direcional. Com o recurso `voice`, que vem com o servidor:

- F9 muda entre sussurrar, falar e gritar. Falar chega a `VoiceProximityMeters` metros, ou aos de `setr voice_range 20` em `server.cfg`. Um sussurro é a quarta parte e um grito o dobro.
- `/radio 25` muda de canal, do 1 ao 899, e `/radio off` o desliga. Quem não está em um canal não recebe o que se fala nele. Ao entrar todos estão no 1; com `set voice_radio 0` em `server.cfg`, em nenhum.
- `/volume ana 50` abaixa uma pessoa, só para quem o escreve. Fica lembrado.
- `/mic` escolhe o microfone e `/clean off` deixa de tirar o ruído dele. `/pad` diz que controle de PlayStation ou Switch está sendo lido, e `/pad off` o deixa só para o jogo. `/wheel` faz o mesmo com um volante: `/wheel off` o desliga e `/wheel force 30` muda quanto ele empurra. Estes quatro funcionam em qualquer servidor.

Cada jogador também decide como vê os nomes sobre as cabeças: `/names off`, `/names 40` (metros) ou `/names walls off`, que volta a mostrá-los através das paredes. Fica salvo de um dia para o outro.

Um recurso coloca alguém em um canal com `SetPlayerRadio(jogador, canal[, { outros que ele ouve }])`, também do 900 em diante, onde ninguém entra com `/radio`. `scarlett-roleplay` faz isso com a polícia e as ambulâncias enquanto estão de serviço. `SetPlayerCall(jogador, número)` junta os que têm o mesmo número, e 0 desliga: é assim que os contatos do celular ligam. `GetPlayerRadio` e `GetPlayerCall` dizem como está cada um.

Com muita gente junta, cada um ouve as oito vozes mais próximas; o rádio e as ligações vêm antes. Se você instalar `pma-voice` ou outro recurso de voz, o nosso sai da frente.

## Gravar o que você faz e ver de fora

Para testar um salto, uma briga ou uma curva não é preciso mais ninguém:

1. `/bot record salto` começa a gravar o primeiro jogador. Com mais gente, escreva de quem: `/bot record salto Ana`.
2. Faça o que você quer ver, a pé ou de carro.
3. `/bot save` guarda em `data/routes/salto.route`.
4. `/bot play salto` põe um bot que repete tudo no mesmo lugar, com a sua postura, os seus golpes, os seus tiros e o seu carro, até você escrever `/bot clear`. Com `once` ele faz uma vez e vai embora.

Os golpes do bot não machucam ninguém. Uma gravação dura no máximo dez minutos, não guarda o seu nome nem o que você escreve, e pode ser passada a outra pessoa copiando o arquivo. Os personagens da rua e os outros jogadores não aparecem nela.

## Códigos postais

Vêm ligados. Cada pedaço da cidade tem um código de quatro dígitos, igual para todos: "vou para o 5640". Aparece em placas pequenas no mapa grande, mais quanto mais perto você olha, e o de onde você está, num canto da tela.

- `/postal` diz onde você está, `/postal 5640` põe a rota até lá e `/postal off` a tira.
- `/postal hide` tira o do canto, só para quem escreve, e `/postal show` traz de volta.
- No modo Roleplay, os chamados para a polícia e os outros serviços dizem o código.
- **Com os seus códigos.** Coloque em `resources` um recurso com um arquivo deles: [como se faz](RESOURCES.md#postal-codes).
- **Desligar.** `setr scarlett_postals off` desliga tudo na hora, e `setr scarlett_plates off` só as placas do mapa. `/base postals off` tira o recurso.

O servidor não traz os códigos: eles saem de onde o jogo dos seus jogadores tem ruas. Até entrar o primeiro, `/postal` diz que ainda não são conhecidos. Depois ficam guardados.

## Backups

São arquivos `.zip` na pasta `backups`, com tudo o que há em `data`, as configurações, `server.cfg` e as pastas `resources` e `server-mods`. Se uma dessas duas passar de 256 MB ela fica de fora, e o console avisa. O servidor faz um a cada hora, e o painel faz um quando você pede.

- Os bancos de dados são copiados inteiros mesmo que os recursos estejam escrevendo, e a cópia é conferida. Se algum estiver danificado, o console avisa com um ERROR e os backups antigos não são apagados.
- Para restaurar um, clique em "Restaurar" na página Segurança do painel. Dá para fazer com o servidor aberto, e antes é salvo como tudo estava. Um banco de dados que esteja danificado dentro do backup não é restaurado: fica o de agora.
- Um banco de dados MySQL seu não vai neles: ele tem seus próprios programas para isso.
- `data/server_identity.key` é a chave pela qual o launcher e o jogo de cada jogador conhecem o seu servidor. Se você mudar de PC ou instalar de novo, leve a pasta `data` ou restaure um backup: sem esse arquivo ele é outro servidor para eles, e o launcher pergunta a cada jogador antes de entrar. Não dê esse arquivo a ninguém.

Uma lista que não pode ser lida, como `bans.json`, é guardada ao lado com `.bad` no final, e o console avisa. Para recuperá-la, feche o servidor, corrija esse arquivo e devolva o nome a ele.

## Importar um arquivo de SQL

`/db import install.sql` executa um arquivo que esteja na pasta do servidor, como os que muitos recursos trazem. Ele entra inteiro ou não entra: se algo estiver errado, o console diz o quê e onde, e o banco de dados fica como estava.

Com um banco de dados MySQL seu há um limite que o MySQL coloca: o que muda em tabelas que já existiam não pode ser desfeito. As tabelas que o arquivo criou são removidas, e o console diz o que ficou.
