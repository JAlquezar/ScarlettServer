fx_version 'cerulean'
game 'gta6'
scarlett_dialect 'fivem'

name 'scarlett-races'
author 'Scarlett'
description 'Record a track by driving it, race on it with laps and places in a world of its own, and keep the best times. In the chat and in the phone'
version '2.0.1'
license 'Apache-2.0'

shared_scripts { 'config.lua', 'texts.lua' }
server_scripts { 'kit_server.lua', 'money.lua', 'server.lua', 'world.lua', 'race.lua', 'page.lua', 'orders.lua' }
client_scripts { 'kit.lua', 'client.lua' }

ui_page 'html/index.html'
files { 'html/index.html', 'html/kit.css', 'html/kit.js', 'html/kit.woff2', 'html/style.css', 'html/app.js' }
