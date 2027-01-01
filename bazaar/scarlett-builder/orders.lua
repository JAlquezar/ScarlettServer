-- Scarlett Builder (Apache-2.0). What the chat shows while an order is written.
local MODEL = { { name = { en = 'model', es = 'modelo', pt = 'modelo' }, help = { en = 'Like prop_am_bench_01a', es = 'Como prop_am_bench_01a', pt = 'Como prop_am_bench_01a' } } }
local ORDERS = {
    { 'build', { en = 'Puts a thing of the game in the city, for everybody', es = 'Pone una cosa del juego en la ciudad, para todos', pt = 'Coloca uma coisa do jogo na cidade, para todos' }, MODEL },
    { 'build light', { en = 'Puts a light', es = 'Pone una luz', pt = 'Coloca uma luz' }, { { name = { en = 'red green blue', es = 'rojo verde azul', pt = 'vermelho verde azul' }, help = { en = 'From 0 to 255', es = 'De 0 a 255', pt = 'De 0 a 255' }, optional = true } } },
    { 'build air', { en = 'Whether the next ones can be walked on', es = 'Si los siguientes se pueden pisar', pt = 'Se dá para pisar nos próximos' } },
    { 'build hide', { en = 'Takes the piece of the city in front of you out of sight', es = 'Oculta la pieza de la ciudad que tienes delante', pt = 'Esconde a peça da cidade que está na sua frente' }, { { name = { en = 'radius', es = 'radio', pt = 'raio' }, help = { en = 'Metres, from 0.1 to 25', es = 'Metros, de 0.1 a 25', pt = 'Metros, de 0.1 a 25' }, optional = true } } },
    { 'build show', { en = 'Shows a part of the city that the game keeps hidden', es = 'Enseña una parte de la ciudad que el juego tiene oculta', pt = 'Mostra uma parte da cidade que o jogo mantém escondida' }, { { name = { en = 'name', es = 'nombre', pt = 'nome' }, help = { en = 'Like int_ufo_1. /piece says whether it is there', es = 'Como int_ufo_1. /piece dice si está', pt = 'Como int_ufo_1. /piece diz se está lá' } } } },
    { 'build remove', { en = 'Removes the nearest one', es = 'Quita el más cercano', pt = 'Remove o mais próximo' } },
    { 'build undo', { en = 'Removes the last one', es = 'Quita el último', pt = 'Remove o último' } },
    { 'build list', { en = 'How many there are', es = 'Cuántos hay', pt = 'Quantos há' } },
    { 'build save', { en = 'Writes them in a file for your resource', es = 'Los escribe en un archivo para tu recurso', pt = 'Escreve todos em um arquivo para o seu recurso' }, { { name = { en = 'name', es = 'nombre', pt = 'nome' } } } },
    { 'build clear', { en = 'Removes everything', es = 'Lo quita todo', pt = 'Remove tudo' } },
}

local function explain() for _, order in ipairs(ORDERS) do TriggerEvent('chat:describe', table.unpack(order)) end end
AddEventHandler('chat:ready', explain)  -- the chat may start after this one
explain()
