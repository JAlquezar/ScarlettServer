-- Scarlett Races (Apache-2.0). What the chat shows while an order is written.
local TRACK = { name = { en = 'track', es = 'circuito', pt = 'circuito' }, help = { en = 'Its name: /race list shows them', es = 'Su nombre: /race list los enseña', pt = 'O nome: /race list mostra todos' } }
local LAPS = { name = { en = 'laps', es = 'vueltas', pt = 'voltas' }, type = 'number', min = 1, max = Config.laps, optional = true }
local MAKES = not Config.anybody_records and 'command.racetracks' or nil  -- who may make tracks
local ORDERS = {
    { 'race', { en = 'The tracks that there are', es = 'Los circuitos que hay', pt = 'Os circuitos que há' } },
    { 'race list', { en = 'The tracks that there are', es = 'Los circuitos que hay', pt = 'Os circuitos que há' } },
    { 'race start', { en = 'Begins a race, and the others can join', es = 'Empieza una carrera, y los demás pueden apuntarse', pt = 'Começa uma corrida, e os outros podem entrar' }, { TRACK, LAPS } },
    { 'race join', { en = 'Joins the race that is going to start', es = 'Te apunta a la carrera que va a salir', pt = 'Coloca você na corrida que vai começar' }, { { name = TRACK.name, help = { en = 'Only if there are several', es = 'Solo si hay varias', pt = 'Só se houver várias' }, optional = true } } },
    { 'race back', { en = 'Puts you back at the last point, with the car as new', es = 'Te devuelve al último punto, con el coche como nuevo', pt = 'Leva você de volta ao último ponto, com o carro como novo' } },
    { 'race leave', { en = 'Leaves the race', es = 'Sale de la carrera', pt = 'Sai da corrida' } },
    { 'race records', { en = 'The best times of a track', es = 'Los mejores tiempos de un circuito', pt = 'Os melhores tempos de um circuito' }, { TRACK, LAPS } },
    { 'race record', { en = 'Makes a new track while you drive', es = 'Crea un circuito nuevo mientras conduces', pt = 'Cria um circuito novo enquanto você dirige' }, { { name = { en = 'name', es = 'nombre', pt = 'nome' }, help = { en = 'Letters, numbers and dashes: 3 to 24', es = 'Letras, números y guiones: de 3 a 24', pt = 'Letras, números e hifens: de 3 a 24' } } }, MAKES },
    { 'race save', { en = 'Keeps the track that you are making', es = 'Guarda el circuito que estás creando', pt = 'Salva o circuito que você está criando' }, nil, MAKES },
    { 'race cancel', { en = 'Forgets the track that you are making', es = 'Descarta el circuito que estás creando', pt = 'Descarta o circuito que você está criando' }, nil, MAKES },
    { 'race delete', { en = 'Deletes a track and its times', es = 'Borra un circuito y sus tiempos', pt = 'Apaga um circuito e os tempos dele' }, { TRACK }, MAKES },
}

local function explain() for _, order in ipairs(ORDERS) do TriggerEvent('chat:describe', table.unpack(order, 1, 4)) end end
AddEventHandler('chat:ready', explain)  -- the chat may start after this one
explain()
