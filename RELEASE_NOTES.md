# Scarlett Server v2.28.1

Los recursos en JavaScript que se pasan de memoria o de tiempo se paran mejor. Úsalo con Scarlett Launcher v2.23.1, que se actualiza a la vez. Si vienes de una versión anterior a la v2.28.0, lee también sus notas: tu coche, su tuneo, el dinero y el móvil.

## Arreglado

- **Un recurso en JavaScript que gasta su memoria o su tiempo se para solo él.** El servidor y el juego siguen, aunque ocurra mientras se lee un archivo muy largo.
- **Después de pararlo por la memoria, lo que ya no usa se limpia,** y el recurso puede seguir si queda sitio. La consola lo dice con un aviso propio: antes solo hablaba del tiempo.

## English

- A JavaScript resource that uses up its memory or its time is stopped without affecting the server or the game, also while a very long file is read.
- After it is stopped for its memory, what it does not use any more is cleaned, and the console says why it was stopped.
- It includes everything of v2.28.0: the car of the garage, its paint and parts, the money and the phone.
- Not played in GTA VI yet. Use it with Scarlett Launcher v2.23.1.

## Estado

| Comprobación | Resultado |
|---|---|
| Compilado | Sí |
| Tests automáticos | 1617 de 1617, y las comprobaciones en un juego simulado |
| Jugado en GTA VI | Pendiente |
