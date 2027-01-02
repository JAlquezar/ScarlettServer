# Scarlett Server v2.29.0

El servidor completo, también en Linux: con Docker o con un paquete que no necesita instalar nada más. En Windows cambia poco. Úsalo con Scarlett Launcher v2.23.1 o posterior: no hay cambios en la red.

## Nuevo

- **Imagen de Docker:** `ghcr.io/jalquezar/scarlett-server`. Lleva el motor de scripts, los recursos de serie y el bazar, igual que en Windows. Funciona sin privilegios y solo escribe en su carpeta de datos.
- **Paquete para Linux x64** en cada versión publicada, con .NET dentro, para quien no usa Docker.
- **Pterodactyl y Pelican:** el archivo de instalación descarga y comprueba la última versión.
- Los pasos de cada forma están en `deploy/README.md`.

## Cambiado

- **Los registros ya no crecen sin fin.** Se guardan los de los últimos 30 días, y como máximo 256 MB. Si quieres conservar alguno más antiguo, cópialo antes de actualizar.

## Arreglado

- La imagen de Docker que había en el repositorio no se podía construir.
- Si el servidor se cerraba justo mientras pedía un puerto al router, ese puerto podía quedarse abierto hasta una hora.

## English

- The whole server now runs on Linux: a Docker image, `ghcr.io/jalquezar/scarlett-server`, with the script engine, the built-in resources and the bazaar.
- There is also a Linux x64 package in each release that needs no .NET installed, and a working Pterodactyl egg.
- Logs older than 30 days are deleted, and they never take more than 256 MB.
- Closing the server while it was asking the router for a port no longer leaves that port open.
- Nobody has joined a Linux server from GTA VI yet. The network did not change: use it with Scarlett Launcher v2.23.1 or later.

## Estado

| Comprobación | Resultado |
|---|---|
| Compilado | Sí, en Windows y en Linux |
| Tests automáticos | 1620 de 1620 en Windows; 1618 de 1619 en Linux, y el que falta solo tiene sentido en Windows |
| Imagen de Docker | Arranca, ejecuta un recurso en Lua y otro en JavaScript, se reinicia y conserva sus datos |
| Pterodactyl y Pelican | Sin probar en un panel real |
| Jugado en GTA VI | Pendiente |
