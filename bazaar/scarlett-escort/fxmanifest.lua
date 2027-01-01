fx_version 'cerulean'
game 'gta6'
scarlett_dialect 'fivem'

name 'scarlett-escort'
author 'Scarlett'
description 'Somebody who goes with you through the city, gets in your car and fights whoever attacks you. An example of ScarlettPedTasks'
version '1.0.0'
license 'Apache-2.0'

dependency 'scarlett'
shared_scripts { '@scarlett/lib.lua', 'config.lua' }
server_script 'server.lua'
files { 'words/*.json' }
