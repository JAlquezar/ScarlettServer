fx_version 'cerulean'
game 'gta6'
scarlett_dialect 'fivem'

name 'scarlett-events'
author 'Scarlett'
description 'Something to do every half an hour: be there, get there first, or a race. The owner puts the places with /event add; without any, nothing happens'
version '1.1.1'
license 'Apache-2.0'

dependency 'scarlett'
shared_scripts { '@scarlett/lib.lua', 'config.lua' }
server_scripts { '@scarlett/zones.lua', 'server.lua' }
client_script 'client.lua'
files { 'words/*.json' }
