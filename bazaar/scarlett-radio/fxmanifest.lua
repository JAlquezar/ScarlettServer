fx_version 'cerulean'
game 'gta6'
scarlett_dialect 'fivem'

name 'scarlett-radio'
author 'Scarlett'
description 'The own stations of the server. The owner leaves the songs in a folder, and everybody hears the same one at the same second: in the car that is tuned, around it, and near the speakers. /radio'
version '1.0.0'
license 'Apache-2.0'

dependency 'scarlett'
shared_scripts { '@scarlett/lib.lua', 'config.lua' }
server_scripts { '@scarlett/zones.lua', 'server.lua' }
client_script 'client.lua'
files { 'words/*.json' }
scarlett_sounds { 'songs/*.ogg', 'songs/*.wav', 'songs/*/*.ogg', 'songs/*/*.wav' }
