fx_version 'cerulean'
game 'gta6'
scarlett_dialect 'fivem'

name 'scarlett-territories'
author 'Scarlett'
description 'Streets that the gangs take and that pay whoever holds them. The owner puts them with /territory add; without any, nothing changes'
version '1.1.0'
license 'Apache-2.0'

dependency 'scarlett'
shared_scripts { '@scarlett/lib.lua', 'config.lua' }
server_scripts { '@scarlett/zones.lua', 'crews.lua', 'server.lua' }
client_scripts { '@scarlett/zones_client.lua', 'client.lua' }
files { 'words/*.json' }
