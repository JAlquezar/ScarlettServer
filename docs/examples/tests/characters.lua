local CAR, GUARD = 0xE35F4C932B2E9C3F, 0x2234567812345678

local function somebody() return CreatePed(4, GUARD, 10.0, 20.0, 5.0, 90.0, true, true) end
-- What it is doing now, as one word.
local function doing(ped) return (ScarlettGetPedTask(ped)) end

-- ES: Un personaje que corre a un coche, conduce a un sitio, se baja y se pone a fumar
test('A character that runs to a car, drives to a place, gets out and smokes', function()
    local ped, car = somebody(), CreateVehicle(CAR, 30.0, 20.0, 5.0, 90.0, true, true)
    equal(ScarlettPedTasks(ped, {
        { enter = car, seat = -1, run = true },
        { drive = vector3(900.0, 40.0, 6.0), car = car, speed = 20.0 },
        { leave = true },
        { scenario = 'WORLD_HUMAN_SMOKING', ms = 30000 },
    }), true)
    equal({ ScarlettGetPedTask(ped) }, { 'enter', 1, 4 })
    equal(ScarlettPedTasks(ped, { dance = true }), false)  -- and why not, as the second one
    equal(ScarlettPedTasks(ped, {}), true)                 -- it stops
    equal(ScarlettGetPedTask(ped), nil)
    DeleteEntity(ped)
    DeleteEntity(car)
end)

-- ES: Un escolta que va con un jugador, sube a su coche y pelea con quien le ataque
test('An escort that goes with a player, gets in their car and fights whoever attacks them', function(player)
    local ped = somebody()
    GiveWeaponToPed(ped, 'WEAPON_PISTOL', 200, false, true)
    equal(ScarlettPedTasks(ped, { protect = GetPlayerPed(player.number), ride = true }), true)
    equal(doing(ped), 'protect')
    DeleteEntity(ped)
end)

-- ES: Una ronda que no se acaba
test('A round that never ends', function()
    local ped = somebody()
    equal(ScarlettPedTasks(ped, { { go = vector3(20.0, 20.0, 5.0) }, { stay = 3000 }, { go = vector3(10.0, 20.0, 5.0) }, { look = vector3(0.0, 0.0, 5.0), ms = 2000 } }, { loop = true }), true)
    equal({ ScarlettGetPedTask(ped) }, { 'go', 1, 4 })
    DeleteEntity(ped)
end)

-- ES: Las funciones de FiveM, a pie
test('The functions of FiveM, on foot', function(player)
    local ped, who = somebody(), GetPlayerPed(player.number)
    TaskGoToCoordAnyMeans(ped, 40.0, 20.0, 5.0, 2.0, 0, false, 786603, 0.0)
    equal({ doing(ped), GetPedScriptTaskCommand(ped) == GetHashKey('SCRIPT_TASK_GO_TO_COORD_ANY_MEANS'), GetPedScriptTaskStage(ped) < 3 }, { 'go', true, true })
    TaskGoStraightToCoord(ped, 40.0, 20.0, 5.0, 1.0, 20000, 0.0, 0.5)
    TaskFollowNavMeshToCoord(ped, 40.0, 20.0, 5.0, 1.0, 20000, 2.0, false, 0.0)
    TaskGoToEntity(ped, who, -1, 2.0, 1.0, 0, 0)
    equal(doing(ped), 'go')
    TaskFollowToOffsetOfEntity(ped, who, 0.0, -1.0, 0.0, 1.0, -1, 3.0, true)
    equal(doing(ped), 'follow')
    TaskTurnPedToFaceEntity(ped, who, 1500)
    TaskTurnPedToFaceCoord(ped, 0.0, 0.0, 5.0, 1500)
    equal(doing(ped), 'look')
    TaskStandStill(ped, 5000)
    equal(doing(ped), 'stay')
    TaskWanderStandard(ped, 10.0, 10)
    equal(doing(ped), 'wander')
    ClearPedTasks(ped)
    equal({ doing(ped), GetPedScriptTaskStage(ped) }, { nil, 3 })
    DeleteEntity(ped)
end)

-- ES: Pelear, huir y rendirse
test('To fight, to run away and to give up', function(player)
    local ped, who = somebody(), GetPlayerPed(player.number)
    TaskCombatPed(ped, who, 0, 16)
    equal(doing(ped), 'attack')
    TaskSmartFleePed(ped, who, 80.0, -1, false, false)
    TaskReactAndFleePed(ped, who)
    TaskSmartFleeCoord(ped, 0.0, 0.0, 5.0, 80.0, -1, false, false)
    equal(doing(ped), 'flee')
    TaskHandsUp(ped, 5000, who, -1, false)
    equal(doing(ped), 'hands')
    TaskCower(ped, -1)
    equal(doing(ped), 'cower')
    DeleteEntity(ped)
end)

-- ES: Una escena y un clip
test('A scene and a clip', function()
    local ped = somebody()
    TaskStartScenarioInPlace(ped, 'WORLD_HUMAN_SMOKING', 0, true)
    equal(doing(ped), 'scenario')
    TaskPlayAnim(ped, 'dictionary', 'clip', 8.0, -8.0, -1, 1, 0.0, false, false, false)
    equal(doing(ped), 'clip')
    DeleteEntity(ped)
end)

-- ES: Las funciones de FiveM, en coche
test('The functions of FiveM, in a car', function()
    local ped, car = somebody(), CreateVehicle(CAR, 30.0, 20.0, 5.0, 90.0, true, true)
    TaskEnterVehicle(ped, car, 10000, -1, 2.0, 1, 0)
    equal(doing(ped), 'enter')
    TaskVehicleDriveToCoord(ped, car, 900.0, 40.0, 6.0, 20.0, 1.0, CAR, 786603, 5.0, true)
    TaskVehicleDriveToCoordLongrange(ped, car, 900.0, 40.0, 6.0, 20.0, 786603, 10.0)
    equal(doing(ped), 'drive')
    TaskVehicleDriveWander(ped, car, 15.0, 786603)
    equal(doing(ped), 'cruise')
    TaskLeaveVehicle(ped, car, 0)
    TaskLeaveAnyVehicle(ped, 0, 0)
    equal(doing(ped), 'leave')
    local driver = CreatePedInsideVehicle(car, 4, GUARD, -1, true, true)
    equal(doing(driver), 'enter')
    DeleteEntity(driver)
    DeleteEntity(ped)
    DeleteEntity(car)
end)
