# Scarlett Server without a window

The same server as the one of the panel, for a PC that is always on. It needs neither GTA VI nor a graphics card. Each way keeps everything in one folder: settings, resources, database and logs.

Open UDP `27019` in the router. TCP `27020` is the web page of the server and its panel: open it only if you want to use them from outside.

## Docker

```bash
curl -fsSLO https://raw.githubusercontent.com/JAlquezar/ScarlettServer/main/docker-compose.yml
echo "SCARLETT_ADMIN_KEY=$(openssl rand -hex 24)" > .env
docker compose up -d --no-build
docker compose logs -f
```

The panel is in `http://<address>:27020/admin`, with the key of `.env`.

| To | Write |
|---|---|
| Update | `docker compose pull && docker compose up -d --no-build` |
| Put a resource | `docker compose cp ./my-resource scarlett-server:/data/resources/`. If it does not start by itself, `/resource start my-resource` in the panel |
| Take the settings out | `docker compose cp scarlett-server:/data/server-config.json .` |
| Use the code of this folder | `docker compose up -d --build` |

The image is `ghcr.io/jalquezar/scarlett-server`, for Linux x64, with a tag for each version. It runs without privileges, as the user 10001, and writes only in `/data`. If you use a folder instead of the volume, give it to that user first: `sudo chown -R 10001:10001 <folder>`.

Until v2.28.1 the file `docker-compose.yml` used the folder `./scarlett-data`. If you have a server there, write `- ./scarlett-data:/data` in `volumes` before you start the new one.

## Linux without Docker

It brings .NET inside. It needs two libraries of the system: without the one of SQLite, the data is kept in files of text.

```bash
sudo apt install libsqlite3-0 libicu-dev
tag=$(basename "$(curl -fsSLI -o /dev/null -w '%{url_effective}' https://github.com/JAlquezar/ScarlettServer/releases/latest)")
curl -fsSLO "https://github.com/JAlquezar/ScarlettServer/releases/download/$tag/ScarlettServer-$tag-linux-x64.tar.gz"
curl -fsSL "https://github.com/JAlquezar/ScarlettServer/releases/download/$tag/SHA256SUMS.txt" | sha256sum --check --ignore-missing
sudo useradd --system --home /var/lib/scarlett-server --create-home --shell /usr/sbin/nologin scarlett
sudo mkdir -p /opt/scarlett-server
sudo tar -xzf "ScarlettServer-$tag-linux-x64.tar.gz" -C /opt/scarlett-server --strip-components=1
sudo cp /opt/scarlett-server/scarlett-server.service /etc/systemd/system/
sudo systemctl daemon-reload
sudo systemctl enable --now scarlett-server
journalctl -u scarlett-server -f
```

To update, stop the service, unpack the new version in the same folder and start it. What the server keeps is in `/var/lib/scarlett-server`.

## Pterodactyl and Pelican

Import `pterodactyl-egg-scarlett.json`. The installation downloads the last version and checks it. The server needs its port and another one of UDP: write the second in `UDP_PORT`.

## Servers for other people

`SCARLETT_HOSTED=1` keeps the owner of a server inside of it, and `SCARLETT_MAINTENANCE=1` opens only its administration. Both are in [docs/ADMIN_API.md](../docs/ADMIN_API.md#a-server-in-the-computer-of-somebody-else).

## From the code

With the SDK of .NET 8 or later, and a C++ compiler for the engine of the scripts:

```bash
bash native/ScarlettScript/build_script.sh
dotnet run --project src/ScarlettServer.Headless -c Release -- --config ./data/server-config.json
```

`tools/image-test/run.sh <image>` starts an image closed from every side and checks that it runs a resource in Lua and another in JavaScript, that it restarts and that it keeps its data.

## Options

All of them are in [SERVER.md](../docs/SERVER.md#without-a-window). There is no build for ARM or macOS yet: there it is used from the code, and we do not test it.
