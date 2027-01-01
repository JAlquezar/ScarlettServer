fx_version 'cerulean'
game 'gta6'
scarlett_dialect 'fivem'

name 'scarlett-try'
author 'Scarlett'
description 'An admin writes a line of Lua and sees what it answers, in their game or in the server. To look at a function before it is in a resource'
version '1.0.0'
license 'Apache-2.0'

dependency 'scarlett'
shared_scripts { '@scarlett/lib.lua', 'try.lua' }
server_script 'server.lua'
client_script 'client.lua'
files { 'words/*.json' }
scarlett_test 'tests/*.lua'
