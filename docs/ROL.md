# Un servidor de rol con ESX o QBCore

ESX y QBCore son bases hechas para FiveM: dan a cada jugador un personaje con nombre, dinero, trabajo e inventario. Casi todos los recursos de rol que hay por ahí piden una de las dos. Scarlett los instala por ti.

English version: [ROLEPLAY.md](ROLEPLAY.md).

**Qué está comprobado.** Los dos arrancan sin cambiarles nada, y con dos jugadores se crea el personaje, se cobra, se paga, se cambia de trabajo, se usa un objeto, se sale y se vuelve, y todo sigue ahí al reiniciar. Es una prueba automática sobre un juego simulado. **Nadie lo ha jugado todavía en GTA VI.**

## Cuál elegir

| | ESX | QBCore |
|---|---|---|
| Recursos que trae | 18 | 33 |
| Descarga | 3 MB | 80 MB |
| Trae ya hecho | Personajes, dinero, trabajos, inventario | Lo mismo, y policía, médicos, tiendas, casas, garaje y móvil |
| Te conviene si | Quieres empezar con poco y añadir | Quieres ver muchas cosas desde el primer día |

Elige uno. Cada uno tiene sus personajes y su dinero, y los dos a la vez se estorban: Scarlett no instala el segundo.

## Instalarlo

1. Abre Scarlett Server y entra en **Recursos**, y ahí en **Bazar**.
2. Pulsa **Instalar** en ESX o en QBCore.
3. Espera al aviso de que está en marcha. No hay que reiniciar.
4. Entra al servidor con el juego y crea tu personaje.

En un servidor sin ventana, lo mismo es una orden de la consola: `/bazaar install esx` o `/bazaar install qbcore`.

Se descargan de sus repositorios oficiales de GitHub, en la versión con la que se ha probado. Scarlett no los modifica ni guarda copias. Su licencia es GPL-3.0.

## Lo que se hace solo

En FiveM estas cosas se escriben a mano. Aquí no hace falta:

| Qué | Cómo apagarlo |
|---|---|
| Crear sus tablas en la base de datos. Solo añade lo que falta: nunca cambia ni borra | `/db tables off` |
| Darles los permisos que necesitan para sus órdenes. En QBCore, tus administradores lo son también allí | `/frameworks off` |
| Arrancarlos en el orden correcto | Escribe el tuyo con `ensure` en `server.cfg` |
| Ponerlos en el idioma del servidor | `setr esx:locale "en"` o `setr qb_locale "en"` en `server.cfg` |
| Usar su dinero y sus nombres en el banco, los contactos y los mensajes de Scarlett | `setr scarlett_phone_money scarlett` en `server.cfg` |
| Enseñar tu pantalla de carga, o la de Scarlett, en vez de la que traen ellos | `setr scarlett_loadscreen qb-loading`, o `esx_loadingscreen`, para ver la suya |
| Dejarte en el suelo cuando un recurso te lleva a un sitio de GTA V | `setr scarlett_landing off` en la consola o en `server.cfg` |

## Las primeras órdenes

Se escriben en la consola del servidor. El número es el del jugador: lo ves con `/players`.

| Para | ESX | QBCore |
|---|---|---|
| Cambiar el trabajo | `/setjob 1 police 1` | `/setjob 1 police 1` |
| Dar dinero | `/giveaccountmoney 1 bank 500` | `/givemoney 1 bank 500` |
| Dar un objeto | `/giveitem 1 bread 3` | `/giveitem 1 sandwich 3` |

## Lo que no vas a ver igual

Están hechos para GTA V, y GTA VI es otro juego. No es algo que se arregle instalando más cosas:

- **Lugares.** Las comisarías, las tiendas y los garajes están en coordenadas de Los Santos, y aquí caen en cualquier parte. Se cambian en la configuración de cada recurso.
- **Ropa y cara.** Los menús salen, pero la ropa de GTA V no existe aquí. Tu personaje es Jason o Lucia.
- **Animaciones, interiores, puertas y dibujos** de GTA V no están. El recurso sigue sin ellos.
- **Vehículos y personas.** Un vehículo de GTA V no aparece. Una persona se cambia por otra de este juego.
- **El tiempo atmosférico.** Lo lleva el juego.

Cuando un recurso pide algo que aquí no hace nada, el registro lo dice una vez, con el motivo. Para saberlo antes de instalar cualquier recurso de FiveM, escribe `/import <carpeta>` en la consola: lo lee sin ejecutarlo y deja un informe.

## Los sitios donde apareces

Un sitio de Los Santos puede ser aquí el aire, el subsuelo o el mar. Cuando un recurso de FiveM te mueve a más de 30 metros, Scarlett espera a que cargue la calle y te deja en el suelo. Si allí no hay suelo, te devuelve a donde estabas y te lo dice en el chat.

Para que los personajes nuevos aparezcan donde tú quieras:

1. Ve a ese sitio en el juego y escribe `/players` en la consola del servidor: dice dónde está cada uno.
2. Escribe esos tres números aquí y reinicia el recurso:

| Marco | Archivo | Línea |
|---|---|---|
| ESX | `es_extended/shared/config/main.lua` | `Config.DefaultSpawns` |
| QBCore | `qb-core/config.lua` | `QBCore.Config.DefaultSpawn` |

Un recurso que te suelte en el aire a propósito, como un salto en paracaídas, necesita `setr scarlett_landing off`.

## El móvil

- El banco, los contactos y los mensajes de Scarlett usan el personaje y el dinero de ESX o de QBCore.
- QBCore trae su propio móvil, que también se abre con M. En ese caso el de Scarlett se abre con F6 o con `/apps`.
- El garaje, las carreras y los grupos de Scarlett todavía usan el dinero de Scarlett.

## Cambiar algo, pararlo o quitarlo

- Sus archivos están en `resources/[bazaar]/esx` o `resources/[bazaar]/qbcore`. Al actualizar se conservan los que hayas cambiado, y el nuevo queda al lado, terminado en `.new`.
- En **Recursos**, **Parar** detiene el conjunto entero y **Quitar** lo guarda en una copia. Los personajes siguen en la base de datos.

## Si ya lo tienes descargado

Copia sus carpetas dentro de `resources` y vuelve a abrir el servidor. En ESX copia también la carpeta `[SQL]`: trae los trabajos y los objetos. No lo tengas a la vez copiado e instalado desde el bazar.

## Si algo no va

| Ves | Haz |
|---|---|
| Un recurso no arranca | Mira el registro del servidor: dice qué archivo y qué línea |
| "this server already has..." | Ya hay otro marco. Quítalo antes en **Recursos** |
| No se puede cambiar el trabajo o dar un objeto en ESX | Falta la carpeta `[SQL]`: cópiala junto a `[core]` y reinicia |
| Has instalado un recurso de rol y pide otro que no está | `/import resources` dice qué le falta a cada uno |
