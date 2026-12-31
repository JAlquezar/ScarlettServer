fx_version 'cerulean'
game 'gta6'
scarlett_dialect 'fivem'

name 'scarlett-contacts'
author 'Scarlett'
description 'Contacts and messages in the phone. What somebody writes to you waits until you come back'
version '1.3.0'
license 'Apache-2.0'

dependency 'scarlett-phone'

shared_scripts { 'config.lua', 'texts.lua' }
server_scripts { 'kit_server.lua', 'store.lua', 'server.lua' }
client_scripts { 'kit.lua', 'client.lua' }

ui_page 'html/index.html'
files { 'html/index.html', 'html/kit.css', 'html/kit.js', 'html/kit.woff2', 'html/style.css', 'html/app.js' }
