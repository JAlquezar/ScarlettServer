# Scarlett Server v2.19.0

La base propia de Scarlett: administración dentro del juego, una ciudad que montas tú y un modo de rol, sin instalar ESX ni QBCore. Funciona con Scarlett Launcher v2.13.0, el mismo de antes.

## Libre o Rol

- **Un servidor nuevo pregunta al abrirse** si es Libre o de Rol. Uno que ya tenías sigue como estaba, en Libre.
- Se cambia cuando quieras, también con gente dentro: `/mode roleplay` y `/mode freeroam`, o "Modo de juego" en la página Mundo. Sin ventana, `--mode roleplay` o `SCARLETT_MODE=roleplay`.

## Administración

- **`/admin` abre un menú** con los jugadores, los vehículos, el tiempo y los sitios del mapa.
- Órdenes: `/god`, `/fly`, `/heal`, `/car`, `/dv`, `/fix`, `/freeze`, `/give`, `/money`, `/time` y `/weather`. El chat las completa con Tab.
- `/ban <jugador> [motivo]` en la consola del servidor, también para quien ya se ha ido.
- Solo las ve quien tiene el rol de administrador.

## La ciudad

- **Tiendas de comida, farmacia, armería, ropa, concesionario, garaje y cajero.** El mapa empieza vacío: ve al sitio y escribe `/place`.
- **Mochila** con `/bag`, para lo que se compra.
- Garaje, Grupo y Carreras vienen ya con el servidor. Si los tenías del Bazar, conservan sus datos.

## El rol

- Policía, ambulancia, mecánico y taxi, y bandas, con grados, nómina, fondo y jefes que contratan. `/job`, `/duty`, `/call` y `/gang`.
- Hambre y sed, que empiezan cuando hay una tienda de comida en el mapa, y heridas que sangran hasta usar una venda.
- Si tienes ESX o QBCore, nuestro rol se aparta y mandan ellos.

## Para quien crea recursos

- Un menú, una pregunta, un aviso, dinero, objetos y sitios del mapa con una línea de Lua cada uno: `shared_script '@scarlett/lib.lua'`. Está en [docs/RECURSOS.md](https://github.com/JAlquezar/ScarlettServer/blob/main/docs/RECURSOS.md) y [docs/ROL.md](https://github.com/JAlquezar/ScarlettServer/blob/main/docs/ROL.md).
- `/base roleplay copy` deja una copia en tu carpeta `resources` para cambiar trabajos, sueldos y multas. Con `city`, las tiendas y los precios.

## Arreglado

- **`setr scarlett_chat native` y las demás órdenes `set` y `setr` no hacían nada escritas sin la barra**, que es como salen en las guías: el panel las enviaba al chat. Ahora valen con barra y sin ella.
- `/resource restart <id>` reinicia un recurso.
- La consola confundía a veces a un jugador con otro cuando escribías su nombre o su id.
- Al restaurar una copia de seguridad, el servidor seguía con la configuración anterior hasta reiniciarlo.

## Si algo falla

| Para | Haz, en la consola del servidor |
|---|---|
| Quitar el rol | `/mode freeroam` |
| Quitar una parte | `/base admin off`, `/base city off`. Con `on` vuelve |
| Quitar todo lo que viene con el servidor | `/base off` |
| Que no salgan los sitios del mapa | `setr scarlett_places off` |
| Quitar el hambre y la sed | `set scarlett_needs off` |
| Quitar las heridas | `setr scarlett_injuries off` |

## English

- Scarlett now has its own base: administration, a city and roleplay, without ESX or QBCore. A new server asks whether it is Freeroam or Roleplay.
- Administration inside the game: a menu with `/admin`, and `/god`, `/fly`, `/heal`, `/car`, `/give` and more.
- Food, pharmacy, weapons, clothes, car dealer, garage and cash machine: go to the place and type `/place`.
- Roleplay with jobs, gangs, wages, fines, hunger, thirst and injuries: `/mode roleplay`. `/mode freeroam` turns it off.
- Fixed: `set` and `setr` typed in the console without the slash went to the chat instead of doing their work.
- It has not been played in GTA VI yet.

## Estado

| Comprobación | Resultado |
|---|---|
| Compilado | Sí |
| Tests automáticos | Sí, 851 de 851, y las comprobaciones en un juego simulado |
| Jugado en GTA VI | Pendiente |
