# Scarlett Server v2.7.0

El servidor se pone al día solo al abrirlo. Úsalo con Scarlett Launcher v2.6.2 o v2.6.3: la partida no cambia.

## Nuevo

- **Actualización al abrir:** una ventana con barra busca la versión nueva, la descarga, la comprueba con SHA-256, la instala y abre el panel. Si no hay red o algo falla, se abre la versión que tenías y te dice por qué. "Abrir sin actualizar" la salta.
- **Aviso cada 30 minutos** con el programa abierto. Solo avisa: nunca corta una partida.
- **El servidor vuelve a arrancar solo** si estaba en marcha cuando pulsaste "Actualizar ahora".
- **Servidores sin ventana:** la consola avisa de las versiones nuevas, y `ScarlettServer.Headless --check-update` lo pregunta en el momento.

## Arreglado

- **Decía "está actualizado" sin haber podido comprobarlo.** Ahora dice que no ha podido y el motivo. Además, si GitHub agota las consultas de tu conexión, lo mira por otra vía.
- `--check-update` y `--auto-update` se quedaban colgados.

## Cuándo no se instala solo

| Caso | Qué hace |
|---|---|
| Hay otro Scarlett Server abierto desde la misma carpeta | Avisa, para no tocar los archivos de una partida |
| La versión la ofrece tu hub, no GitHub | Avisa y decides tú |
| Has quitado la casilla de actualizaciones en Configuración | Ni instala ni avisa |

## English

- New: the server updates itself when you open it, with a progress bar. If there is no network or something fails, your installed version opens and tells you why.
- New: while it is open it checks every 30 minutes and only tells you. It never interrupts a game.
- New: if the server was running when you pressed "Update now", it starts again by itself.
- Fixed: it said "up to date" when it had not been able to check.
- Fixed: `--check-update` and `--auto-update` never finished.

## Estado

| Comprobación | Resultado |
|---|---|
| Compilado | Sí |
| Tests automáticos | Sí, 609 de 609 |
| Ensayo real: una copia antigua se actualiza sola a la release publicada | Sí |
| Validado en partida | No hace falta: la partida no cambia |
