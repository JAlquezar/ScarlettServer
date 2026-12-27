# Scarlett Server v2.8.0

Un bazar de recursos ya revisados: se instalan con un clic y tus jugadores los reciben al entrar. Úsalo con Scarlett Launcher v2.6.2 o v2.6.3: la partida no cambia.

## Nuevo

- **Página "Recursos"**, con lo que tienes instalado y el bazar. Cada ficha dice autor, licencia, versión y lo que no funciona en Scarlett.
- **Instalar, actualizar y quitar con un clic**, sin reiniciar el servidor. Si un recurso necesita otro, se instala antes.
- **Tus cambios se respetan.** Al actualizar se quedan los archivos que hayas tocado, y el nuevo se deja al lado. Al quitar un recurso se guarda una copia.
- **Desde la consola:** `/bazaar`, `/bazaar install <nombre>`, `/bazaar update all` y `/bazaar remove <nombre>`.
- **Un recurso que paras sigue parado** al reiniciar el servidor. Antes volvía a arrancar solo.

## Qué conviene saber

- El catálogo lo sirve tu hub, que debe tener Scarlett Backend v0.8.0. Con uno anterior, la página lo dice.
- Empieza con 20 recursos de la comunidad de VI:MP. "Compatible" quiere decir que arrancan sin errores en Scarlett. "Probado en partida" lo marca el dueño del hub, y hoy no lo tiene ninguno.
- "Allow list" se instala parado: su lista empieza vacía y, en marcha, no dejaría entrar a nadie.
- Antes de instalar se comprueban la firma del catálogo y el SHA-256 del paquete.

## Si algo falla

Para el recurso en su ficha, o con `/resource stop <nombre>`.

## English

- New: a Resources page with a bazaar of reviewed resources. One click installs them and your players receive them when they join.
- New: each card shows author, licence and what does not work yet in Scarlett.
- New: updates keep the files that you changed, and removing a resource leaves a copy.
- New: `/bazaar` does the same from the console, for servers without a window.
- Changed: a resource that you stop stays stopped after a restart.
- It needs a hub with Scarlett Backend v0.8.0. No resource is marked as tested in game yet.

## Estado

| Comprobación | Resultado |
|---|---|
| Compilado | Sí |
| Tests automáticos | Sí, 646 de 646 |
| Ensayo real: 20 recursos instalados desde un hub, arrancan sin errores y se descargan íntegros | Sí |
| Validado en partida | Pendiente |
