-- Scarlett Races (Apache-2.0). While it runs, each race has a dimension of its own, without traffic, people or police. Everybody in the car goes,
-- and everybody comes back to where they were: when it ends, when they leave it, when they go, and when this resource stops.
World = {}
local FIRST = 73000  -- the dimensions of the races, where nobody else puts anything

local function driverOf(car) return GetPedInVehicleSeat(car, -1) end

-- Who sits in a car, with who drives it first.
local function inside(car)
    local list = {}
    for seat = -1, 6 do
        local ped = GetPedInVehicleSeat(car, seat)
        if ped ~= 0 and IsPedAPlayer(ped) then list[#list + 1] = NetworkGetEntityOwner(ped) end
    end
    return list
end

-- The car that somebody drives, or nil.
function World.carOf(player)
    local ped = GetPlayerPed(player)
    local car = GetVehiclePedIsIn(ped, false)
    return car ~= 0 and driverOf(car) == ped and car or nil
end

function World.open(race)
    if Config.world == false then return end
    race.world, race.people, race.cars = FIRST + race.id, {}, {}
    ScarlettSetPopulation(race.world, 0, 0, false)
end

function World.enter(race, racer)
    if not race.world or not racer.car then return end
    race.cars[racer.car] = race.cars[racer.car] or GetEntityRoutingBucket(racer.car)
    -- The car first: whoever drives it arrives where it already is, and does not lose it on the way.
    SetEntityRoutingBucket(racer.car, race.world)
    for _, one in ipairs(inside(racer.car)) do
        race.people[one] = race.people[one] or { before = GetPlayerRoutingBucket(one), with = racer }
        SetPlayerRoutingBucket(one, race.world)
    end
end

-- Another resource may have taken them somewhere else in the meantime: then they stay there.
function World.leave(race, racer)
    if not race.world then return end
    local car = racer.car
    if car and race.cars[car] then
        if DoesEntityExist(car) and GetEntityRoutingBucket(car) == race.world then SetEntityRoutingBucket(car, race.cars[car]) end
        race.cars[car] = nil
    end
    for player, one in pairs(race.people) do
        if one.with == racer then
            race.people[player] = nil
            if GetPlayerName(player) and GetPlayerRoutingBucket(player) == race.world then SetPlayerRoutingBucket(player, one.before) end
        end
    end
end

function World.close(race)
    if not race.world then return end
    for _, racer in pairs(race.racers) do World.leave(race, racer) end
    ScarlettSetPopulation(race.world, nil, nil, nil)
    race.world = nil
end
