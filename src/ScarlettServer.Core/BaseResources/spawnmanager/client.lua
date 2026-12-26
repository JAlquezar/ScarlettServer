-- Where a player appears, with the exports that the game modes of FiveM call. By itself it moves nobody: Scarlett has already
-- put the player in the world, and this only tells it with 'playerSpawned', that is what most resources wait for.
local points, lastPoint = {}, 0
local auto, onAuto = false, nil
local busy, spawned = false, false
local AFTER_DEATH = 2500  -- milliseconds that a player stays on the ground before the automatic spawn

local function addSpawnPoint(point)
    local x, y, z = tonumber(point.x), tonumber(point.y), tonumber(point.z)
    if not (x and y and z) then error('a spawn point needs x, y and z') end
    lastPoint = lastPoint + 1
    points[#points + 1] = { idx = lastPoint, x = x + 0.0, y = y + 0.0, z = z + 0.0, heading = (tonumber(point.heading) or 0) + 0.0, model = point.model, skipFade = point.skipFade }
    return lastPoint
end

local function find(which)
    if type(which) == 'table' then return which end
    for _, point in ipairs(points) do if point.idx == which then return point end end
    return #points > 0 and points[math.random(#points)] or nil
end

local function waitUntil(done, limit)
    local last = GetGameTimer() + limit
    while not done() and GetGameTimer() < last do Wait(50) end
    return done()
end

local function here()
    local ped = PlayerPedId()
    local at = GetEntityCoords(ped)
    return { x = at.x, y = at.y, z = at.z, heading = GetEntityHeading(ped), model = GetEntityModel(ped) }
end

local function getUp()
    local ped = PlayerPedId()
    if not IsEntityDead(ped) then return end
    ResurrectPed(ped)
    waitUntil(function() return not IsEntityDead(PlayerPedId()) end, 3000)
    ped = PlayerPedId()
    SetEntityHealth(ped, GetEntityMaxHealth(ped))
    ClearPedTasksImmediately(ped)
end

local function place(point)
    local ped = PlayerPedId()
    FreezeEntityPosition(ped, true)
    RequestCollisionAtCoord(point.x, point.y, point.z)
    SetEntityCoords(ped, point.x, point.y, point.z)
    SetEntityHeading(ped, (point.heading or 0) + 0.0)
    waitUntil(function() RequestCollisionAtCoord(point.x, point.y, point.z) return HasCollisionLoadedAroundEntity(PlayerPedId()) end, 5000)
    FreezeEntityPosition(PlayerPedId(), false)
end

local function wear(model)
    if not model then return end
    if not SetPlayerModel then print('spawnmanager: this version cannot change the model of the player') return end
    RequestModel(model)
    if waitUntil(function() return HasModelLoaded(model) end, 10000) then SetPlayerModel(PlayerId(), model) end
end

local function spawnPlayer(which, done)
    if busy then return end
    busy = true
    CreateThread(function()
        local point = find(which)
        local fade = point and not point.skipFade and DoScreenFadeOut and DoScreenFadeIn
        local ok, problem = pcall(function()
            if fade then DoScreenFadeOut(500) waitUntil(IsScreenFadedOut, 1500) end
            getUp()
            if point then
                wear(point.model)
                if point.x then place(point) end
            end
        end)
        if fade then DoScreenFadeIn(500) end
        busy, spawned = false, true
        if not ok then print('spawnmanager: ' .. tostring(problem)) end
        local where = point and point.x and point or here()
        TriggerEvent('playerSpawned', where)
        if done then done(where) end
    end)
end

exports('addSpawnPoint', addSpawnPoint)
exports('removeSpawnPoint', function(which)
    for i = #points, 1, -1 do if points[i].idx == which then table.remove(points, i) end end
end)
exports('loadSpawns', function(text)
    local data = json.decode(text)
    if type(data) ~= 'table' or type(data.spawns) ~= 'table' then error('loadSpawns needs {"spawns": [...]}') end
    for _, point in ipairs(data.spawns) do addSpawnPoint(point) end
end)
exports('getSpawnPoints', function() return points end)
exports('spawnPlayer', spawnPlayer)
exports('setAutoSpawn', function(on) auto = on and true or false end)
exports('setAutoSpawnCallback', function(call) onAuto, auto = call, true end)
exports('forceRespawn', function() spawned = false end)

CreateThread(function()
    local deadSince, readySince
    while true do
        Wait(250)
        local ped = PlayerPedId()
        local dead = ped ~= 0 and IsEntityDead(ped)
        if ped == 0 or busy then
            readySince = nil
        elseif dead then
            deadSince, readySince = deadSince or GetGameTimer(), nil
            if auto and GetGameTimer() - deadSince >= AFTER_DEATH then
                deadSince = GetGameTimer()  -- if the game does not let the player get up, it is tried again later
                if onAuto then onAuto() else spawnPlayer() end
            end
        elseif IsScreenFadedIn() then
            readySince = readySince or GetGameTimer()
            if deadSince then deadSince, spawned = nil, false end  -- the game itself brought the player back
            if not spawned and GetGameTimer() - readySince >= 1000 then
                if auto then
                    spawned = true
                    if onAuto then onAuto() else spawnPlayer() end
                else
                    spawned = true
                    TriggerEvent('playerSpawned', here())
                end
            end
        end
    end
end)
