fx_version 'cerulean'
game 'gta6'
scarlett_dialect 'fivem'

name 'scarlett-postals'
author 'Scarlett'
description 'Postal codes for the whole city, the same for everybody: small plates on the big map, /postal 4512 for the way there, and where you are in a corner of the screen. With your own codes in a file, those'
version '1.0.0'
license 'Apache-2.0'

dependency 'scarlett'
-- It answers in the place of this one when it is not there. See "Postal codes" in docs/RESOURCES.md.
provide 'nearest-postal'

shared_scripts { '@scarlett/lib.lua', 'config.lua', 'codes.lua' }
server_script 'server.lua'
client_script 'client.lua'
files { 'words/*.json' }
