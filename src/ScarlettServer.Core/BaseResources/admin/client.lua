-- Scarlett (Apache-2.0). What of the administration has to be done in the game of that player: flying.
--   W A S D where the camera looks, Space and Ctrl for up and down, Shift faster. In a vehicle that you drive, the vehicle flies.
local FORWARD, LEFT, BACK, RIGHT, UP, DOWN, FAST = 0x57, 0x41, 0x53, 0x44, 0x20, 0x11, 0x10  -- keys of Windows
local SOFT = 200.0  -- from less than this height it goes down to the ground by itself

local flying, god, moving = nil, false, nil
local soft = nil    -- they have just come down: until it ends the fall does not count
local frozen = nil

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
    if flying then return end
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

-- Also when they leave the server. After this nothing else of here runs: whoever comes down now is left as they were.
AddEventHandler('onClientResourceStop', function(name)
    if name ~= GetCurrentResourceName() then return end
    if flying then land() end
    if soft and not god then SetEntityInvincible(PlayerPedId(), false) end
    if frozen then frozen = nil FreezeEntityPosition(PlayerPedId(), false) end
end)
