fx_version 'cerulean'
game 'common'
scarlett_dialect 'fivem'

author 'Scarlett'
description 'The chat of every player'
version '1.0.0'

-- The game of each player already draws it: this resource is what turns it on and off. One of your own with the same name takes its place.
scarlett_native_hud 'yes'
server_script 'server.lua'
client_script 'client.lua'
