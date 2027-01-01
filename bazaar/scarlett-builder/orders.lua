-- Scarlett Builder (Apache-2.0). What the chat shows while an order is written.
local MODEL = { { name = { en = 'model', es = 'modelo' }, help = { en = 'Like prop_am_bench_01a', es = 'Como prop_am_bench_01a' } } }
local ORDERS = {
    { 'build', { en = 'Puts a thing of the game in the city, for everybody', es = 'Pone una cosa del juego en la ciudad, para todos' }, MODEL },
    { 'build light', { en = 'Puts a light', es = 'Pone una luz' }, { { name = { en = 'red green blue', es = 'rojo verde azul' }, help = { en = 'From 0 to 255', es = 'De 0 a 255' }, optional = true } } },
    { 'build air', { en = 'Whether the next ones can be walked on', es = 'Si los siguientes se pueden pisar' } },
    { 'build remove', { en = 'Removes the nearest one', es = 'Quita el más cercano' } },
    { 'build undo', { en = 'Removes the last one', es = 'Quita el último' } },
    { 'build list', { en = 'How many there are', es = 'Cuántos hay' } },
    { 'build save', { en = 'Writes them in a file for your resource', es = 'Los escribe en un archivo para tu recurso' }, { { name = { en = 'name', es = 'nombre' } } } },
    { 'build clear', { en = 'Removes everything', es = 'Lo quita todo' } },
}

local function explain() for _, order in ipairs(ORDERS) do TriggerEvent('chat:describe', table.unpack(order)) end end
AddEventHandler('chat:ready', explain)  -- the chat may start after this one
explain()
