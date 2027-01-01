fx_version 'cerulean'
game 'common'
scarlett_dialect 'fivem'

author 'Scarlett'
description 'The sounds of the scripts that ask xsound or interact-sound for them, heard from their place'
version '1.0.0'

-- It answers in the place of these two when they are not there. With your own copy of one of them in 'resources', that one is used.
-- The sounds are files of any resource, in WAV of 16 bits or Opus: see "Sounds" in docs/RESOURCES.md. The internet is not heard.
provide 'xsound'
provide 'interact-sound'

client_script 'client.lua'
server_script 'server.lua'
