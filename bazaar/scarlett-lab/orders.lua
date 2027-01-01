-- Scarlett Lab (Apache-2.0). What the chat shows while an order is written.
local IDS = {}
for i, test in ipairs(Tests) do IDS[i] = test.id end
local SEEN = { { name = { en = 'what you see', es = 'lo que ves', pt = 'o que você vê' }, optional = true } }
local WHICH = {}
for i, group in ipairs(Groups) do WHICH[i] = group end
local ORDERS = {
    { 'lab start', { en = 'Begins the tests', es = 'Empieza las pruebas', pt = 'Começa os testes' }, { { name = { en = 'test', es = 'prueba', pt = 'teste' }, help = { en = 'To begin from that one', es = 'Para empezar desde esa', pt = 'Para começar por esse' }, type = 'choice', options = IDS, optional = true } } },
    { 'lab functions', { en = 'Goes over the functions that nobody has seen yet', es = 'Recorre las funciones que nadie ha visto todavía', pt = 'Percorre as funções que ninguém viu ainda' }, { { name = { en = 'group or function', es = 'grupo o función', pt = 'grupo ou função' }, help = { en = 'All of that group, or from that function on', es = 'Todo ese grupo, o desde esa función', pt = 'Todo esse grupo, ou a partir dessa função' }, type = 'choice', options = WHICH, optional = true } } },
    { 'lab clothes', { en = 'Says what you wear, as ScarlettSetClothesNumbers wants it', es = 'Dice lo que llevas puesto, como lo quiere ScarlettSetClothesNumbers', pt = 'Diz o que você veste, como ScarlettSetClothesNumbers quer' }, {
        { name = { en = 'category', es = 'categoría', pt = 'categoria' }, help = { en = 'Its pieces, like pants or shoes', es = 'Sus prendas, como pants o shoes', pt = 'As suas peças, como pants ou shoes' }, optional = true },
        { name = { en = 'number', es = 'número', pt = 'número' }, help = { en = 'To put that one on', es = 'Para ponerte esa', pt = 'Para vestir essa' }, type = 'number', min = 0, optional = true } } },
    { 'lab yes', { en = 'It is seen well. On to the next one', es = 'Se ve bien. Pasa a la siguiente', pt = 'Dá para ver bem. Passa ao próximo' }, SEEN },
    { 'lab no', { en = 'It is not seen well. On to the next one', es = 'No se ve bien. Pasa a la siguiente', pt = 'Não dá para ver bem. Passa ao próximo' }, SEEN },
    { 'lab skip', { en = 'Leaves this one for another day', es = 'Deja esta para otro día', pt = 'Deixa este para outro dia' } },
    { 'lab back', { en = 'Goes back to the one before', es = 'Vuelve a la anterior', pt = 'Volta ao anterior' } },
    { 'lab stop', { en = 'Ends, and writes the report', es = 'Termina, y escribe el informe', pt = 'Termina, e escreve o relatório' } },
}

local function explain() for _, order in ipairs(ORDERS) do TriggerEvent('chat:describe', table.unpack(order)) end end
AddEventHandler('chat:ready', explain)  -- the chat may start after this one
explain()
