fx_version 'cerulean'
game 'gta6'
scarlett_dialect 'fivem'

name 'scarlett-builder'
author 'Scarlett'
description 'Puts things of the game and lights in the city, with /build. They stay for everybody, and they can be taken to a resource as a file'
version '1.1.0'
license 'Apache-2.0'

shared_scripts { 'config.lua', 'texts.lua' }
server_scripts { 'server.lua', 'orders.lua' }
client_script 'client.lua'
