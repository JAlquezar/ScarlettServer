fx_version 'cerulean'
game 'common'
scarlett_dialect 'fivem'

author 'Scarlett'
description 'The photos of the game for the scripts that ask screenshot-basic for them'
version '1.0.0'

-- It answers in the place of this one when it is not there. With your own copy in 'resources', that one is used.
-- The photos are always JPEG and have only the game, without pages nor chat. See "Photos of the game" in docs/RESOURCES.md.
provide 'screenshot-basic'

client_script 'client.lua'
server_script 'server.lua'
