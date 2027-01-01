-- Scarlett Races (Apache-2.0). What the chat shows while an order is written.
local TRACK = { name = { en = 'track', es = 'circuito' }, help = { en = 'Its name: /race list shows them', es = 'Su nombre: /race list los enseña' } }
local LAPS = { name = { en = 'laps', es = 'vueltas' }, type = 'number', min = 1, max = Config.laps, optional = true }
local MAKES = not Config.anybody_records and 'command.racetracks' or nil  -- who may make tracks
local ORDERS = {
    { 'race', { en = 'The tracks that there are', es = 'Los circuitos que hay' } },
    { 'race list', { en = 'The tracks that there are', es = 'Los circuitos que hay' } },
    { 'race start', { en = 'Begins a race, and the others can join', es = 'Empieza una carrera, y los demás pueden apuntarse' }, { TRACK, LAPS } },
    { 'race join', { en = 'Joins the race that is going to start', es = 'Te apunta a la carrera que va a salir' }, { { name = TRACK.name, help = { en = 'Only if there are several', es = 'Solo si hay varias' }, optional = true } } },
    { 'race back', { en = 'Puts you back at the last point, with the car as new', es = 'Te devuelve al último punto, con el coche como nuevo' } },
    { 'race leave', { en = 'Leaves the race', es = 'Sale de la carrera' } },
    { 'race records', { en = 'The best times of a track', es = 'Los mejores tiempos de un circuito' }, { TRACK, LAPS } },
    { 'race record', { en = 'Makes a new track while you drive', es = 'Crea un circuito nuevo mientras conduces' }, { { name = { en = 'name', es = 'nombre' }, help = { en = 'Letters, numbers and dashes: 3 to 24', es = 'Letras, números y guiones: de 3 a 24' } } }, MAKES },
    { 'race save', { en = 'Keeps the track that you are making', es = 'Guarda el circuito que estás creando' }, nil, MAKES },
    { 'race cancel', { en = 'Forgets the track that you are making', es = 'Descarta el circuito que estás creando' }, nil, MAKES },
    { 'race delete', { en = 'Deletes a track and its times', es = 'Borra un circuito y sus tiempos' }, { TRACK }, MAKES },
}

local function explain() for _, order in ipairs(ORDERS) do TriggerEvent('chat:describe', table.unpack(order, 1, 4)) end end
AddEventHandler('chat:ready', explain)  -- the chat may start after this one
explain()
