-- Scarlett Races (Apache-2.0). A sprint: from where somebody is to the mark that they have on their map, without a track and without a world of its own,
-- in the city with everybody. Who is near joins, and the first one that the server sees there wins. Nobody is moved, and no times are kept.
local sprints, sprintOf, asked, lately = {}, {}, {}, {}  -- id -> sprint, and player -> theirs, until when their mark is waited for, and when they started the last one
local last = 0
local EARLY = 25.0  -- meters that somebody may move before the "go"

local orders, tell, placeOf, clock = Races.orders, Races.tell, Races.placeOf, Races.clock

local function flat(at) return vector2(at.x, at.y) end
local function left(one, player) return #(flat(placeOf(player)) - one.to) end  -- seen from above: a mark has no height
local function tellAll(one, key, ...) for player in pairs(one.racers) do tell(player, key, ...) end end
local function count(all) local n = 0 for _ in pairs(all) do n = n + 1 end return n end

-- Why they cannot be in it now, or nothing.
local function cannot(one, player)
    if GetPlayerRoutingBucket(player) ~= one.bucket then return 'sprint_gone' end
    if not World.carOf(player) then return 'in_car' end
    return Races.rides(player) ~= one.kind and 'needs_' .. one.kind or nil
end

local function takeOut(one, player)
    one.racers[player], sprintOf[player] = nil, nil
    TriggerClientEvent('scarlett-races:end', player)
end

local function finish(one, key)
    if sprints[one.id] ~= one then return end
    sprints[one.id] = nil
    if key then tellAll(one, key) end
    for player in pairs(one.racers) do takeOut(one, player) end
end

-- Who has less left, first.
local function standings(one)
    local list = {}
    for player, racer in pairs(one.racers) do list[#list + 1] = { player = player, racer = racer, left = left(one, player) } end
    table.sort(list, function(a, b) return a.left < b.left end)
    return list
end

local function show(one)
    local list = standings(one)
    for i, who in ipairs(list) do TriggerClientEvent('scarlett-races:state', who.player, 0, one.places + i, one.places + #list) end
end

local function enter(one, player)
    one.racers[player] = { name = GetPlayerName(player) }
    sprintOf[player] = one
    TriggerClientEvent('scarlett-races:track', player, { { one.to.x, one.to.y, one.from.z } }, 1, 1, { kind = one.kind, sprint = true })
end

-- ---------------------------------------------------------------- on the way

local function arrive(one, player, racer, now)
    one.places = one.places + 1
    local time = now - one.began
    tellAll(one, 'sprint_finished', racer.name, one.places, clock(time))
    TriggerClientEvent('scarlett-races:arrived', player, one.places, clock(time))
    TriggerEvent('scarlett-races:sprinted', player, one.places, time, math.floor(one.metres))
    takeOut(one, player)
    if one.places == 1 and next(one.racers) then
        one.ends = now + Sprint.after * 1000
        tellAll(one, 'hurry', Sprint.after)
    end
end

local function look(one, now)
    for player, racer in pairs(one.racers) do
        local why = GetPlayerRoutingBucket(player) ~= one.bucket and 'sprint_gone' or not Rules.look(player, racer, one.way, now) and 'sprint_jumped' or nil
        if why then
            tell(player, why)
            takeOut(one, player)
        end
    end
    for _, who in ipairs(standings(one)) do
        if who.left <= math.max(Sprint.reach, one.way.reach) and not cannot(one, who.player) then arrive(one, who.player, who.racer, now) end
    end
end

local function run(one)
    Wait(Sprint.wait * 1000)
    if sprints[one.id] ~= one then return end
    local ids = {}
    for player, racer in pairs(one.racers) do
        local here = placeOf(player)
        local no = cannot(one, player) or #(here - one.from) > one.near and 'sprint_far' or nil
        if no then tell(player, no) takeOut(one, player) else ids[#ids + 1], racer.from = player, here end
    end
    if #ids == 0 then return finish(one) end
    one.state = 'running'
    for _, player in ipairs(ids) do
        TriggerClientEvent('scarlett-races:grid', player, nil, ids)
        TriggerClientEvent('scarlett-races:count', player, 3)
    end
    Wait(3000)
    if sprints[one.id] ~= one then return end
    one.began = GetGameTimer()
    for player, racer in pairs(one.racers) do
        Rules.begin(player, racer, one.began)
        if not one.way.gate and #(placeOf(player) - racer.from) > EARLY then tell(player, 'sprint_early') takeOut(one, player) end
    end
    tellAll(one, 'go')
    local shown = 0
    while sprints[one.id] == one do
        local now = GetGameTimer()
        look(one, now)
        if next(one.racers) == nil then return finish(one) end
        if now > (one.ends or one.began + Sprint.lasts * 1000) then return finish(one, 'over') end
        if now - shown >= 1000 then shown = now show(one) end
        Wait(100)
    end
end

-- ---------------------------------------------------------------- the orders

local function free(player)
    if Sprint.off then return 'sprint_off' end
    if Races.of(player) or sprintOf[player] then return 'already' end
    if not World.carOf(player) then return 'in_car' end
    if Ways[Races.rides(player)].off then return 'kind_off' end
    if count(sprints) >= Sprint.at_once then return 'too_many' end
end

function orders.sprint(player)
    local no = free(player)
    if no then return tell(player, no) end
    local rests = Sprint.rest * 1000 - (GetGameTimer() - (lately[player] or -1000000000))
    if rests > 0 then return tell(player, 'resting', math.ceil(rests / 1000)) end
    asked[player] = GetGameTimer() + 5000
    TriggerClientEvent('scarlett-races:where', player)
end

local function good(n) return type(n) == 'number' and n == n and math.abs(n) < 100000 end

-- The mark is only of their map, so their game says where it is. It only counts right after the order.
RegisterNetEvent('scarlett-races:there', function(x, y)
    local player = tonumber(source)
    local till = asked[player]
    asked[player] = nil
    if not till or GetGameTimer() > till then return end
    if x == nil then return tell(player, 'no_mark') end
    if not good(x) or not good(y) then return end
    local no = free(player)
    if no then return tell(player, no) end
    local here, to, kind = placeOf(player), vector2(x + 0.0, y + 0.0), Races.rides(player)
    local metres = #(flat(here) - to)
    if metres < Sprint.least then return tell(player, 'mark_near', math.floor(metres), math.floor(Sprint.least)) end
    if metres > Sprint.most then return tell(player, 'mark_far', metres / 1000, Sprint.most / 1000) end
    last = last + 1
    local now, name = GetGameTimer(), GetPlayerName(player)
    local one = { id = last, by = name, kind = kind, way = Ways[kind], to = to, from = here, metres = metres, near = math.max(Sprint.near, Ways[kind].gate and Ways[kind].near or 0.0),
                  bucket = GetPlayerRoutingBucket(player), racers = {}, state = 'ready', places = 0, starts = now + Sprint.wait * 1000 }
    sprints[one.id], lately[player] = one, now
    enter(one, player)
    tell(player, 'sprint_yours', metres / 1000, Sprint.wait)
    for _, id in ipairs(GetPlayers()) do
        local other = tonumber(id)
        if other ~= player and not Races.of(other) and not sprintOf[other] and GetPlayerRoutingBucket(other) == one.bucket and #(placeOf(other) - here) <= one.near then
            tell(other, 'sprint_open', name, metres / 1000, Sprint.wait)
        end
    end
    CreateThread(function() run(one) end)
end)
SetNetEventLimit('scarlett-races:there', 4, 8, 128)

-- The one that they can join from where they are, and how far it starts.
local function near(player)
    local here, bucket, found, nearest = placeOf(player), GetPlayerRoutingBucket(player), nil, math.huge
    for _, one in pairs(sprints) do
        local away = #(here - one.from)
        if one.state == 'ready' and one.bucket == bucket and away <= one.near and away < nearest then found, nearest = one, away end
    end
    return found, nearest
end

local join, leave, back = orders.join, orders.leave, orders.back

function orders.join(player, name)
    local one, away = near(player)
    if name ~= '' or not one or Races.of(player) then return join(player, name) end
    for _, race in ipairs(Races.all('ready')) do if #(placeOf(player) - Races.at(race.points[1])) < away then return join(player, name) end end
    if sprintOf[player] then return tell(player, 'already') end
    local no = cannot(one, player)
    if no then return tell(player, no) end
    if count(one.racers) >= Sprint.racers then return tell(player, 'full') end
    enter(one, player)
    tellAll(one, 'joined', GetPlayerName(player), count(one.racers))
end

local function out(player)
    local one = sprintOf[player]
    if not one then return false end
    tellAll(one, 'left', one.racers[player].name)
    takeOut(one, player)
    if next(one.racers) == nil then finish(one) end
    return true
end

function orders.leave(player) if not out(player) then return leave(player) end end
function orders.back(player) if sprintOf[player] then return tell(player, 'no_back') end return back(player) end

Races.sprinting = function(player) return sprintOf[player] end
Races.sprintNear, Races.sprintStandings = near, standings

AddEventHandler('playerDropped', function()
    local player = tonumber(source)
    out(player)
    asked[player], lately[player] = nil, nil
end)
