fx_version 'cerulean'
game 'common'
scarlett_dialect 'fivem'

author 'Scarlett'
description 'The other players on the map'
version '1.0.0'

-- The game of each player already draws it: this resource is what turns it on and off. One of your own with the same name takes its place.
scarlett_native_hud 'yes'
-- setr playerblips_global true   in server.cfg shows also the ones that are far away: everybody knows where everybody is.
server_script 'server.lua'
client_script 'client.lua'
