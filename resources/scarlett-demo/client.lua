-- Scarlett: demostracion de scripts (Apache-2.0). Lado del jugador.
local blips = {}

local function say(text) TriggerEvent('chat:addMessage', { args = { 'Demo', text } }) end

-- Lo que se resuelve en este PC, sin preguntar al servidor.
local orders = {}

function orders.visitas()
    say(('Has entrado %d veces con la demostracion en este servidor'):format(GetResourceKvpInt('visits')))
end

function orders.puertas()
    local car = GetVehiclePedIsIn(PlayerPedId(), false)
    if car == 0 then return say('Sube antes a un coche') end
    CreateThread(function()
        for door = 0, 3 do SetVehicleDoorOpen(car, door, false, false) Wait(300) end
        Wait(1500)
        SetVehicleDoorsShut(car, false)
        say(('Puertas abiertas y cerradas. Rumbo %.0f grados, %.0f km/h'):format(GetEntityHeading(car), GetEntitySpeed(car) * 3.6))
    end)
end

-- Un recurso mal escrito. El juego debe seguir, y el recurso se para solo a la quinta.
function orders.bucle()
    say('Un bucle sin fin: tirones cortos, y el recurso se para solo en este PC')
    CreateThread(function() while true do Wait(1000) CreateThread(function() while true do end end) end end)
end

RegisterCommand('demo', function(_, args)
    local order = orders[(args[1] or ''):lower()]
    if order then order() else TriggerServerEvent('demo:order', args[1] or '') end
end)

RegisterNetEvent('demo:hello', function(who, name)
    if who == GetPlayerServerId(PlayerId()) then return say('Has saludado a todos') end
    local ped = GetPlayerPed(GetPlayerFromServerId(who))
    if ped == 0 then return say(name .. ' te saluda desde lejos') end
    say(('%s te saluda a %.0f metros'):format(name, #(GetEntityCoords(ped) - GetEntityCoords(PlayerPedId()))))
end)

AddStateBagChangeHandler('demo', 'global', function(_, _, value) say(('La suma compartida va por %d'):format(value)) end)

RegisterNetEvent('demo:car', function(netId)
    for _ = 1, 100 do
        local car = NetworkDoesNetworkIdExist(netId) and NetworkGetEntityFromNetworkId(netId) or 0
        if car ~= 0 and DoesEntityExist(car) then
            blips[netId] = AddBlipForEntity(car)
            return say(('Coche de %s a %.0f metros'):format(Entity(car).state.owner, #(GetEntityCoords(car) - GetEntityCoords(PlayerPedId()))))
        end
        Wait(200)
    end
    say('El coche nuevo no ha aparecido en 20 segundos: esta lejos, o es un fallo')
end)

-- Las marcas del mapa son de este PC: se quitan cuando el coche ya no esta, y al parar.
CreateThread(function()
    while true do
        Wait(1000)
        for netId, blip in pairs(blips) do
            if not NetworkDoesNetworkIdExist(netId) then RemoveBlip(blip) blips[netId] = nil end
        end
    end
end)
AddEventHandler('onResourceStop', function(name)
    if name == GetCurrentResourceName() then for _, blip in pairs(blips) do RemoveBlip(blip) end end
end)

SetResourceKvpInt('visits', GetResourceKvpInt('visits') + 1)
say('En marcha. Escribe /demo en el chat')
TriggerServerEvent('demo:ready')
