-- Scarlett Garage (Apache-2.0). What the chat shows while an order is written.
local MODELS = {}
for i, car in ipairs(Config.shop) do MODELS[i] = { value = car.model, help = ('%s  $%d'):format(car.name, car.price) } end
local CAR = { name = { en = 'number', es = 'número' }, help = { en = 'The one that /garage list says', es = 'El que dice /garage list' }, type = 'number', min = 1, max = Config.most }
local ORDERS = {
    { 'garage', { en = 'Your cars', es = 'Tus coches' } },
    { 'garage shop', { en = 'The cars that you can buy', es = 'Los coches que puedes comprar' } },
    { 'garage list', { en = 'Your cars in the chat, with their numbers', es = 'Tus coches en el chat, con sus números' } },
    { 'garage buy', { en = 'Buys a car', es = 'Compra un coche' }, { { name = { en = 'model', es = 'modelo' }, type = 'choice', options = MODELS } } },
    { 'garage out', { en = 'Takes a car out of the garage', es = 'Saca un coche del garaje' }, { CAR } },
    { 'garage store', { en = 'Keeps the car that is next to you', es = 'Guarda el coche que tienes al lado' } },
    { 'garage lock', { en = 'Locks your car, or opens it', es = 'Cierra tu coche, o lo abre' } },
    { 'garage find', { en = 'Your car on the map', es = 'Tu coche en el mapa' } },
    { 'garage sell', { en = 'Sells a car', es = 'Vende un coche' }, { CAR } },
}

local function explain() for _, order in ipairs(ORDERS) do TriggerEvent('chat:describe', table.unpack(order)) end end
AddEventHandler('chat:ready', explain)  -- the chat may start after this one
explain()
