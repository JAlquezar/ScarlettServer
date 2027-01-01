-- Scarlett Races (Apache-2.0). The side of the player: the points on the map, what the screen says and when one is passed.
local track          -- { points, laps, total, passed, place, racers, began, way, air, gate, sprint }
local marks = {}
local light           -- the point that comes, standing in the street, with the metres that are left
local counting = 0
local held, heldUntil      -- my vehicle, that waits for the start in its place
local flying = 0.0         -- how fast I was going when the count began, in the air
local rivals, solidAt, through = {}, 0, {}  -- the players of this race, until when they are ghosts, and the vehicles that mine goes through
-- What is said because something could not be done. The page writes it in another colour.
local NO = {}
for key in ('not_allowed bad_name taken no_track in_car not_recording too_short too_long busy no_race already far not_in nobody no_records too_many full later no_car kind_off needs_road needs_water needs_air jumped own_car sprint_off no_mark mark_near mark_far resting sprint_far sprint_gone sprint_jumped no_back hosts_off on_foot host_far host_world no_host'):gmatch('%S+') do NO[key] = true end
local WHITE, RED, DARK = 0xFFFFFF, 0xE23B4E, 0x10141C

local function text(key, ...)
    local language = Config.language == 'auto' and GetPlayerLanguage() or Config.language
    return ((Texts[language] or Texts.en)[key] or Texts.en[key] or key):format(...)
end

-- For hosts_client.lua.
RaceText = text
function Racing() return track ~= nil end

local function say(what) TriggerEvent('chat:addMessage', { args = { text('title'), what } }) end

local function unmark()
    for _, mark in ipairs(marks) do RemoveBlip(mark) end
    marks = {}
    if light then DeleteCheckpoint(light) light = nil end
end

local function pointAfter(passed) return track.points[(passed - (track.gate and 1 or 0)) % #track.points + 1] end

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

-- It stands in the street, or at its height in the air. A launcher from before v2.17.0 does not have it: the map is enough.
local function stand(point, last)
    if light or not CreateCheckpoint then return end
    light = CreateCheckpoint(last and 4 or 0, point[1], point[2], point[3] - (track.air and 0.0 or 1.0), point[1], point[2], point[3], track.way.reach * 1.0, 255, 205, 90, 200, 0)
    if light == 0 then light = nil end
end

-- On the map, the point that comes, with the way to it, and the one after it, that is smaller. In a sprint there is only the end.
local function mark()
    unmark()
    if not track then return end
    for ahead = 1, 2 do
        if track.passed + ahead <= track.total then
            local point = pointAfter(track.passed + ahead)
            local last = track.passed + ahead == track.total
            marks[ahead] = onMap(vector3(point[1], point[2], point[3]), track.sprint and text('sprint') or ('%s %d/%d'):format(text('title'), track.passed + ahead, track.total), last and 38 or nil, 5, ahead == 1)
            if ahead == 2 then SetBlipScale(marks[ahead], 0.6) elseif not track.sprint then stand(point, last) end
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
        if Config.back_key and not track.sprint then say(text('stuck', '/race back, ' .. tostring(Config.back_key))) end
        if ScarlettGameNotice then ScarlettGameNotice('big', text('go'), nil, 1.5) end
    end
    -- With the page open it is said there: who is looking at it does not look at the chat.
    if not PhoneAppSay('notice', { key = key, text = text(key, ...), good = not NO[key] }) then say(text(key, ...)) end
end)

-- how: { kind, gate, sprint }. A sprint is a track with one point, that is the end.
RegisterNetEvent('scarlett-races:track', function(points, laps, total, how)
    how = how or {}
    local kind = type(Ways[how.kind]) == 'table' and how.kind or 'road'
    track = { points = points, laps = laps, total = total, passed = 0, place = 1, racers = 1, way = Ways[kind], air = kind == 'air', gate = how.gate, sprint = how.sprint }
    unmark()
    marks[1] = onMap(vector3(points[1][1], points[1][2], points[1][3]), text(track.sprint and 'sprint' or 'title'), 38, 5, true)
    if not track.sprint then stand(points[1], true) end
end)

-- ---------------------------------------------------------------- the place of the start, and back to the last point

local CRUISE = 60.0  -- metres per second, with which a plane comes out. More slowly it falls before its pilot has it

local function put(car, spot)
    SetEntityCoords(car, spot[1], spot[2], spot[3], false, false, false, false)
    SetEntityHeading(car, spot[4])
    SetEntityVelocity(car, 0.0, 0.0, 0.0)
    if Ways.of(car) == 'road' then SetVehicleOnGroundProperly(car) end
end

-- In the air it comes out level and already flying, as it was where it comes from: at the last point, or where it waited for the start.
local function fly(car)
    local fast = track.passed > 0 and CRUISE or flying
    if track.passed == 0 and fast < 15.0 and not IsEntityInAir(car) then return end  -- it waited on the ground
    SetEntityRotation(car, 0.0, 0.0, GetEntityHeading(car), 2, true)
    if GetVehicleType(car) == 'heli' then SetHeliBladesFullSpeed(car) else SetVehicleForwardSpeed(car, math.max(fast, CRUISE)) end
end

-- Without a place (a track from before 2.0) they start from where they are, but nobody before the rest.
RegisterNetEvent('scarlett-races:grid', function(spot, players)
    rivals = players
    held, heldUntil = GetVehiclePedIsIn(PlayerPedId(), false), GetGameTimer() + 12000
    if held == 0 then held = nil return end
    -- Nobody stops in the air: they wait flying, and the start is a point that they pass.
    if track and track.air then flying, held = GetEntitySpeed(held), nil return end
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
    if track and track.air then fly(car) end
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
    if moved and track.gate and passed == 1 then track.began = GetGameTimer() end  -- my time begins there
    if moved then mark() end
end)

-- The mark that I have on my map, for a sprint. Nothing if there is none.
RegisterNetEvent('scarlett-races:where', function()
    if not IsWaypointActive() then return TriggerServerEvent('scarlett-races:there') end
    local to = GetWaypointCoords()
    TriggerServerEvent('scarlett-races:there', to.x, to.y)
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
    track, counting, rivals, flying = nil, 0, {}, 0.0
    release()
    unmark()
end)

-- How far the point that comes is, and how much higher. The mark of a map has no height: to the end of a sprint it is seen from above.
local function away()
    local here, point = GetEntityCoords(PlayerPedId()), pointAfter(track.passed + 1)
    if track.sprint then return #(vector2(here.x, here.y) - vector2(point[1], point[2])), 0.0 end
    return #(here - vector3(point[1], point[2], point[3])), point[3] - here.z
end

-- Whoever goes at 300 km/h is less than half a second inside of a point, so it is looked at in every frame.
CreateThread(function()
    local told, when = -1, 0
    while true do
        if track and track.began and not track.sprint then
            local next = track.passed + 1
            -- If the server did not hear it, or did not believe it, it is told again while the player is still there.
            if next <= track.total and away() <= track.way.reach and (told ~= next or GetGameTimer() - when > 300) then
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

-- A ring in the air around the point that comes, that is flown through. Only what the screen shows of it is drawn, and from any distance.
local DOTS = 28
local function ring()
    local here, next = GetEntityCoords(PlayerPedId()), pointAfter(track.passed + 1)
    local at = vector3(next[1], next[2], next[3])
    local to = at - here
    local flat = math.max(0.01, #vector2(to.x, to.y))
    local side, wide = vector3(-to.y / flat, to.x / flat, 0.0), track.way.reach
    local width, height = GetActiveScreenResolution()
    local size = math.max(0.004, math.min(0.016, 2.0 / math.max(1.0, #to)))  -- of the height of the screen
    for i = 1, DOTS do
        local turn = i / DOTS * 2 * math.pi
        local seen, x, y = GetScreenCoordFromWorldCoord(at.x + side.x * math.cos(turn) * wide, at.y + side.y * math.cos(turn) * wide, at.z + math.sin(turn) * wide)
        if seen then DrawRect(x, y, size * height / width, size, 255, 205, 90, 220) end
    end
end

local function far()
    local metres, higher = away()
    if track.air and math.abs(higher) > 15.0 then return text(higher > 0 and 'next_up' or 'next_down', math.floor(metres), math.floor(math.abs(higher))) end
    return text('next', math.floor(metres))
end

-- The picture of the screen is only a help. If it fails once it is left alone, and the race goes on with the chat and the map.
local function draw()
    if counting > 0 then
        DrawVimpText(tostring(counting), 960, 380, 160, 'plain', RED, 1, 1)
    elseif track and track.began and track.passed < track.total then
        local gate = track.gate and 1 or 0
        local around, waits = (track.total - gate) // track.laps, track.passed < gate
        DrawVimpRect(1590, 60, 290, 172, DARK, 0.75)
        DrawVimpText(text('place', track.place, track.racers), 1610, 76, 34, 'plain', WHITE)
        DrawVimpText(track.sprint and text('sprint') or waits and text('to_start') or text('lap', (track.passed - gate) // around + 1, track.laps), 1610, 120, 26, 'plain', WHITE, 0.8)
        DrawVimpText(clock(waits and 0 or GetGameTimer() - track.began), 1610, 154, 26, 'plain', WHITE, 0.8)
        DrawVimpText(far(), 1610, 188, 26, 'plain', RED)
    end
    if track and track.air and track.passed < track.total then ring() end
end

CreateThread(function()
    while true do
        if counting > 0 or (track and (track.began or track.air)) then
            local ok, why = pcall(draw)
            if not ok then return print('without the picture: ' .. tostring(why)) end
            Wait(0)
        else
            Wait(250)
        end
    end
end)

-- The end of a sprint stands in the street when it is near enough for the game to know how high the ground is there.
CreateThread(function()
    while true do
        Wait(500)
        if track and track.sprint and track.began and not light and away() < 250.0 then
            local point = track.points[1]
            local found, z = GetGroundZFor_3dCoord(point[1], point[2], 1000.0, false)
            if found then stand({ point[1], point[2], z + 1.0 }, true) end
        end
    end
end)

-- What I go in, only when it is not the same as before: the server does not know what each model is.
CreateThread(function()
    local told = 'road'
    while true do
        Wait(300)
        local car = GetVehiclePedIsIn(PlayerPedId(), false)
        local kind = car ~= 0 and Ways.of(car) or told
        if kind ~= told then
            told = kind
            TriggerServerEvent('scarlett-races:riding', kind)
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
