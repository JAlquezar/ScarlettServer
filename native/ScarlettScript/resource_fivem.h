// SPDX-License-Identifier: Apache-2.0
// Only on a client, and only for the resources of FiveM: functions of GTA V that this game has with another name or in two steps.
// The ones that the plugin draws are in ScriptWorldFiveM.h of ScarlettLauncher. The code is our own.
#pragma once

namespace scarlett
{
constexpr const char* kPreludeFiveM = R"LUA(
local G = _G
if not G.ScarlettDialect or G.ScarlettDialect() ~= "fivem" then return end
local type, tonumber, rawset = type, tonumber, rawset
local sin, cos, rad = math.sin, math.cos, math.rad

-- One that this game does not have stays out: a script that looks whether it is there sees the truth.
local function when(needs, name, fn)
    for word in needs:gmatch("%S+") do if not G[word] then return end end
    rawset(G, name, fn)
end
local function alias(name, same) when(same, name, G[same]) end

-- ---------------------------------------------------------------- the names behind the short numbers of the models

local core = ...
local hash, tell, known, count = core.hash, G.ScarlettModelName, {}, 0
if tell then
    local function short(name)
        local number = known[name]
        if number then return number end
        number = hash(name)
        if type(name) == "string" and count < 4096 and #name <= 64 and name:find("^[%w_-]+$") then
            count = count + 1
            known[name] = number
            tell(name)
        end
        return number
    end
    GetHashKey, joaat = short, short
end

-- ---------------------------------------------------------------- small sums

function Sin(degrees) return sin(rad(degrees)) end
function Cos(degrees) return cos(rad(degrees)) end
alias("GetHeadingFromVector_2d", "GetHeadingFromVector2d")
-- Ahead, to the right, up and where it is.
when("GetEntityRotation GetEntityCoords", "GetEntityMatrix", function(entity)
    local r = GetEntityRotation(entity, 2)
    local sx, cx, sy, cy, sz, cz = sin(rad(r.x)), cos(rad(r.x)), sin(rad(r.y)), cos(rad(r.y)), sin(rad(r.z)), cos(rad(r.z))
    return vector3(-sz * cx, cz * cx, sx), vector3(cz * cy - sz * sx * sy, sz * cy + cz * sx * sy, -cx * sy), vector3(cz * sy + sz * sx * cy, sz * sy - cz * sx * cy, cx * cy), GetEntityCoords(entity)
end)
function GetLocalTime()
    local t = os.date("*t")
    return t.year, t.month, t.day, t.hour, t.min, t.sec
end

-- ---------------------------------------------------------------- people

when("TaskLeaveAnyVehicle", "TaskLeaveVehicle", function(ped, _, flags) return TaskLeaveAnyVehicle(ped, 0, flags or 0) end)
when("TaskStartScenarioInPlaceHash", "TaskStartScenarioInPlace", function(ped, name, _, begins) return TaskStartScenarioInPlaceHash(ped, name, -1, begins and true or false) end)
when("IsPedDeadOrDying", "IsPedInjured", function(ped) return IsPedDeadOrDying(ped, true) end)
when("GetPedStamina GetPedMaxStamina", "GetPlayerSprintStaminaRemaining", function()  -- in FiveM it is what was already spent
    local ped = PlayerPedId()
    local most = GetPedMaxStamina(ped)
    return most and most > 0 and (1.0 - GetPedStamina(ped) / most) * 100.0 or 0.0
end)
when("RestorePedStamina", "RestorePlayerStamina", function(_, part) return RestorePedStamina(PlayerPedId(), part or 1.0) end)
when("GetPlayerPed GetEntityCoords", "NetworkGetPlayerCoords", function(player) return GetEntityCoords(GetPlayerPed(player)) end)
when("SetEntityCoords GetVehiclePedIsIn", "SetPedCoordsKeepVehicle", function(ped, x, y, z)
    local car = GetVehiclePedIsIn(ped, false)
    return SetEntityCoords(car and car ~= 0 and car or ped, x, y, z)
end)

when("GetPedAmmoByType GetPedAmmoTypeFromWeapon", "GetAmmoInPedWeapon", function(ped, weapon) return GetPedAmmoByType(ped, GetPedAmmoTypeFromWeapon(ped, weapon)) end)
when("GetAmmoInPedWeapon", "AddAmmoToPed", function(ped, weapon, rounds) return SetPedAmmo(ped, weapon, (GetAmmoInPedWeapon(ped, weapon) or 0) + rounds) end)

when("IsWeaponMeleeWeapon IsWeaponAGun", "GetWeaponDamageType", function(weapon) return IsWeaponMeleeWeapon(weapon) and 2 or IsWeaponAGun(weapon) and 3 or 0 end)
when("GetNumberOfVehicleDoors", "GetIsDoorValid", function(car, door) return door >= 0 and door < (GetNumberOfVehicleDoors(car) or 0) end)

-- ---------------------------------------------------------------- what is around

-- The models of this game have 64 bits: with the short number of GetHashKey there is never one.
when("ScarlettObjectsNow GetEntityModel", "GetClosestObjectOfType", function(x, y, z, radius, model, ...)
    if type(x) ~= "number" then x, y, z, radius, model = x.x, x.y, x.z, y, z end
    if type(model) == "string" then model = GetModelKey(model) end
    local best, near = 0, radius * radius
    for _, object in ipairs(ScarlettObjectsNow()) do
        if GetEntityModel(object) == model then
            local at = GetEntityCoords(object)
            local far = (at.x - x) ^ 2 + (at.y - y) ^ 2 + (at.z - z) ^ 2
            if far <= near then best, near = object, far end
        end
    end
    return best
end)
when("GetEntityCoords", "IsObjectNearPoint", function(object, _, x, y, z, radius) return DoesEntityExist(object) and #(GetEntityCoords(object) - vector3(x, y, z)) <= radius end)
-- The server decides who moves each thing: asking for it changes nothing, and the answer is who has it now.
alias("NetworkRequestControlOfEntity", "NetworkHasControlOfEntity")
when("NetworkHasControlOfEntity", "NetworkGetEntityOwner", function(entity) return NetworkHasControlOfEntity(entity) and PlayerId() or -1 end)

when("StartShapeTestRay", "CastRayPointToPoint", function(...) return StartShapeTestRay(...) end)
alias("GetRaycastResult", "GetShapeTestResult")
when("GetShapeTestResult", "GetShapeTestResultEx", function(ray)
    local state, hit, at, normal, entity = GetShapeTestResult(ray)
    return state, hit, at, normal, 0, entity
end)

-- The mark of the player on the map, the only one of the game that a script looks for.
local WAYPOINT = -8
when("IsWaypointActive GetWaypointCoords DoesBlipExist", "GetFirstBlipInfoId", function(sprite) return tonumber(sprite) == 8 and IsWaypointActive() and WAYPOINT or 0 end)
when("GetFirstBlipInfoId", "GetBlipInfoIdCoord", function(blip)
    if blip == WAYPOINT then return GetWaypointCoords() end
    return G.GetBlipCoords and G.GetBlipCoords(blip) or vector3(0.0, 0.0, 0.0)
end)
when("GetFirstBlipInfoId", "DoesBlipExist", (function(exists) return function(blip) return blip == WAYPOINT and IsWaypointActive() or (blip ~= nil and blip ~= 0 and blip ~= WAYPOINT and exists(blip)) end end)(G.DoesBlipExist or function() return false end))

-- ---------------------------------------------------------------- loading, time and place

function HaveAllStreamingRequestsCompleted() return true end
function IsNetworkLoadingScene() return false end
-- What GTA V has and this game does not would never be loaded, and scripts wait for it without an end. Its animations do nothing here.
when("HasAnimDictLoaded DoesAnimDictExist", "HasAnimDictLoaded", (function(loaded, exists) return function(name) return not exists(name) or loaded(name) end end)(G.HasAnimDictLoaded, G.DoesAnimDictExist))
for _, name in ipairs({ "HasAnimSetLoaded", "HasClipSetLoaded" }) do rawset(G, name, function() return true end) end
when("SetClockTime", "NetworkOverrideClockTime", function(hour, minute, second) return SetClockTime(hour, minute, second or 0, false) end)
when("SetFocusPosAndVel", "SetFocusArea", function(x, y, z, vx, vy, vz) return SetFocusPosAndVel(x, y, z, vx or 0.0, vy or 0.0, vz or 0.0) end)
-- 2 is that the player closed it: there is no box of the game to write in.
function UpdateOnscreenKeyboard() return 2 end
)LUA";
} // namespace scarlett
