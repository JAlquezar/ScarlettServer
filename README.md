# Scarlett Server Host

Standalone Windows server host & community master directory for **Scarlett Launcher** (FiveM-style server browser). Run it on a second PC, home server, or Windows VPS with either the dark desktop UI or `--headless` CLI mode.

- **Stack:** .NET 8 (`net8.0-windows`), WPF + `HttpListener`, zero external NuGet packages
- **License:** Apache-2.0 (`LICENSE` + `NOTICE.md`)
- **Version:** `0.1.0`

## Features
- **Public or Private Hosting:** Advertise on a Master Directory (`public`) or keep unlisted (`private` — joinable only by knowing the IP:port).
- **Password Protection:** Salted SHA-256 verification on `/api/join` (clients never see the hash or room code without the password).
- **Managed Relay Hosting:** Starts and monitors `menyoo-relay.exe --bind 0.0.0.0:<RelayPort>` for 6-character room codes.
- **Built-in Master Directory:** Toggle **Enable Master Directory** to make this instance act as a community hub (`/api/directory` + `/api/heartbeat`) for other servers.
- **Headless Mode:** `ScarlettServer.exe --headless [--config path\to\server-config.json]`

## Ports to Forward (Router / Windows Firewall)
- **TCP `27020`** (default `InfoPort`): Server browser `/api/info`, `/api/join`, `/api/directory`
- **UDP `27019`** (default `RelayPort`): Menyoo Co-Op relay traffic
- **UDP `7788`** (optional direct P2P): Gameplay traffic

> Note: On Windows, binding `http://+:27020/` for LAN/Internet access requires either running as Administrator once or adding a URL ACL:
> `netsh http add urlacl url=http://+:27020/ user=Everyone`
> Without it, `ScarlettServer` automatically falls back to `http://localhost:27020/` for local testing.

## Build & Run
```powershell
dotnet build ScarlettServer.csproj -c Release -o ..\build\ScarlettServer
..\build\ScarlettServer\ScarlettServer.exe
```
