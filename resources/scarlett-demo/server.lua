-- Scarlett: demostracion de scripts (Apache-2.0). Lado del servidor.
local cars, ready = {}, {}
GlobalState.demo = 0

local function say(who, text) TriggerClientEvent('chat:addMessage', who, { args = { 'Demo', text } }) end
local function count(t) local n = 0 for _ in pairs(t) do n = n + 1 end return n end

RegisterNetEvent('demo:ready', function()
    ready[source] = true
    print(('%s lo tiene en marcha (%d de %d jugadores)'):format(GetPlayerName(source), count(ready), #GetPlayers()))
    say(-1, ('%d de %d jugadores listos'):format(count(ready), #GetPlayers()))
end)

AddEventHandler('playerDropped', function() ready[source] = nil end)

-- Lo que cada uno escribe despues de /demo.
local orders = {}

function orders.saludo(player)
    TriggerClientEvent('demo:hello', -1, player, GetPlayerName(player))
end

function orders.suma()
    GlobalState.demo = GlobalState.demo + 1
end

function orders.coche(player)
    local mine = GetVehiclePedIsIn(GetPlayerPed(player), false)
    if mine == 0 then return say(player, 'Sube antes a un coche: se crea otro igual a su lado') end
    if #cars >= 10 then return say(player, 'Ya hay 10. Usa /demo limpiar') end
    local at, heading = GetEntityCoords(mine), GetEntityHeading(mine)
    local side = math.rad(heading)
    local car = CreateVehicle(GetEntityModel(mine), at.x + math.cos(side) * 4.0, at.y + math.sin(side) * 4.0, at.z, heading, true, true)
    if car == 0 then return say(player, 'El servidor no ha podido crearlo. Hace falta /entities vehicles o mas') end
    cars[#cars + 1] = car
    Entity(car).state.owner = GetPlayerName(player)
    TriggerClientEvent('demo:car', -1, NetworkGetNetworkIdFromEntity(car))
    print(('coche %d creado para %s'):format(NetworkGetNetworkIdFromEntity(car), GetPlayerName(player)))
end

function orders.limpiar()
    for _, car in ipairs(cars) do if DoesEntityExist(car) then DeleteEntity(car) end end
    say(-1, ('%d coches de la demostracion borrados'):format(#cars))
    cars = {}
end

RegisterNetEvent('demo:order', function(name)
    local order = type(name) == 'string' and orders[name:lower()]
    if order then order(source) else say(source, 'Escribe /demo y una de estas: saludo, suma, coche, limpiar, visitas, puertas, pantalla, bucle') end
end)

-- En la consola del servidor.
RegisterCommand('demo', function(_, args)
    print(('jugadores listos: %d, coches: %d, suma: %d'):format(count(ready), #cars, GlobalState.demo))
    if args[1] == 'limpiar' then orders.limpiar() end
end, true)
