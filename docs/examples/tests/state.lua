-- ES: Algo que saben todos los juegos, sin mandar eventos
test('Something that every game knows, without sending events', function()
    GlobalState.round = 3
    equal(GlobalState.round, 3)
    equal(GetStateBagValue('global', 'round'), 3)
end)

-- ES: Lo que se sabe de un jugador, y avisar cuando cambia
test('What is known of a player, and knowing when it changes', function(player)
    local now
    local handler = AddStateBagChangeHandler('job', 'player:' .. player.number, function(_, _, value) now = value end)
    Player(player.number).state:set('job', 'baker', true)  -- true: the games know it too
    Wait(20)
    equal(now, 'baker')
    equal(Player(player.number).state.job, 'baker')
    RemoveStateBagChangeHandler(handler)
    equal(GetPlayerFromStateBagName('player:' .. player.number), player.number)
end)

-- ES: Lo que se sabe de un vehículo
test('What is known of a vehicle', function()
    local car = CreateVehicle(0x1234567812345678, 10.0, 20.0, 5.0, 0.0, true, true)
    Entity(car).state:set('owner', 'Ana', true)
    local name = GetStateBagNameForEntity(car)
    equal(GetStateBagValue(name, 'owner'), 'Ana')
    equal(GetEntityFromStateBagName(name), car)
    equal(GetEntityHandleFromStateBagName(name), car)
    equal(GetEntityStateBagNameFromHandle(car), name)
    DeleteEntity(car)
end)

-- ES: Por el nombre de quién es
test('By the name of whose it is', function(player)
    local bag = 'player:' .. player.number
    EnsureEntityStateBag(GetPlayerPed(player.number))
    SetStateBagValue(bag, 'level', 4, true)
    equal(StateBagHasKey(bag, 'level'), true)
    equal(StateBagHasKey(bag, 'nothing'), false)
    equal(GetStateBagKeys(bag), { 'level' })
end)
