fx_version 'cerulean'
game 'gta6'
scarlett_dialect 'fivem'

name 'scarlett-roleplay'
author 'Scarlett'
description 'What a roleplay server needs: jobs with ranks, pay and bosses, gangs, calls, hunger, thirst and wounds. The police stops the cars of the street'
version '1.4.0'
license 'Apache-2.0'

dependency 'scarlett'
shared_scripts { '@scarlett/lib.lua', 'config.lua' }
server_scripts { 'crews.lua', 'work.lua', 'carry.lua', 'staff.lua', 'street.lua', 'server.lua', 'body.lua' }
client_script 'client.lua'
files { 'words/*.json' }
