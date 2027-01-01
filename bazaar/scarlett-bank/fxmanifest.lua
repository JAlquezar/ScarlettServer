fx_version 'cerulean'
game 'gta6'
scarlett_dialect 'fivem'

name 'scarlett-bank'
author 'Scarlett'
description 'The bank in the phone: what you have, sending money to somebody and your last movements. It is also the screen of the cash machines'
version '1.6.0'
license 'Apache-2.0'

dependency 'scarlett-phone'

shared_scripts { 'config.lua', 'texts.lua' }
server_scripts { 'kit_server.lua', 'server.lua' }
client_scripts { 'kit.lua', 'client.lua' }

ui_page 'html/index.html'
files { 'html/index.html', 'html/kit.css', 'html/kit.js', 'html/kit.woff2', 'html/style.css', 'html/app.js' }
