# Un servidor de rol

Hay dos caminos, y se elige uno:

- **El rol de Scarlett.** Viene dentro del servidor, hecho para GTA VI. Se enciende con una respuesta o una orden, y no hay que descargar nada.
- **ESX o QBCore.** Son las bases de FiveM. Te convienen si ya tienes recursos hechos para una de ellas.

English version: [ROLEPLAY.md](ROLEPLAY.md).

## El rol de Scarlett

Desde Scarlett Server v2.19.0. Al abrir por primera vez un servidor nuevo, el panel pregunta si es **Libre** o de **Rol**. Se puede cambiar cuando quieras, también con gente dentro:

| Quiero | Cómo |
|---|---|
| Pasar a rol, o volver a libre | `/mode roleplay`, `/mode freeroam`, o "Modo de juego" en la página Mundo |
| Arrancar en rol un servidor sin ventana | `--mode roleplay`, o la variable `SCARLETT_MODE=roleplay` |

**Qué está comprobado.** Los trabajos, las bandas, el dinero, las multas, el hambre y las heridas pasan pruebas automáticas sobre un juego simulado. **Nadie lo ha jugado todavía en GTA VI.**

### Poner la ciudad en marcha

El mapa empieza vacío: tú decides dónde va cada cosa. Entra al juego como administrador, ve al sitio y escribe la orden.

| Orden | Qué pone donde estás |
|---|---|
| `/place food`, `/place pharmacy`, `/place weapons` | Tienda de comida, farmacia y armería |
| `/place clothes` | Tienda de ropa, con las prendas del juego |
| `/place dealer`, `/place garage` | Concesionario, y garaje para guardar y sacar los coches |
| `/place atm` | Cajero, con la página del banco |
| `/place register` | Una tienda que se puede robar. Ponte donde irá el dependiente, mirando a los clientes |
| `/place remove` | Quita el sitio que tengas más cerca |

Con `/place` a secas sale un menú con todos. Los jugadores los usan con **E**, o con `/use`.

### Trabajos y bandas

- `/job` abre tu trabajo. Sin trabajo, enseña los que se cogen libremente: mecánico y taxi.
- `/duty` empieza y termina de trabajar. Solo trabajando se cobra la nómina y llegan los avisos. Los demás reciben una ayuda pequeña.
- `/call police hay un robo` avisa a quien esté trabajando, con el sitio en su mapa y su código postal. Con ese código, `/postal 5640` pone la ruta.
- `/gang` abre tu banda.
- `/setjob ana police 4` y `/setgang ana tide` son del dueño: con ellas pones al primer jefe. A partir de ahí, el jefe contrata, asciende, despide y lleva el fondo desde su menú.

| Trabajo | Qué puede hacer con quien tiene cerca |
|---|---|
| Policía | Multar, esposar, y registrar o llevar del brazo a quien esté esposado |
| Ambulancia | Curar, y pasar la factura |
| Mecánico | Reparar el vehículo, y pasar la factura |
| Taxi | Cobrar el viaje |

Una factura la acepta quien la paga. La multa se cobra en el momento.

Cualquiera puede llevar en brazos a otro: con `/carry`, o mirándolo y eligiendo **Llevar en brazos**. El otro dice sí o no; a quien está muerto no se le pregunta. Con `/carry` otra vez se le baja, y quien va en brazos se baja igual. Dónde va el cuerpo se cambia en `config.lua`: `carry` y `lead`.

Quien trabaja de policía para los coches de la calle: con `/pullover` el que tiene delante, hasta 40 metros, o mirándolo con **Alt**. Va al lado de la calle y espera. Junto a él, `/pullover` abre lo que se puede hacer: que salga del coche, manos arriba, al suelo, registrar, y dejar que siga. Si se aleja más de 120 metros, el coche sigue su camino.

Cualquiera puede registrar a quien está muerto en la calle, o a quien se rindió porque se lo dijo la policía: cerca de él, con `/search` o mirándolo. Tarda cuatro segundos, a cada uno se le registra una sola vez, y hay poco: hasta 60 $, y a veces agua, comida o una venda. Cada jugador saca 250 $ y ocho registros cada veinte minutos como mucho. Se cambia en `config.lua`: `stops` y `bodies`.

Cuando la policía del juego detiene a alguien, pierde las estrellas, paga una multa al fondo de la policía, 200 $ por cada estrella, y aparece suelto en la calle de la comisaría más cercana. Durante medio minuto los agentes del juego no se fijan en él. Quien trabaja de policía recibe un aviso, y la policía del juego no lo busca. Se cambia en `config.lua`: `arrest_fine`, `arrest_quiet` (segundos de calma), `arrest_cuffs` (minutos esposado por cada estrella; de fábrica, ninguno), `stations` (las comisarías) y `police_safe`.

### El dinero del juego es el del servidor

Desde Scarlett Server v2.20.0 y Scarlett Launcher v2.14.0 no hay dos dineros. El juego tiene siempre el que dice el servidor, también con ESX o QBCore:

- Lo que cobra una tienda o un taller del juego sale del dinero del servidor. Si no llega, se cobra lo que haya.
- Un cajero del mapa abre la página de tu banco, con **E**: sacar, ingresar, enviar y ver los movimientos. Solo se usa delante de él.
- Lo que el juego regala, como el botín de un atraco, **no cuenta**: cada juego lo decide por su cuenta y el servidor no puede comprobarlo. Con `set scarlett_loot 500` cuenta, hasta esa cantidad por minuto.
- Al salir del servidor, el juego recupera el dinero que tenía.

El dinero está siempre en pantalla, arriba a la derecha. Es una prueba sobre un juego simulado: **falta verlo en GTA VI.**

### Robos y cuerpos

`/place register` pone a alguien detrás de un mostrador. Quien se acerca con un arma en la mano le roba mirándolo y eligiendo **Robar la tienda**, o con **E**:

- El dinero sale poco a poco, mientras siga a menos de 8 metros, vivo y con el arma. Si se aleja se acaba, y se queda con lo que lleve.
- Recibe dos estrellas, y quien trabaja de policía recibe el aviso con el sitio.
- Va en una bolsa a la espalda, que ven todos. Es dinero cuando se ha alejado 150 metros y han pasado dos minutos.
- Si muere o se va, la bolsa cae y la puede coger otro. Quien trabaja de policía la recupera, por una recompensa.
- La misma tienda descansa 15 minutos, y el mismo jugador espera 5.

Está en todos los modos del servidor: sin ningún `/place register` no hay nada que robar. En el modo Rol, al mirar a un jugador muerto sale **Registrar el cuerpo**: la mitad del efectivo, hasta 1.000 $, y dos cosas de su mochila. A cada jugador, una vez cada diez minutos. A los muertos de la calle se les registra de otra forma: mira [Trabajos y bandas](#trabajos-y-bandas).

Todo se cambia en el `config.lua` que te deja `/base heists copy`. Pasa pruebas automáticas: **nadie lo ha jugado todavía en GTA VI**, y puede que haya que cambiar dónde va la bolsa en la espalda (`bag.at` y `bag.turn`).

### Hambre, sed y heridas

El hambre y la sed empiezan cuando hay una tienda de comida en el mapa. Lo que se come y se bebe en las tiendas del juego también cuenta, bocado a bocado (`bite` y `sip` en `config.lua`). Un golpe fuerte hace sangrar hasta usar una venda o encontrar a un médico. Ninguna de las tres mata: quitan vida hasta un punto y ahí se quedan.

### Cambiarlo a tu gusto

Escribe `/base roleplay copy`. Deja una copia en tu carpeta `resources`, y desde ese momento el servidor usa la tuya. En su `config.lua` están los trabajos, los grados, los sueldos, las bandas y las multas. Las tiendas y los precios, en `/base city copy`. Tu copia ya no se actualiza con el servidor: para volver a la nuestra, borra su carpeta.

Otro recurso puede añadir lo suyo sin tocar esos archivos:

```lua
exports['scarlett-roleplay']:AddJob('baker', { label = 'Baker', open = true, ranks = {
    { label = 'Helper', pay = 90 }, { label = 'Baker', pay = 130, boss = true },
} })
```

`GetJob(player)`, `GetGang(player)`, `GetWorking(job)`, `GetFund('job', id)`, `MoveFund('job', id, amount)`, `IsCuffed(player)`, `IsPolice(player)` y `CountPolice()` cuentan cómo está todo, `CallPolice(text, at)` avisa a quien trabaja de policía, y los eventos `scarlett:job` y `scarlett:gang` avisan de cada cambio. `SearchBody(player, personaje)` registra a alguien de la calle: `true`, o `false` y por qué (`'who'`, `'far'`, `'searched'`, `'enough'`, `'busy'` u `'off'`), y al acabar el servidor lanza `scarlett:bodySearched` (jugador, personaje, efectivo, cosas). Cómo se hace un recurso, en [RECURSOS.md](RECURSOS.md).

### Apagar una parte

| Qué | Orden |
|---|---|
| Todo el rol | `/mode freeroam`, o `/base roleplay off` |
| Las tiendas, la ropa y el garaje | `/base city off` |
| Los robos y registrar a los muertos | `/base heists off` |
| La página del banco en los cajeros | `machines = false` en el `config.lua` de `/base scarlett-bank copy` |
| Que la policía pare coches de la calle | `set scarlett_street_stops off` |
| Registrar a los muertos de la calle | `set scarlett_street_bodies off` |
| El hambre y la sed | `set scarlett_needs off`. Con `on` las hay siempre |
| Las heridas | `setr scarlett_injuries off` |
| Los círculos y los puntos del mapa | `setr scarlett_places off` |
| Que el juego use el dinero del servidor | `setr scarlett_game_money off` |
| El dinero en pantalla | `setr scarlett_money_hud off`. Con `moves` sale solo cuando cambia, y con `left`, a la izquierda |
| A qué altura sale | `setr scarlett_money_top 17`, en centésimas del alto de la pantalla. De fábrica va debajo del arma y la munición del juego |
| Entrar sin pulsar nada en el título del juego | `set scarlett_autostart off` |

La tienda de F11, que llevaba un dinero aparte, ya no sale: se compra en las del mapa. Si instalas ESX o QBCore, los trabajos los lleva esa base, y los de Scarlett se apartan solos.

## Con ESX o QBCore

ESX y QBCore son bases hechas para FiveM: dan a cada jugador un personaje con nombre, dinero, trabajo e inventario. Casi todos los recursos de rol que hay por ahí piden una de las dos. Scarlett los instala por ti.

**Qué está comprobado.** Los dos arrancan sin cambiarles nada, y con dos jugadores se crea el personaje, se cobra, se paga, se cambia de trabajo, se usa un objeto, se sale y se vuelve, y todo sigue ahí al reiniciar. Es una prueba automática sobre un juego simulado. **Nadie lo ha jugado todavía en GTA VI.**

### Cuál elegir

| | ESX | QBCore |
|---|---|---|
| Recursos que trae | 18 | 33 |
| Descarga | 3 MB | 80 MB |
| Trae ya hecho | Personajes, dinero, trabajos, inventario | Lo mismo, y policía, médicos, tiendas, casas, garaje y móvil |
| Te conviene si | Quieres empezar con poco y añadir | Quieres ver muchas cosas desde el primer día |

Elige uno. Cada uno tiene sus personajes y su dinero, y los dos a la vez se estorban: Scarlett no instala el segundo.

### Instalarlo

1. Abre Scarlett Server y entra en **Recursos**, y ahí en **Bazar**.
2. Pulsa **Instalar** en ESX o en QBCore.
3. Espera al aviso de que está en marcha. No hay que reiniciar.
4. Entra al servidor con el juego y crea tu personaje.

En un servidor sin ventana, lo mismo es una orden de la consola: `/bazaar install esx` o `/bazaar install qbcore`.

Se descargan de sus repositorios oficiales de GitHub, en la versión con la que se ha probado. Scarlett no los modifica ni guarda copias. Su licencia es GPL-3.0.

### Lo que se hace solo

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

### Las primeras órdenes

Se escriben en la consola del servidor. El número es el del jugador: lo ves con `/players`.

| Para | ESX | QBCore |
|---|---|---|
| Cambiar el trabajo | `/setjob 1 police 1` | `/setjob 1 police 1` |
| Dar dinero | `/giveaccountmoney 1 bank 500` | `/givemoney 1 bank 500` |
| Dar un objeto | `/giveitem 1 bread 3` | `/giveitem 1 sandwich 3` |

### Lo que no vas a ver igual

Están hechos para GTA V, y GTA VI es otro juego. No es algo que se arregle instalando más cosas:

- **Lugares.** Las comisarías, las tiendas y los garajes están en coordenadas de Los Santos, y aquí caen en cualquier parte. Se cambian en la configuración de cada recurso.
- **Ropa y cara.** Los menús de ropa ponen prendas de GTA VI, no las de GTA V: un uniforme guardado con números de allí sale distinto. Se arregla con [una tabla tuya](RECURSOS.md#la-ropa-por-números). La cara y el pelo no cambian: tu personaje es Jason o Lucia.
- **Animaciones, interiores, puertas y dibujos** de GTA V no están. El recurso sigue sin ellos.
- **Vehículos y personas.** Un vehículo de GTA V no aparece. Una persona se cambia por otra de este juego.
- **La nieve.** Este juego no tiene. Cada clima de GTA V se cambia por el de aquí que más se le parece.

Cuando un recurso pide algo que aquí no hace nada, el registro lo dice una vez, con el motivo. Para saberlo antes de instalar cualquier recurso de FiveM, escribe `/import <carpeta>` en la consola: lo lee sin ejecutarlo y deja un informe.

### Los sitios donde apareces

Un sitio de Los Santos puede ser aquí el aire, el subsuelo o el mar. Cuando un recurso de FiveM te mueve a más de 30 metros, Scarlett espera a que cargue la calle y te deja en el suelo. Si allí no hay suelo, te devuelve a donde estabas y te lo dice en el chat.

Para que los personajes nuevos aparezcan donde tú quieras:

1. Ve a ese sitio en el juego y escribe `/players` en la consola del servidor: dice dónde está cada uno.
2. Escribe esos tres números aquí y reinicia el recurso:

| Marco | Archivo | Línea |
|---|---|---|
| ESX | `es_extended/shared/config/main.lua` | `Config.DefaultSpawns` |
| QBCore | `qb-core/config.lua` | `QBCore.Config.DefaultSpawn` |

Un recurso que te suelte en el aire a propósito, como un salto en paracaídas, necesita `setr scarlett_landing off`.

### El móvil

- El banco, los contactos y los mensajes de Scarlett usan el personaje y el dinero de ESX o de QBCore.
- QBCore trae su propio móvil, que también se abre con M. En ese caso el de Scarlett se abre con F6 o con `/apps`.
- El garaje y las carreras de Scarlett también usan el dinero de ESX o de QBCore.

### Cambiar algo, pararlo o quitarlo

- Sus archivos están en `resources/[bazaar]/esx` o `resources/[bazaar]/qbcore`. Al actualizar se conservan los que hayas cambiado, y el nuevo queda al lado, terminado en `.new`.
- En **Recursos**, **Parar** detiene el conjunto entero y **Quitar** lo guarda en una copia. Los personajes siguen en la base de datos.

### Si ya lo tienes descargado

Copia sus carpetas dentro de `resources` y vuelve a abrir el servidor. En ESX copia también la carpeta `[SQL]`: trae los trabajos y los objetos. No lo tengas a la vez copiado e instalado desde el bazar.

### Si algo no va

| Ves | Haz |
|---|---|
| Un recurso no arranca | Mira el registro del servidor: dice qué archivo y qué línea |
| "this server already has..." | Ya hay otro marco. Quítalo antes en **Recursos** |
| No se puede cambiar el trabajo o dar un objeto en ESX | Falta la carpeta `[SQL]`: cópiala junto a `[core]` y reinicia |
| Has instalado un recurso de rol y pide otro que no está | `/import resources` dice qué le falta a cada uno |
