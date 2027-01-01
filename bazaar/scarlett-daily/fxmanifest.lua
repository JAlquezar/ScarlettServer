fx_version 'cerulean'
game 'gta6'
scarlett_dialect 'fivem'

name 'scarlett-daily'
author 'Scarlett'
description 'Three things to do each day, the same ones for everybody, with a prize for each one and another one for the three. /daily'
version '1.1.0'
license 'Apache-2.0'

dependency 'scarlett'
shared_scripts { '@scarlett/lib.lua', 'config.lua' }
server_script 'server.lua'
files { 'words/*.json' }
