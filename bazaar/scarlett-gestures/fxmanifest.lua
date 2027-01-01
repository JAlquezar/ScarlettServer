fx_version 'cerulean'
game 'gta6'
scarlett_dialect 'fivem'

name 'scarlett-gestures'
author 'Scarlett'
description 'Sit, smoke, dance, work out: what your character does when you ask for it, and everybody sees it. A menu with F3, or /e and its name'
version '1.1.0'
license 'Apache-2.0'

dependency 'scarlett'

shared_script '@scarlett/lib.lua'
client_scripts { 'config.lua', 'list.lua', 'client.lua' }
files { 'words/*.json' }
