-- Scarlett Races (Apache-2.0). Who stands at the start of a track, where the owner puts them with /race host: everybody sees them and their mark on the
-- map, and with them one sees the tracks, their records and who races, and opens a race or joins one. lib.lua is a copy of the one of "scarlett", that
-- draws the menu: without that resource they answer in the chat.
local hosts = {}  -- track -> { ped, at }
local TALK, SPARE = 7.0, 3.0  -- meters: from a vehicle one is not nearer, and the position of who moves comes late

local orders, tell, placeOf, clock = Races.orders, Races.tell, Races.placeOf, Races.clock

-- In every language: each player reads theirs. What goes inside may also be one of these.
local function words(key, ...)
    local text, values = {}, table.pack(...)
    for language, all in pairs(Texts) do
        local now = {}
        for i = 1, values.n do now[i] = type(values[i]) == 'table' and values[i][language] or values[i] end
        text[language] = (all[key] or Texts.en[key]):format(table.unpack(now, 1, values.n))
    end
    return text
end

-- ---------------------------------------------------------------- what they say

local function about(track)
    return words('m_about', Races.long(track) / 1000, words(track.loop and 'm_circuit' or 'm_one_way'), words('m_' .. Races.kindOf(track)))
end

-- The race of that track that can be joined, or else the one that runs.
local function raceOn(name)
    local found
    for _, race in ipairs(Races.all()) do if race.track == name and (not found or race.state == 'ready') then found = race end end
    return found
end

local function times(name, laps)
    local options = {}
    for i, one in ipairs(Races.best(name, laps)) do options[i] = { label = ('%d. %s'):format(i, one.name), value = clock(one.time) } end
    return { title = words('m_best'), note = words('m_laps', name, laps), empty = words('m_no_best'), options = options }
end

local function racers(name) return function()
    local options = {}
    for _, race in ipairs(Races.all()) do
        if race.track == name then
            for i, one in ipairs(Races.standings(race)) do
                options[#options + 1] = { label = ('%d. %s'):format(one.racer.place or i, one.racer.name), value = race.state == 'ready' and words('m_ready') or ('%d/%d'):format(one.racer.passed, race.total) }
            end
        end
    end
    return { title = words('m_racers'), empty = words('m_nobody'), options = options }
end end

-- What can be done with a track, here or from another one.
local function offers(name, track)
    local race, list, laps = raceOn(name), {}, nil
    if track.loop then
        laps = {}
        for i = 1, Config.laps do laps[i] = i end
    end
    if race and race.state == 'ready' then
        list[1] = { label = words('m_join'), note = words('m_starts', math.max(0, (race.starts - GetGameTimer()) // 1000), #Races.standings(race)),
                    action = function(player) Races.enter(player, name, true) return false end }
    end
    if race then list[#list + 1] = { label = words('m_racers'), value = #Races.standings(race), menu = racers(name) } end
    list[#list + 1] = { label = words('m_best'), choices = laps, action = function(_, many) return times(name, Races.lapsOf(laps and many or 1)) end }
    return list, race, laps
end

local function other(name) return function()
    local track = Races.load(name)
    if not track then return nil end
    local list, start = offers(name, track), track.points[1]
    table.insert(list, 1, { label = words('m_way'), action = function(player) TriggerClientEvent('scarlett-races:way', player, start[1], start[2]) return false end })
    return { title = name, note = about(track), options = list }
end end

local function others(mine) return function()
    local options = {}
    for _, name in ipairs(Races.names()) do
        local track = name ~= mine and Races.load(name)
        if track and not Ways[Races.kindOf(track)].off then
            local first, race = Races.best(name, 1)[1], raceOn(name)
            options[#options + 1] = { label = name, note = about(track), value = race and words(race.state == 'ready' and 'm_opens' or 'm_runs') or first and clock(first.time) or nil, menu = other(name) }
        end
    end
    return { title = words('m_others'), empty = words('m_none'), options = options }
end end

local function menu(name) return function()
    local track, host = Races.load(name), hosts[name]
    if not track or not host then return nil end
    local list, race, laps = offers(name, track)
    if not race or race.state ~= 'ready' then
        table.insert(list, 1, { label = words('m_start'), note = words(laps and 'm_wait' or 'm_wait_way', Config.wait), choices = laps, action = function(player, many) Races.start(player, name, many, true) return false end })
    end
    list[#list + 1] = { label = words('m_others'), menu = others(name) }
    return { title = name, note = about(track), at = host.at, reach = TALK + SPARE, options = list }
end end

-- With the key, near them. Looking at them with Alt it is the resource "target" that looks at where the player is.
RegisterNetEvent('scarlett-races:talk', function(name)
    local player = tonumber(source)
    local host = type(name) == 'string' and hosts[name]
    if not host or GetPlayerRoutingBucket(player) ~= 0 or #(placeOf(player) - host.at) > TALK + SPARE or GetEntityHealth(GetPlayerPed(player)) <= 0 then return end
    if GetResourceState('scarlett') == 'started' then return Scarlett.menu(player, menu(name)) end
    orders.list(player)
    tell(player, 'host_help', name, name)
end)
SetNetEventLimit('scarlett-races:talk', 2, 4, 128)

-- ---------------------------------------------------------------- where they are

local function show(target)
    local list = {}
    for name, host in pairs(hosts) do list[#list + 1] = { name = name, x = host.at.x, y = host.at.y, z = host.at.z } end
    TriggerClientEvent('scarlett-races:hosts', target, list)
end

local function remove(name)
    if not hosts[name] then return false end
    Scarlett.target('host:' .. name)
    ScarlettRemovePlaced(hosts[name].ped)
    hosts[name] = nil
    return true
end

-- spot: { x, y, z, heading }
local function stand(name, spot)
    remove(name)
    local ped = ScarlettPlacePed(Hosts.models[name:byte() % #Hosts.models + 1], spot[1], spot[2], spot[3], spot[4], { scenario = Hosts.scenario })
    if ped == 0 then return false end
    hosts[name] = { ped = ped, at = vector3(spot[1], spot[2], spot[3]) }
    Scarlett.target('host:' .. name, { placed = ped, reach = 4.0, label = words('m_talk'), use = function() return menu(name) end })
    return true
end

function orders.host(player, name, off)
    if Hosts.off then return tell(player, 'hosts_off') end
    -- Also where everybody records tracks: what one puts there, everybody sees.
    if not IsPlayerAceAllowed(player, 'command.racetracks') then return tell(player, 'not_allowed') end
    if off == 'off' then
        if not remove(name) then return tell(player, 'no_host', name:sub(1, 24)) end
        DeleteResourceKvp('host:' .. name)
        show(-1)
        return tell(player, 'host_gone', name)
    end
    local track = Races.load(name)
    if not track then return tell(player, 'no_track', name:sub(1, 24)) end
    if Ways[Races.kindOf(track)].off then return tell(player, 'kind_off') end
    local ped = GetPlayerPed(player)
    if GetVehiclePedIsIn(ped, false) ~= 0 then return tell(player, 'on_foot') end
    if GetPlayerRoutingBucket(player) ~= 0 then return tell(player, 'host_world') end
    local here = placeOf(player)
    local away = #(here - Races.at(track.points[1]))
    -- The start of a track in the air is up there: they stand in the airfield, or where the owner wants.
    if away > Hosts.near and not Ways[Races.kindOf(track)].gate then return tell(player, 'host_far', math.floor(away), math.floor(Hosts.near)) end
    local spot = { here.x, here.y, here.z, GetEntityHeading(ped) }
    if not stand(name, spot) then return end
    SetResourceKvp('host:' .. name, json.encode(spot))
    show(-1)
    tell(player, 'host_put', name, name)
end

RegisterNetEvent('scarlett-races:here', function() if next(hosts) then show(tonumber(source)) end end)
SetNetEventLimit('scarlett-races:here', 1, 3, 64)

AddEventHandler('scarlett-races:trackDeleted', function(name)
    DeleteResourceKvp('host:' .. name)
    if remove(name) then show(-1) end
end)

if not Hosts.off then
    for _, name in ipairs(Races.names()) do
        local spot, track = GetResourceKvpString('host:' .. name), Races.load(name)
        if spot and not Ways[Races.kindOf(track)].off then stand(name, json.decode(spot)) end
    end
end
