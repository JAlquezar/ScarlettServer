-- Scarlett Radio (Apache-2.0). The server says which songs there are, in which order, and when they began. Each game works out the rest: which
-- one is on now, and in which second. What a car is tuned to goes with the car.
local T, notify = Scarlett.text, Scarlett.notify
local KEY = 'scarlettRadio'
local stations, began = {}, GetGameTimer()

local function title(file) return (file:match('[^/]+$'):gsub('%.%w+$', ''):gsub('_', ' ')) end

local function shuffle(all) for i = #all, 2, -1 do local j = math.random(i) all[i], all[j] = all[j], all[i] end end

for _, sound in ipairs(ScarlettGetSounds()) do
    local folder = sound.file:match('^songs/([^/]+)/')
    local id = folder and folder:lower() or 'radio'
    local station
    for _, one in ipairs(stations) do if one.id == id then station = one end end
    if not station then
        station = { id = id, name = folder and ((Config.names or {})[id] or folder) or Config.name or 'Radio', songs = {} }
        stations[#stations + 1] = station
    end
    if sound.seconds >= 1 then station.songs[#station.songs + 1] = { file = sound.file, title = title(sound.file), seconds = sound.seconds } end
end
for i = #stations, 1, -1 do if #stations[i].songs == 0 then table.remove(stations, i) end end
table.sort(stations, function(a, b) return (a.id == 'radio' and '' or a.id) < (b.id == 'radio' and '' or b.id) end)  -- the one of the folder itself goes first
if Config.shuffle ~= false then for _, station in ipairs(stations) do shuffle(station.songs) end end
if #stations == 0 then print('there are no songs yet. Leave them in the folder songs of this resource, and write: restart ' .. GetCurrentResourceName()) end

-- By its id, by its name, or by how any of the two begins.
local function find(text)
    text = tostring(text or ''):lower()
    if text == '' then return nil end
    for _, one in ipairs(stations) do if one.id == text or one.name:lower() == text then return one end end
    for _, one in ipairs(stations) do if one.id:sub(1, #text) == text or one.name:lower():sub(1, #text) == text then return one end end
end

RegisterNetEvent('scarlett-radio:here', function() TriggerClientEvent('scarlett-radio:stations', source, stations, GetGameTimer() - began) end)

-- ---------------------------------------------------------------- the cars

local function tune(car, station) Entity(car).state:set(KEY, station and station.id or nil, true) end

-- The two of the front have it at hand.
RegisterNetEvent('scarlett-radio:tune', function(id)
    local player = source
    local ped = GetPlayerPed(player)
    local car = ped ~= 0 and GetVehiclePedIsIn(ped, false) or 0
    if car == 0 or (GetPedInVehicleSeat(car, -1) ~= ped and GetPedInVehicleSeat(car, 0) ~= ped) then return end
    if id == nil then return tune(car, nil) end
    for _, one in ipairs(stations) do if one.id == id then return tune(car, one) end end
end)

-- For other resources: exports['scarlett-radio']:Tune(car, 'rock'), and nil to turn it off. Returns whether there is such a station.
exports('Tune', function(car, id)
    local station = id ~= nil and find(id) or nil
    if not DoesEntityExist(car) or (id ~= nil and not station) then return false end
    tune(car, station)
    return true
end)
exports('Stations', function()
    local all = {}
    for i, one in ipairs(stations) do all[i] = { id = one.id, name = one.name, songs = #one.songs } end
    return all
end)

-- ---------------------------------------------------------------- the speakers

local speakers
local function playing(zone) return find(zone.station) or stations[1] end
local function tell(player, zone)
    local station = zone and playing(zone)
    TriggerClientEvent('scarlett-radio:speaker', player, station and { name = zone.name, x = zone.x, y = zone.y, z = zone.z, reach = zone.reach, station = station.id } or nil)
end
speakers = Scarlett.zones('speaker', {
    help = T('The speakers of the radio of the server', 'Los altavoces de la radio del servidor'),
    reach = Config.speaker.metres, least = 5, most = 300,
    look = function() return nil end,  -- they are heard, and are not on the map
    enter = tell, leave = function(player) if GetPlayerName(player) then tell(player) end end,
    orders = {
        next = { help = T('The next station, in that speaker', 'La siguiente emisora, en ese altavoz'), act = function(player, name)
            local zone = speakers.find(name)
            if not zone or #stations == 0 then return notify(player, T('There is no speaker with that name, or there are no songs yet', 'No hay ningún altavoz con ese nombre, o todavía no hay canciones'), 'bad') end
            local now, at = playing(zone), 1
            for i, one in ipairs(stations) do if one == now then at = i end end
            local station = stations[at % #stations + 1]
            zone.station = station.id
            speakers.save()
            for _, each in ipairs(speakers.inside(zone)) do tell(each, zone) end
            notify(player, T('%s plays %s', '%s pone %s', zone.name, station.name), 'good')
        end },
    },
})
RegisterNetEvent('scarlett-radio:here', function() local zone = speakers.of(source) if zone then tell(source, zone) end end)
