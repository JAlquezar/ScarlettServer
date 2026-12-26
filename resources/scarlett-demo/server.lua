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

-- La base de datos que viene con el servidor: cada vez, una fila mas, tambien despues de reiniciar.
function orders.datos(player)
    local name = GetPlayerName(player)
    if GetResourceState('oxmysql') ~= 'started' then return say(player, 'La base de datos esta apagada: /base oxmysql on') end
    exports.oxmysql:query('CREATE TABLE IF NOT EXISTS demo_notes (id INT AUTO_INCREMENT PRIMARY KEY, who VARCHAR(64) NOT NULL)', {}, function()
        exports.oxmysql:insert('INSERT INTO demo_notes (who) VALUES (?)', { name }, function(id)
            exports.oxmysql:scalar('SELECT COUNT(*) FROM demo_notes WHERE who = ?', { name }, function(mine)
                say(player, ('Fila %s guardada en la base de datos. Tuyas hay %s'):format(tostring(id), tostring(mine)))
            end)
        end)
    end)
end

RegisterNetEvent('demo:order', function(name)
    local order = type(name) == 'string' and orders[name:lower()]
    if order then order(source) else say(source, 'Escribe /demo y una de estas: saludo, suma, coche, limpiar, visitas, puertas, copia, objeto, dibujo, ropa, datos, pantalla, bucle') end
end)

-- La puerta: con "/demo puerta" en la consola del servidor, quien entra espera una cola de mentira y rellena un formulario.
local door = false
AddEventHandler('playerConnecting', function(name, _, deferrals)
    if not door then return end
    deferrals.defer()
    Wait(0)
    for place = 3, 1, -1 do
        deferrals.update(('Hola, %s. Estas en el puesto %d de la cola'):format(name, place))
        Wait(2000)
    end
    deferrals.presentCard({
        type = 'AdaptiveCard',
        body = {
            { type = 'TextBlock', text = 'Tu personaje', size = 'Large', weight = 'Bolder' },
            { type = 'Input.Text', id = 'who', label = 'Nombre', isRequired = true, errorMessage = 'Escribe un nombre' },
            { type = 'Input.Date', id = 'born', label = 'Fecha de nacimiento' },
        },
        actions = { { type = 'Action.Submit', title = 'Entrar' } },
    }, function(data)
        if type(data.who) ~= 'string' or data.who == '' then return deferrals.done('Hace falta un nombre. Vuelve a entrar') end
        print(('%s entra como %s, nacido el %s'):format(name, data.who, tostring(data.born)))
        deferrals.done()
    end)
end)

-- En la consola del servidor.
RegisterCommand('demo', function(_, args)
    if args[1] == 'puerta' then door = not door return print(door and 'La puerta pregunta a quien entra' or 'Se entra sin preguntas') end
    print(('jugadores listos: %d, coches: %d, suma: %d'):format(count(ready), #cars, GlobalState.demo))
    if args[1] == 'limpiar' then orders.limpiar() end
end, true)
