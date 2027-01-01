-- Scarlett Builder (Apache-2.0). What the chat shows while an order is written.
local MODEL = { { name = { en = 'model', es = 'modelo' }, help = { en = 'Like prop_am_bench_01a', es = 'Como prop_am_bench_01a' } } }
local ORDERS = {
    { 'build', { en = 'Puts a thing of the game in the city, for everybody', es = 'Pone una cosa del juego en la ciudad, para todos' }, MODEL },
    { 'build light', { en = 'Puts a light', es = 'Pone una luz' }, { { name = { en = 'red green blue', es = 'rojo verde azul' }, help = { en = 'From 0 to 255', es = 'De 0 a 255' }, optional = true } } },
    { 'build air', { en = 'Whether the next ones can be walked on', es = 'Si los siguientes se pueden pisar' } },
    { 'build hide', { en = 'Takes the piece of the city in front of you out of sight', es = 'Oculta la pieza de la ciudad que tienes delante' }, { { name = { en = 'radius', es = 'radio' }, help = { en = 'Metres, from 0.1 to 25', es = 'Metros, de 0.1 a 25' }, optional = true } } },
    { 'build show', { en = 'Shows a part of the city that the game keeps hidden', es = 'Enseña una parte de la ciudad que el juego tiene oculta' }, { { name = { en = 'name', es = 'nombre' }, help = { en = 'Like int_ufo_1. /piece says whether it is there', es = 'Como int_ufo_1. /piece dice si está' } } } },
    { 'build remove', { en = 'Removes the nearest one', es = 'Quita el más cercano' } },
    { 'build undo', { en = 'Removes the last one', es = 'Quita el último' } },
    { 'build list', { en = 'How many there are', es = 'Cuántos hay' } },
    { 'build save', { en = 'Writes them in a file for your resource', es = 'Los escribe en un archivo para tu recurso' }, { { name = { en = 'name', es = 'nombre' } } } },
    { 'build clear', { en = 'Removes everything', es = 'Lo quita todo' } },
}

local function explain() for _, order in ipairs(ORDERS) do TriggerEvent('chat:describe', table.unpack(order)) end end
AddEventHandler('chat:ready', explain)  -- the chat may start after this one
explain()
