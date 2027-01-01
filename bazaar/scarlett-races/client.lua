-- Scarlett Races (Apache-2.0). The side of the player: the points on the map, what the screen says and when one is passed.
local track          -- { points, laps, total, passed, place, racers, began }
local marks = {}
local light           -- the point that comes, standing in the street, with the metres that are left
local counting = 0
local held, heldUntil      -- my vehicle, that waits for the start in its place
local rivals, solidAt, through = {}, 0, {}  -- the players of this race, until when they are ghosts, and the vehicles that mine goes through
-- What is said because something could not be done. The page writes it in another colour.
local NO = {}
for key in ('not_allowed bad_name taken no_track in_car not_recording too_short too_long busy no_race already far not_in nobody no_records too_many full later no_car'):gmatch('%S+') do NO[key] = true end
local WHITE, RED, DARK = 0xFFFFFF, 0xE23B4E, 0x10141C

local function text(key, ...)
    local language = Config.language == 'auto' and GetPlayerLanguage() or Config.language
    return ((Texts[language] or Texts.en)[key] or Texts.en[key] or key):format(...)
end

local function say(what) TriggerEvent('chat:addMessage', { args = { text('title'), what } }) end

local function unmark()
    for _, mark in ipairs(marks) do RemoveBlip(mark) end
    marks = {}
    if light then DeleteCheckpoint(light) light = nil end
end

local function pointAfter(passed) return track.points[passed % #track.points + 1] end

-- On the map with its name, and the way there if it is somewhere to go.
local function onMap(at, name, sprite, colour, go)
    local mark = AddBlipForCoord(at.x, at.y, at.z)
    if sprite then SetBlipSprite(mark, sprite) end
    SetBlipColour(mark, colour)
    BeginTextCommandSetBlipName('STRING')
    AddTextComponentSubstringPlayerName(name)
    EndTextCommandSetBlipName(mark)
    if go then SetBlipRoute(mark, true) end
    return mark
end

-- On the map, the point that comes, with the way to it, and the one after it, that is smaller.
local function mark()
    unmark()
    if not track then return end
    for ahead = 1, 2 do
        if track.passed + ahead <= track.total then
            local point = pointAfter(track.passed + ahead)
            local last = track.passed + ahead == track.total
            marks[ahead] = onMap(vector3(point[1], point[2], point[3]), ('%s %d/%d'):format(text('title'), track.passed + ahead, track.total), last and 38 or nil, 5, ahead == 1)
            if ahead == 2 then SetBlipScale(marks[ahead], 0.6)
            -- A launcher from before v2.17.0 does not have it: the map is enough.
            elseif CreateCheckpoint then
                light = CreateCheckpoint(last and 4 or 0, point[1], point[2], point[3] - 1.0, point[1], point[2], point[3], Config.reach * 1.0, 255, 205, 90, 200, 0)
                if light == 0 then light = nil end
            end
        end
    end
end

local function release()
    if held and DoesEntityExist(held) then FreezeEntityPosition(held, false) end
    held = nil
end

RegisterNetEvent('scarlett-races:tell', function(key, ...)
    if key == 'go' and track then
        track.began = GetGameTimer()
        release()
        solidAt = track.began + 1000 * (type(Config.ghosts) == 'number' and Config.ghosts or 0)
        mark()
        if Config.back_key then say(text('stuck', '/race back, ' .. tostring(Config.back_key))) end
        if ScarlettGameNotice then ScarlettGameNotice('big', text('go'), nil, 1.5) end
    end
    -- With the page open it is said there: who is looking at it does not look at the chat.
    if not PhoneAppSay('notice', { key = key, text = text(key, ...), good = not NO[key] }) then say(text(key, ...)) end
end)

RegisterNetEvent('scarlett-races:track', function(points, laps, total)
    track = { points = points, laps = laps, total = total, passed = 0, place = 1, racers = 1 }
    unmark()
    marks[1] = onMap(vector3(points[1][1], points[1][2], points[1][3]), text('title'), 38, 5, true)
    if CreateCheckpoint then
        light = CreateCheckpoint(4, points[1][1], points[1][2], points[1][3] - 1.0, points[1][1], points[1][2], points[1][3], Config.reach * 1.0, 255, 205, 90, 200, 0)
        if light == 0 then light = nil end
    end
end)

-- ---------------------------------------------------------------- the place of the start, and back to the last point

local function put(car, spot)
    SetEntityCoords(car, spot[1], spot[2], spot[3], false, false, false, false)
    SetEntityHeading(car, spot[4])
    SetEntityVelocity(car, 0.0, 0.0, 0.0)
    SetVehicleOnGroundProperly(car)
end

-- Without a place (a track from before 2.0) they start from where they are, but nobody before the rest.
RegisterNetEvent('scarlett-races:grid', function(spot, players)
    rivals = players
    held, heldUntil = GetVehiclePedIsIn(PlayerPedId(), false), GetGameTimer() + 12000
    if held == 0 then held = nil return end
    if spot then put(held, spot) end
    FreezeEntityPosition(held, true)
end)

-- If the server does not say "go", nobody is left there without being able to drive.
CreateThread(function()
    while true do
        Wait(500)
        if held and GetGameTimer() > heldUntil then release() end
    end
end)

RegisterNetEvent('scarlett-races:back', function(spot, net)
    local car = NetworkDoesNetworkIdExist(net) and NetworkGetEntityFromNetworkId(net) or 0
    if car == 0 or not DoesEntityExist(car) then return say(text('no_car')) end
    solidAt = math.max(solidAt, GetGameTimer() + 3000)  -- nobody comes out inside of another one
    if GetVehiclePedIsIn(PlayerPedId(), false) ~= car then SetPedIntoVehicle(PlayerPedId(), car, -1) end
    SetVehicleFixed(car)
    put(car, spot)
    SetVehicleEngineOn(car, true, true, false)
end)

if Config.back_key then
    RegisterCommand('race-back', function() if track and track.began then ExecuteCommand('race back') end end, false)
    RegisterKeyMapping('race-back', text('title') .. ': ' .. text('go_back'), 'keyboard', Config.back_key)
end

-- ---------------------------------------------------------------- ghosts

local function pass(mine, other, yes)
    SetEntityNoCollisionEntity(mine, other, not yes)
    SetEntityNoCollisionEntity(other, mine, not yes)
    through[other] = yes and mine or nil
end

local function ghosts()
    if not track or not next(rivals) then return false end
    if Config.ghosts == true or Config.ghosts == nil then return true end
    return (Config.ghosts ~= false and not track.began) or GetGameTimer() < solidAt
end

-- Each game does it with its own vehicle. Two that are one inside of the other become solid when they are apart.
CreateThread(function()
    while true do
        Wait(200)
        local mine = track and GetVehiclePedIsIn(PlayerPedId(), false) or 0
        if mine ~= 0 and ghosts() then
            for _, player in ipairs(rivals) do
                local who = GetPlayerFromServerId(player)
                local other = who ~= -1 and who ~= PlayerId() and GetVehiclePedIsIn(GetPlayerPed(who), false) or 0
                if other ~= 0 and other ~= mine then pass(mine, other, true) end
            end
        else
            for other, car in pairs(through) do
                if not DoesEntityExist(other) or not DoesEntityExist(car) then through[other] = nil
                elseif #(GetEntityCoords(other) - GetEntityCoords(car)) > 7.0 then pass(car, other, false) end
            end
        end
    end
end)

RegisterNetEvent('scarlett-races:state', function(passed, place, racers)
    if not track then return end
    local moved = passed ~= track.passed
    track.passed, track.place, track.racers = passed, place, racers
    if moved then mark() end
end)

RegisterNetEvent('scarlett-races:count', function(seconds)
    for left = seconds, 1, -1 do
        counting = left
        say(tostring(left))
        Wait(1000)
    end
    counting = 0
end)

-- In big, as the game says it. Everybody reads it in the chat too.
RegisterNetEvent('scarlett-races:arrived', function(place, time)
    if ScarlettGameNotice then ScarlettGameNotice('big', text('arrived', place), time, 5.0) end
end)

RegisterNetEvent('scarlett-races:end', function()
    track, counting, rivals = nil, 0, {}
    release()
    unmark()
end)

local function away()
    local point = pointAfter(track.passed + 1)
    return #(GetEntityCoords(PlayerPedId()) - vector3(point[1], point[2], point[3]))
end

-- Whoever goes at 300 km/h is less than half a second inside of a point, so it is looked at in every frame.
CreateThread(function()
    local told, when = -1, 0
    while true do
        if track and track.began then
            local next = track.passed + 1
            -- If the server did not hear it, or did not believe it, it is told again while the player is still there.
            if next <= track.total and away() <= Config.reach and (told ~= next or GetGameTimer() - when > 300) then
                told, when = next, GetGameTimer()
                TriggerServerEvent('scarlett-races:passed', next)
            end
            Wait(0)
        else
            told = -1
            Wait(250)
        end
    end
end)

local function clock(ms) return ('%d:%02d.%d'):format(ms // 60000, ms // 1000 % 60, ms // 100 % 10) end

-- The picture of the screen is only a help. If it fails once it is left alone, and the race goes on with the chat and the map.
local function draw()
    if counting > 0 then
        DrawVimpText(tostring(counting), 960, 380, 160, 'plain', RED, 1, 1)
    elseif track and track.began and track.passed < track.total then
        local around = track.total // track.laps
        DrawVimpRect(1590, 60, 290, 172, DARK, 0.75)
        DrawVimpText(text('place', track.place, track.racers), 1610, 76, 34, 'plain', WHITE)
        DrawVimpText(text('lap', track.passed // around + 1, track.laps), 1610, 120, 26, 'plain', WHITE, 0.8)
        DrawVimpText(clock(GetGameTimer() - track.began), 1610, 154, 26, 'plain', WHITE, 0.8)
        DrawVimpText(text('next', math.floor(away())), 1610, 188, 26, 'plain', RED)
    end
end

CreateThread(function()
    while true do
        if counting > 0 or (track and track.began) then
            local ok, why = pcall(draw)
            if not ok then return print('without the picture: ' .. tostring(why)) end
            Wait(0)
        else
            Wait(250)
        end
    end
end)

AddEventHandler('onClientResourceStop', function(name)
    if name ~= GetCurrentResourceName() then return end
    unmark()
    release()
    for other, car in pairs(through) do if DoesEntityExist(other) and DoesEntityExist(car) then pass(car, other, false) end end
end)

-- The page, in the phone. Everything that it does is one of the orders of the chat.
if Config.phone ~= false then
    local language = Config.language == 'auto' and GetPlayerLanguage() or Config.language
    if not Texts[language] then language = 'en' end
    local words = Texts[language].page or Texts.en.page
    PhoneApp({ id = 'races', label = words.app, icon = 'flag', color = '#33363F', bar = '#17181D', order = 11, words = words, language = language })
end
