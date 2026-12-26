fx_version 'cerulean'
game 'common'

name 'Scarlett database'
author 'Scarlett'
description 'MySQL.* and exports.oxmysql over the database of the server'
version '1.0.0'

provide 'mysql-async'
provide 'ghmattimysql'

server_script 'server.lua'
files { 'lib/MySQL.lua' }
