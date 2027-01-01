fx_version 'cerulean'
game 'gta6'
scarlett_dialect 'fivem'

name 'scarlett-city'
author 'Scarlett'
description 'Shops where the owner of the server puts them: food, first aid, weapons, clothes, cars and cash machines'
version '1.3.0'
license 'Apache-2.0'

dependency 'scarlett'
shared_scripts { '@scarlett/lib.lua', 'config.lua', 'clothes.lua' }
server_script 'server.lua'
client_script 'client.lua'
files { 'words/*.json' }
