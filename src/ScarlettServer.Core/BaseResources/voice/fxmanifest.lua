fx_version 'cerulean'
game 'common'
scarlett_dialect 'fivem'

author 'Scarlett'
description 'Voice of the players that are near'
version '1.0.0'

-- The game of each player already draws it: this resource is what turns it on and off. One of your own with the same name takes its place.
scarlett_native_hud 'yes'
-- setr voice_range 20   in server.cfg: how many metres a voice reaches.
client_script 'client.lua'
