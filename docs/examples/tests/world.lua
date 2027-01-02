-- ES: La hora y el tiempo de todos
test('The time and the weather of everybody', function()
    equal(ScarlettSetTime(21, 30), true)
    equal({ GetClockHours(), GetClockMinutes() }, { 21, 30 })
    equal(ScarlettSetWeather('rain', 60), true)  -- it takes a minute to change
    local weather, changes = ScarlettGetWeather()
    equal({ weather, changes }, { 'rain', false })
    ScarlettSetWeather()  -- again the one of the owner
end)

-- ES: Cuánto tráfico y cuánta gente hay, hasta que el servidor se cierre
test('How much traffic and how many people there are, until the server closes', function()
    SetServerTime(8, 15)
    SetServerWeather('clear')
    SetServerTraffic(0.5)
    SetServerPeds(0.3)
    SetServerCops(false)
    local world = GetServerWorld()
    equal({ world.hour, world.minute, world.weather, world.traffic, world.cops }, { 8, 15, 'clear', 0.5, false })
end)

-- ES: Otra cantidad solo en una dimensión
test('Another amount in one dimension only', function()
    equal(ScarlettSetPopulation(7, 0.0, 0.2, false), true)  -- no traffic, few people, no police
    ScarlettSetPopulation(7)  -- again what the server says
    SetRoutingBucketPopulationEnabled(8, false)
end)

-- ES: Una plaza sin coches, y la calle de al lado como siempre
test('A square without cars, and the street beside it as always', function()
    local square = ScarlettAddPopulationArea(100.0, 50.0, 8.0, 60.0, 0, 0.5)  -- no traffic, half of the people
    equal(ScarlettRemovePopulationArea(square), true)
end)

-- ES: La policía: estrellas, el máximo y las zonas sin ella
test('The police: stars, the most that there may be, and places without it', function(player)
    SetPlayerWantedLevel(player.number, 3, false)
    SetPlayerWantedLevelNow(player.number, false)
    ClearPlayerWantedLevel(player.number)
    equal(GetPlayerWantedLevel(player.number), 0)
    equal(ScarlettSetMaxStars(-1, 2), true)  -- -1 is everybody
    ScarlettSetMaxStars(-1)
    local quiet = ScarlettAddPoliceArea(100.0, 50.0, 8.0, 60.0, 0)
    equal(ScarlettRemovePoliceArea(quiet), true)
end)

-- ES: Quién puede hacer daño a quién
test('Who can hurt whom', function(player)
    SetPlayerPvpTeam(player.number, 2)
    equal(GetPlayerPvpTeam(player.number), 2)
    SetPlayerPassive(player.number, true)
    equal(IsPlayerPassive(player.number), true)
    ScarlettSetPlayerSafe(player.number, true)
    equal(ScarlettIsPlayerSafe(player.number), true)
    ScarlettSetPlayerSafe(player.number, false)
    PlayerPvpCommand(player.number, 'passive off')  -- as if they had written /pvp passive off
    player:hears('chat:addMessage')
    VimpPvpCommand(player.number, 'passive on')
    player:hears('chat:addMessage')
end)

-- ES: Las puertas de los edificios, las tiendas del juego y sus precios
test('The doors of the buildings, the shops of the game and their prices', function(player)
    equal(ScarlettLockDoors(-1, 100.0, 50.0, 8.0, 3.0, true), true)
    equal(ScarlettLockDoors(player.number, 100.0, 50.0, 8.0, 3.0, false), true)  -- but not for this player
    ScarlettLockDoors(-1, 100.0, 50.0, 8.0, 3.0)
    equal(ScarlettCloseGameShops(-1, true), true)
    ScarlettCloseGameShops(-1, false)
    equal(ScarlettSetShopPrice('soda', 9), true)
    ScarlettSetShopPrice('soda')
end)

-- ES: Apagar algo de la historia, y los puntos de los jugadores en el mapa
test('Turn off something of the story, and the dots of the players on the map', function()
    equal(ScarlettSetWorldSystem(-1, 'random_events', false), true)
    ScarlettSetWorldSystem(-1, 'random_events')
    VimpSetGlobalBlips(true)
    equal(GetConvar('playerblips_global', ''), 'true')
end)

-- ES: El personaje que el servidor guarda de cada jugador
test('The character that the server keeps of each player', function(player)
    equal(ScarlettGetCharacter(player.number).created, false)  -- they have not made it
    equal(ScarlettSaveCharacter(player.number, 'lucia', nil, { 0xC1676513 }), true)
    local kept = ScarlettGetCharacter(player.number)
    equal({ kept.base, kept.pieces }, { 'lucia', { 0xC1676513 } })
    local asks, making, world = ScarlettCreatorSettings()
    equal({ asks, #making, #world }, { true, 4, 4 })  -- x, y, z and where to look
end)
