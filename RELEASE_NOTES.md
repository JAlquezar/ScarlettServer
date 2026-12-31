# Scarlett Server v2.17.1

Arregla la pantalla de carga con ESX y QBCore. Úsalo con Scarlett Launcher v2.12.0.

## Arreglado

- **Con ESX o QBCore instalado se veía su pantalla de carga y no la del servidor.** Ahora se ve la tuya y, si no tienes, la de Scarlett.

## Nuevo

- `setr scarlett_loadscreen <recurso>` elige la pantalla de carga por su nombre. Por ejemplo, `setr scarlett_loadscreen qb-loading` pone la de QBCore, y `esx_loadingscreen`, la de ESX. En `server.cfg` queda para siempre. Con `auto` vuelve a elegir el servidor.

## English

- With ESX or QBCore, the loading screen is the one of your server, and not the one that they bring.
- `setr scarlett_loadscreen qb-loading`, or the name of any other resource, chooses which one is shown.
- It includes everything of v2.17.0: walking with the phone applications open, their new look and the loading screen.

## Estado

| Comprobación | Resultado |
|---|---|
| Compilado | Sí |
| Tests automáticos | Sí, 800 de 800 |
| Jugado en GTA VI | Pendiente |
