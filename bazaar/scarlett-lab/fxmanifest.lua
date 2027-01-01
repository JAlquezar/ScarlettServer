fx_version 'cerulean'
game 'gta6'
scarlett_dialect 'fivem'

name 'scarlett-lab'
author 'Scarlett'
description 'Goes with you through what has to be looked at inside of the game, one thing after another, and writes a report'
version '1.16.0'
license 'Apache-2.0'

shared_scripts { 'config.lua', 'tests.lua', 'texts.lua', 'functions.lua' }
server_scripts { 'functions_server.lua', 'server.lua', 'orders.lua' }
client_scripts { 'phone.lua', 'functions_client.lua', 'client.lua' }
ui_page 'html/index.html'
files { 'html/index.html', 'html/board.html', 'motions/check.bvh' }
scarlett_sound 'sounds/bell.wav'
scarlett_picture 'drawings/star.png'
scarlett_models { 'models/lab_arrow.model', 'models/lab_cube.model', 'models/lab_ramp.model' }
