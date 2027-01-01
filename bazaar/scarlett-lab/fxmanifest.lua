fx_version 'cerulean'
game 'gta6'
scarlett_dialect 'fivem'

name 'scarlett-lab'
author 'Scarlett'
description 'Goes with you through what has to be looked at inside of the game, one thing after another, and writes a report'
version '1.10.0'
license 'Apache-2.0'

shared_scripts { 'config.lua', 'tests.lua', 'texts.lua' }
server_scripts { 'server.lua', 'orders.lua' }
client_scripts { 'phone.lua', 'client.lua' }
ui_page 'html/index.html'
files { 'html/index.html', 'html/board.html' }
scarlett_sound 'sounds/bell.wav'
scarlett_picture 'drawings/star.png'
