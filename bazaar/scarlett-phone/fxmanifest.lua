fx_version 'cerulean'
game 'gta6'
scarlett_dialect 'fivem'

name 'scarlett-phone'
author 'Scarlett'
description 'A phone with icons, and the same icons in the phone of the game. Any resource can add its own with one call, and ask for the number and the money of a player'
version '1.10.0'
license 'Apache-2.0'

shared_scripts { 'config.lua', 'texts.lua' }
server_scripts { 'framework.lua', 'server.lua' }
client_script 'client.lua'
ui_page 'html/index.html'
files { 'html/index.html', 'html/style.css', 'html/app.js', 'html/kit.woff2', 'html/dusk.webp', 'html/night.webp' }
