fx_version 'cerulean'
game 'common'
scarlett_dialect 'fivem'

author 'Scarlett'
description 'Voice of the players that are near, the radio, and how far and how loud each one is heard'
version '1.2.0'

-- The game of each player already draws it: this resource is what turns it on and off. One of your own with the same name takes its place.
scarlett_native_hud 'yes'
-- setr voice_range 20   in server.cfg: how many metres a normal voice reaches. A whisper is a quarter, and a shout the double.
-- set voice_radio 1     the channel of the radio of whoever did not choose any. 0: without radio.
client_script 'client.lua'
server_script 'server.lua'
