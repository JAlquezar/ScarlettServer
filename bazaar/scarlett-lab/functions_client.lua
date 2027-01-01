-- Scarlett Lab (Apache-2.0). What each function does in front of the player. It goes on until they answer, in case they were looking somewhere else.
-- Each one gets the test that is on, with: test.on() while it is, test.later(undo) for what has to be given back, and test.wait(ms), false when it ended.
LookRun = {}
local run = LookRun

local function me() return PlayerPedId() end

local function ahead(meters, side)
    local at, turn = GetEntityCoords(me()), math.rad(GetEntityHeading(me()))
    local right = side or 0.0
    return vector3(at.x - math.sin(turn) * meters + math.cos(turn) * right, at.y + math.cos(turn) * meters + math.sin(turn) * right, at.z)
end

-- Goes from one thing to the next one, and begins again.
local function turns(test, ms, ...)
    local steps, at = { ... }, 0
    while test.on() do
        at = at % #steps + 1
        steps[at]()
        if not test.wait(ms) then return end
    end
end

local function keep(test, entity, what)
    if entity == 0 then error('the game did not make ' .. what, 0) end
    test.later(function() if DoesEntityExist(entity) then DeleteEntity(entity) end end)
    return entity
end

-- A car across the way, that is seen from the side of the driver.
local function newCar()
    local at = ahead(6.0)
    return CreateVehicle(Config.car, at.x, at.y, at.z + 0.3, (GetEntityHeading(me()) + 270.0) % 360.0, false, false)
end
local function car(test) return keep(test, newCar(), 'the car') end

local function newThing(meters, up)
    local at = ahead(meters or 3.0)
    return CreateObject(Config.thing, at.x, at.y, at.z + (up or 0.0) - 0.9, false, false, false)
end
local function thing(test, up) return keep(test, newThing(3.0, up), 'the thing') end

local function newPerson(meters, turn)
    local at = ahead(meters)
    return CreatePed(4, GetEntityModel(me()), at.x, at.y, at.z, (GetEntityHeading(me()) + (turn or 180.0)) % 360.0, false, false)
end
local function person(test, meters, turn) return keep(test, newPerson(meters or 3.0, turn), 'the person') end

-- ---- the car

local function comesAndGoes(test, make, drop, what)
    local now
    test.later(function() if now and DoesEntityExist(now) then drop(now) end end)
    turns(test, 5000, function()
        now = make()
        if now == 0 then now = nil error('the game did not make ' .. what, 0) end
    end, function() drop(now) now = nil end)
end

function run.CreateVehicle(test) comesAndGoes(test, newCar, DeleteVehicle, 'the car') end

function run.SetVehicleCustomPrimaryColour(test)
    local it = car(test)
    turns(test, 3000, function() SetVehicleCustomPrimaryColour(it, 220, 20, 20) end, function() SetVehicleCustomPrimaryColour(it, 20, 180, 40) end)
end

function run.SetVehicleNumberPlateText(test) SetVehicleNumberPlateText(car(test), 'SCARLETT') end

function run.SetVehicleDirtLevel(test)
    local it = car(test)
    turns(test, 4000, function() SetVehicleDirtLevel(it, 15.0) end, function() SetVehicleDirtLevel(it, 0.0) end)
end

function run.SetVehicleDoorOpen(test)
    local it = car(test)
    turns(test, 3000, function() SetVehicleDoorOpen(it, 0, false, false) end, function() SetVehicleDoorShut(it, 0, false) end)
end

function run.SetVehicleDoorsShut(test)
    local it = car(test)
    turns(test, 4000, function() for door = 0, 3 do SetVehicleDoorOpen(it, door, false, false) end end, function() SetVehicleDoorsShut(it, false) end)
end

function run.RollDownWindow(test)
    local it = car(test)
    turns(test, 3000, function() RollDownWindow(it, 0) end, function() RollUpWindow(it, 0) end)
end

function run.SmashVehicleWindow(test)
    local it = car(test)
    if test.wait(1500) then SmashVehicleWindow(it, 0) end
end

function run.SetVehicleWindowTint(test) SetVehicleWindowTint(car(test), 1) end

function run.SetVehicleTyreBurst(test)
    local it = car(test)
    turns(test, 5000, function() SetVehicleTyreBurst(it, 0, true, 1000.0) end, function() SetVehicleFixed(it) end)
end

function run.SetVehicleEngineOn(test)
    local it = car(test)
    turns(test, 5000, function() SetVehicleEngineOn(it, true, true, false) end, function() SetVehicleEngineOn(it, false, true, false) end)
end

function run.SetVehicleLights(test)
    local it = car(test)
    SetVehicleEngineOn(it, true, true, false)
    turns(test, 3000, function() SetVehicleLights(it, 2) end, function() SetVehicleLights(it, 1) end)
end

function run.SetVehicleFullbeam(test)
    local it = car(test)
    SetVehicleEngineOn(it, true, true, false)
    SetVehicleLights(it, 2)
    turns(test, 3000, function() SetVehicleFullbeam(it, true) end, function() SetVehicleFullbeam(it, false) end)
end

function run.SetVehicleIndicatorLights(test)
    local it = car(test)
    turns(test, 4000, function() SetVehicleIndicatorLights(it, 0, false) SetVehicleIndicatorLights(it, 1, true) end,
        function() SetVehicleIndicatorLights(it, 1, false) SetVehicleIndicatorLights(it, 0, true) end)
end

function run.SetEntityVelocity(test)
    local it = car(test)
    turns(test, 3000, function() SetEntityVelocity(it, 0.0, 0.0, 5.0) end)
end

function run.SetVehicleForwardSpeed(test)
    local it = car(test)
    local at, turn = GetEntityCoords(it), GetEntityHeading(it)
    turns(test, 3000, function() SetVehicleForwardSpeed(it, 14.0) end, function()
        SetEntityCoords(it, at.x, at.y, at.z, false, false, false, false)
        SetEntityHeading(it, turn)
        SetVehicleForwardSpeed(it, 0.0)
    end)
end

-- They are in it when it goes away: first out, and then the car.
local function outOf(test, it)
    test.later(function()
        if GetVehiclePedIsIn(me(), false) == it then
            local at = GetEntityCoords(it)
            SetEntityCoords(me(), at.x, at.y, at.z + 1.0, false, false, false, false)
        end
    end)
end

function run.SetPedIntoVehicle(test)
    local it = newCar()
    outOf(test, it)
    keep(test, it, 'the car')
    SetPedIntoVehicle(me(), it, -1)
end

function run.SetVehicleDoorsLocked(test) SetVehicleDoorsLocked(car(test), 2) end

function run.SetVehicleUndriveable(test)
    local it = newCar()
    outOf(test, it)
    SetVehicleUndriveable(keep(test, it, 'the car'), true)
end

-- ---- things

function run.CreateObject(test) comesAndGoes(test, newThing, DeleteObject, 'the thing') end

function run.SetEntityAlpha(test)
    local it = thing(test)
    turns(test, 3000, function() SetEntityAlpha(it, 60, false) end, function() ResetEntityAlpha(it) end)
end

function run.SetEntityVisible(test)
    local it = thing(test)
    turns(test, 2000, function() SetEntityVisible(it, false) end, function() SetEntityVisible(it, true) end)
end

function run.SetEntityHeading(test)
    local it, turn = thing(test), 0.0
    turns(test, 500, function() turn = (turn + 30.0) % 360.0 SetEntityHeading(it, turn) end)
end

function run.SetEntityRotation(test)
    local it = thing(test)
    FreezeEntityPosition(it, true)
    turns(test, 2500, function() SetEntityRotation(it, 0.0, 45.0, 0.0, 2, true) end, function() SetEntityRotation(it, 0.0, 0.0, 0.0, 2, true) end)
end

function run.SetEntityCoords(test)
    local it = thing(test)
    local left, right = ahead(3.0, -2.0), ahead(3.0, 2.0)
    turns(test, 2000, function() SetEntityCoords(it, left.x, left.y, left.z - 0.9, false, false, false, false) end,
        function() SetEntityCoords(it, right.x, right.y, right.z - 0.9, false, false, false, false) end)
end

function run.FreezeEntityPosition(test) FreezeEntityPosition(thing(test, 2.5), true) end

function run.AttachEntityToEntity(test)
    local it = thing(test)
    turns(test, 8000, function() AttachEntityToEntity(it, me(), 0, 0.0, 0.0, 1.3, 0.0, 0.0, 0.0, false, false, false, false, 2, true) end,
        function() DetachEntity(it, true, true) end)
end

-- ---- people

function run.CreatePed(test) comesAndGoes(test, function() return newPerson(3.0) end, DeletePed, 'the person') end

function run.ScarlettUseSeat(test)
    test.later(function() ScarlettLeaveSeat(true) end)
    turns(test, 10000, function() ScarlettUseSeat(ScarlettFindSeat()) end, function() ScarlettLeaveSeat() end)
end

function run.TaskHandsUp(test)
    local who = person(test)
    turns(test, 5000, function() TaskHandsUp(who, -1, me(), -1, false) end, function() ClearPedTasks(who) end)
end

function run.TaskTurnPedToFaceEntity(test)
    local who = person(test, 3.0, 0.0)
    if test.wait(2500) then TaskTurnPedToFaceEntity(who, me(), -1) end
end

function run.TaskGoToEntity(test) TaskGoToEntity(person(test, 10.0), me(), -1, 1.5, 1.0) end

function run.TaskJump(test)
    local who = person(test)
    turns(test, 4000, function() TaskJump(who, true) end)
end

function run.TaskWanderStandard(test) TaskWanderStandard(person(test), 10.0, 10) end

function run.GiveWeaponToPed(test) GiveWeaponToPed(person(test), 'WEAPON_PISTOL', 12, false, true) end

function run.SetEntityHealth(test)
    local who = person(test)
    if test.wait(3000) then SetEntityHealth(who, 0) end
end

function run.TaskEnterVehicle(test)
    local it, who = car(test), person(test, 2.5)
    turns(test, 10000, function() TaskEnterVehicle(who, it, -1, -1, 1.0, 1) end, function() TaskLeaveVehicle(who, it, 0) end)
end

-- What they wore comes back when it ends.
local function ownClothes(test)
    local pieces, looks = {}, {}
    for i, piece in ipairs(GetPlayerOutfit()) do pieces[i], looks[i] = piece.hash, piece.variant end
    if #pieces > 0 then test.later(function() SetPlayerOutfit(pieces, looks) end) end
end

function run.SetPedComponentVariation(test)
    local many, number = GetNumberOfPedDrawableVariations(me(), 4), 0
    if many < 2 then error('the game has no trousers with a number', 0) end
    ownClothes(test)
    turns(test, 5000, function()
        number = number % (many - 1) + 1
        SetPedComponentVariation(me(), 4, number, 0, 0)
    end)
end

function run.SetPedPropIndex(test)
    local many, number = GetNumberOfPedPropDrawableVariations(me(), 0), -1
    if many < 1 then error('the game has no hats with a number', 0) end
    ownClothes(test)
    turns(test, 5000, function()
        number = (number + 1) % many
        SetPedPropIndex(me(), 0, number, 0, true)
    end, function() ClearPedProp(me(), 0) end)
end

-- ---- the camera

local function camera(test, fov)
    local at = GetEntityCoords(me())
    local cam = CreateCamWithParams('DEFAULT_SCRIPTED_CAMERA', at.x + 4.0, at.y + 4.0, at.z + 5.0, 0.0, 0.0, 0.0, fov or 50.0, false, 2)
    if not cam or cam <= 0 then error('the game did not make the camera', 0) end
    test.later(function()
        RenderScriptCams(false, false, 0, true, false)
        DestroyCam(cam, false)
    end)
    PointCamAtEntity(cam, me(), 0.0, 0.0, 0.0, true)
    SetCamActive(cam, true)
    return cam
end

function run.CreateCamWithParams(test)
    camera(test)
    turns(test, 6000, function() RenderScriptCams(true, false, 0, true, false) end, function() RenderScriptCams(false, false, 0, true, false) end)
end

function run.SetCamCoord(test)
    local cam, turn = camera(test), 0.0
    RenderScriptCams(true, false, 0, true, false)
    while test.on() do
        local at = GetEntityCoords(me())
        turn = turn + 0.02
        SetCamCoord(cam, at.x + math.cos(turn) * 5.0, at.y + math.sin(turn) * 5.0, at.z + 2.0)
        Wait(0)
    end
end

function run.SetCamFov(test)
    local cam, fov = camera(test, 80.0), 80.0
    RenderScriptCams(true, false, 0, true, false)
    while test.on() do
        fov = fov > 20.0 and fov - 0.25 or 80.0
        SetCamFov(cam, fov)
        Wait(0)
    end
end

function run.ShakeGameplayCam(test)
    test.later(function() StopGameplayCamShaking(true) end)
    turns(test, 4000, function() ShakeGameplayCam('HAND_SHAKE', 3.0) end, function() StopGameplayCamShaking(true) end)
end

function run.SetFollowPedCamViewMode(test)
    test.later(function() SetFollowPedCamViewMode(1) end)
    turns(test, 4000, function() SetFollowPedCamViewMode(0) end, function() SetFollowPedCamViewMode(2) end)
end

-- ---- the screen

local function word(what)
    SetTextFont(4)
    SetTextScale(0.0, 0.7)
    SetTextColour(255, 205, 70, 255)
    SetTextEntry('STRING')
    AddTextComponentString(tostring(what))
    DrawText(0.05, 0.47)
end

-- What the function says, in each frame.
local function value(test, read)
    while test.on() do
        word(read())
        Wait(0)
    end
end

local function frames(test, draw)
    while test.on() do
        draw()
        Wait(0)
    end
end

function run.DoScreenFadeOut(test)
    test.later(function() DoScreenFadeIn(0) end)
    turns(test, 3000, function() DoScreenFadeOut(1000) end, function() DoScreenFadeIn(1000) end)
end

function run.SetNightvision(test)
    test.later(function() SetNightvision(false) end)
    turns(test, 5000, function() SetNightvision(true) end, function() SetNightvision(false) end)
end

function run.DrawRect(test) frames(test, function() DrawRect(0.12, 0.5, 0.15, 0.12, 220, 20, 20, 220) end) end

function run.SetTextFont(test) value(test, function() return 'SCARLETT' end) end

function run.DrawLine(test)
    frames(test, function()
        local from, to = ahead(0.5), ahead(5.0)
        DrawLine(from.x, from.y, from.z - 0.8, to.x, to.y, to.z - 0.8, 255, 0, 0, 255)
    end)
end

function run.DrawBox(test)
    local at = ahead(4.0)
    frames(test, function() DrawBox(at.x - 0.5, at.y - 0.5, at.z - 0.9, at.x + 0.5, at.y + 0.5, at.z + 0.1, 40, 110, 255, 120) end)
end

function run.DrawLightWithRange(test)
    local at = ahead(3.0)
    frames(test, function() DrawLightWithRange(at.x, at.y, at.z, 255, 0, 0, 6.0, 10.0) end)
end

function run.World3dToScreen2d(test)
    local at = ahead(5.0)
    frames(test, function()
        local seen, x, y = World3dToScreen2d(at.x, at.y, at.z)
        if seen then DrawRect(x, y, 0.01, 0.018, 220, 20, 20, 255) end
    end)
end

function run.BeginTextCommandThefeedPost(test)
    turns(test, 8000, function()
        BeginTextCommandThefeedPost('STRING')
        AddTextComponentSubstringPlayerName('Scarlett, a notice')
        EndTextCommandThefeedPostTicker(false, true)
    end)
end

function run.BeginTextCommandDisplayHelp(test)
    turns(test, 8000, function()
        BeginTextCommandDisplayHelp('STRING')
        AddTextComponentSubstringPlayerName('Scarlett, some help')
        EndTextCommandDisplayHelp(0, false, true, 5000)
    end)
end

-- ---- the map

function run.SetNewWaypoint(test)
    local at = ahead(200.0)
    SetNewWaypoint(at.x, at.y)
end

local function mark(test, blip)
    if not blip or blip == 0 then error('the game did not make the mark', 0) end
    test.later(function() RemoveBlip(blip) end)
    return blip
end

local function near(test)
    local at = ahead(30.0)
    local blip = mark(test, AddBlipForCoord(at.x, at.y, at.z))
    SetBlipSprite(blip, 52)
    return blip
end

function run.SetBlipScale(test)
    local blip = near(test)
    turns(test, 3000, function() SetBlipScale(blip, 1.8) end, function() SetBlipScale(blip, 0.6) end)
end

function run.SetBlipAlpha(test)
    local blip = near(test)
    turns(test, 3000, function() SetBlipAlpha(blip, 50) end, function() SetBlipAlpha(blip, 255) end)
end

function run.SetBlipFlashes(test) SetBlipFlashes(near(test), true) end

function run.ScarlettMapPlates(test)
    local at = GetEntityCoords(PlayerPedId())
    test.later(function() ScarlettMapPlates() end)
    if not ScarlettMapPlates({ { at.x, at.y + 150, 'N' }, { at.x, at.y - 150, 'S' }, { at.x + 150, at.y, 'E' }, { at.x - 150, at.y, 'W' } }, { apart = 0 }) then error('this game cannot do it: the log says why', 0) end
end

function run.AddBlipForEntity(test)
    local who = person(test, 4.0)
    TaskWanderStandard(who, 10.0, 10)
    mark(test, AddBlipForEntity(who))
end

-- ---- the world

function run.SetWeatherTypeNowPersist(test)
    test.later(function() ClearOverrideWeather() ClearWeatherTypePersist() end)
    SetWeatherTypeNowPersist('RAIN')
end

function run.NetworkOverrideClockTime(test)
    test.later(NetworkClearClockTimeOverride)
    turns(test, 10000, function() NetworkOverrideClockTime(0, 0, 0) end, function() NetworkOverrideClockTime(12, 0, 0) end)
end

function run.SetTimeScale(test)
    test.later(function() SetTimeScale(1.0) end)
    turns(test, 4000, function() SetTimeScale(0.3) end, function() SetTimeScale(1.0) end)
end

function run.StartScriptFire(test)
    local at, fire = ahead(12.0), nil
    local function out() if fire then RemoveScriptFire(fire) fire = nil end end
    test.later(out)
    turns(test, 8000, function() fire = StartScriptFire(at.x, at.y, at.z - 0.9, 5, false) end, out)
end

function run.AddExplosion(test)
    local at = ahead(40.0)
    turns(test, 8000, function() AddExplosion(at.x, at.y, at.z, 2, 1.0, true, false, 1.0) end)
end

-- ---- what they answer

function run.GetEntitySpeed(test)
    value(test, function()
        local it = GetVehiclePedIsIn(me(), false)
        return ('%.0f km/h'):format(GetEntitySpeed(it ~= 0 and it or me()) * 3.6)
    end)
end
function run.GetEntityHeading(test) value(test, function() return ('%.0f'):format(GetEntityHeading(me())) end) end
function run.GetEntityHealth(test) value(test, function() return GetEntityHealth(me()) end) end
function run.GetClockHours(test) value(test, function() return ('%02d:%02d'):format(GetClockHours(), GetClockMinutes()) end) end

function run.GetGroundZFor_3dCoord(test)
    frames(test, function()
        local at = GetEntityCoords(me())
        local found, z = GetGroundZFor_3dCoord(at.x, at.y, at.z, false)
        if found then DrawMarker(1, at.x, at.y, z, 0.0, 0.0, 0.0, 0.0, 0.0, 0.0, 1.2, 1.2, 0.3, 255, 205, 70, 200, false, false, 2, false) end
    end)
end

local function truth(what) return what and what ~= 0 and true or false end
function run.IsPedRunning(test) value(test, function() return truth(IsPedRunning(me())) or truth(IsPedSprinting(me())) end) end
function run.IsPedJumping(test) value(test, function() return truth(IsPedJumping(me())) end) end
function run.IsPedInAnyVehicle(test) value(test, function() return truth(IsPedInAnyVehicle(me(), false)) end) end
function run.IsPedSwimming(test) value(test, function() return truth(IsPedSwimming(me())) end) end
