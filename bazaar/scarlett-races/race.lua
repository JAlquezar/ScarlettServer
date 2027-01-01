-- Scarlett Races (Apache-2.0). The races: there may be several at the same time, each one with its racers, its clock and its world.
local races, raceOf = {}, {}  -- id -> race, and player -> the one where they are
local last = 0
local READY, RUNNING = 'ready', 'running'
local EARLY = 25.0  -- meters from their place. Whoever is farther when it begins has not waited

local orders, tell, placeOf, at, clock = Races.orders, Races.tell, Races.placeOf, Races.at, Races.clock

local function count(race)
    local n = 0
    for _ in pairs(race.racers) do n = n + 1 end
    return n
end

local function tellRacers(race, key, ...) for player in pairs(race.racers) do tell(player, key, ...) end end

local function sorted(state)
    local list = {}
    for _, race in pairs(races) do if not state or race.state == state then list[#list + 1] = race end end
    table.sort(list, function(a, b) return a.id < b.id end)
    return list
end

-- Takes somebody out, to the dimension where they were and with the car free.
local function takeOut(race, player)
    World.leave(race, race.racers[player])
    race.racers[player], raceOf[player] = nil, nil
    TriggerClientEvent('scarlett-races:end', player)
end

local function finish(race, key)
    if races[race.id] ~= race then return end
    if key then tellRacers(race, key) end
    races[race.id] = nil
    World.close(race)
    for player in pairs(race.racers) do
        raceOf[player] = nil
        TriggerClientEvent('scarlett-races:end', player)
    end
end

-- Points passed first, and then who passed the last one before.
local function standings(race)
    local list = {}
    for player, racer in pairs(race.racers) do list[#list + 1] = { player = player, racer = racer } end
    table.sort(list, function(a, b)
        if (a.racer.place or 99) ~= (b.racer.place or 99) then return (a.racer.place or 99) < (b.racer.place or 99) end
        if a.racer.passed ~= b.racer.passed then return a.racer.passed > b.racer.passed end
        if a.racer.when ~= b.racer.when then return a.racer.when < b.racer.when end
        return a.racer.order < b.racer.order
    end)
    return list
end

local function show(race)
    local list = standings(race)
    for i, one in ipairs(list) do
        if not one.racer.place then TriggerClientEvent('scarlett-races:state', one.player, one.racer.passed, i, #list) end
    end
end

-- Why they cannot race there with what they drive, or nothing.
local function cannot(race, player)
    if not World.carOf(player) then return 'in_car' end
    return Races.rides(player) ~= race.kind and 'needs_' .. race.kind or nil
end

-- walking: who is spoken to by somebody on foot has until the start to bring a vehicle.
local function join(race, player, walking)
    local no = cannot(race, player)
    if no and not (walking and no == 'in_car') then return tell(player, no) end
    if count(race) >= (Config.most_racers or 16) then return tell(player, 'full') end
    race.came = race.came + 1
    race.racers[player] = { passed = 0, when = 0, name = GetPlayerName(player), order = race.came }
    raceOf[player] = race
    TriggerClientEvent('scarlett-races:track', player, race.points, race.laps, race.total, { kind = race.kind, gate = race.way.gate })
    tellRacers(race, 'joined', GetPlayerName(player), count(race))
    local away = #(placeOf(player) - at(race.points[1]))
    if away > race.way.near then tell(player, 'far', math.floor(away)) end
    if no then tell(player, 'bring') end
    return true
end

-- ---------------------------------------------------------------- the start

-- A place on the way of whoever recorded the track, so many meters from its beginning: where it is, and where it looks.
local function along(trail, meters)
    for i = 2, #trail do
        local from, to = at(trail[i - 1]), at(trail[i])
        local long = #(to - from)
        if meters <= long or i == #trail then return from + (to - from) * math.min(1.0, meters / math.max(long, 0.01)), to - from end
        meters = meters - long
    end
end

local function facing(way) return (math.deg(math.atan(-way.x, way.y)) + 360.0) % 360.0 end

-- The first one to join is at the front. One at each side of the way, each one a little behind the one before.
-- A track from before 2.0 does not know its first meters, and everybody starts from where they are.
local function places(race, n)
    local trail, list, row, side = race.trail, {}, race.way.row, race.way.side
    if Config.grid == false or not row or type(trail) ~= 'table' or #trail < 3 then return list end
    local long = 0
    for i = 2, #trail do long = long + #(at(trail[i]) - at(trail[i - 1])) end
    for i = 1, n do
        local meters = math.min(long, (n - 1) * row) - (i - 1) * row
        if meters < 0 then break end
        local spot, way = along(trail, meters)
        local flat = math.max(0.01, #vector2(way.x, way.y))
        if i % 2 == 0 then spot = spot + vector3(-way.y / flat * side, way.x / flat * side, 0.0) end
        list[i] = { spot.x, spot.y, spot.z, facing(way) }
    end
    return list
end

-- In the air nobody is moved, stopped or held: a plane that stands still falls, and two that are put in a row crash. Each one goes on flying where
-- they are, as ghosts for the others, and the start is a point that they pass after the "go".
local function line(race)
    local list, ids = standings(race), {}
    local spots = places(race, #list)
    for i, one in ipairs(list) do ids[i] = one.player end
    World.open(race)
    for i, one in ipairs(list) do
        local here, car = placeOf(one.player), World.carOf(one.player)
        one.racer.car, one.racer.spot = car, spots[i]
        one.racer.from = { here.x, here.y, here.z, car and GetEntityHeading(car) or 0.0 }
        World.enter(race, one.racer)
        if spots[i] then Rules.send(one.player, one.racer, spots[i], 8000) end
        TriggerClientEvent('scarlett-races:grid', one.player, spots[i], ids)
    end
end

-- There, with the car as new.
local function put(player, racer, spot)
    Rules.send(player, racer, spot, 5000)
    TriggerClientEvent('scarlett-races:back', player, spot, NetworkGetNetworkIdFromEntity(racer.car))
end

local function begin(race)
    race.began = GetGameTimer()
    for player, racer in pairs(race.racers) do
        racer.when = race.began
        Rules.begin(player, racer, race.began)
        local place = racer.spot or racer.from
        if not race.way.gate and racer.car and #(placeOf(player) - at(place)) > EARLY and DoesEntityExist(racer.car) then
            racer.lost = true
            put(player, racer, place)
        end
    end
    tellRacers(race, 'go')
    show(race)
end

-- Their points do not count again until they go back to the last one.
local function look(race, player, racer, now)
    Rules.drives(player, racer, now)
    local was = racer.lost
    if not Rules.look(player, racer, race.way, now) and not was then tell(player, 'jumped') end
end

local function run(race, wait)
    Wait(wait * 1000)
    if races[race.id] ~= race then return end
    for player in pairs(race.racers) do
        local away, no = #(placeOf(player) - at(race.points[1])), cannot(race, player)
        if away > race.way.near then tell(player, 'far', math.floor(away)) takeOut(race, player)
        elseif no then tell(player, no) takeOut(race, player) end
    end
    if next(race.racers) == nil then
        races[race.id] = nil
        return tell(-1, 'nobody')
    end
    race.state = RUNNING
    line(race)
    for player in pairs(race.racers) do TriggerClientEvent('scarlett-races:count', player, 3) end
    Wait(3000)
    if races[race.id] ~= race then return end
    begin(race)
    while races[race.id] == race do
        Wait(200)
        local now = GetGameTimer()
        for player, racer in pairs(race.racers) do if not racer.place then look(race, player, racer, now) end end
        if now - race.began > 3600000 or (race.ends and now > race.ends) then finish(race, 'over') end
    end
end

local function open(name, track, laps, by, wait)
    laps = track.loop and Races.lapsOf(laps) or 1
    repeat last = last % 1000 + 1 until not races[last]
    -- After the start: the other points, and in a circuit the start again to close the lap.
    -- And before them the start, where it is passed on the move.
    local around, kind = track.loop and #track.points or #track.points - 1, Races.kindOf(track)
    local race = { id = last, track = name, kind = kind, way = Ways[kind], points = track.points, trail = track.trail, laps = laps, total = around * laps + (Ways[kind].gate and 1 or 0),
                   racers = {}, state = READY, places = 0, came = 0, by = by, starts = GetGameTimer() + wait * 1000 }
    races[race.id] = race
    return race
end

local function call(race, wait)
    tell(-1, 'open', race.by, race.track, race.laps, wait)
    if race.kind ~= 'road' then tell(-1, 'by_' .. race.kind) end
    CreateThread(function() run(race, wait) end)
end

local function start(player, name, laps, walking)
    local track = Races.load(name)
    if not track then return tell(player, 'no_track', name:sub(1, 24)) end
    if Ways[Races.kindOf(track)].off then return tell(player, 'kind_off') end
    for _, race in ipairs(sorted(READY)) do if race.track == name then return tell(player, 'busy') end end
    if raceOf[player] or Races.sprinting(player) then return tell(player, 'already') end
    if #sorted() >= (Config.most_races or 8) then return tell(player, 'too_many') end
    local race = open(name, track, laps, GetPlayerName(player), Config.wait)
    if not join(race, player, walking) then races[race.id] = nil return end
    call(race, Config.wait)
end
function orders.start(player, name, laps) start(player, name, laps) end

-- For other resources: a race that nobody has to start. by: who the chat says. Where it starts, or nothing if it cannot be.
exports('OpenRace', function(name, laps, wait, by)
    name, wait = tostring(name or ''), math.max(5, math.min(900, math.tointeger(tonumber(wait)) or Config.wait))
    local track = Races.load(name)
    if not track or Ways[Races.kindOf(track)].off or #sorted() >= (Config.most_races or 8) then return nil end
    for _, race in ipairs(sorted(READY)) do if race.track == name then return nil end end
    local race = open(name, track, laps, tostring(by or name), wait)
    call(race, wait)
    return { track = name, laps = race.laps, x = race.points[1][1], y = race.points[1][2], z = race.points[1][3] }
end)
-- kind: only the ones by 'road', on the 'water' or in the 'air'.
exports('GetTracks', function(kind)
    local list = {}
    for _, name in ipairs(Races.names()) do
        local of = Races.kindOf(Races.load(name))
        if not Ways[of].off and (kind == nil or kind == of) then list[#list + 1] = name end
    end
    return list
end)

-- With several, the one of that track, and without saying it, the one that starts nearest.
local function enter(player, name, walking)
    if raceOf[player] or Races.sprinting(player) then return tell(player, 'already') end
    local here, found, nearest = placeOf(player), nil, math.huge
    for _, race in ipairs(sorted(READY)) do
        local away = #(here - at(race.points[1]))
        if name ~= '' and race.track == name then found, nearest = race, -1 elseif name == '' and away < nearest then found, nearest = race, away end
    end
    if not found then return tell(player, 'no_race') end
    join(found, player, walking)
end
function orders.join(player, name) enter(player, name) end

local function leave(player)
    local race = raceOf[player]
    if not race then return false end
    tellRacers(race, 'left', race.racers[player].name)
    takeOut(race, player)
    local racing = false
    for _, one in pairs(race.racers) do racing = racing or not one.place end
    if not racing then finish(race, 'over') else show(race) end
    return true
end

function orders.leave(player) if not leave(player) then return tell(player, 'not_in') end end

-- ---------------------------------------------------------------- on the way

-- Which point comes after so many: the first is the start, that nobody has to pass, except where it is a gate.
local function pointAfter(race, passed) return race.points[(passed - (race.way.gate and 1 or 0)) % #race.points + 1] end

-- To the last point that they passed, looking at the next one, with the car as new. The clock goes on.
function orders.back(player)
    local race = raceOf[player]
    local racer = race and race.racers[player]
    if not racer or not race.began or racer.place then return tell(player, 'not_in') end
    local now = GetGameTimer()
    if now - (racer.back or -10000) < 4000 then return tell(player, 'later') end
    if not racer.car or not DoesEntityExist(racer.car) then return tell(player, 'no_car') end
    racer.back = now
    local spot = racer.passed == 0 and (racer.spot or race.way.gate and racer.from)
    if not spot then
        local from, to = at(pointAfter(race, racer.passed)), at(pointAfter(race, racer.passed + 1))
        spot = { from.x, from.y, from.z, facing(to - from) }
    end
    put(player, racer, spot)
end

local function arrive(race, player, racer, now)
    race.places = race.places + 1
    racer.place, racer.when = race.places, now
    local time = now - (racer.began or race.began)
    tellRacers(race, 'finished', racer.name, racer.place, clock(time))
    TriggerClientEvent('scarlett-races:arrived', player, racer.place, clock(time))
    if Races.keepTime(race, player, time) then tell(-1, 'best', racer.name, clock(time)) end
    local prize = math.tointeger(Config.prizes[racer.place]) or 0
    if prize > 0 and Money.give(player, prize, 'race: ' .. race.track) then tell(player, 'prize', prize) end
    TriggerEvent('scarlett-races:finished', player, race.track, racer.place, time)
    for _, one in pairs(race.racers) do
        if not one.place then
            if racer.place == 1 then race.ends = now + Config.after * 1000 tellRacers(race, 'hurry', Config.after) end
            return show(race)
        end
    end
    finish(race, 'over')
end

-- The game of the player says that they passed a point. It counts if it is the one that comes, if they are there in the vehicle with which they started,
-- and if they have come on their own.
RegisterNetEvent('scarlett-races:passed', function(passed)
    local player = tonumber(source)
    local race = raceOf[player]
    local racer = race and race.began and race.racers[player]
    if not racer or racer.place or type(passed) ~= 'number' or passed ~= racer.passed + 1 then return end
    local now = GetGameTimer()
    look(race, player, racer, now)
    if racer.lost or #(placeOf(player) - at(pointAfter(race, passed))) > race.way.reach + race.way.over then return end
    if not Rules.drives(player, racer, now) then
        if now - (racer.told or -10000) > 5000 then racer.told = now tell(player, 'own_car') end
        return
    end
    racer.passed, racer.when = passed, now
    if race.way.gate and passed == 1 then racer.began = now end  -- the time of each one begins when they pass the start
    if passed >= race.total then return arrive(race, player, racer, now) end
    show(race)
end)

Races.standings, Races.all, Races.start, Races.enter = standings, sorted, start, enter
Races.of = function(player) return raceOf[player] end
Races.get = function(id) return races[id] end

RegisterCommand('race', function(player, args)
    if player == 0 then return print('/race is for the players') end
    local order = args[1] == nil and orders.list or orders[args[1]:lower()] or orders.help
    order(player, args[2] or '', args[3])
end, false)

AddEventHandler('playerDropped', function() leave(tonumber(source)) end)

AddEventHandler('onResourceStop', function(name)
    if name ~= GetCurrentResourceName() then return end
    for _, race in ipairs(sorted()) do finish(race) end
end)
