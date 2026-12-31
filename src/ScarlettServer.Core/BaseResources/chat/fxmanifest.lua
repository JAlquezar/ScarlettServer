fx_version 'cerulean'
game 'common'
scarlett_dialect 'fivem'

author 'Scarlett'
description 'The chat of every player: what was said before, the orders with their help, and how each one wants to see it'
version '2.0.0'

-- Without its page (/nui off, or a launcher from before) the game of each player draws the chat: this resource turns both on and off. One of
-- your own with the same name takes its place. To have the one that the game draws:  setr scarlett_chat native
scarlett_native_hud 'yes'
server_script 'server.lua'
client_scripts { 'texts.lua', 'client.lua' }
ui_page 'html/index.html'
files { 'html/index.html', 'html/style.css', 'html/complete.js', 'html/app.js', 'html/kit.woff2' }
