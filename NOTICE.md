Scarlett Server Host
Copyright 2026 JAlquezar

Licensed under the Apache License, Version 2.0 (see LICENSE).
All code and UI in Scarlett Server Host are original clean-room implementations.

The photograph of the panel:
- 2026-12-28: `assets/backdrop.jpg` comes from a photograph of Miami taken from Dodge Island on 2019-01-01 by Joe deSousa,
  released under CC0 1.0 (https://creativecommons.org/publicdomain/zero/1.0/):
  https://commons.wikimedia.org/wiki/File:Miami_Sunset_(45863661094).jpg
  Changes: cropped, colours graded, a slightly blurred night version, and company signs on the buildings removed.
  It is not an image of the game.

External relay binary notice:
- menyoo-relay.exe (MIT License, joeplenty/menyoo-dx12) is not bundled inside this
  repository; the host points to the user's installed menyoo-relay.exe binary
  and runs it as an external process.

Clean-room UI design reference:
- 2026-12-11: Studied command-center layout ergonomics (navigation rail with live count
  badges, circular live telemetry gauge, 4 KPI tiles, quick world strip, recent events
  feed, dedicated console filter chips, and pill toggle switches) from WARDOGS
  Host/Backend UI. All WPF XAML, styles, C# telemetry, and HTML5 Web Admin code in
  Scarlett Server Host are 100% original implementations in Scarlett's obsidian +
  Scarlet (#E23B4E) palette.

Clean-room architecture roadmap reference:
  AGPL-3.0-or-later) for planning future server roadmap milestones (encrypted binary UDP
  handshake/AEAD/TOFU, reliable ordered lanes, join-burst pacing, stationary vehicle
  throttling, routing buckets, Anti-Cheat v2 + lag compensation, observer-protected idle
  vehicles, static fxmanifest/server.cfg reader, presets/rules/durable webhooks, and
  Ed25519 signed heartbeats). Zero AGPL source code, wire bytes, structs, assets, or
  binaries are copied; all future ScarlettServer implementations are 100% original
  clean-room Apache-2.0 code.

Clean-room open-standard cryptography & reliable transport (Tanda 25 / v2.0.0):
- 2026-12-14: Implemented clean-room SNET2 binary UDP protocol (`Services/Net/*`) from
  open IETF specifications: RFC 7748 (X25519), RFC 8032 (Ed25519), RFC 8439
  (ChaCha20-Poly1305 AEAD), and RFC 6298 (SRTT/RTO), verified with official RFC test
  vectors and zero external NuGet dependencies.
- 2026-12-26: When the reliable lane repeats a message: the threshold of three later messages
  is the one of RFC 9002 (QUIC loss detection), and the steady pace with little on its way is
  the idea of the thin streams of TCP. VI-MP was read to compare. Own implementation.

Structured Storage & SQLite3 ABI (Tandas 26-27 / v2.1.0):
- 2026-12-14: Separated `ScarlettServer.Core` and `ScarlettServer.Headless` onto pure
  cross-platform `.NET 8` (0 WPF/Win32/NuGet). Added original clean-room implementations
  of Anti-Cheat v2, Lag Compensation, strict-CSP `/admin` (`default-src 'self'`), World
  Presets, Interactive Rules Gate (`/api/rules/accept`), HTTP/TCP RCON, disk-backed
  Durable Webhooks, Staff Governance shifts/approvals, `scarlett-core` economy resource,
  `StateBags`, `KVP`, and dynamic P/Invoke bindings to the host OS public-domain SQLite3
  C ABI (`winsqlite3.dll` / `libsqlite3.so` / `libsqlite3.dylib`) with JSON fallback.

Isolated Native Scripting Engines (`scarlett_script`, Tandas 28-29 / v2.2.0):
- 2026-12-14: Added the clean-room `scarlett_script` (`.dll`/`.so`/`.dylib`) native C++17
  bridge loaded via zero-NuGet P/Invoke (`NativeScriptRuntime`), embedding two permissive
  MIT-licensed scripting runtimes strictly isolated inside the plugin binary:
  - **CfxLua 5.4** (`citizenfx/lua`, commit `60c8150` of the retired `grit-power` branch, **MIT License**): GLM-free C Lua
    5.4 runtime with native `LUA_TVECTOR` (`vector2`/`vector3`/`vector4`/`quat`) and
    compile-time JOAAT backtick literals, running under per-resource memory quotas,
    instruction/wall-clock watchdogs, and OS-API sandboxing. Since 2027-01-01 `build_script` compiles copies of its `lgc.c` and
    `ltable.c` with a few lines more, so that a loop with `pairs` goes on when the key that it stands on was taken out. The original stays as it came.
  - **QuickJS-ng** (`quickjs-ng/quickjs`, tag `v0.18.0`, **MIT License**): lightweight
    ES2023 JavaScript runtime running under `JS_SetMemoryLimit`, stack cap, and interrupt
    watchdogs. Since v2.16.1 `build_script` compiles a copy of its `quickjs.c` with a few lines
    more, that only ask more often whether the time of a script is over. Since v2.28.1 a few more stop the work in time when there is
    no memory left. The original stays as it came.
  - All C# manifest/config parsers (`ManifestParser`, `ServerCfgParser`), ACE engine
    (`AcePermissionService`), sliding token-bucket `EventRateLimiter`, RFC MessagePack
    codec (`MessagePackCodec` / `scarlett_msgpack.h`), dependency graph / conflict
    detector, and opt-in `resources/scarlett-compat/` layer are 100% original Apache-2.0
    clean-room implementations (zero GPL/LGPL/source-available code copied).

Opus 48 kHz Voice Router & Persistent Player Blocks (Tanda 30 part 1 / v2.3.0):
- 2026-12-14: Added SNET2 binary `VoiceOpusFrame` (`0x15`, `Snet2Caps.VoiceOpus48k`)
  routing and persistent per-player `VoiceBlockStore` (`data/voice_blocks.json`,
  `/api/voice/blocks`, `/api/voice/block`) on `ScarlettServer.Core` — 100% clean-room
  Apache-2.0 C# (.NET 8, 0 NuGet) interoperating with `libopus` (BSD-3-Clause, `xiph/opus`
  `v1.5.2`) isolated on the client inside `scarlett_opus.dll`.

In-Launcher Whitelist Access Requests (Tanda 39 / v2.3.1):
- 2026-12-14: Added clean-room `WhitelistRequestService` (`data/whitelist_requests.json`)
  and `/api/whitelist/request`, `/api/whitelist/status`, `/api/admin/whitelist/requests`,
  `/api/admin/whitelist/requests/resolve` endpoints in `ScarlettServer.Core` (0 NuGet).

Hub v0.4.0 Signed Heartbeats, Opt-In Banlist & LAN Discovery (Tanda 40 / v2.4.0):
- 2026-12-14: Added `HubIntegrationService` (persistent server Ed25519 identity
  signing public heartbeats, opt-in `GlobalBanlist` verification, optional Hub identity
  attestation verification on `/api/join`) and UDP `LanDiscoveryResponder`
  (`SCARLETT_LAN_DISCOVER_V1`) in `ScarlettServer.Core` (100% Apache-2.0, 0 NuGet).

Entity registry (F2 / v2.5.17):
- 2026-12-22: Conceptual review of how other projects decide who owns each shared entity:
  OneSync (`citizenfx/fivem`, source-available), VI-MP (GPL-3.0) and AmericasM
  (AGPL-3.0). Ideas considered: one owner with a growing epoch, candidates that already
  hold the entity, zones kept by whoever arrived first, sender time in each pose and
  separate budgets for traffic. The registry, the wire format, the simulator, the bots
  and the limits are an original Apache-2.0 implementation. The limits come from our own
  measurements. No code, text, constants or assets were copied.

Console completion (v2.5.21):
- 2026-12-23: The behaviour (Tab goes through the options, the usage is shown while writing) follows
  what players know from the Minecraft chat and from command shells. `ConsoleInput/*`,
  `ConsoleLineEditor` and `MainWindow.Console.cs` are an original Apache-2.0 implementation (0 NuGet).

Agreed cipher, delivery by turns and anti-cheat record (v2.5.23):
- 2026-12-23: AES-256-GCM comes from `System.Security.Cryptography.AesGcm` of .NET (NIST SP 800-38D; the test vectors
  are the public ones of that document). No package was added.
- 2026-12-23: Conceptual review of how other projects share out the traffic: OneSync (`citizenfx/fivem`,
  source-available), VI-MP (GPL-3.0) and AmericasM (AGPL-3.0). Ideas considered: cells of the map, a budget of bytes
  for each player in which whoever waits goes first, and less frequency with distance. Discarded: culling by the camera,
  sending from several threads, delta snapshots, divided ticks and fixed maximums.
- 2026-12-23: Conceptual review of the movement checks of VI-MP and AmericasM. Ideas considered: a list of arrivals that the
  server itself caused, a pause when leaving a vehicle, and one record for each rule. Discarded: expelling, moving the
  player back and the acceleration rule. The limits come from our own recorded sessions.
- `DeliveryPacer`, `SpatialGrid`, `Snet2PacketCipher`, `AntiCheatRecorder` and the rest are an original Apache-2.0 implementation. No code,
  text, constants or assets were copied.

Resources in the client (v2.5.23):
- 2026-12-23: Conceptual review of FiveM (`citizenfx/fivem`, source-available), VI-MP (GPL-3.0) and AmericasM (AGPL-3.0):
  which functions a resource expects and how they behave, how the events wait their turn, how shared state is written and
  how files are kept by digest. The names of the functions are those of FiveM, so that its resources are recognized.
  The engine (`resource_vm.cpp`, `resource_prelude.h`), the channel (`Snet2ScriptWire`) and `ScriptWorld` are an original
  Apache-2.0 implementation. No code, text, constants or assets were copied. `scarlett_script` still embeds CfxLua 5.4
  and QuickJS-ng, both MIT, as described above.

Full synchronization (v2.5.24):
- 2026-12-23: Conceptual review of FiveM (`citizenfx/fivem`, source-available), VI-MP (GPL-3.0) and AmericasM (AGPL-3.0).
  Ideas considered: the damage goes to the owner of the victim and the server may refuse it, counters instead of notices for
  what may be lost, and a list of what is worth synchronizing. Discarded: the network nodes of the game. The police of a
  wanted player belonging to its own game, in any cell, is our own rule. `LiveHub`, `Snet2LiveWire` and `BotDouble` are an
  original Apache-2.0 implementation. No code, text, constants or assets were copied.

Clothes piece by piece (v2.5.25):
- 2026-12-23: Conceptual review of VI-MP 0.3.8 (GPL-3.0, commit `d612a6c3`). Idea considered: telling what the character really
  wears, each piece with its variant. The format is an extension of our own message. No code, text or constants were copied.

Dents, pushed objects and crashes (v2.5.26):
- 2026-12-24: Second conceptual review of VI-MP 0.3.8 (GPL-3.0, commit `d612a6c3`). Ideas considered: sharing the shape of the
  body of a vehicle, and letting whoever is about to hit an empty vehicle have it a moment before. The messages, the limits,
  what the server keeps and its checks are our own. `LiveShape`, `LiveHub.Shapes` and `FullSyncParts` are an original Apache-2.0
  implementation. No code, text, constants or assets were copied.

Traffic quotas and blows (v2.5.27):
- 2026-12-24: Conceptual review of VI-MP 0.3.9-beta.1 (GPL-3.0). Idea considered: a blow travels with the animations of whoever gave
  it. The limits of the traffic, giving the place of what is far to what is near, and never handing a vehicle back to whoever gave
  it up come from the logs of our own sessions. No code, text, constants or assets were copied.

Compatibility with resources of FiveM and VI-MP (v2.6.0):
- 2026-12-26: Conceptual review of FiveM (`citizenfx/fivem` and `citizenfx/cfx-server-data`, source-available) and VI-MP (GPL-3.0),
  and of the public documentation of `oxmysql` and `mysql-async`. Taken: the names of functions, events and exports, and how they
  behave, so that a resource finds what it expects. The database client follows the public documentation of the MySQL protocol.
  `ResourceDialect`, `ManifestRunner`, `Door`, `Services/Database/*`, `BaseResources/*`, `ScriptWorld.*`, `Services/Import/*`, `resource_compat.h` and `tools/compat` are an
  original Apache-2.0 implementation. No code, text, constants or assets were copied, and no resource of others is included.

Taking the car of another player (v2.6.2):
- 2026-12-27: Conceptual review of VI-MP 0.3.9 (GPL-3.0). Idea considered: the server tells whoever drove, and their own game takes
  them out. The checks of the server, keeping the wheel for whoever takes it, freeing the seat of a silent connection and the rates of
  `/synchz` are our own and come from the logs of our own sessions. No code, text, constants or assets were copied.

The bazaar (v2.8.0):
- 2026-12-27: The resources of the bazaar are the work of their authors, each one under its own licence. The server includes none:
  its owner chooses them, and they are downloaded from the hub. Author and licence are shown before installing. Putting them in a
  group folder (`[bazaar]`) follows the way in which FiveM orders resources. `Services/Bazaar/*` is an original Apache-2.0 implementation.

The official scripts (v2.9.0):
- 2026-12-27: `bazaar/scarlett-*` are original Apache-2.0 resources, written for the functions that Scarlett has. The ideas of a garage,
  of races through points, of a party of players and of a list of checks are common to many games. No code, text or assets of others are included.

The garage with its page, and the phone (v2.11.0):
- 2026-12-28: `bazaar/scarlett-phone` and the page of `bazaar/scarlett-garage` are original Apache-2.0 work. The drawings of the cars and
  the icons were made for them: nothing of the game is included. A phone where other resources put their applications is a common idea;
  from `vimp-phone` (VI-MP) only its key, M, was considered. The font is the one that Windows has (Bahnschrift), and it is not included.
- 2026-12-30: in `scarlett-phone` 1.3.0 the page of an application goes to the screen of the phone of the game. The numbers of `DRAWINGS`
  are names of drawings that the game already has, read from it while it ran. No drawing is included.
- 2026-12-31: `scarlett-bank`, `scarlett-contacts` and the pages of `scarlett-groups` and `scarlett-races` are original Apache-2.0 work, with
  their icons. `qbcore-framework/qb-phone` (GPL-3.0) and `esx-framework/esx_core` (GPL-3.0) were read to know what players expect from a phone
  and how those two keep the money. No code, text or drawing of them is included.

Resources in JavaScript, and templates (v2.16.1):
- 2026-12-31: the documentation of FiveM and `data/shared/citizen/scripting/v8/main.js` and `timer.js` of `citizenfx/fivem`
  (source-available) were read to know the names that a resource expects (`on`, `onNet`, `emit`, `emitNet`, `exports`, `setTick`) and what
  each one promises. `native/ScarlettScript/resource_js.cpp` and `resource_js_prelude.h` are original Apache-2.0 work.
- `templates/`: original Apache-2.0 work, with its pages. What somebody makes with `/resource new` belongs to them.

ESX and QBCore (v2.15.0):
- 2026-12-31: ESX (`esx-framework/esx_core`, commit `03c3fc7c`, GPL-3.0), QBCore (30 repositories, `menuv` and `progressbar` of the
  organization `qbcore-framework`, today `qbcore-fivem`; `qb-core` at commit `9b3cddc`, GPL-3.0) and PolyZone (`mkafrin/PolyZone`, commit
  `0f90030`, MIT) are run as they come, only in our test bench, to find what they miss here. Nothing of them is in this repository, in its
  releases or in our hub. `tools/compat/frameworks.json`, that goes inside the program, only has their addresses, their commits and a checksum: when the owner of
  a server asks for one, that server downloads it from the repositories of its authors on GitHub, with its license, and nothing in it is changed.
  Which resources belong together is what the recipe of `qbcore-framework/txAdminRecipe` and the documentation of ESX say.
  `tests/InteropHost/FrameworkStory.cs` and `story/*.lua` are our own and only call what those resources offer to others.
- 2026-12-31: `citizenfx/fivem` (source-available) and its documentation were read for the order in which resources and their threads start,
  what a nil or a text means where a number goes, and which file goes to the client. `native/ScarlettScript/resource_fivem.h`,
  `ScriptWorld.FiveM.cs` and `Services/Database/MissingTables.cs` are original Apache-2.0 implementations.

The new look of the phone, and the loading screen (v2.17.0):
- `html/kit.woff2` in `bazaar/scarlett-*` is a part (Latin letters, weights 400 to 800, widths 75 to 100) of Roboto, copyright 2011 The Roboto
  Project Authors (https://github.com/googlefonts/roboto-classic), SIL Open Font License 1.1 (https://openfontlicense.org). It was made from the
  variable font of `google/fonts`. It has no reserved font name.
- `dusk.webp` and `night.webp`, in `bazaar/scarlett-phone/html` and `bazaar/scarlett-loadscreen/html`, come from a photograph of Miami taken
  from Dodge Island on 2019-01-01 by Joe deSousa, released under CC0 1.0 (https://creativecommons.org/publicdomain/zero/1.0/):
  https://commons.wikimedia.org/wiki/File:Miami_Sunset_(45863661094).jpg. We changed its colours and lit its windows.
- The order of the menus of GTA VI (what is chosen is white, titles in narrow capitals, the keys at the bottom) was seen in the game and in the
  public documentation of VISE (`letilav0/VISE`, `docs/ui`, MIT). No image, font or file of the game or of VISE is included.
- `scarlett-loadscreen` is original Apache-2.0 work. `vimp-loadscreen` (VI-MP, GPL-3.0) was read to know what a loading screen offers to the
  owner of a server: title, text, pictures, tips and links. No code, text or picture of it is included.

The chat with a page (v2.18.0):
- `BaseResources/chat` is original Apache-2.0 work. `system-resources/chat` of `citizenfx/fivem` (source-available) and the resource `chat` of VI-MP
  (GPL-3.0) were read for the names of their events and for what players expect: the arrows for what was sent before, PageUp and PageDown, and
  three ways of being seen. How Tab and the arrows choose is the one of our own console. No code, text or style of them is included.
- `html/kit.woff2` is the same part of Roboto as above (SIL OFL 1.1).

The core, the administration, the city and roleplay (v2.19.0):
- `BaseResources/scarlett`, `BaseResources/admin`, `bazaar/scarlett-city` and `bazaar/scarlett-roleplay` are original Apache-2.0 work. What ESX and
  QBCore (GPL-3.0) offer to a server was compared, system by system, to know what players and owners expect: jobs with ranks and bosses, a fund,
  duty, bills, gangs, hunger and thirst, and orders for the staff. No code, text, price list or drawing of them is included.
- `bazaar/scarlett-city/clothes.lua` has the numbers of the clothes that GTA VI already has, with names of ours. It comes from the catalogue of
  the character menu of Scarlett (`WardrobeCatalog.h`). No model or texture is included.
- `BaseResources/scarlett/html/kit.woff2` is the same part of Roboto as above (SIL OFL 1.1).

The list of players and the applications of the phone (v2.20.0):
- `BaseResources/playerlist`, `BaseResources/scarlett/money.lua` and the pages of the phone are original Apache-2.0 work. Their drawings are SVG paths
  written for them. `html/kit.woff2` is the same part of Roboto as above (SIL OFL 1.1).

The posture of the players and what each line carries:
- 2027-01-01: Conceptual review of how FasterMP (GPL-3.0) spends the network. Ideas taken: the real posture of each player for whoever is near, a short
  number instead of the name, saying once what almost never changes, silence of whoever stands still, and a budget that follows the line of each
  player. The format, the distances, the turns and the budget are ours and were measured with our own load test. Original Apache-2.0 work in
  `Snet2BodyPose.cs`, `LiveHub.Poses.cs`, `Snet2Motion.cs`, `AppearanceBook.cs` and `LinkBudget.cs`. No code or text of it is included.

The libraries of FiveM as they come (2027):
- 2027-01-01: `ox_lib` 3.43.2 (LGPL-3.0, with `cfxlua-require` 1.0.2, MPL-2.0), `ox_inventory` 2.48.3 (GPL-3.0), `ox_target` 1.18.1 (MIT), all of
  `overextended`, and `pma-voice` (`AvarianKnight/pma-voice`, commit `6c9d96e`, MIT) are run as they come, only in our test bench, to find what they
  miss here. Nothing of them is in this repository, in its releases or in our hub: `tools/compat/libraries.json` only has their addresses and checksums.
  `resource_modules.h` of `native/ScarlettScript`, `FrameworkStory.Ox.cs` and `story/ox*.lua` are our own. What each name has to answer comes from how
  those resources call it and from the public documentation of CfxLua and of FiveM.

The care of a server (2027):
- 2027-01-01: Posture of the characters of the street and radio of the vehicles, from a conceptual review of FasterMP (GPL-3.0). Taken: that only whoever moves
  a character tells its posture, to those who are near, and that one station exists only once in each game. Ours: how the server shares it out by distance and by
  crowd (`LiveHub.Poses.cs`), and that the song goes with the moment in which it began. Original Apache-2.0 work; no code is copied.
- 2027-01-01: Conceptual review of how FasterMP (GPL-3.0) is administered. Ideas considered: going over the settings without starting, naming
  the one that has a letter wrong, saying which rule decides a permission, and a test that compares the documents with the program.
  `ServerConfigCheck.cs`, `DataFile.cs`, `AcePermissionService.Explain` and `ServerDocsTests.cs` are original Apache-2.0 work.
- `test_ace` is the name that FiveM gives to that order. Which functions of the clock a script expects comes from the documentation of FiveM.
- The copy of a database in use follows the public documentation of SQLite (Online Backup API, `PRAGMA quick_check`), and which orders end a
  transaction, the one of MySQL (statements that cause an implicit commit). `SqliteCopy.cs` and `SqlImport.cs` are original Apache-2.0 work.
- `WebGate.cs`: the reserved ranges are the ones that IANA publishes (RFC 6890 and the registries of IPv4 and IPv6). Original Apache-2.0 work.

The restart (2027):
- `txAdmin:events:scheduledRestart` and `txAdmin:events:serverShuttingDown` are the names that ESX and QBCore listen to, to save before the server
  closes. FasterMP (GPL-3.0) was read for the idea of ending with a code when a service opens the program again. Original Apache-2.0 work.

Whether people can enter (2027):
- `Services/Ports`: the orders to the router follow the public documents of UPnP (UPnP Forum / OCF: Device Architecture 1.1, WANIPConnection:1 and :2).
  How FasterMP (GPL-3.0) opens its ports was read for its ideas: a lease of an hour, one for ever when the router has no other, not touching what
  the owner opened by hand, and knowing CGNAT by the outside address. The ranges are of RFC 1918, 3927, 6333 and 6598. Original Apache-2.0 work.
- `Services/Downloads`: pieces of a file as RFC 9110 describes them (Range, If-Range). From reading FasterMP (GPL-3.0), the idea of a limit for each
  player and another for the whole server, with the big files going on from where they were cut. The numbers are ours. Original Apache-2.0 work.
- One key for each server: from comparing with FasterMP (GPL-3.0), the idea that the directory gives the key by which the game knows the server, and that
  who joins signs for which server it is. The text that is signed and the way to go on with the versions from before are ours. Original Apache-2.0 work.
- 2027-01-01: Voice, from a conceptual review of FasterMP (GPL-3.0): a limit of voices for each listener, and a whisper and a shout. Ours: who keeps their
  place and who takes it, channels and calls that only the server and its resources give, the byte that says how far a voice goes, and the resource
  `voice` and the calls of `scarlett-contacts`. The names `NetworkSetTalkerProximity` and the others are the public ones of FiveM. No code was copied.

Cars that stay (2027):
- 2027-01-01: Conceptual review of FasterMP (GPL-3.0): cars that are nobody's wait for whoever comes, and a resource may keep cars that only
  exist while somebody is near. Taken: both ideas, and its limits of 256 left cars, and of 1024 places for a resource and 4096 in all. Not
  taken: keeping them only in memory, and for half an hour. How long they stay, how many fit together, the file, telling the new owner how the
  car was before believing it and what happens to one that is taken are ours. `EntityRegistry.Parked.cs`, `ParkedCar.cs`, `LiveHub.Kept.cs` and
  `ScriptWorld.Parking.cs` are original Apache-2.0 work. No code or text of it is included.

Gestures (2027):
- The numbers of the scenes of the game in `bazaar/scarlett-gestures/list.lua` and in `native/ScarlettScript/resource_gestures.h` come from the
  list of **Kerosene** (https://github.com/ACDevkit/Kerosene, **MIT License**, Copyright (c) 2026 ACDevkit and the Kerosene contributors), read
  through the copy that FasterMP (GPL-3.0) keeps. Which scene looks like each animation of GTA V, the names, the two languages and all the code
  are original Apache-2.0 work. The names of GTA V are the public ones that the resources of FiveM write.
- MIT License of Kerosene: permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated
  documentation files (the "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy,
  modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished
  to do so, subject to the following conditions: the above copyright notice and this permission notice shall be included in all copies or
  substantial portions of the Software. THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT
  LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT
  HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN
  CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.

- 2027-01-01: conceptual review of **FasterMP** (GPL-3.0) for the shops of the game. One idea was taken: that a server closes them, sets prices and hears
  about each bite. Who may set what, the limits, and how hunger counts it are ours. `ScriptWorld.Shops.cs` is original Apache-2.0 work. No code
  or text of it is included.
- 2027-01-01: conceptual review of **FasterMP** (GPL-3.0) for the systems of the story. Taken: the idea that a server switches them by name, and the
  names, which are data of the game. That off wins between two resources, and the limits, are ours. `ScriptWorld.Story.cs` is original Apache-2.0
  work. No code or text of it is included.
- 2027-01-01: conceptual review of **FasterMP** (`larp-net/src/world_sync.rs` and its server, GPL-3.0) for the doors of the buildings. Taken: the idea
  that a door has the same number in every game, that only a player next to it may say that it is open, and that a broken one lasts while there is
  somebody around. The rules by place and by player, the shared states and the limits are ours. `ScriptWorld.Doors.cs` is original Apache-2.0
  work. No code or text of it is included.
- 2027-01-01: conceptual review of **FasterMP** (`apps/sixm-server/src/weather.rs`, GPL-3.0) for the weather that changes by itself. Taken: the idea
  of a cycle of the server and of a change that is told with where it is, for whoever comes in halfway. The steps from fine to storm, the fog of the
  dawn and the times are ours. `LiveWeather.cs` is original Apache-2.0 work. No code or text of it is included.
- 2027-01-01: conceptual review of **FasterMP** (its `traffic-cleanup` resource, `mods/sixm/src/npcs.rs` and the zones of its server, GPL-3.0) for the
  traffic that gets stuck and for the dimensions without people. Taken: the idea that only what nobody has near goes away, and that a jam goes
  sooner than one car alone. Undoing each queue from its front, one at a time, and the traffic, people and police of each dimension are ours.
  `EntityRegistry.Streets.cs` and `ScriptWorld.Population.cs` are original Apache-2.0 work. No code or text of it is included.


What the resources may ask for (2027):
- 2027-01-01: Conceptual review of FasterMP (GPL-3.0). Ideas considered: texts in files for each language, a limit for each event that the resource
  puts, state that only its player receives, and what each resource spends. `ScriptWorld.Tools.cs`, `resource_helpers.h` and `Scarlett.t` are
  original Apache-2.0 work. Which helpers of FiveM were missing, and what they answer, comes from its public documentation.
- `MySqlToSqlite.Columns.cs`, `SqliteSession.Columns.cs` and `SqliteFunctions.More.cs`: what each order and each function does follows the reference
  manual of MySQL 8.0, and how a table is made again with other columns, the public documentation of SQLite. Original Apache-2.0 work.
- `ScriptWorld.Sockets.cs`: RFC 6455. In JavaScript, the names are the ones of the WebSocket of the browsers (WHATWG) and of the `ws` package (MIT),
  that is not included. Original Apache-2.0 work.
- `BaseResources/target` and `Scarlett.target`: from reading FasterMP (GPL-3.0), the idea that the server looks again at the place, the distance and
  the pace, and a limit for each resource and for all. The names, what they take and what they give back are the ones of `ox_target` 1.18.1 and
  `qtarget` (MIT, `overextended`) and of `qb-target` (GPL-3.0, `qbcore-framework`), so that what was written for them runs here. The code, the page
  and how it is chosen, with the wheel and without taking the mouse, are original Apache-2.0 work.
Entering by one port and with a code (2027), in `Services/Passage`, `Services/Meet`, `ScarlettUdpRelay.Passage.cs` and `ServerApiHost.Invite.cs`:
- From reading **FasterMP** (`net/meet.rs`, `net/client.rs`, GPL-3.0): the idea that a service introduces both sides so that each one opens its own
  router, and that the code which is shared comes from the key of the server. It is ours that the web of the server also goes by the port of the game,
  encrypted, with its own control of speed; how a code is made and how a mistake in it is noticed; who may know which addresses; and the notices.
- Public documents: RFC 8489 and RFC 5769 (STUN), RFC 9002 (the ideas with which QUIC notices what was lost), RFC 5869 (HKDF). The cryptography is the one of
  .NET (ECDH P-256, HKDF, AES-256-GCM) and the Ed25519 that this repository already had. No code of others.
- `stun.cloudflare.com` and `stun.l.google.com` are public services of Cloudflare and Google. They are only asked for the own address. See `docs/PRIVACY.md`.

- 2027-01-01: `ScarlettPlaceObject`, `ScarlettPlacePed`, `ScarlettAttachObject` and `ScarlettStartFire`: from reading FasterMP (GPL-3.0), the ideas that each game makes
  its own copy of what is near, that those people do not move and cannot be hurt, and a limit for each resource and for all. How it is shared (state by
  squares of 128 metres), the names and the code are original Apache-2.0 work.
- 2027-01-01: `ScarlettAttachPlayer` and the `/carry` of `scarlett-roleplay`: from reading FasterMP (GPL-3.0), the ideas that the other one is asked first,
  that who is carried hangs from the body and not from a bone, and that it ends by itself if they get apart. The rules, the names, the places and the code
  are original Apache-2.0 work.
- 2027-01-01: the cash machines of `scarlett-bank`: the names of the three models of the map come from the data of Kerosene (MIT, Copyright (c) 2026 ACDevkit
  and the Kerosene contributors), read through FasterMP (GPL-3.0). The page, the rules and the code are original Apache-2.0 work.
- 2027-01-01: `scarlett-heists`: from reading FasterMP (GPL-3.0), the ideas that a robbery ends when who robs goes away, that the shop and the player rest after
  it, and a limit of how many at once; and one fact, the number of the bag that this game puts on a back. The bag that falls, the times, the search of a body and
  the code are original Apache-2.0 work.
- 2027-01-01: the camera that comes down from the sky when a player enters (`screen_client.lua`) takes from **FasterMP** (GPL-3.0) the idea and the four heights
  that it saw work in the game (1000, 550, 300 and 45 metres). The times, the rules of when it does not show and all of the code are ours.
- 2027-01-01: Maps of objects. From reading FasterMP (GPL-3.0), the idea that a resource carries a file with objects of the game that exist only near
  the player, checked in both sides. The format, its words, the limits, the builder and `MapFile.cs` are original Apache-2.0 work. No code or text
  of it is included.
- 2027-01-01: Hidden pieces and parts of the city in those same files: the facts of the game are in the notice of ScarlettLauncher.
- 2027-01-01: Sounds of the resources. `SoundFile.cs` reads the Ogg and Opus of RFC 3533, RFC 6716 and RFC 7845, and the WAV of its public description. The
  resource `sounds` answers to the public names of the exports of xsound and of the events of interact-sound, so that the scripts that call them work. Only
  the names are theirs: neither their code nor their pages were read or included. The bell of `scarlett-lab` was made here, with a formula.
- 2027-01-01: Drawings of the resources. `PictureFile.cs` reads the PNG of its public specification (W3C). The facts of the game are in the notice of ScarlettLauncher.
- 2027-01-01: Models of the resources. `GltfReader.cs` reads the glTF 2.0 of its public specification (Khronos Group), and `PngImage.cs` the PNG of its own (W3C).
  From FasterMP (GPL-3.0), the idea that a resource brings a model as numbers that are checked in both sides, and the facts of how many corners and faces
  fit in a piece. The format, the converter, the cut in pieces, the boxes of collision and the join of the pictures are original Apache-2.0 work.
- 2027-01-01: The resource `photos` answers to the public names of screenshot-basic (Cfx.re), as its README describes them. The code is ours.
- 2027-01-01: The phone in the hand of the others. From FasterMP (`docs/modding/game-phone.md`, `mods/sixm/src/phone_held.rs`, `puppets.rs`, GPL-3.0), the facts: which states of the phone are which, that the functions of the phone work on the body of another player, and that the game ends it at times. The resource `heldphones`, that shares it in the state of the player, is ours.
- `bazaar/scarlett-races` 2.0: from reading FasterMP (GPL-3.0), the ideas of a world for each race, a place for each racer at the start, going back to the
  last point, and ghosts in both ways that become solid only when they are apart. How the places are made, with the way of whoever recorded the track,
  the rules of the server, the page and all the code are original Apache-2.0 work.
- `bazaar/scarlett-races` 2.2: from reading FasterMP (GPL-3.0), the ideas of tracks in the air with points that are spheres, a sprint to the mark of the map
  and a person at the start of a track. The start that is passed on the move, the lap that closes by itself, how the server looks at who moves, the ring, the
  menu and all the code are original Apache-2.0 work.
- `/lab functions` and `docs/compat/FUNCTIONS.md`: from reading FasterMP (GPL-3.0), the idea of saying of each function whether somebody has seen it
  in the game. The list, the walk through it and the table are our own.
- `bazaar/scarlett-safezones`, `scarlett-territories`, `scarlett-events` and `scarlett-daily`: from reading FasterMP (GPL-3.0), the ideas of a safe zone
  around the owner, a minute without rivals to take a territory, an event each so many minutes that takes turns, and three things a day that are the same
  for everybody. Who is not protected after a fight, what they pay, the zones that any resource can have and all the code are original Apache-2.0 work.
- `/resource test`: from reading FasterMP (GPL-3.0), the idea that an author tries a resource with players that do not exist, without the game and
  without building anything. The world apart, the kit, what is read without running and all the code are our own.
- Places with less traffic or fewer people (`ScriptWorld.Population.cs`, `EntityRegistry.Streets.cs`): from reading FasterMP (GPL-3.0), the idea that
  a resource empties one place and not the whole dimension. The list, its limits, who refuses what appears there and the code are our own.
- 2027-01-01: characters with tasks from the server (`ScarlettPedTasks`). From reading FasterMP (GPL-3.0), which tasks a resource wants to give, and that
  the game that drives the vehicle should move the character too. From reading FiveM (OneSync), that the task of a character is part of its state, and how
  `GetPedScriptTaskCommand` and `GetPedScriptTaskStage` answer. The chain of steps, who goes on with it, what is checked and all the code are our own.
- `--mcp` (`Services/Mcp`): from reading FasterMP (GPL-3.0), the idea that an assistant starts the server of an author and writes in
  its console. Ours is the same program and not a script of Python beside it, and it also has the guides, the functions, the templates and the tests.
  The protocol is written from the public specification of the Model Context Protocol, versions 2026-07-28 and 2025-11-25.
- `bazaar/scarlett-try`: from reading FasterMP (GPL-3.0), the idea of calling a function of the game from the console of an author. Ours takes a line of
  Lua, in the game or in the server, and only from an admin.
- `PlayerNames`, `/w` and `/r`, and hiding words in the chat: the idea that a server needs them, from the same reading. The rules are ours.
- 2027-01-01: entering by IPv6 (`Ipv6.cs`, `ScarlettUdpRelay.Six.cs`). FasterMP (GPL-3.0) can connect to an address of IPv6 written by hand. Ours also finds it
  with the code, the hub checks it, and it goes through the launcher so that the plugin does not change. The ranges are the ones of RFC 4291, 3056 and 4380.
- `bazaar/scarlett-gestures/motions` and `bazaar/scarlett-lab/motions`: written by `tools/motions/make.py` of this repository, without recording anybody and
  without a clip of any game or library. From reading FasterMP (GPL-3.0), the ideas that an author brings movements of their own and that two people begin one at the
  same moment. The file is BVH, whose format is public; the one of FasterMP is another one and is not read.
- `BotRoute.cs`, `BotRouteRecorder.cs` and `BotReplay.cs`: from reading FasterMP (GPL-3.0), whose bot can walk a path taken from the records of a game, the idea
  that what a person did can be tried again without that person. Ours keeps what the game said, whole, in a file of our own.
- `ScriptWorld.StreetPeople.cs`, `ScriptWorld.CitySeats.cs`, and `street.lua` of `bazaar/scarlett-roleplay`: from reading FasterMP (`traffic.*`, `traffic_ops.rs`, `body_search.rs`,
  `sit_watch.rs`; GPL-3.0), the ideas that a resource asks for the cars of the street near a place, that one is held only for a while, that a body is searched once, and that a
  place of the map has one owner. The lists of steps, who arbitrates, the limits and the code are ours.
- `bazaar/scarlett-postals`: the idea of short codes on the map that people say is the one of the servers of FiveM. From `nearest-postal` (MIT, DevBlocky) come only the names
  of its exports, the setting `postal_file` and the format of its file, so that what is written for it works. None of its code nor of its codes is here. From reading FasterMP
  (GPL-3.0, `map_numbers.rs`, `docs/modding`), the idea of numbers that are fewer with the map far away, and how far the map goes. How a code comes from its place, that it is only
  where the game has streets, who says it, the way, the corner of the screen and all the code are our own.
- 2027-01-01: `money_client.lua` of the base resource and `bazaar/scarlett-garage`: from reading FasterMP (GPL-3.0, `money_hud.rs`, `owned_cars.rs`, `docs/dev/game-money.md`), the ideas
  that the counter of the game is covered while ours is there and that what the game changes by itself when it loads is not a purchase. What is kept of a car, who may say
  it, the mark on the map and all the code are our own.
- 2027-01-02: the image of Docker is made on `mcr.microsoft.com/dotnet/runtime:10.0` (Microsoft, MIT; Ubuntu 24.04 inside) and adds the packages `libsqlite3-0` (public domain), `curl`,
  `tzdata` and `ca-certificates` of Ubuntu. The package for Linux brings the runtime of .NET 10 (MIT) inside of the program. The engine of the scripts has the C++ library of GCC inside,
  with its runtime library exception.
- 2027-01-02: Room for the traffic (`EntityRegistry.Room.cs`). From reading FasterMP (GPL-3.0), the idea that whoever makes a street keeps to what the games
  beside it can show. How much room each game has was measured in our own sessions. Original Apache-2.0 work.
- 2027-01-02: `BaseResources/character`, where each player makes their character. From reading `vimp-appearance` (VI-MP, GPL-3.0), the ideas that it is a page of a resource with the
  character in front, that it turns and comes closer with the mouse, and that the camera is let go when the resource stops. From reading FasterMP (GPL-3.0), that the people of the street go in groups with a
  search. That nobody is moved until the page is seen, what is kept, the looks by chance and all the code are our own. The numbers and the names of the clothes and of the bodies come from
  the lists that Scarlett Launcher already had, from the data of Kerosene (MIT, Copyright (c) 2026 ACDevkit and the Kerosene contributors).
- 2027-01-02: The arrests of `bazaar/scarlett-roleplay`: where the thirteen police stations of the map are comes from the documentation of AmericasM (AGPL-3.0). From reading FasterMP (GPL-3.0), the ideas that
  the state of the arrest of the game is cleared and that the agents leave the player alone for a while. Original Apache-2.0 work.
