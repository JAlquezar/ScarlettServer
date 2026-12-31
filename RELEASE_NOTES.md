# Scarlett Server v2.14.0

El móvil trae aplicaciones: Banco, Contactos y Mensajes vienen con el servidor, encendidas. Grupo y Carreras tienen ya su página. Úsalo con Scarlett Launcher v2.9.0.

## Nuevo

- **Banco.** Tu saldo, tus movimientos, ingresar el efectivo y enviar dinero a quien esté conectado. El servidor lo comprueba todo, y un envío que llega dos veces solo se paga una.
- **Contactos y Mensajes.** Cada jugador tiene un número, siempre el mismo. Los mensajes se guardan aunque el otro no esté, y el icono avisa. Se puede compartir el contacto, enviar dónde estás y bloquear a alguien.
- **Grupo 1.1.0 y Carreras 1.1.0** se manejan desde el móvil. Sus órdenes del chat siguen. Se actualizan solos si los tenías.
- **Las páginas se manejan con el mando**, con Scarlett Launcher v2.9.0. Para escribir hace falta un teclado.
- **Para quien hace recursos:** los cuatro archivos con los que están hechas estas aplicaciones se pueden copiar, y la guía los explica. Funciones nuevas: `SendPlayerMoney`, `DepositPlayerMoney`, `WithdrawPlayerMoney` y el evento `scarlett:moneyMoved`.

## Cambios

- "Más" se llama ahora "Apps". Abre todas las aplicaciones cuando no caben en el móvil del juego.
- Se quitan los atajos de fábrica de Grupo y Carreras: ya ponen su propio icono. Los que escribiera el dueño siguen.

## Si algo falla

| Para | Haz, en la consola del servidor |
|---|---|
| Quitar el Banco | `/base scarlett-bank off` |
| Quitar Contactos y Mensajes | `/base scarlett-contacts off` |
| Que Grupo o Carreras vuelvan a ser solo órdenes | `Config.phone = false` en su `config.lua` |
| Que las páginas se abran en la esquina | `setr scarlett_phone icons` |
| Dejar el móvil del juego como el original | `setr scarlett_phone off` |

## English

- The phone comes with applications: a bank, contacts and messages. They are part of the server and they are on.
- The bank shows your balance and your movements, and sends money to anybody that is playing.
- Messages are kept when the other player is not there, and the icon tells you that there is something new.
- The groups and the races are used from the phone now. Their chat commands still work.
- Pages can be used with a controller, with Scarlett Launcher v2.9.0.
- It has not been checked in a game yet: `/base scarlett-bank off` and `/base scarlett-contacts off` take them away.

## Estado

| Comprobación | Resultado |
|---|---|
| Compilado | Sí |
| Tests automáticos | Sí, 699 de 699 |
| Las páginas en el móvil del juego | Sí, en partida, con el garaje de la v2.13.0 |
| Las aplicaciones nuevas | Pendiente de partida. Probadas con páginas y mensajes reales, fuera del juego |
