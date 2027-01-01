-- Scarlett Races (Apache-2.0). The tracks, how they are recorded and their best times. Each race is in race.lua, and its world in world.lua.
-- The page, in page.lua, is made with what the end of race.lua leaves in Races.
local recording = {}  -- player -> { name, kind, points, trail, full, closed }
local riding = {}     -- player -> what they go in, if it is not by road

local function tell(player, key, ...) TriggerClientEvent('scarlett-races:tell', player, key, ...) end
local function placeOf(player) return GetEntityCoords(GetPlayerPed(player)) end

-- Their game says it when it changes, because only the game knows what each model is.
RegisterNetEvent('scarlett-races:riding', function(kind)
    if type(kind) == 'string' and Ways[kind] and type(Ways[kind]) == 'table' then riding[tonumber(source)] = kind end
end)
SetNetEventLimit('scarlett-races:riding', 4, 8, 64)
local function rides(player) return riding[player] or 'road' end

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

-- By road if it does not say it: the ones from before 2.2 do not.
local function kindOf(track) return type(Ways[track.kind]) == 'table' and track.kind or 'road' end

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

-- The first meters, step by step: the road is there, and not in the straight line to the next point. The places of the start are on them.
local STEP = 3.0
local function trailOf(way) return math.max(0, math.min((way.row or 0.0) * 15 + 0.5, way.gap - way.reach - 4.0)) end

local orders = {}

function orders.help(player) tell(player, 'help') end

function orders.list(player)
    local all = names()
    if #all == 0 then return tell(player, 'no_tracks') end
    for _, name in ipairs(all) do
        local track = load(name)
        local kind = kindOf(track)
        tell(player, kind == 'road' and 'track' or 'track_' .. kind, name, #track.points, long(track) / 1000)
    end
end

function orders.record(player, name)
    if not mayRecord(player) then return end
    if not isName(name) then return tell(player, 'bad_name') end
    if load(name) then return tell(player, 'taken', name) end
    if GetVehiclePedIsIn(GetPlayerPed(player), false) == 0 then return tell(player, 'in_car') end
    local here, kind = placeOf(player), rides(player)
    if Ways[kind].off then return tell(player, 'kind_off') end
    recording[player] = { name = name, kind = kind, points = { { here.x, here.y, here.z } }, trail = { { here.x, here.y, here.z } }, long = 0 }
    tell(player, kind == 'road' and 'recording' or 'recording_away', name)
end

-- While somebody records, the server looks where they are. Nothing that their game says is needed.
-- In the air and on the water nobody can stop at the start to write: the lap closes by itself when they pass by there again.
local function follow(player, one)
    local way, here = Ways[one.kind], placeOf(player)
    local step = #(here - at(one.trail[#one.trail]))
    if #one.points == 1 and step >= STEP and one.long + step <= trailOf(way) then one.trail[#one.trail + 1], one.long = { here.x, here.y, here.z }, one.long + step end
    if one.kind ~= 'road' and #one.points >= Config.fewest and #(here - at(one.points[1])) < way.gap / 2 then
        one.closed = true
        return tell(player, 'closed', #one.points)
    end
    if #(here - at(one.points[#one.points])) < way.gap then return end
    if #one.points < Config.most then
        one.points[#one.points + 1] = { here.x, here.y, here.z }
        tell(player, 'point', #one.points)
    elseif not one.full then
        one.full = true
        tell(player, 'too_long', #one.points)
    end
end

CreateThread(function()
    while true do
        Wait(200)
        for player, one in pairs(recording) do if not one.closed then follow(player, one) end end
    end
end)

function orders.save(player)
    local one = recording[player]
    if not one then return tell(player, 'not_recording') end
    if #one.points < Config.fewest then return tell(player, 'too_short', #one.points, Config.fewest) end
    recording[player] = nil
    -- It is a circuit when it is saved where it began. The start closes the lap, so a last point next to it is not needed.
    local gap = Ways[one.kind].gap
    local track = { points = one.points, trail = one.trail, author = GetPlayerName(player), loop = one.closed or #(placeOf(player) - at(one.points[1])) < gap, kind = one.kind ~= 'road' and one.kind or nil }
    if track.loop and #(at(track.points[#track.points]) - at(track.points[1])) < gap / 2 then table.remove(track.points) end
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
    TriggerEvent('scarlett-races:trackDeleted', name)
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
local function keepTime(race, player, time)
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

Races = {
    orders = orders, records = records, names = names, load = load, long = long, best = best, clock = clock, keepTime = keepTime, lapsOf = lapsOf,
    tell = tell, placeOf = placeOf, at = at, rides = rides, kindOf = kindOf,
    recording = function(player) return recording[player] end,
}

AddEventHandler('playerDropped', function() recording[tonumber(source)], riding[tonumber(source)] = nil, nil end)
