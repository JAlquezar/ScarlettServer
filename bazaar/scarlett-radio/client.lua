-- Scarlett Radio (Apache-2.0). What is heard here: in this car, from the ones around, and from the speaker that is near. All of them go by the
-- same clock, so two cars side by side play the same second.
--   /radio    the stations      /radio <name>    that one      /radio off
local T, notify = Scarlett.text, Scarlett.notify
local KEY, EVERY, NEAR, FADE = 'scarlettRadio', 250, 3, 300  -- ms; how many cars of the others; ms
local stations, began = {}, 0
local speaker            -- the one that is near: { name, x, y, z, reach, station }
local heard = {}         -- what is on: where -> { station, song, inside, sound }
local quiet = {}         -- the radio of the game in the car that is tuned here: { id, off: since when, tries, asked }
local told

local function find(id) for _, one in ipairs(stations) do if one.id == id then return one end end end

-- The song of a station at this moment, and in which second it is.
local function now(station)
    local all = 0
    for _, song in ipairs(station.songs) do all = all + song.seconds end
    local at = (GetGameTimer() - began) / 1000 % all
    for i, song in ipairs(station.songs) do
        if at < song.seconds then return i, at end
        at = at - song.seconds
    end
    return 1, 0.0
end

local function stop(where, ms)
    if heard[where].sound then ScarlettStopSound(heard[where].sound, ms or FADE) end
    heard[where] = nil
end

-- how: what ScarlettPlaySound is given, besides the second. It is started again when something of it is not the same.
local function play(where, id, kind, how)
    local station = find(id)
    if not station then if heard[where] then stop(where) end return end
    local song, at = now(station)
    local on = heard[where]
    if on and on.station == id and on.song == song and on.kind == kind then return end
    if on then stop(where) end
    how.from, how.fade = at, FADE
    heard[where] = { station = id, song = song, kind = kind, sound = ScarlettPlaySound(station.songs[song].file, how) }
    return station, station.songs[song]
end

local function mine()
    local car = GetVehiclePedIsIn(PlayerPedId(), false)
    return car ~= 0 and car or nil
end
local function atHand(car)
    local ped = PlayerPedId()
    return GetPedInVehicleSeat(car, -1) == ped or GetPedInVehicleSeat(car, 0) == ped
end

local function around(car)
    local out = Config.outside or {}
    local metres = tonumber(out.metres) or 0
    if metres <= 0 then return {} end
    local here, all = GetEntityCoords(PlayerPedId()), {}
    for _, other in ipairs(GetGamePool('CVehicle')) do
        local id = other ~= car and Entity(other).state[KEY]
        local away = id and #(GetEntityCoords(other) - here)
        if away and away < metres then all[#all + 1] = { car = other, id = id, away = away } end
    end
    table.sort(all, function(a, b) return a.away < b.away end)
    return all
end

-- Its own radio goes off when it is tuned here, and some games turn it on by themselves as one gets in. Once it has been off for a while, who
-- turns it on again wants that one.
local function own(car, id)
    if not id then quiet[car] = nil return end
    local one, at = quiet[car], GetGameTimer()
    if not one or one.id ~= id then
        one = { id = id, tries = 0, asked = at - 1000 }
        quiet[car] = one
    end
    if not IsVehicleRadioOn(car) then one.off = one.off or at return end
    if not atHand(car) then return end
    if one.off and at - one.off > 3000 then
        quiet[car] = nil
        return TriggerServerEvent('scarlett-radio:tune', nil)
    end
    one.off = nil
    if one.tries < 5 and at - one.asked >= 1000 then
        one.tries, one.asked = one.tries + 1, at
        SetVehRadioStation(car, 'OFF')
    end
end

local function step()
    local want, car = {}, mine()
    for other in pairs(quiet) do if other ~= car then quiet[other] = nil end end
    local id = car and Entity(car).state[KEY]
    if car then own(car, id) end
    if id then
        want[car] = true
        local station, song = play(car, id, 'inside', { volume = Config.volume or 0.7 })
        if song and Config.tell ~= false and told ~= song.file then
            told = song.file
            notify(('%s: %s'):format(station.name, song.title))
        end
    else told = nil end
    for i, one in ipairs(around(car)) do
        if i > NEAR then break end
        want[one.car] = true
        play(one.car, one.id, 'outside', { entity = one.car, range = Config.outside.metres + 0.0, volume = Config.outside.volume or 0.35 })
    end
    if speaker then
        want.speaker = true
        play('speaker', speaker.station, speaker.name, { at = vector3(speaker.x, speaker.y, speaker.z), range = speaker.reach + 0.0, volume = Config.speaker.volume or 0.6 })
    end
    for where in pairs(heard) do if not want[where] then stop(where) end end
end

RegisterNetEvent('scarlett-radio:stations', function(all, since)
    local first = #stations == 0
    stations, began = all, GetGameTimer() - since
    if first and #all > 0 then CreateThread(function() while true do step() Wait(EVERY) end end) end
end)
RegisterNetEvent('scarlett-radio:speaker', function(one) speaker = one end)

-- ---------------------------------------------------------------- the order, and the menu

local function tune(id) TriggerServerEvent('scarlett-radio:tune', id) end

local function menu()
    local car = mine()
    local on = car and Entity(car).state[KEY]
    local options = {}
    for _, station in ipairs(stations) do
        local song = station.songs[(now(station))]
        options[#options + 1] = { label = station.name, note = song.title, value = on == station.id and T('On', 'Puesta') or nil, action = function() tune(station.id) return false end }
    end
    if on then options[#options + 1] = { label = T('Turn it off', 'Apagarla'), action = function() tune(nil) return false end } end
    return { title = T('Radio of the server', 'Radio del servidor'), options = options }
end

RegisterCommand('radio', function(_, words)
    if #stations == 0 then return notify(T('This server has no songs of its own yet', 'Este servidor todavía no tiene canciones propias'), 'bad') end
    local car = mine()
    if not car or not atHand(car) then return notify(T('From one of the front seats of a car', 'Desde uno de los asientos delanteros de un coche'), 'bad') end
    local text = table.concat(words, ' '):lower()
    if text == '' then return Scarlett.menu(menu()) end
    if text == 'off' then return tune(nil) end
    for _, station in ipairs(stations) do
        if station.id:sub(1, #text) == text or station.name:lower():sub(1, #text) == text then return tune(station.id) end
    end
    local names = {}
    for i, station in ipairs(stations) do names[i] = station.name end
    notify(T('The stations are: %s', 'Las emisoras son: %s', table.concat(names, ', ')), 'bad')
end, false)
TriggerEvent('chat:addSuggestion', '/radio', Scarlett.read(T('The stations of the server, in the car: a name, or off', 'Las emisoras del servidor, en el coche: un nombre, u off')))
if Config.key ~= '' then RegisterKeyMapping('radio', Scarlett.read(T('Radio of the server', 'Radio del servidor')), 'keyboard', Config.key or 'F10') end

-- For a page of your own: what is heard in this car, or nil. { id, station, title, seconds, length }
exports('Now', function()
    local car = mine()
    local station = car and find(Entity(car).state[KEY])
    if not station then return nil end
    local song, at = now(station)
    return { id = station.id, station = station.name, title = station.songs[song].title, seconds = at, length = station.songs[song].seconds }
end)

AddEventHandler('onClientResourceStop', function(name) if name == GetCurrentResourceName() then for where in pairs(heard) do stop(where, 0) end end end)
TriggerServerEvent('scarlett-radio:here')
