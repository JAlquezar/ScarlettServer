-- Scarlett Lab (Apache-2.0). What the functions of the server do in front of the player, and what is known of every function.
-- Nothing is known by itself: only what somebody who was looking at the game has answered.
local FILE = 'reports/functions.json'
local known = {}  -- 'client' or 'server' -> name -> { result = 'seen' or 'fails', version, date, words, with }

local saved = LoadResourceFile(GetCurrentResourceName(), FILE)
if saved then
    local ok, read = pcall(json.decode, saved)
    if ok and type(read) == 'table' then known = read
    else
        SaveResourceFile(GetCurrentResourceName(), 'reports/functions.broken.json', saved, -1)
        print(FILE .. ' could not be read. It is kept in reports/functions.broken.json')
    end
end

local function of(side, name) return known[side] and known[side][name] end

function IsSeen(look)
    for _, name in ipairs(look.functions) do
        local one = of(look.side, name)
        if not one or one.result ~= 'seen' then return false end
    end
    return true
end

-- When there are several, nobody can tell which one it was: each one says the others.
function Learn(test, result, words)
    if not test.functions or result == 'skip' then return end
    local side = test.side or 'client'
    known[side] = known[side] or {}
    for _, name in ipairs(test.functions) do
        known[side][name] = { result = result == 'yes' and 'seen' or 'fails', version = GetConvar('scarlett_version', '?'), date = os.date('%Y-%m-%d'),
            words = words ~= '' and words or nil, with = #test.functions > 1 and table.concat(test.functions, ' ') or nil }
    end
    if not SaveResourceFile(GetCurrentResourceName(), FILE, json.encode(known), -1) then print(FILE .. ' could not be written') end
end

-- How many functions of the looks were seen, how many fail, and how many nobody has looked at.
function Progress()
    local seen, fails, left = 0, 0, 0
    for _, look in ipairs(AllLooks) do
        for _, name in ipairs(look.functions) do
            local one = of(look.side, name)
            if not one then left = left + 1 elseif one.result == 'seen' then seen = seen + 1 else fails = fails + 1 end
        end
    end
    return seen, fails, left
end

-- Each one gets the player and what has to be given back: later(undo).
LookServer = {}
local run = LookServer

local function place(player, meters, side)
    local ped = GetPlayerPed(player)
    local at, turn = GetEntityCoords(ped), math.rad(GetEntityHeading(ped))
    return ped, at.x - math.sin(turn) * meters + math.cos(turn) * side, at.y + math.cos(turn) * meters + math.sin(turn) * side, at.z
end

local function car(player, later)
    local ped, x, y, z = place(player, 0.0, 4.0)
    local it = CreateVehicle(Config.car, x, y, z + 0.5, GetEntityHeading(ped), true, true)
    if it == 0 then return end
    later(function() if DoesEntityExist(it) then DeleteEntity(it) end end)
    return it, ped
end

local function guard(player, later, meters, side)
    local ped, x, y, z = place(player, meters, side)
    local it = CreatePed(4, 's_m_x_aa_securityguard_00', x, y, z, (GetEntityHeading(ped) + 180.0) % 360.0, true, true)
    if it == 0 then return end
    later(function() if DoesEntityExist(it) then DeleteEntity(it) end end)
    return it
end

run['server:SetEntityCoords'] = function(player)
    local ped, x, y, z = place(player, 6.0, 0.0)
    SetEntityCoords(ped, x, y, z, false, false, false, false)
end

run['server:SetEntityHeading'] = function(player) SetEntityHeading(GetPlayerPed(player), 0.0) end

run['server:FreezeEntityPosition'] = function(player, later)
    local held = true
    local function free() if held then held = false FreezeEntityPosition(GetPlayerPed(player), false) end end
    FreezeEntityPosition(GetPlayerPed(player), true)
    later(free)
    SetTimeout(6000, free)
end

run['server:SetPlayerWantedLevel'] = function(player, later)
    local hunted = true
    local function calm() if hunted then hunted = false ClearPlayerWantedLevel(player) end end
    SetPlayerWantedLevel(player, 1, false)
    later(calm)
    SetTimeout(6000, calm)
end

run['server:CreateVehicle'] = function(player, later)
    local it = car(player, later)
    if not it then return 'car_failed' end
    SetVehicleCustomPrimaryColour(it, 220, 20, 20)
    SetVehicleNumberPlateText(it, 'SERVER')
end

run['server:SetVehicleDoorsLocked'] = function(player, later)
    local it = car(player, later)
    if not it then return 'car_failed' end
    SetVehicleDoorsLocked(it, 2)
end

run['server:SetPedIntoVehicle'] = function(player, later)
    local it, ped = car(player, later)
    if not it then return 'car_failed' end
    SetTimeout(1500, function() if DoesEntityExist(it) and GetPlayerName(player) then SetPedIntoVehicle(ped, it, -1) end end)
end

run['server:CreatePed'] = function(player, later)
    local it = guard(player, later, 12.0, 0.0)
    if not it then return 'person_failed' end
    local _, x, y, z = place(player, 2.0, 0.0)
    TaskGoToCoordAnyMeans(it, x, y, z, 1.0, 0, false, 786603, 0.0)
end

run['server:ScarlettPedTasks'] = function(player, later)
    local it = car(player, later)
    if not it then return 'car_failed' end
    local ped = guard(player, later, 8.0, 4.0)
    if not ped then return 'person_failed' end
    local _, x, y, z = place(player, 80.0, 4.0)
    ScarlettPedTasks(ped, { { enter = it, seat = -1, run = true }, { drive = vector3(x, y, z), car = it, speed = 8.0 }, { leave = true }, { hands = 5000 }, { wander = true } })
end

-- The street of a player alone is not known until somebody asks for it: it looks again until there is a car.
run['server:ScarlettStopStreetCar'] = function(player, later)
    local car, over
    local function free() if car then ScarlettFreeStreetCar(car) car = nil end end
    later(function() over = true free() ScarlettWatchStreet(false) end)
    local function look(left)
        if over or not GetPlayerName(player) then return end
        for _, one in ipairs(ScarlettGetStreetCars(GetEntityCoords(GetPlayerPed(player)), 40.0)) do
            if not one.busy and ScarlettStopStreetCar(one.car) then
                car = one.car
                return SetTimeout(12000, free)
            end
        end
        if left > 0 then SetTimeout(1000, function() look(left - 1) end) end
    end
    look(30)
end

run['server:TaskCombatPed'] = function(player, later)
    local one, other = guard(player, later, 12.0, -3.0), guard(player, later, 12.0, 3.0)
    if not one or not other then return 'person_failed' end
    TaskCombatPed(one, other, 0, 16)
    TaskCombatPed(other, one, 0, 16)
end
