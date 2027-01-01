local CAR, PERSON = 0x1234567812345678, 0x2234567812345678

-- ES: Hacer un coche y una persona, y quitarlos
test('Make a car and a person, and take them away', function()
    local car = CreateVehicle(CAR, 10.0, 20.0, 5.0, 90.0, true, true)
    local other = CreateVehicleServerSetter(CAR, 'automobile', 30.0, 20.0, 5.0, 90.0)
    local person = CreatePed(4, PERSON, 12.0, 20.0, 5.0, 0.0, true, true)
    equal(DoesEntityExist(car), true)
    equal({ GetEntityType(car), GetEntityType(person) }, { 2, 1 })
    equal(GetEntityModel(car), CAR)
    equal(#GetAllVehicles(), 2)
    equal(#GetAllPeds(), 1)
    equal(#GetGamePool('CVehicle'), 2)
    DeleteVehicle(other)
    DeletePed(person)
    DeleteEntity(car)
    equal(DoesEntityExist(car), false)
end)

-- ES: Dónde está, hacia dónde mira y cómo de entero
test('Where it is, which way it looks and how whole', function()
    local car = CreateVehicle(CAR, 10.0, 20.0, 5.0, 90.0, true, true)
    equal(GetEntityCoords(car), vector3(10.0, 20.0, 5.0))
    equal(math.floor(GetEntityHeading(car) + 0.5), 90)
    equal(math.floor(GetEntityRotation(car).z + 0.5), 90)
    equal(GetEntityHealth(car), 1000)
    DeleteEntity(car)
end)

-- ES: El personaje de un jugador
test('The character of a player', function(player)
    player:goes(100.0, 50.0, 8.0, 180.0)
    local ped = GetPlayerPed(player.number)
    equal(GetEntityCoords(ped), vector3(100.0, 50.0, 8.0))
    equal(IsPedAPlayer(ped), true)
    equal(GetEntityHealth(ped), 200)
    equal(GetPedArmour(ped), 0)
    equal(GetSelectedPedWeapon(ped), 0)
    equal(GetCurrentPedWeapon(ped), 0)
end)

-- ES: Quién va en qué coche
test('Who goes in which car', function(player)
    local car, ped = CreateVehicle(CAR, 10.0, 20.0, 5.0, 90.0, true, true), GetPlayerPed(player.number)
    equal(IsPedInAnyVehicle(ped), false)
    player:sits(car)
    equal(IsPedInAnyVehicle(ped), true)
    equal(GetVehiclePedIsIn(ped, false), car)
    equal(GetPedInVehicleSeat(car, -1), ped)  -- -1 is who drives
    DeleteEntity(car)
end)

-- ES: El número que tiene para todos, y el juego que lo mueve
test('The number that everybody has for it, and the game that moves it', function()
    local car = CreateVehicle(CAR, 10.0, 20.0, 5.0, 90.0, true, true)
    local number = NetworkGetNetworkIdFromEntity(car)
    equal(NetworkDoesNetworkIdExist(number), true)
    equal(NetworkGetEntityFromNetworkId(number), car)
    equal(NetworkGetEntityOwner(car) >= -1, true)
    DeleteEntity(car)
end)

-- ES: En otra dimensión, desde más lejos, y cuando nadie lo cuida
test('In another dimension, from farther away, and when nobody looks after it', function(player)
    local car = CreateVehicle(CAR, 10.0, 20.0, 5.0, 90.0, true, true)
    SetEntityRoutingBucket(car, 3)
    equal(GetEntityRoutingBucket(car), 3)
    SetEntityDistanceCullingRadius(car, 500.0)  -- it is seen from 500 metres
    SetPlayerCullingRadius(player.number, 600.0)  -- this player sees everything from 600
    SetEntityOrphanMode(car, 2)  -- it stays when nobody is near
    equal(GetEntityOrphanMode(car), 2)
    DeleteEntity(car)
end)

-- ES: La matrícula, la gasolina y el cierre
test('The plate, the fuel and the lock', function(player)
    local car = CreateVehicle(CAR, 10.0, 20.0, 5.0, 90.0, true, true)
    SetVehicleNumberPlateText(car, 'BAKERY 1')
    equal(GetVehicleNumberPlateText(car), 'BAKERY 1')
    SetVehicleFuelLevel(car, 50.0)
    equal(GetVehicleFuelLevel(car) > 0, true)
    ScarlettLockVehicle(car, true)
    equal(GetVehicleDoorLockStatus(car), 2)
    ScarlettGiveVehicleKey(car, player.number)
    equal(ScarlettHasVehicleKey(car, player.number), true)
    ScarlettTakeVehicleKey(car, player.number)
    equal(ScarlettHasVehicleKey(car, player.number), false)
    DeleteEntity(car)
end)

-- ES: La pintura y las piezas de un coche, guardadas y puestas en otro
test('The paint and the parts of a car, kept and put on another one', function()
    local car, other = CreateVehicle(CAR, 10.0, 20.0, 5.0, 90.0, true, true), CreateVehicle(CAR, 16.0, 20.0, 5.0, 90.0, true, true)
    equal(ScarlettGetVehicleLook(car), nil)  -- as the game makes it. What its driver changes in a workshop is here a moment later
    equal(ScarlettSetVehicleLook(car, 'AQAAAAIAAAA='), true)
    local kept = ScarlettGetVehicleLook(car)  -- a text, for a SetResourceKvp or a database
    equal(ScarlettSetVehicleLook(other, kept), true)
    equal(ScarlettGetVehicleLook(other), kept)
    DeleteEntity(car)
    DeleteEntity(other)
end)

-- ES: Un coche aparcado que espera a que alguien lo coja, y luego hay otro
test('A parked car that waits for somebody to take it, and then there is another', function()
    local spot = ScarlettParkVehicle(CAR, 40.0, 20.0, 5.0, 90.0, { plate = 'RENT 1', fuel = 80, refill = 600 })
    Wait(1200)
    equal(DoesEntityExist(ScarlettGetParkedVehicle(spot)), true)
    equal(ScarlettUnparkVehicle(spot), true)
end)

-- ES: Lo que hace el juego de quien lo mueve, a petición del servidor
test('What the game of whoever moves it does, when the server asks', function(player)
    local ped = GetPlayerPed(player.number)
    local car = CreateVehicle(CAR, 10.0, 20.0, 5.0, 90.0, true, true)
    SetEntityCoords(ped, 100.0, 50.0, 8.0, false, false, false, false)
    SetEntityHeading(ped, 90.0)
    FreezeEntityPosition(ped, true)
    SetPedArmour(ped, 50)
    GiveWeaponToPed(ped, `WEAPON_PISTOL`, 30, false, true)
    SetPedAmmo(ped, `WEAPON_PISTOL`, 60)
    RemoveWeaponFromPed(ped, `WEAPON_PISTOL`)
    RemoveAllPedWeapons(ped, true)
    ClearPedTasks(ped)
    ClearPedTasksImmediately(ped)
    TaskWarpPedIntoVehicle(ped, car, -1)
    SetPedIntoVehicle(ped, car, -1)
    SetVehicleDoorsLocked(car, 2)
    SetVehicleColours(car, 12, 12)
    SetVehicleCustomPrimaryColour(car, 255, 120, 0)
    SetVehicleCustomSecondaryColour(car, 0, 0, 0)
    DeleteEntity(car)
end)
