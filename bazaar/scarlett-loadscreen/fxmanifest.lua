fx_version 'cerulean'
game 'gta6'
scarlett_dialect 'fivem'

name 'scarlett-loadscreen'
author 'Scarlett'
description 'What the players see while they come in: the name of the server, how far they are, and the sun going down over the city'
version '1.1.0'
license 'Apache-2.0'

-- It is seen from the moment that they connect, before the game runs any script, and it goes away by itself when the player is in.
loadscreen 'html/index.html'

-- What is not here does not reach the players: also the pictures of yours that you name in config.js.
files { 'config.js', 'html/index.html', 'html/style.css', 'html/app.js', 'html/kit.woff2', 'html/logo.webp', 'html/dusk.webp', 'html/night.webp' }
