# Scarlett Server v2.11.0

El garaje tiene página propia, hay un móvil con iconos y una guía para que hagas tus recursos. Úsalo con Scarlett Launcher v2.6.5.

## Nuevo

- **Garaje 1.1.0, con página.** `/garage shop` abre la tienda en mitad de la pantalla: lista, precio, lo que te queda y comprar. `/garage` abre tus coches, cada uno con su matrícula: sacar, guardar, cerrar, buscar y vender.
- **Scarlett Phone.** Un móvil que se abre con M, con la hora del juego. El garaje pone su icono y se ve dentro. Las Carreras y los Grupos también salen si los tienes, y puedes añadir iconos que escriban una orden sin programar.
- **Guía para hacer recursos**, en español y en inglés: `docs/RECURSOS.md`. Empieza por uno de cuatro archivos y termina desmontando el garaje. Sus ejemplos se ejecutan en nuestros tests.
- **Quien no tiene permiso para una orden lo lee en el chat.** Antes, `/lab` sin ser administrador no contestaba nada.

El garaje y el móvil se instalan o se actualizan en la página "Recursos". Si cambiaste el `config.lua` del garaje, tu archivo se queda.

## Arreglos

- Un remolque podía cambiar de dueño decenas de veces por segundo cuando el juego de quien llevaba el camión ya lo había quitado.
- El panel usa una fotografía real de Miami como fondo, la misma del launcher.

## Si algo falla

| Para | Haz |
|---|---|
| Volver al garaje solo por chat | `page = false` en su `config.lua` |
| Cerrar una página que no suelta el ratón | Mayús + Escape |
| Apagar todas las páginas | `/nui off` en la consola |

## English

- The garage has a page of its own: `/garage shop` to browse and buy on the screen, `/garage` for your cars.
- New: Scarlett Phone. Press M to open it; the garage is inside, and any resource can add its icon.
- New guide to make your own resources, with examples that run in our tests: `docs/RESOURCES.md`.
- Whoever is not allowed to use a command now reads why in the chat.
- Fixed: a trailer that changed owner many times each second.
- Real photo of Miami in the background of the panel.

## Estado

| Comprobación | Resultado |
|---|---|
| Compilado | Sí |
| Tests automáticos | Sí, 671 de 671 |
| Páginas dibujadas y pulsadas en el navegador real del juego (WebView2) | Sí |
| Validado en partida | Pendiente |
