fx_version 'cerulean'
game 'common'
scarlett_dialect 'fivem'

author 'Scarlett'
description 'What who runs the server needs inside the game: /admin with everything in a menu, and an order for each thing'
version '2.0.0'

-- lib.lua is a copy of the one of "scarlett": the orders work also without it, and only the menu needs it.
shared_scripts { 'lib.lua', 'config.lua' }
server_scripts { 'server.lua', 'menu.lua' }
client_script 'client.lua'
