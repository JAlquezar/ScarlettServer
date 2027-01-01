# Scarlett Server Host — Multiplatform Headless Deployment (`v2.1.0+`)

`ScarlettServer.Headless` runs natively on **.NET 8** with **0 NuGet dependencies** and **0 WPF/Win32 dependencies** on:
- **Linux:** `linux-x64`, `linux-arm64` (Debian/Ubuntu/Alpine/VPS/Oracle Cloud/Docker/Pterodactyl)
- **Windows:** `win-x64` (`ScarlettServer.Headless.exe` or `ScarlettServer.exe --headless`)
- **macOS:** `osx-arm64` (Apple Silicon), `osx-x64`

---

## 1. Quick Start from Source

```bash
dotnet run --project src/ScarlettServer.Headless/ScarlettServer.Headless.csproj -c Release -- --config ./data/server-config.json --preset freeroam
```

Publish self-contained single-file for Linux/macOS/Windows:
```bash
dotnet publish src/ScarlettServer.Headless/ScarlettServer.Headless.csproj -c Release -r linux-x64 --self-contained true -p:PublishSingleFile=true -o dist/linux-x64
dotnet publish src/ScarlettServer.Headless/ScarlettServer.Headless.csproj -c Release -r linux-arm64 --self-contained true -p:PublishSingleFile=true -o dist/linux-arm64
dotnet publish src/ScarlettServer.Headless/ScarlettServer.Headless.csproj -c Release -r osx-arm64 --self-contained true -p:PublishSingleFile=true -o dist/osx-arm64
```

Open Web Admin anywhere at `http://<host>:27020/admin` (strict CSP `default-src 'self'`).

---

## 2. Docker & Docker Compose

```bash
docker compose up -d --build
docker compose logs -f scarlett-server
```

---

## 3. Linux `systemd` Hardened Service

```bash
sudo useradd --system --home /var/lib/scarlett-server --shell /usr/sbin/nologin scarlett
sudo mkdir -p /opt/scarlett-server /var/lib/scarlett-server
sudo chown -R scarlett:scarlett /var/lib/scarlett-server
sudo cp deploy/scarlett-server.service /etc/systemd/system/scarlett-server.service
sudo systemctl daemon-reload
sudo systemctl enable --now scarlett-server
```

---

## 4. Pterodactyl Panel

Import `deploy/pterodactyl-egg-scarlett.json` as a `PTDL_v2` Egg, allocate TCP `27020` + UDP `27019`, and optionally set `SCARLETT_ADMIN_KEY`, `SCARLETT_RCON_PASSWORD`, `SCARLETT_PRESET`, and `SCARLETT_MODE`.

---

## 5. CLI Flags & Environment Variables

| CLI Flag | Env Variable | Description |
|---|---|---|
| `--config <path>` | `SCARLETT_CONFIG` | Path to `server-config.json` |
| `--profile <name>` | `SCARLETT_PROFILE` | Multi-instance profile under `profiles/<name>/` |
| `--preset <id>` | `SCARLETT_PRESET` | Apply `freeroam`, `rp-starter`, or `sandbox` |
| `--mode <mode>` | `SCARLETT_MODE` | `freeroam` or `roleplay`. Without it, a server that already exists keeps the one it has |
| `--http-port <port>` | `SCARLETT_HTTP_PORT` | HTTP API & `/admin` port (default `27020`) |
| `--udp-port <port>` | `SCARLETT_UDP_PORT` | UDP SNET2 relay port (default `27019`) |
| `--admin-key <key>` | `SCARLETT_ADMIN_KEY` | Enables `/api/admin/*` and `/admin` login |
| `--rcon-port <port>` | `SCARLETT_RCON_PORT` | TCP RCON port (default `27021`) |
| `--rcon-password <pwd>` | `SCARLETT_RCON_PASSWORD` | Password enabling TCP RCON listener |
| `--public-host <host>` | `SCARLETT_PUBLIC_HOST` | Public IP/hostname advertised to clients & master |
| `--server-name <name>` | `SCARLETT_SERVER_NAME` | Display server name |
| — | `SCARLETT_SUPERVISED` | `1` when something opens the program again after it ends (the service, the compose file and the script of the panel already say it). Then `/restart` and `ScheduledRestartMinutes` end it with code 75. Without it, the server closes and opens inside the same program |
| `--with-bot` | — | Spawn 3D test bot immediately on boot |
| `--stress-test [N]` | — | Run encrypted SNET2 load harness (2..128 clients) |
