fx_version 'cerulean'
game 'gta6'
scarlett_dialect 'fivem'

name 'examples'
author 'Scarlett'
description 'An example of each function of the server. They run each time that Scarlett changes, and docs/compat/REFERENCE-SERVER.md is written from them'
version '1.0.0'
license 'Apache-2.0'

dependency 'scarlett'
shared_script '@scarlett/lib.lua'
server_scripts { '@scarlett/zones.lua', 'server.lua' }
client_script '@scarlett/zones_client.lua'
scarlett_sounds 'bell.wav'
scarlett_test 'tests/*.lua'
