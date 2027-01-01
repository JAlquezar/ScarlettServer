-- Scarlett (Apache-2.0). What of the administration has to be done in the game of that player: the key of the menu, flying, and going to the mark.
--   W A S D where the camera looks, Space and Ctrl for up and down, Shift faster. In a vehicle that you drive, the vehicle flies.
local FORWARD, LEFT, BACK, RIGHT, UP, DOWN, FAST = 0x57, 0x41, 0x53, 0x44, 0x20, 0x11, 0x10  -- keys of Windows
local HIGH = 900.0  -- above anything of the map: from there the ground is looked for
local SOFT = 200.0  -- from less than this height it goes down to the ground by itself

local flying, god, moving = nil, false, nil
local soft = nil    -- they have just come down: until it ends the fall does not count
local frozen = nil
local trip = nil    -- on the way to the mark: { thing, from }

RegisterCommand('admin-menu', function() TriggerServerEvent('admin:open') end, false)
RegisterKeyMapping('admin-menu', Scarlett.read(Scarlett.text('Menu of the administration', 'Menú de administración')), 'keyboard', Config.key)

RegisterNetEvent('admin:god', function(on) god = on == true end)

RegisterNetEvent('admin:freeze', function(on)
    local mine = on == true and {} or nil
    frozen = mine
    if not mine then return FreezeEntityPosition(PlayerPedId(), false) end
    while frozen == mine do  -- also in the body that they have after dying
        FreezeEntityPosition(PlayerPedId(), true)
        Wait(1000)
    end
end)

local function what()
    local me = PlayerPedId()
    local car = GetVehiclePedIsIn(me, false)
    return car ~= 0 and GetPedInVehicleSeat(car, -1) == me and car or me
end

local function hold(thing, on)
    FreezeEntityPosition(thing, on)
    SetEntityCollision(thing, not on, not on)
end

local function land()
    local thing = moving
    flying, moving = nil, nil
    if not thing or not DoesEntityExist(thing) then return end
    local at = GetEntityCoords(thing)
    local found, ground = GetGroundZFor_3dCoord(at.x, at.y, at.z + 1.0, false)
    if found and at.z - ground < SOFT then SetEntityCoordsNoOffset(thing, at.x, at.y, ground + 1.0, false, false, false) end
    hold(thing, false)
    soft = {}
    local mine, me = soft, PlayerPedId()
    SetEntityInvincible(me, true)
    SetTimeout(5000, function()
        if soft ~= mine then return end
        soft = nil
        if not god then SetEntityInvincible(me, false) end
    end)
end

local function back()
    local thing, from = trip.thing, trip.from
    trip = nil
    if not DoesEntityExist(thing) then return end
    SetEntityCoordsNoOffset(thing, from.x, from.y, from.z, false, false, false)
    hold(thing, false)
end

-- Nobody knows how high the ground is until that part of the city is there. If it does not come, they go back.
RegisterNetEvent('admin:mark', function()
    if trip then return end
    if flying then return Scarlett.notify(Scarlett.text('Come down first: /fly', 'Baja antes: /fly'), 'bad') end
    if not IsWaypointActive() then return Scarlett.notify(Scarlett.text('Put a mark on the map first', 'Pon antes una marca en el mapa'), 'bad') end
    local to, thing = GetWaypointCoords(), what()
    local found, ground = false, 0.0
    trip = { thing = thing, from = GetEntityCoords(thing) }
    hold(thing, true)
    SetEntityCoordsNoOffset(thing, to.x, to.y, HIGH, false, false, false)
    local last = GetGameTimer() + 8000
    repeat
        RequestCollisionAtCoord(to.x, to.y, HIGH)
        Wait(100)
        found, ground = GetGroundZFor_3dCoord(to.x, to.y, HIGH, false)
    until found or GetGameTimer() > last or not DoesEntityExist(thing)
    if not trip then return end
    if found then trip.from = vector3(to.x, to.y, math.max(ground, 0.0) + 1.0) end
    back()
    if not found then Scarlett.notify(Scarlett.text('The ground of that place does not arrive. You are back', 'El suelo de ese sitio no llega. Has vuelto'), 'bad') end
end)

local function step(at)
    if IsNuiFocused() then return at end  -- they are writing, or in a menu
    local rot, seconds = GetGameplayCamRot(2), math.min(GetFrameTime(), 0.1)
    local yaw, pitch = math.rad(rot.z), math.rad(rot.x)
    local ahead = vector3(-math.sin(yaw) * math.cos(pitch), math.cos(yaw) * math.cos(pitch), math.sin(pitch))
    local side = vector3(math.cos(yaw), math.sin(yaw), 0.0)
    local go = vector3(0.0, 0.0, 0.0)
    if IsRawKeyDown(FORWARD) then go = go + ahead end
    if IsRawKeyDown(BACK) then go = go - ahead end
    if IsRawKeyDown(RIGHT) then go = go + side end
    if IsRawKeyDown(LEFT) then go = go - side end
    if IsRawKeyDown(UP) then go = go + vector3(0.0, 0.0, 1.0) end
    if IsRawKeyDown(DOWN) then go = go - vector3(0.0, 0.0, 1.0) end
    local size = #go
    if size < 0.01 then return at, rot.z end
    return at + go * (Config.fly.speed * (IsRawKeyDown(FAST) and Config.fly.fast or 1.0) * seconds / size), rot.z
end

RegisterNetEvent('admin:fly', function(on)
    if not on then if flying then land() end return end
    if flying or trip then return end
    local mine = {}
    flying, moving = mine, what()
    hold(moving, true)
    local at = GetEntityCoords(moving)
    Scarlett.notify(Scarlett.text('Flying: W A S D, Space and Ctrl, Shift faster. /fly to come down', 'Volando: W A S D, Espacio y Ctrl, Mayús más rápido. /fly para bajar'))
    while flying == mine do
        local now = what()
        if now ~= moving then  -- they got in or out of a vehicle
            if DoesEntityExist(moving) then hold(moving, false) end
            moving = now
            hold(moving, true)
            at = GetEntityCoords(moving)
        end
        if IsEntityDead(PlayerPedId()) then return land() end
        local heading
        at, heading = step(at)
        SetEntityCoordsNoOffset(moving, at.x, at.y, at.z, false, false, false)
        if heading then SetEntityHeading(moving, heading) end
        Wait(0)
    end
end)

-- Their own body goes with the other player, not seen, so the usual camera does it and the mouse turns it. The server hides them from the rest.
local HANDS = { 23, 24, 25, 37, 44, 45, 75, 140, 141, 142, 257, 263 }  -- controls of FiveM: hitting, aiming, weapons, getting in
local watching = nil  -- { who, at }

local function unseen(body, on)
    hold(body, on)
    SetEntityVisible(body, not on, false)
    SetEntityInvincible(body, on or god)
end

local function unwatch(from, quick)
    watching = nil
    local me = PlayerPedId()
    if from then
        SetEntityCoordsNoOffset(me, from.x, from.y, from.z, false, false, false)
        local last = GetGameTimer() + 5000
        while not quick and not HasCollisionLoadedAroundEntity(me) and GetGameTimer() < last do
            RequestCollisionAtCoord(from.x, from.y, from.z)
            Wait(100)
        end
    end
    if not watching then unseen(PlayerPedId(), false) end
end

RegisterNetEvent('admin:spectate', function(who, at)
    if not who then if watching then unwatch(at or watching.from) end return end
    if watching then watching.who, watching.at = who, at or watching.at return end  -- the server says it again each second
    if trip then return end
    if flying then land() end
    local mine, body = { who = who, at = at, from = GetEntityCoords(PlayerPedId()) }, nil
    watching = mine
    while watching == mine do
        local me = PlayerPedId()
        if me ~= body then body = me unseen(me, true) end
        local player = GetPlayerFromServerId(mine.who)
        local other = player ~= -1 and GetPlayerPed(player) or 0
        local to = mine.at
        if other ~= 0 and other ~= me and DoesEntityExist(other) then to = GetEntityCoords(other) end
        if to then SetEntityCoordsNoOffset(me, to.x, to.y, to.z, false, false, false) end
        for _, control in ipairs(HANDS) do DisableControlAction(0, control, true) end
        Wait(0)
    end
end)

-- Also when they leave the server. After this nothing else of here runs: whoever comes down now is left as they were.
AddEventHandler('onClientResourceStop', function(name)
    if name ~= GetCurrentResourceName() then return end
    if flying then land() end
    if trip then back() end
    if watching then unwatch(watching.from, true) end
    if soft and not god then SetEntityInvincible(PlayerPedId(), false) end
    if frozen then frozen = nil FreezeEntityPosition(PlayerPedId(), false) end
end)
