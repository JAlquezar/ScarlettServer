fx_version 'cerulean'
game 'gta6'
scarlett_dialect 'fivem'

name 'target'
author 'Scarlett'
description 'With Alt held, one looks at a thing and chooses what to do with it. The resources use it with Scarlett.target, or as they do with ox_target, qtarget and qb-target'
version '1.0.0'
license 'Apache-2.0'

-- With one of these in the folder of the owner, theirs answers to its name, and this one goes on with Scarlett.target.
provide 'ox_target'
provide 'qtarget'
provide 'qb-target'

server_script 'server.lua'
client_scripts { 'shapes.lua', 'list.lua', 'who.lua', 'names.lua', 'client.lua' }
ui_page 'html/index.html'
files { 'html/index.html', 'html/style.css', 'html/app.js', 'html/kit.woff2' }
