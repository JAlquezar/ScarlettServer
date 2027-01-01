-- Scarlett Lab (Apache-2.0). What the chat shows while an order is written.
local IDS = {}
for i, test in ipairs(Tests) do IDS[i] = test.id end
local SEEN = { { name = { en = 'what you see', es = 'lo que ves' }, optional = true } }
local WHICH = {}
for i, group in ipairs(Groups) do WHICH[i] = group end
local ORDERS = {
    { 'lab start', { en = 'Begins the tests', es = 'Empieza las pruebas' }, { { name = { en = 'test', es = 'prueba' }, help = { en = 'To begin from that one', es = 'Para empezar desde esa' }, type = 'choice', options = IDS, optional = true } } },
    { 'lab functions', { en = 'Goes over the functions that nobody has seen yet', es = 'Recorre las funciones que nadie ha visto todavía' }, { { name = { en = 'group or function', es = 'grupo o función' }, help = { en = 'All of that group, or from that function on', es = 'Todo ese grupo, o desde esa función' }, type = 'choice', options = WHICH, optional = true } } },
    { 'lab yes', { en = 'It is seen well. On to the next one', es = 'Se ve bien. Pasa a la siguiente' }, SEEN },
    { 'lab no', { en = 'It is not seen well. On to the next one', es = 'No se ve bien. Pasa a la siguiente' }, SEEN },
    { 'lab skip', { en = 'Leaves this one for another day', es = 'Deja esta para otro día' } },
    { 'lab back', { en = 'Goes back to the one before', es = 'Vuelve a la anterior' } },
    { 'lab stop', { en = 'Ends, and writes the report', es = 'Termina, y escribe el informe' } },
}

local function explain() for _, order in ipairs(ORDERS) do TriggerEvent('chat:describe', table.unpack(order)) end end
AddEventHandler('chat:ready', explain)  -- the chat may start after this one
explain()
