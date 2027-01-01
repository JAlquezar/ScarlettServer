fx_version 'cerulean'
game 'common'

name 'Scarlett database'
author 'Scarlett'
description 'MySQL.* and exports.oxmysql over the database of the server'
-- The one of oxmysql that it answers as: others ask for a version before they start.
version '2.14.1'

provide 'mysql-async'
provide 'ghmattimysql'

server_script 'server.lua'
files { 'lib/MySQL.lua' }
