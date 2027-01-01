fx_version 'cerulean'
game 'gta6'
scarlett_dialect 'fivem'

name 'scarlett-races'
author 'Scarlett'
description 'Record a track by road, on the water or in the air, race on it with laps and places in a world of its own, and keep the best times. Sprints to the mark of the map, and somebody at each start. In the chat and in the phone'
version '2.2.0'
license 'Apache-2.0'

shared_scripts { 'config.lua', 'texts.lua', 'ways.lua' }
-- lib.lua is a copy of the one of "scarlett": everything works also without it, and only the menu of who stands at a start needs it.
server_scripts { 'lib.lua', 'kit_server.lua', 'money.lua', 'server.lua', 'world.lua', 'rules.lua', 'race.lua', 'sprint.lua', 'hosts.lua', 'page.lua', 'orders.lua' }
client_scripts { 'kit.lua', 'client.lua', 'hosts_client.lua' }

ui_page 'html/index.html'
files { 'html/index.html', 'html/kit.css', 'html/kit.js', 'html/kit.woff2', 'html/style.css', 'html/app.js', 'words/*.json' }
