fx_version 'cerulean'
game 'gta6'
scarlett_dialect 'fivem'

name 'scarlett-garage'
author 'Scarlett'
description 'Buy cars with the money of the server, keep them, take them out and lock them. On the screen, in the phone and in the chat'
version '1.8.0'
license 'Apache-2.0'

shared_scripts { 'config.lua', 'texts.lua', 'page_texts.lua' }
server_scripts { 'money.lua', 'server.lua', 'orders.lua' }
client_scripts { 'client.lua', 'page.lua' }

-- The page, and every file that it opens. What is not here does not reach the players.
ui_page 'html/index.html'
files { 'html/index.html', 'html/style.css', 'html/cars.js', 'html/app.js', 'html/kit.woff2' }
