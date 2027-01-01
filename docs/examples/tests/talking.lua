-- ES: Lo que manda un juego, y lo que se le contesta
test('What a game sends, and what it is answered', function(player)
    RegisterNetEvent('shop:buy', function(what)
        local buyer = source
        TriggerClientEvent('shop:bought', buyer, what, 3)
    end)
    player:emits('shop:buy', 'bread')
    equal({ player:hears('shop:bought') }, { 'bread', 3 })
end)

-- ES: A todos a la vez, también algo grande sin llenar la conexión
test('To everybody at once, also something big without filling the connection', function(player)
    local leo = join('Leo')
    TriggerClientEvent('news', -1, 'It rains')
    equal(leo:hears('news'), 'It rains')
    TriggerLatentClientEvent('map', player.number, 50000, { 1, 2, 3 })
    equal(player:hears('map'), { 1, 2, 3 })
end)

-- ES: Entre recursos del servidor, y uno que dice que no
test('Between resources of the server, and one that says no', function()
    local heard
    local handler = AddEventHandler('door:opened', function(which) heard = which end)
    TriggerEvent('door:opened', 'bank')
    equal(heard, 'bank')
    RemoveEventHandler(handler)
    TriggerEvent('examples:refuse')  -- who hears it calls CancelEvent()
    equal(WasEventCanceled(), true)
    TriggerEvent('nobody:says:no')
    equal(WasEventCanceled(), false)
end)

-- ES: Decir que no a un evento
test('Say no to an event', function()
    local handler = AddEventHandler('may:i', function() CancelEvent() end)
    TriggerEvent('may:i')
    equal(WasEventCanceled(), true)
    RemoveEventHandler(handler)
end)

-- ES: Eventos de la red con los otros nombres que tienen
test('Events of the network with the other names that they have', function(player)
    RegisterServerEvent('old:way')
    AddEventHandler('old:way', function() TriggerClientEvent('old:answer', source) end)
    player:emits('old:way')
    player:hears('old:answer')
    AddNetEventHandler('other:way', function() TriggerClientEvent('other:answer', source) end)
    player:emits('other:way')
    player:hears('other:answer')
end)

-- ES: Un evento que ya viene empaquetado
test('An event that is already packed', function(player)
    local data = msgpack.pack_args('a', 1)
    TriggerClientEventInternal('packed', player.number, data, #data)
    equal({ player:hears('packed') }, { 'a', 1 })
    TriggerLatentClientEventInternal('packed', player.number, data, #data, 50000)
    player:hears('packed')
    local heard
    local handler = AddEventHandler('packed:here', function(what) heard = what end)
    TriggerEventInternal('packed:here', data, #data)
    equal(heard, 'a')
    RemoveEventHandler(handler)
end)

-- ES: Una orden del chat
test('An order in the chat', function(player)
    RegisterCommand('hello', function(source, args) TriggerClientEvent('hello', source, args[1]) end, false)
    player:says('/hello Leo')
    equal(player:hears('hello'), 'Leo')
    ExecutePlayerCommand(player.number, 'hello Eva')  -- as if they had written it
    equal(player:hears('hello'), 'Eva')
end)

-- ES: Dar una orden desde un recurso, y saber cuáles hay
test('Give an order from a resource, and know which ones there are', function()
    local who
    RegisterCommand('count', function(source) who = source end, true)
    ExecuteCommand('count')
    equal(who, 0)  -- 0 is the console
    equal(GetResourceCommands('examples')[1].name, 'examples')
    equal(#GetRegisteredCommands() >= 2, true)
    equal(RunServerCommand('say hello'), true)  -- an order of the console of the server
end)

-- ES: Un juego pregunta al servidor y espera la respuesta
test('A game asks the server and waits for the answer', function(player)
    RegisterServerCallback('price', function(source, what) return what == 'bread' and 3 or nil end)
    equal(player:asks('price', 'bread'), 3)
end)

-- ES: El servidor pregunta al juego de un jugador
test('The server asks the game of a player', function(player)
    player:answers('where', function(what) return what .. ' is here' end)
    equal(TriggerClientCallbackAwait('where', player.number, 'the car'), 'the car is here')
    local said
    TriggerClientCallback('where', player.number, function(answer) said = answer end, 'the boat')
    Wait(100)
    equal(said, 'the boat is here')
end)

-- ES: Cuántas veces por segundo puede llegar un evento
test('How many times a second an event may arrive', function(player)
    local times = 0
    RegisterNetEvent('press', function() times = times + 1 end)
    SetNetEventLimit('press', 1, 2)  -- once a second, and two at once
    for _ = 1, 5 do player:emits('press') end
    equal(times, 2)
    SetNetEventLimit('press')
end)

-- ES: Escribir en la consola, y leer lo que dicen los demás
test('Write in the console, and read what the others say', function()
    local lines = {}
    RegisterConsoleListener(function(channel, text) lines[#lines + 1] = text end)
    RconPrint('one\n')
    RconLog({ what = 'two' })
    equal(type(GetConsoleBuffer()), 'string')
end)
