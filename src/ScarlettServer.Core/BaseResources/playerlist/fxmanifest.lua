fx_version 'cerulean'
game 'common'
scarlett_dialect 'fivem'

author 'Scarlett'
description 'The list of who is in the server (F2). A resource may write something next to a name: Player(id).state:set("badge", "Police", true)'
version '2.0.0'

server_script 'server.lua'
client_script 'client.lua'
ui_page 'html/index.html'
files { 'html/index.html', 'html/style.css', 'html/app.js', 'html/kit.woff2' }
