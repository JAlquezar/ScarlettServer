# Scarlett Server v2.31.0

Un cambio para quien aloja servidores de otras personas y un arreglo para los servidores en Linux. Si tienes tu servidor en Windows, todo sigue igual que en la v2.30.0. Úsalo con Scarlett Launcher v2.23.1 o posterior: no hay cambios en la red.

## Nuevo

- **Los servidores de un hosting se identifican ante el hub** con un pase que firma quien los aloja (`SCARLETT_HOSTED_PASS`). Así salen como verificados y cada uno tiene su propio límite, aunque todos lleguen desde la misma dirección. Necesita un hub v0.29.0 o posterior. Está explicado en `docs/ADMIN_API.md`, en inglés.

## Arreglado

- **En Linux, el servidor a veces no abría** y decía `Failed to start: Value cannot be null`. Pasaba si alguien preguntaba justo en el instante de arrancar, por ejemplo un launcher al reiniciar el servidor.

## English

- Fixed on Linux: the server could fail to start with `Value cannot be null` when somebody was asking for it at that very moment, for example a launcher during a restart.
- Servers run by a host can now prove who runs them to the hub, with a pass signed by the host in `SCARLETT_HOSTED_PASS`. Each one gets its own request limit and shows up as verified, even when they all share one address.
- It needs hub v0.29.0 or later. See `docs/ADMIN_API.md`.
- Nothing changes for a server on Windows. The network did not change either: use it with Scarlett Launcher v2.23.1 or later.

## Estado

| Comprobación | Resultado |
|---|---|
| Compilado | Sí, en Windows y en Linux |
| Tests automáticos | 1672 de 1672 en Windows |
| Con un hub real y servidores alojados | Pendiente |
| Jugado en GTA VI | Pendiente |
