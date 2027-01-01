fx_version 'cerulean'
game 'common'
scarlett_dialect 'fivem'

author 'Scarlett'
description 'What who runs the server needs inside the game: a menu with everything, on a key, and an order for each thing'
version '2.4.0'

-- lib.lua is a copy of the one of "scarlett": the orders work also without it, and only the menu needs it.
shared_scripts { 'lib.lua', 'config.lua' }
server_scripts { 'server.lua', 'menu.lua' }
client_script 'client.lua'
files { 'words/*.json' }
