// Scarlett Loading Screen (Apache-2.0). Change what you want. Open html/index.html in a browser to see how it looks.
window.LoadScreen = {
  // 'auto' is the language of each player. Or 'en', 'es' or 'pt', for everybody.
  language: 'auto',
  // The big name, and what is under it. Empty: the name and the description that the server has.
  title: '',
  text: '',
  // Your picture at the top, and what is written next to it. Empty: nothing.
  logo: 'logo.webp',
  brand: 'Scarlett',
  // The pictures of the back, from 1 to 8. A file of yours goes in html/, and its name also in "files" of fxmanifest.lua. 1920 x 1080 is enough.
  images: ['dusk.webp', 'night.webp'],
  // 0: they change as the player comes in, from the first one to the last one. A number: another one each so many seconds, again and again.
  seconds: 0,
  // The bar.
  accent: '#ff86b4',
  // Whether it says how many are playing.
  players: true,
  // One after the other. {} for none.
  tips: {
    en: ['Take the phone out as always: the applications of the server are in it', 'Y opens the chat. Write /help to see what you can do', 'F2 shows who is playing', 'Hold V to talk to whoever is near you', 'If a page does not let you play, Shift and Escape close it'],
    es: ['Saca el móvil como siempre: las aplicaciones del servidor están en él', 'Con Y se abre el chat. Escribe /help para ver qué puedes hacer', 'F2 enseña quién está jugando', 'Mantén V para hablar con quien tengas cerca', 'Si una página no te deja jugar, Mayús y Escape la cierran'],
    pt: ['Pegue o celular como sempre: os aplicativos do servidor estão nele', 'Y abre o chat. Escreva /help para ver o que você pode fazer', 'F2 mostra quem está jogando', 'Segure V para falar com quem está perto de você', 'Se uma página não deixa você jogar, Shift e Escape a fecham'],
  },
  tipSeconds: 7,
  // Where to find you: { label: 'Discord', text: 'discord.gg/yours' }
  links: [],
};
