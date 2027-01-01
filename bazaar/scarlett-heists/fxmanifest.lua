fx_version 'cerulean'
game 'gta6'
scarlett_dialect 'fivem'

name 'scarlett-heists'
author 'Scarlett'
description 'Shops that can be robbed, where the owner puts them with /place register. The money goes in a bag, that falls if its carrier does. In roleplay, who is dead can be searched'
version '1.1.0'
license 'Apache-2.0'

dependency 'scarlett'

shared_scripts { '@scarlett/lib.lua', 'config.lua' }
server_scripts { 'loot.lua', 'shops.lua', 'bodies.lua' }
client_script 'client.lua'
files { 'words/*.json' }
