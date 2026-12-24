# Scarlett Server v2.5.26

Va con Scarlett Launcher v2.5.30. Un launcher anterior entra y juega, pero sin la sincronización total: esa parte ha cambiado de versión y las dos puntas tienen que coincidir.

## Nuevo

Todo dentro de `/fullsync on`, que sigue apagado por defecto.

- **Abolladuras:** el servidor comparte la forma de la carrocería de cada coche y las piezas que ha perdido, y se la da a quien llega más tarde.
- **Objetos empujados:** contenedores, conos y cajas acaban en el mismo sitio para todos.
- **Choques:** quien va a chocar con un coche vacío o del tráfico pasa a llevarlo un instante antes. El servidor comprueba que conduce, que está cerca y que dentro no va ningún jugador.
- **De pie sobre un vehículo**, mojado, con sangre, ardiendo, con la linterna o dentro de un edificio: llega a los demás.
- **Apagar por partes:** `/fullsync dents|blows|objects|riding|marks|rooms|crashes|glass on|off`, en caliente. Si una falla, se apaga y el resto sigue.
- **`/bot double`** repite también tus abolladuras en su coche.

## Corregido

- **Coches de otros que no explotaban.** Si destruías el coche de otro jugador con varios golpes, su dueño no se enteraba. Las notas del launcher v2.5.29 decían que ya funcionaba, y solo era así cuando se destruía de una vez.
- **Ráfagas:** el servidor admite 60 golpes por segundo y jugador, antes 20. Con un arma automática se perdían.

## Estado

| Comprobación | Resultado |
|---|---|
| Compilado | Sí |
| Tests automáticos | Sí, 401 de 401 |
| Cliente nativo y servidor reales, sin el juego | Sí, con clientes simulados, pérdida y retardo |
| Estos cambios en partida | Pendiente |
