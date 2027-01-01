fx_version 'cerulean'
game 'gta6'
scarlett_dialect 'fivem'  -- angles in degrees, as in FiveM. Without this line they are the ones of GTA VI, in radians

name 'my-resource'
author 'Me'
version '1.0.0'

shared_script 'config.js'  -- the settings, for the two sides. Never a password: the players receive this file
server_script 'server.js'
client_script 'client.js'
scarlett_test 'tests/*.lua'  -- what /resource test my-resource runs

ui_page 'html/index.html'
files { 'html/index.html', 'html/style.css', 'html/app.js' }  -- what is not here does not reach the players
