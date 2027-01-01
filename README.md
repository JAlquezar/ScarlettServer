# Scarlett Server Host (`v2.16.1`)

Standalone, 100% original dedicated & community server host for **Scarlett Launcher**, licensed under **Apache-2.0**.

**Website:** https://scarlett.jalquezar.com · **Community and support:** [Discord](https://discord.gg/QuKAtzvj3Q)

[Privacy](docs/PRIVACY.md) ([en español](docs/PRIVACIDAD.md)) · [Report a security problem](SECURITY.md) · [Contribute](CONTRIBUTING.md)

- **Zero external NuGet dependencies** across `ScarlettServer.Core` (`.NET 8`), `ScarlettServer.Headless` (Linux `x64`/`arm64`, Windows `x64`, macOS `arm64`/`x64`), and optional Windows WPF Desktop UI.
- **Zero dependency on Menyoo or external mods** in core mode: uses `ScarlettUdpRelay` (async UDP peer relay built in C#), `PlayerDatabase`, `ModerationService`, `ServerModsService`, and `AdminCommandQueue`.
- **Does a dedicated 2nd PC need GTA 6 installed?** **No.** A dedicated server PC does **not** need the ~121 GB game files or a high-end GPU. It only needs Windows 10/11 + **.NET 8 Desktop Runtime** (or a self-contained build) and open TCP/UDP ports (or a virtual LAN such as Tailscale / ZeroTier).

---

## Features (`v1.0.0`)

1. **Original Native UDP Transport (`native-udp`)**: built-in async UDP peer relay (`ScarlettUdpRelay.cs`) tracking peer registrations and datagram forwarding without third-party binaries. (An optional `external-relay` adapter remains available if an admin chooses to wrap a custom executable.)
2. **Unique Player Registry & Persistent Stats (`data/players.json`)**: tracks `PlayerId`, `Username`, `AvatarColor`, `Bio`, known IPs, connection counts, cash, bank balance, level, XP, coordinates, and inventory across sessions.
3. **Server Required Mods (`server-mods/`)**: drop `.zip`, `.asi`, `.dll`, or `.luau` mods into `server-mods\`, scan SHA-256 checksums in one click, optionally enforce them at `/api/join` (returns `HTTP 428` with missing mods), and serve direct downloads via `/api/mods/download/{file}`.
4. **Moderation & Live Admin Panel**: kick online players, apply timed (`1h` / `24h`) or permanent bans by `PlayerId` and/or IP (`data/bans.json`), edit player cash/bank/level, give items, teleport coordinates, trigger entity spawn commands, and broadcast announcements via `/api/commands/poll`.
5. **FiveM-Style Community Master Directory**: hosts `/api/directory` + `/api/heartbeat` or publishes public servers to an external Master URL every 30 s.
6. **Roles, Whitelist, Priority Queue & Rate-Limiting (`v0.3.0`)**: per-player roles (`owner`/`admin`/`mod`/`vip`/`player`), whitelist authorization (`data/whitelist.json`), role-prioritized waiting queue (`HTTP 202`) when full, sliding-window IP rate-limiting (`HTTP 429`), daily rotated logs (`logs/server-yyyy-MM-dd.log`), separate admin audit trail (`logs/audit.log`), scheduled `.zip` backups of `data/`, and remote `/api/admin/*` endpoints secured by `X-Admin-Key`.
7. **Economy Item Catalog, Waypoints, Rich Identity & Discord Webhooks (`v0.4.0`)**: editable `data/items.json` catalog & `data/waypoints.json` with 1-click individual or mass teleport, rich server branding (`BannerUrl`, `RulesText`, `DiscordUrl`, `WebsiteUrl`), rotating global announcements & scheduled restart countdowns, plus zero-NuGet Discord Webhook embeds for start/stop/joins/kicks/bans.
8. **Real-Time World Sync, Modular Resources & 2nd-PC Deployment (`v0.5.0`)**: server-authoritative weather/clock/entity sync (`WorldSyncService` + UDP `SYNC:` / `PING` / `WORLD:` broadcasts in `ScarlettUdpRelay`), hot-reloadable `resources/<id>/manifest.json` packs with SHA-256 verification and safe distribution (`/api/resources`), multi-instance `--profile <name>`, auto-restart headless watchdog, and 2nd-PC startup Scheduled Task script generator.
9. **Embedded Web Admin Panel, Self-Updater & Load-Tested CI (`v1.0.0`)**: self-contained mobile/desktop Web Admin UI served on `GET /admin` (secured by `X-Admin-Key`), SHA-256 host self-updater (`ServerUpdater` with `--wait-pid` & rollback), automated `dotnet test` suite (including a 72-session concurrent load test), and self-contained `win-x64` single-file GitHub Actions CI/Release pipelines.
10. **Headless Multiplatform CLI & Containers (`v2.1.0`)**: run `ScarlettServer.Headless` natively on Linux/macOS/Windows, Docker Compose (`Dockerfile`), hardened `systemd`, or Pterodactyl (`deploy/`). Features Anti-Cheat v2, Lag Compensation, strict-CSP `/admin`, World Presets (`freeroam` / `rp-starter` / `sandbox`), Interactive Rules Gate (`/api/rules/accept`), TCP/HTTP RCON, Durable Webhooks, Staff Shifts/Approvals, `scarlett-core` modular economy, `StateBags`, `KVP`, and OS-native WAL SQLite3 persistence.
11. **Isolated Scripting Runtime & Resource VFS (`v2.2.0`)**: clean-room `scarlett.toml` + zero-execution `fxmanifest.lua`/`server.cfg` readers, Kahn dependency graph, file-watcher hot-reload, CLI validation (`--validate-resources`, `--conflicts`), declarative ACE permissions, clean sliding token-bucket event rate limits (`/api/events/trigger`), RFC MessagePack binary IPC (with native `vector2/3/4` & `quat` extensions), and per-resource isolated CfxLua 5.4 + QuickJS-ng VMs via zero-NuGet `scarlett_script` native library + `resources/scarlett-compat/`.
12. **Opus 48 kHz Binary Voice & Persistent Player Blocks (`v2.3.0`)**: routes binary `VoiceOpusFrame` (`0x15`) packets over encrypted SNET2 with Routing Bucket & 3D proximity/radio filtering and per-player persistent blocklists (`data/voice_blocks.json`, `/api/voice/blocks`, `/api/voice/block`).
13. **In-Launcher Whitelist, Signed Hub Heartbeats, Opt-In Banlist & LAN UDP (`v2.4.0`)**: `/api/whitelist/{request,status}` workflow, Ed25519 signed `ScarlettBackend v0.4.0` heartbeats, opt-in shared Global Banlist & Hub identity attestations on `/api/join`, plus zero-config `LanDiscoveryResponder` on UDP `27029`.
    ```bash
    dotnet run --project src/ScarlettServer.Headless/ScarlettServer.Headless.csproj -c Release -- --preset freeroam
    ```

## Make a resource

[docs/RESOURCES.md](docs/RESOURCES.md) makes one from nothing, with a page and an icon in the phone, and takes apart the official garage. En español: [docs/RECURSOS.md](docs/RECURSOS.md).

[docs/ROLEPLAY.md](docs/ROLEPLAY.md) explains the roleplay that comes with the server (`/mode roleplay`), and how to put ESX or QBCore instead with one button. En español: [docs/ROL.md](docs/ROL.md).
The official resources are in [bazaar](bazaar).

[docs/SERVER.md](docs/SERVER.md) has every order of the console, every setting of `server-config.json`, the options to start without a window, and the backups. En español: [docs/SERVIDOR.md](docs/SERVIDOR.md). Em português: [docs/SERVIDOR_PT.md](docs/SERVIDOR_PT.md).

## HTTP Endpoints

| Method & Route | Purpose |
|---|---|
| `GET /admin` | Self-contained HTML5 remote Web Admin panel (`X-Admin-Key`) |
| `GET /api/info` | Server metadata, transport mode, banner/rules/links, online count, required mods list |
| `GET /api/rules` | Server rules text and Discord/website links |
| `GET /api/items` | Editable server item catalog (`data/items.json`) |
| `GET /api/waypoints` | Saved server teleport waypoints (`data/waypoints.json`) |
| `GET /api/world/state` / `POST /api/world/sync` | Server weather, game clock & active synced entities |
| `GET /api/resources` / `/api/resources/download/{id}/{file}` | Modular SHA-256 resources & hot-reload distribution |
| `POST /api/admin/world` / `POST /api/admin/resources/reload` | Remote admin (`X-Admin-Key`) weather/time & resource hot-reload |
| `GET /api/mods` | Required/optional mods manifest and enforcement flag |
| `GET /api/mods/download/{fileName}` | Path-traversal-safe binary mod download |
| `POST /api/join` | Password SHA-256 auth, ban check, required mod enforcement, player upsert, session token |
| `GET /api/player/profile?playerId=...` | Synced player stats for this server (no IPs exposed) |
| `POST /api/player/sync` | Token-authenticated stats persistence |
| `GET /api/commands/poll?token=...` | Polls queued admin actions (kick, money, items, teleport, spawn, announce) |
| `GET/POST /api/admin/{status,role,whitelist,kick,ban,bans,unban,backup,bot}` | Token-protected (`X-Admin-Key`) remote administration & 3D test bot endpoints |
| `GET /api/directory` / `POST /api/heartbeat` | FiveM-style public community directory |

> **Built-in 3D Test Bot:** Pass `--headless --with-bot` on CLI or click **Spawn 3D Test Bot** in the **World** tab / `/admin` panel to simulate a live second player orbiting your coordinates at 20 Hz for solo 3D testing with `ScarlettNet.asi`.

## Build

```powershell
dotnet build ScarlettServer.csproj -c Release -o ..\..\_build\ScarlettServer
```
