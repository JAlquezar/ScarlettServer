fx_version 'cerulean'
game 'common'
scarlett_dialect 'fivem'

author 'Scarlett'
description 'Who enters for the first time makes their character: body, face, hair and clothes. Later, with /character'
version '1.0.0'

-- With your own copy in 'resources', that one is used. Without it, or without pages (/nui off), the game of each player has an older menu.
--   /creator off                              nobody has to make a character to enter
--   setr scarlett_character_edit off          nobody changes it later with /character
server_script 'server.lua'
client_scripts { 'texts.lua', 'client.lua' }
ui_page 'html/index.html'
files { 'html/index.html', 'html/style.css', 'html/catalogue.js', 'html/people.js', 'html/look.js', 'html/app.js', 'html/kit.woff2' }
