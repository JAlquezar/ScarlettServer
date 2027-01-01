local BENCH, GUARD, BOX = 0x3234567812345678, 0x2234567812345678, 0x4234567812345678

-- ES: Dejar un banco y un guardia en la calle, para todos y también para quien llegue después
test('Leave a bench and a guard in the street, for everybody and for whoever comes later', function()
    local bench = ScarlettPlaceObject(BENCH, 10.0, 20.0, 5.0, 90.0, { sight = 60 })
    local guard = ScarlettPlacePed(GUARD, 12.0, 20.0, 5.0, 180.0, { scenario = 'WORLD_HUMAN_GUARD_STAND', bucket = 5 })
    equal(ScarlettGetPlaced(bench), vector3(10.0, 20.0, 5.0))
    equal(select(2, ScarlettGetPlaced(guard)), 5)  -- the dimension
    equal(ScarlettMovePlaced(bench, 11.0, 20.0, 5.0, 0.0), true)
    equal(ScarlettGetPlaced(bench), vector3(11.0, 20.0, 5.0))
    equal(ScarlettActPlaced(guard, { scenario = 'WORLD_HUMAN_SMOKING' }), true)
    equal(ScarlettActPlaced(bench, {}), false)  -- a bench does nothing
    equal({ ScarlettRemovePlaced(bench), ScarlettRemovePlaced(guard) }, { true, true })
    equal(ScarlettGetPlaced(bench), nil)
end)

-- ES: Una caja en la mano derecha de un jugador, que ven todos
test('A box in the right hand of a player, that everybody sees', function(player)
    local box = ScarlettAttachObject(GetPlayerPed(player.number), BOX, 57005, 0.1, 0.0, 0.0, 0.0, 90.0, 0.0)
    equal(box ~= 0, true)
    equal(ScarlettRemovePlaced(box), true)
end)

-- ES: Un fuego que se apaga solo al minuto
test('A fire that goes out by itself after a minute', function()
    local fire = ScarlettStartFire(10.0, 20.0, 5.0, 3, { gas = true, seconds = 60 })
    equal(fire ~= 0, true)
    skip(61000)
    Wait(1200)
    equal(ScarlettRemovePlaced(fire), false)  -- there is none any more
end)

-- ES: Llevar a un jugador a cuestas, y soltarlo
test('Carry a player, and let go', function(player)
    local leo = join('Leo')
    player:goes(10.0, 20.0, 5.0)
    leo:goes(11.0, 20.0, 5.0)
    equal(ScarlettAttachPlayer(leo.number, GetPlayerPed(player.number), 0, 0.3, 0.1, 0.6, 0.0, 0.0, 0.0), true)
    equal(ScarlettGetPlayerCarrier(leo.number), GetPlayerPed(player.number))
    equal(ScarlettDetachPlayer(leo.number), true)
    equal(ScarlettGetPlayerCarrier(leo.number), 0)
end)

-- ES: Que nadie vea a un jugador
test('Nobody sees a player', function(player)
    equal(ScarlettHidePlayer(player.number, true), true)
    equal(ScarlettIsPlayerHidden(player.number), true)
    ScarlettHidePlayer(player.number, false)
    equal(ScarlettIsPlayerHidden(player.number), false)
end)

-- ES: Hacer que un jugador se caiga, desde el servidor
test('Make a player fall, from the server', function(player)
    SetPedToRagdoll(GetPlayerPed(player.number), 2000, 2000, 0, false, false, false)
    equal(player:hears('scarlett:order'), 'SetPedToRagdoll')
    SetPedToRagdollWithFall(GetPlayerPed(player.number), 2000, 2000, 0, 0.0, 1.0, 0.0, 1.0, 0.0, 0.0, 0.0, 0.0, 0.0, 0.0)
    equal(player:hears('scarlett:order'), 'SetPedToRagdollWithFall')
end)
