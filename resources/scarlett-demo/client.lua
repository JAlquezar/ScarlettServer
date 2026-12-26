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

-- Lo que crea un script de este PC. Dentro de un hilo, porque el juego tarda varios fotogramas.
local function ahead(meters)
    local at, side = GetEntityCoords(PlayerPedId()), math.rad(GetEntityHeading(PlayerPedId()))
    return at.x - math.sin(side) * meters, at.y + math.cos(side) * meters, at.z
end

function orders.copia()
    local car = GetVehiclePedIsIn(PlayerPedId(), false)
    if car == 0 then return say('Sube antes a un coche: este PC crea otro igual delante') end
    CreateThread(function()
        local x, y, z = ahead(8.0)
        local made = CreateVehicle(GetEntityModel(car), x, y, z, GetEntityHeading(car), true, false)
        say(made ~= 0 and 'Coche creado por el script de este PC. Se borra al parar la demostracion' or 'El juego no ha creado el coche')
    end)
end

function orders.objeto()
    CreateThread(function()
        local x, y, z = ahead(2.0)
        local made = CreateObject('prop_am_carwash_wax_01a', x, y, z, false, false, false)
        say(made ~= 0 and 'Objeto creado a 2 metros, delante de ti. Solo lo ves tu' or 'El juego no ha creado el objeto')
    end)
end

function orders.dibujo()
    CreateThread(function()
        local ends = GetGameTimer() + 8000
        while GetGameTimer() < ends do
            DrawVimpRect(660, 120, 600, 90, 0x1C2430, 0.85)
            DrawVimpText('Dibujado por un script', 960, 140, 40, 'plain', 0xFFFFFF, 1, 1)
            Wait(0)
        end
        say('Dibujo terminado: eran un cuadro y un texto, arriba y en el centro, durante 8 segundos')
    end)
end

-- Se quita la ultima prenda y a los 6 segundos vuelve todo.
function orders.ropa()
    CreateThread(function()
        local worn, all, some, styles = GetPlayerOutfit(), {}, {}, {}
        for i, piece in ipairs(worn) do all[i], styles[i] = piece.hash, piece.variant if i < #worn then some[i] = piece.hash end end
        if #worn < 2 then return say('El juego no dice que ropa llevas') end
        say(('Llevas %d prendas. Quito la ultima: %s'):format(#worn, tostring(SetPlayerOutfit(some, { table.unpack(styles, 1, #some) }))))
        Wait(6000)
        say('Vuelve toda la ropa: ' .. tostring(SetPlayerOutfit(all, styles)))
    end)
end

-- Un recurso mal escrito. El juego debe seguir, y el recurso se para solo a la quinta.
function orders.bucle()
    say('Un bucle sin fin: tirones cortos, y el recurso se para solo en este PC')
    CreateThread(function() while true do Wait(1000) CreateThread(function() while true do end end) end end)
end

-- Una pagina: se abre con /demo pantalla o con F9, y el jugador puede cambiar la tecla con /bind.
local walking = false
local function screen(open)
    walking = false
    SetNuiFocusKeepInput(false)
    SetNuiFocus(open, open)
    SendNUIMessage({ type = open and 'open' or 'close', name = GetPlayerName(PlayerId()), visits = GetResourceKvpInt('visits') })
end

function orders.pantalla() screen(true) end
RegisterCommand('demo-pantalla', orders.pantalla)
RegisterKeyMapping('demo-pantalla', 'Demostracion: abrir la pagina', 'keyboard', 'F9')

RegisterNUICallback('close', function(_, cb) screen(false) cb(true) end)
RegisterNUICallback('greet', function(_, cb) TriggerServerEvent('demo:order', 'saludo') cb(true) end)
RegisterNUICallback('echo', function(data, cb) cb(data.text == '' and '' or 'El juego ha leido: ' .. data.text) end)
RegisterNUICallback('walk', function(_, cb)
    walking = not walking
    SetNuiFocusKeepInput(walking)
    cb(walking)
end)
-- El jugador ha usado Mayusculas + Escape: ya tiene el control, falta quitar la pagina de la vista.
AddEventHandler('scarlett:focusTaken', function(name) if name == GetCurrentResourceName() then screen(false) end end)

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
