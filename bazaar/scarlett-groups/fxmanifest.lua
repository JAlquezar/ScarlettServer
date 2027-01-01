fx_version 'cerulean'
game 'gta6'
scarlett_dialect 'fivem'

name 'scarlett-groups'
author 'Scarlett'
description 'Play with your friends: invitations, a chat of your own, where they are, and no damage between you. In the chat and in the phone'
version '1.5.0'
license 'Apache-2.0'

shared_scripts { 'config.lua', 'texts.lua' }
server_scripts { 'kit_server.lua', 'server.lua', 'orders.lua' }
client_scripts { 'kit.lua', 'client.lua' }

ui_page 'html/index.html'
files { 'html/index.html', 'html/kit.css', 'html/kit.js', 'html/kit.woff2', 'html/style.css', 'html/app.js' }
