fx_version 'cerulean'
game 'gta6'
scarlett_dialect 'fivem'  -- angles in degrees, as in FiveM. Without this line they are the ones of GTA VI, in radians

name 'my-resource'
author 'Me'
version '1.0.0'

dependency 'scarlett-phone'

-- kit.lua, kit_server.lua, html/kit.js, html/kit.css and html/kit.woff2 are the ones of every application of Scarlett: what they offer is written at the top of each one.
shared_scripts { 'config.lua', 'texts.lua' }
server_scripts { 'kit_server.lua', 'server.lua' }
client_scripts { 'kit.lua', 'client.lua' }

ui_page 'html/index.html'
files { 'html/index.html', 'html/kit.css', 'html/kit.js', 'html/kit.woff2', 'html/style.css', 'html/app.js' }  -- what is not here does not reach the players
