-- Scarlett Races (Apache-2.0). The server keeps the tracks, says who passes each point and measures the time.
-- The page, in page.lua, is made with what the end of this file leaves in Races.
local recording = {}  -- player -> { name, points, last }
local race            -- the one that is open or running: { track, points, laps, loop, racers = { player -> racer }, state, began, order }
local READY, RUNNING = 'ready', 'running'
local CHECK_REACH = 40.0  -- what the server gives for the way of a position until here
local FASTEST = 110.0     -- meters per second. Nothing on wheels does more

local function tell(player, key, ...) TriggerClientEvent('scarlett-races:tell', player, key, ...) end
local function placeOf(player) return GetEntityCoords(GetPlayerPed(player)) end
local function number(player) return tonumber(player) end

local function clock(ms)
    return ('%d:%02d.%03d'):format(ms // 60000, ms // 1000 % 60, ms % 1000)
end

-- ---------------------------------------------------------------- tracks

local function isName(name) return #name >= 3 and #name <= 24 and name:find('^[%w_-]+$') ~= nil end

local function names()
    local list, find = {}, StartFindKvp('track:')
    while true do
        local key = FindKvp(find)
        if not key then break end
        list[#list + 1] = key:sub(7)
    end
    EndFindKvp(find)
    table.sort(list)
    return list
end

local function load(name)
    local saved = isName(name) and GetResourceKvpString('track:' .. name)
    return saved and json.decode(saved) or nil
end

local function at(point) return vector3(point[1], point[2], point[3]) end

-- The meters of a lap: a circuit goes back to its start.
local function long(track)
    local points, meters = track.points, 0
    for i = 2, #points do meters = meters + #(at(points[i]) - at(points[i - 1])) end
    return track.loop and meters + #(at(points[1]) - at(points[#points])) or meters
end

local function records(player) return Config.anybody_records == true or IsPlayerAceAllowed(player, 'command.racetracks') end
local function mayRecord(player)
    -- The admins have every command.*, and nobody else has this one: "command.race" is of everybody, because everybody may write /race.
    if records(player) then return true end
    tell(player, 'not_allowed')
end

local orders = {}

function orders.help(player) tell(player, 'help') end

function orders.list(player)
    local all = names()
    if #all == 0 then return tell(player, 'no_tracks') end
    for _, name in ipairs(all) do
        local track = load(name)
        tell(player, 'track', name, #track.points, long(track) / 1000)
    end
end

function orders.record(player, name)
    if not mayRecord(player) then return end
    if not isName(name) then return tell(player, 'bad_name') end
    if load(name) then return tell(player, 'taken', name) end
    if GetVehiclePedIsIn(GetPlayerPed(player), false) == 0 then return tell(player, 'in_car') end
    local here = placeOf(player)
    recording[player] = { name = name, points = { { here.x, here.y, here.z } } }
    tell(player, 'recording', name)
end

-- While somebody records, the server looks where they are. Nothing that their game says is needed.
CreateThread(function()
    while true do
        Wait(200)
        for player, one in pairs(recording) do
            local here, last = placeOf(player), at(one.points[#one.points])
            if #(here - last) >= Config.gap then
                if #one.points >= Config.most then
                    if not one.full then one.full = true tell(player, 'too_long', #one.points) end
                else
                    one.points[#one.points + 1] = { here.x, here.y, here.z }
                    tell(player, 'point', #one.points)
                end
            end
        end
    end
end)

function orders.save(player)
    local one = recording[player]
    if not one then return tell(player, 'not_recording') end
    if #one.points < Config.fewest then return tell(player, 'too_short', #one.points, Config.fewest) end
    recording[player] = nil
    -- It is a circuit when it is saved where it began. The start closes the lap, so a last point next to it is not needed.
    local track = { points = one.points, author = GetPlayerName(player), loop = #(placeOf(player) - at(one.points[1])) < Config.gap }
    if track.loop and #(at(track.points[#track.points]) - at(track.points[1])) < Config.gap / 2 then table.remove(track.points) end
    SetResourceKvp('track:' .. one.name, json.encode(track))
    tell(player, 'saved', one.name, #track.points, long(track) / 1000)
end

function orders.cancel(player)
    if not recording[player] then return tell(player, 'not_recording') end
    recording[player] = nil
    tell(player, 'cancelled')
end

function orders.delete(player, name)
    if not mayRecord(player) then return end
    if not load(name) then return tell(player, 'no_track', name:sub(1, 24)) end
    DeleteResourceKvp('track:' .. name)
    for laps = 1, Config.laps do DeleteResourceKvp(('best:%s:%d'):format(name, laps)) end
    tell(player, 'deleted', name)
end

-- ---------------------------------------------------------------- best times

local function best(name, laps)
    local saved = GetResourceKvpString(('best:%s:%d'):format(name, laps))
    return saved and json.decode(saved) or {}
end

local function lapsOf(text) return math.max(1, math.min(Config.laps, math.tointeger(tonumber(text)) or 1)) end

function orders.records(player, name, laps)
    if not load(name) then return tell(player, 'no_track', name:sub(1, 24)) end
    local list = best(name, lapsOf(laps))
    if #list == 0 then return tell(player, 'no_records', name, lapsOf(laps)) end
    for i, one in ipairs(list) do tell(player, 'record', i, one.name, clock(one.time)) end
end

-- One time for each person, the best of theirs, and the ten best. True when it is the first of all.
local function keepTime(player, time)
    local who, list = GetPlayerIdentifierByType(player, 'license') or GetPlayerIdentifier(player, 0), best(race.track, race.laps)
    for i, one in ipairs(list) do
        if one.who == who then
            if one.time <= time then return false end
            table.remove(list, i)
            break
        end
    end
    list[#list + 1] = { who = who, name = GetPlayerName(player), time = time }
    table.sort(list, function(a, b) return a.time < b.time end)
    while #list > 10 do table.remove(list) end
    SetResourceKvp(('best:%s:%d'):format(race.track, race.laps), json.encode(list))
    return list[1].who == who
end

-- ---------------------------------------------------------------- the race

local function racers()
    local list = {}
    for player, racer in pairs(race.racers) do list[#list + 1] = { player = player, racer = racer } end
    return list
end

local function tellRacers(key, ...) for player in pairs(race.racers) do tell(player, key, ...) end end

local function finish(key)
    if not race then return end
    if key then tellRacers(key) end
    for player in pairs(race.racers) do TriggerClientEvent('scarlett-races:end', player) end
    race = nil
end

-- Points passed first, and then who passed the last one before.
local function standings()
    local list = racers()
    table.sort(list, function(a, b)
        if (a.racer.place or 99) ~= (b.racer.place or 99) then return (a.racer.place or 99) < (b.racer.place or 99) end
        if a.racer.passed ~= b.racer.passed then return a.racer.passed > b.racer.passed end
        return a.racer.when < b.racer.when
    end)
    return list
end

local function show()
    local list = standings()
    for i, one in ipairs(list) do
        if not one.racer.place then TriggerClientEvent('scarlett-races:state', one.player, one.racer.passed, i, #list) end
    end
end

local function join(player)
    if GetVehiclePedIsIn(GetPlayerPed(player), false) == 0 then return tell(player, 'in_car') end
    race.racers[player] = { passed = 0, when = 0, name = GetPlayerName(player) }
    TriggerClientEvent('scarlett-races:track', player, race.points, race.laps, race.total)
    tellRacers('joined', GetPlayerName(player), #racers())
    local away = #(placeOf(player) - at(race.points[1]))
    if away > CHECK_REACH then tell(player, 'far', math.floor(away)) end
    return true
end

local function run(mine)
    Wait(Config.wait * 1000)
    if race ~= mine then return end
    for player in pairs(race.racers) do
        if #(placeOf(player) - at(race.points[1])) > CHECK_REACH then
            race.racers[player] = nil
            tell(player, 'far', math.floor(#(placeOf(player) - at(race.points[1]))))
            TriggerClientEvent('scarlett-races:end', player)
        end
    end
    if next(race.racers) == nil then
        race = nil
        return tell(-1, 'nobody')
    end
    race.state = RUNNING
    for player in pairs(race.racers) do TriggerClientEvent('scarlett-races:count', player, 3) end
    Wait(3000)
    if race ~= mine then return end
    race.began = GetGameTimer()
    for _, one in pairs(race.racers) do one.when = race.began end
    tellRacers('go')
    show()
    while race == mine do
        Wait(1000)
        if race == mine and (GetGameTimer() - race.began > 3600000 or (race.ends and GetGameTimer() > race.ends)) then finish('over') end
    end
end

function orders.start(player, name, laps)
    local track = load(name)
    if not track then return tell(player, 'no_track', name:sub(1, 24)) end
    if race then return tell(player, 'busy') end
    laps = track.loop and lapsOf(laps) or 1
    -- After the start: the other points, and in a circuit the start again to close the lap.
    local around = track.loop and #track.points or #track.points - 1
    race = { track = name, points = track.points, laps = laps, total = around * laps, racers = {}, state = READY, places = 0, by = GetPlayerName(player), starts = GetGameTimer() + Config.wait * 1000 }
    if not join(player) then race = nil return end
    tell(-1, 'open', GetPlayerName(player), name, laps, Config.wait)
    local mine = race
    CreateThread(function() run(mine) end)
end

function orders.join(player)
    if not race or race.state ~= READY then return tell(player, 'no_race') end
    if race.racers[player] then return tell(player, 'already') end
    join(player)
end

local function leave(player)
    if not race or not race.racers[player] then return false end
    local name = race.racers[player].name
    tellRacers('left', name)
    race.racers[player] = nil
    local racing = false
    for _, one in pairs(race.racers) do racing = racing or not one.place end
    if not racing then finish('over') else show() end
    return true
end

function orders.leave(player)
    if not leave(player) then return tell(player, 'not_in') end
    TriggerClientEvent('scarlett-races:end', player)
end

-- Which point comes after so many: the first is the start, that nobody has to pass.
local function pointAfter(passed) return race.points[passed % #race.points + 1] end

local function arrive(player, racer, now)
    race.places = race.places + 1
    racer.place, racer.when = race.places, now
    local time = now - race.began
    tellRacers('finished', racer.name, racer.place, clock(time))
    TriggerClientEvent('scarlett-races:arrived', player, racer.place, clock(time))
    if keepTime(player, time) then tell(-1, 'best', racer.name, clock(time)) end
    local prize = math.tointeger(Config.prizes[racer.place]) or 0
    if prize > 0 and Money.give(player, prize, 'race: ' .. race.track) then tell(player, 'prize', prize) end
    for _, one in pairs(race.racers) do
        if not one.place then
            if racer.place == 1 then race.ends = now + Config.after * 1000 tellRacers('hurry', Config.after) end
            return
        end
    end
    finish('over')
end

-- The game of the player says that they passed a point. It counts if it is the one that comes, if they are there, and if there was time to get there.
RegisterNetEvent('scarlett-races:passed', function(count)
    local player = number(source)
    local racer = race and race.state == RUNNING and race.began and race.racers[player]
    if not racer or racer.place or type(count) ~= 'number' or count ~= racer.passed + 1 then return end
    local point, now = at(pointAfter(count)), GetGameTimer()
    local from = at(pointAfter(count - 1))
    if #(placeOf(player) - point) > CHECK_REACH or (now - racer.when) / 1000 * FASTEST < #(point - from) - 2 * CHECK_REACH then return end
    racer.passed, racer.when = count, now
    if count >= race.total then arrive(player, racer, now) end
    if race then show() end
end)

Races = {
    orders = orders, records = records, names = names, load = load, long = long, best = best, clock = clock, standings = standings,
    now = function() return race end,
    recording = function(player) return recording[player] end,
}

RegisterCommand('race', function(player, args)
    if player == 0 then return print('/race is for the players') end
    local order = args[1] == nil and orders.list or orders[args[1]:lower()] or orders.help
    order(player, args[2] or '', args[3])
end, false)

AddEventHandler('playerDropped', function()
    local player = number(source)
    recording[player] = nil
    leave(player)
end)
