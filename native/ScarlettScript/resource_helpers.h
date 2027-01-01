// SPDX-License-Identifier: Apache-2.0
// Only on a client, and only for the resources of FiveM: helpers that GTA V gives to everybody and that are written here with what this game does have.
// The code is our own.
#pragma once

namespace scarlett
{
constexpr const char* kPreludeHelpers = R"LUA(
local G = _G
if not G.ScarlettDialect or G.ScarlettDialect() ~= "fivem" then return end
local type, select, rawset, ipairs, pairs = type, select, rawset, ipairs, pairs
local sqrt, rad, deg, sin, cos, atan, random = math.sqrt, math.rad, math.deg, math.sin, math.cos, math.atan, math.random

local function when(needs, name, fn)
    for word in needs:gmatch("%S+") do if not G[word] then return end end
    rawset(G, name, fn)
end
local function alias(name, same) when(same, name, G[same]) end

-- For FiveM a vector is its numbers, one after the other.
local parts = { vector2 = 2, vector3 = 3, vector4 = 4 }
local function spread(...)
    local out, n = {}, 0
    for i = 1, select("#", ...) do
        local v = (select(i, ...))
        local many = parts[type(v)]
        if many then
            out[n + 1], out[n + 2] = v.x, v.y
            if many > 2 then out[n + 3] = v.z end
            if many > 3 then out[n + 4] = v.w end
            n = n + many
        else n = n + 1; out[n] = v end
    end
    return table.unpack(out, 1, n)
end
local function there(entity) return entity and entity ~= 0 and DoesEntityExist(entity) end

-- ---------------------------------------------------------------- sums

local function apart(x1, y1, z1, x2, y2, z2) return (x2 - x1) ^ 2 + (y2 - y1) ^ 2 + (z2 - z1) ^ 2 end
function Vdist2(...) return apart(spread(...)) end
function Vdist(...) return sqrt(apart(spread(...))) end
-- Without the last one, the height does not count.
function GetDistanceBetweenCoords(...)
    local x1, y1, z1, x2, y2, z2, height = spread(...)
    if not height or height == 0 then z1, z2 = 0, 0 end
    return sqrt(apart(x1, y1, z1, x2, y2, z2))
end
function GetAngleBetween_2dVectors(...)
    local x1, y1, x2, y2 = spread(...)
    local long = sqrt((x1 * x1 + y1 * y1) * (x2 * x2 + y2 * y2))
    return long > 0 and deg(math.acos(math.max(-1, math.min(1, (x1 * x2 + y1 * y2) / long)))) or 0.0
end
-- The last one never comes out.
function GetRandomIntInRange(from, to)
    from, to = from // 1 | 0, to // 1 | 0
    return to > from and random(from, to - 1) or from
end
function GetRandomFloatInRange(from, to) return from + random() * (to - from) end

local function offset(...)
    local x, y, z, heading, ox, oy, oz = spread(...)
    local s, c = sin(rad(heading)), cos(rad(heading))
    return vector3(x + ox * c - oy * s, y + ox * s + oy * c, z + oz)
end
GetOffsetFromCoordAndHeadingInWorldCoords, GetObjectOffsetFromCoords = offset, offset

when("GetEntityForwardVector", "GetEntityForwardX", function(entity) return GetEntityForwardVector(entity).x end)
when("GetEntityForwardVector", "GetEntityForwardY", function(entity) return GetEntityForwardVector(entity).y end)
when("GetEntityRotation", "GetEntityPitch", function(entity) return GetEntityRotation(entity, 2).x end)
when("GetEntityRotation", "GetEntityRoll", function(entity) return GetEntityRotation(entity, 2).y end)

-- ---------------------------------------------------------------- the time of this computer

function GetUtcTime()
    local t = os.date("!*t")
    return t.year, t.month, t.day, t.hour, t.min, t.sec
end
GetPosixTime = GetUtcTime

-- ---------------------------------------------------------------- notes on an entity

-- In the state of the entity, and so everybody sees what its owner writes.
local kinds = {}
function DecorRegister(name, kind) kinds[name] = kind end
DecorRegisterNetworked = DecorRegister
function DecorIsRegisteredAsType(name, kind) return kinds[name] == kind end
function DecorRegisterLock() end
local function note(entity, name, value)
    if not there(entity) then return false end
    Entity(entity).state:set("decor:" .. name, value, true)
    return true
end
local function read(entity, name) if there(entity) then return Entity(entity).state["decor:" .. name] end end
function DecorExistOn(entity, name) return read(entity, name) ~= nil end
function DecorRemove(entity, name) local was = DecorExistOn(entity, name); note(entity, name, nil); return was end
function DecorSetInt(entity, name, value) return note(entity, name, value // 1 | 0) end
function DecorSetFloat(entity, name, value) return note(entity, name, value + 0.0) end
function DecorSetBool(entity, name, value) return note(entity, name, value ~= false and value ~= nil and value ~= 0) end
function DecorSetString(entity, name, value) return note(entity, name, tostring(value)) end
DecorSetTime = DecorSetInt
function DecorGetInt(entity, name) return (read(entity, name) or 0) // 1 | 0 end
function DecorGetFloat(entity, name) return (read(entity, name) or 0) + 0.0 end
function DecorGetBool(entity, name) return read(entity, name) == true end

-- ---------------------------------------------------------------- who and what is around

when("GetActivePlayers", "GetNumberOfPlayers", function() return #GetActivePlayers() end)
alias("NetworkGetNumConnectedPlayers", "GetNumberOfPlayers")
when("GetActivePlayers GetPlayerPed GetEntityCoords", "GetNearestPlayerToEntity", function(entity)
    local at, best, near = GetEntityCoords(entity), -1, math.huge
    for _, player in ipairs(GetActivePlayers()) do
        local ped = GetPlayerPed(player)
        if ped ~= entity and there(ped) then
            local far = #(GetEntityCoords(ped) - at)
            if far < near then best, near = player, far end
        end
    end
    return best
end)
-- The ones of a pool inside of a ball, the nearest first.
local function around(pool, x, y, z, radius)
    local at, found = vector3(x + 0.0, y + 0.0, z + 0.0), {}
    for _, entity in ipairs(GetGamePool(pool)) do
        local far = #(GetEntityCoords(entity) - at)
        if far <= radius then found[#found + 1] = { entity, far } end
    end
    table.sort(found, function(a, b) return a[2] < b[2] end)
    return found
end
when("GetGamePool GetEntityCoords", "IsAnyPedNearPoint", function(...)
    local x, y, z, radius = spread(...)
    return #around("CPed", x, y, z, radius) > 0
end)
when("GetGamePool GetEntityCoords", "IsAnyVehicleNearPoint", function(...)
    local x, y, z, radius = spread(...)
    return #around("CVehicle", x, y, z, radius) > 0
end)
when("GetGamePool GetEntityCoords", "GetRandomPedAtCoord", function(...)
    local x, y, z, rx, ry, rz = spread(...)
    for _, one in ipairs(around("CPed", x, y, z, math.max(rx, ry or rx, rz or rx))) do if not IsPedAPlayer(one[1]) then return one[1] end end
    return 0
end)
when("GetGamePool GetEntityCoords", "GetRandomVehicleInSphere", function(...)
    local x, y, z, radius = spread(...)
    local one = around("CVehicle", x, y, z, radius)[1]
    return one and one[1] or 0
end)
-- A box between the middles of two of its sides, and how long those sides are.
when("GetEntityCoords", "IsEntityInAngledArea", function(entity, ...)
    local x1, y1, z1, x2, y2, z2, width, _, height = spread(...)
    local at = GetEntityCoords(entity)
    if height and height ~= 0 and (at.z < math.min(z1, z2) or at.z > math.max(z1, z2)) then return false end
    local dx, dy = x2 - x1, y2 - y1
    local long = dx * dx + dy * dy
    if long == 0 then return false end
    local along = ((at.x - x1) * dx + (at.y - y1) * dy) / long
    return along >= 0 and along <= 1 and math.abs((at.x - x1) * dy - (at.y - y1) * dx) / sqrt(long) <= width / 2
end)

-- ---------------------------------------------------------------- vehicles

when("GetVehicleNumberOfPassengers GetPedInVehicleSeat", "IsVehicleEmpty", function(car)
    return there(car) and (GetPedInVehicleSeat(car, -1) or 0) == 0 and (GetVehicleNumberOfPassengers(car) or 0) == 0 or false
end)
when("GetVehicleBodyHealth GetVehicleEngineHealth", "IsVehicleDamaged", function(car) return there(car) and (GetVehicleBodyHealth(car) < 999.0 or GetVehicleEngineHealth(car) < 999.0) or false end)
when("IsVehicleDriveable", "IsVehicleUndriveable", function(car) return not IsVehicleDriveable(car, false) end)
alias("GetVehicleNumberOfWheels", "GetVehicleWheelCount")
alias("IsVehicleEngineOn", "GetIsVehicleEngineRunning")
when("SetVehicleDoorsLocked", "SetVehicleDoorsLockedForAllPlayers", function(car, locked) return SetVehicleDoorsLocked(car, locked and locked ~= 0 and 2 or 1) end)
when("SetEntityAsNoLongerNeeded", "SetObjectAsNoLongerNeeded", function(object) return SetEntityAsNoLongerNeeded(object) end)

-- ---------------------------------------------------------------- the rest

when("NetworkGetEntityFromNetworkId NetworkHasControlOfEntity", "NetworkHasControlOfNetworkId", function(id)
    local entity = NetworkGetEntityFromNetworkId(id)
    return there(entity) and NetworkHasControlOfEntity(entity) or false
end)
alias("NetworkRequestControlOfNetworkId", "NetworkHasControlOfNetworkId")
alias("NetworkGetFirstEntityOwner", "NetworkGetEntityOwner")
-- FiveM says how many stars now and shows them in the next call. Here they are shown at once.
when("ClearPlayerWantedLevel ViRaisePlayerWantedLevel GetPlayerWantedLevel", "SetPlayerWantedLevel", function(player, stars)
    if stars < GetPlayerWantedLevel(player) then ClearPlayerWantedLevel(player) end
    if stars > 0 then ViRaisePlayerWantedLevel(player, stars) end
end)
alias("SetPlayerWantedLevelNoDrop", "SetPlayerWantedLevel")
when("SetPlayerWantedLevel", "SetPlayerWantedLevelNow", function() end)
when("ActivateInteriorEntitySet", "EnableInteriorProp", function(interior, name) return ActivateInteriorEntitySet(interior, GetHashKey(name), 0, false) end)
when("DeactivateInteriorEntitySet", "DisableInteriorProp", function(interior, name) return DeactivateInteriorEntitySet(interior, GetHashKey(name), false) end)
when("IsInteriorEntitySetActive", "IsInteriorPropEnabled", function(interior, name) return IsInteriorEntitySetActive(interior, GetHashKey(name)) end)
when("GetPedMaxStamina RestorePlayerStamina", "ResetPlayerStamina", function(player) return RestorePlayerStamina(player, 1.0) end)
alias("GetScreenResolution", "GetActiveScreenResolution")
alias("GetActualScreenResolution", "GetActiveScreenResolution")
function GetSafeZoneSize() return 1.0 end
-- The numbers that FiveM gives to the languages of GTA V.
local languages = { en = 0, fr = 1, de = 2, it = 3, es = 4, pt = 5, pl = 6, ru = 7, ko = 8, zh = 9, ja = 10 }
when("GetPlayerLanguage", "GetCurrentLanguage", function() return languages[GetPlayerLanguage()] or 0 end)
when("DrawMarker", "DrawMarker_2", function(...) return DrawMarker(...) end)
alias("RegisterNUICallbackType", "RegisterNuiCallbackType")

-- The effects of GTA V that this game does not have would never be loaded, and scripts wait for them without an end.
when("HasNamedPtfxAssetLoaded RequestNamedPtfxAsset", "HasNamedPtfxAssetLoaded", (function(loaded)
    local since = {}
    return function(name)
        if loaded(name) then since[name] = nil return true end
        since[name] = since[name] or GetGameTimer()
        return GetGameTimer() - since[name] > 3000
    end
end)(G.HasNamedPtfxAssetLoaded))
)LUA";
} // namespace scarlett
