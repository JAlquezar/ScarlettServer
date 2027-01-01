fx_version 'cerulean'
game 'gta6'
scarlett_dialect 'fivem'

name 'scarlett-safezones'
author 'Scarlett'
description 'Places where the players do not hurt each other. The owner puts them with /safezone add; without any, nothing changes'
version '1.1.0'
license 'Apache-2.0'

dependency 'scarlett'
shared_scripts { '@scarlett/lib.lua', 'config.lua' }
server_scripts { '@scarlett/zones.lua', 'server.lua' }
client_scripts { '@scarlett/zones_client.lua', 'client.lua' }
files { 'words/*.json' }
