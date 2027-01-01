fx_version 'cerulean'
game 'gta6'
scarlett_dialect 'fivem'

name 'scarlett'
author 'Scarlett'
description 'What the other resources share: menus, notices and questions on one page, the money, also the one of the game, what is kept of each player, their bag and the places of the map'
version '1.3.0'
license 'Apache-2.0'

-- Your resource uses it with these two lines:   dependency 'scarlett'   and   shared_script '@scarlett/lib.lua'
shared_script 'lib.lua'
server_scripts { 'framework.lua', 'server.lua', 'money.lua', 'bag.lua', 'places.lua' }
client_scripts { 'client.lua', 'money_client.lua', 'places_client.lua', 'screen_client.lua' }
ui_page 'html/index.html'
files { 'words/*.json', 'lib.lua', 'zones.lua', 'zones_client.lua', 'html/index.html', 'html/style.css', 'html/app.js', 'html/kit.woff2' }
