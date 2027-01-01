-- Scarlett (Apache-2.0). What the scripts of the server offer on the things of the world, with Scarlett.target. The game of a player says
-- what they chose; here it is looked at again: that it is there, that it is near and that the player can use their hands.
local EACH, MOST, SPARE, GROUP = 512, 4096, 2.0, 100  -- of one resource, of all, metres for who moves meanwhile, and how many in one message
local KINDS = { player = 0, ped = 1, vehicle = 2, object = 3 }
local targets, count = {}, {}  -- "resource/id" -> { id, resource, at, size, net, placed, models, kind, reach, options }, and how many of each resource
local changed

-- ---------------------------------------------------------------- what each player knows

local function plain(t) return t and { at = t.at, size = t.size, net = t.net, placed = t.placed, models = t.models, kind = t.kind, dead = t.dead, reach = t.reach, options = t.options } or nil end

local function send(to, keys, first)
    for from = 1, math.max(#keys, 1), GROUP do
        local some = {}
        for i = from, math.min(from + GROUP - 1, #keys) do some[#some + 1] = { key = keys[i], target = plain(targets[keys[i]]) } end
        TriggerClientEvent('target:some', to, some, first and from == 1)
    end
end

-- A resource puts all of its own at once: they go together.
local function change(key)
    if changed then changed[key] = true return end
    changed = { [key] = true }
    SetTimeout(200, function()
        local keys = {}
        for one in pairs(changed) do keys[#keys + 1] = one end
        changed = nil
        send(-1, keys)
    end)
end

RegisterNetEvent('target:here', function()
    local keys = {}
    for key in pairs(targets) do keys[#keys + 1] = key end
    send(tonumber(source), keys, true)
end)
SetNetEventLimit('target:here', 1, 3)
SetNetEventLimit('target:use', 3, 5, 1024)

-- ---------------------------------------------------------------- what the resources say

local function forget(key)
    local was = targets[key]
    if not was then return end
    targets[key], count[was.resource] = nil, count[was.resource] - 1
    change(key)
end

exports('declare', function(id, target)
    local resource = GetInvokingResource() or GetCurrentResourceName()
    local key = ('%s/%s'):format(resource, id)
    forget(key)
    if not target then return end
    local all = 0
    for _, many in pairs(count) do all = all + many end
    if (count[resource] or 0) >= EACH or all >= MOST then error(('no more targets fit: %d for each resource, and %d for all'):format(EACH, MOST), 2) end
    if not (target.at or target.entity or target.placed or target.models or KINDS[target.kind]) then error("a target needs one of these: at, entity, placed, model or kind ('player', 'vehicle', 'ped' or 'object')", 2) end
    if target.placed and not ScarlettGetPlaced(target.placed) then error('nothing is placed with that number', 2) end
    local net = target.entity and NetworkGetNetworkIdFromEntity(target.entity)
    if target.entity and (not net or net == 0) then error('that entity does not exist', 2) end
    local models = target.models and {}
    for i, model in ipairs(target.models or {}) do models[i] = tonumber(model) or joaat(model) end
    targets[key] = { id = id, resource = resource, at = target.at, size = target.size, net = net, placed = target.placed, models = models, kind = target.kind, dead = target.dead == true or nil, reach = target.reach, options = target.options }
    count[resource] = (count[resource] or 0) + 1
    change(key)
end)
AddEventHandler('onResourceStop', function(name)
    for key, target in pairs(targets) do if target.resource == name then forget(key) end end
end)

CreateThread(function()  -- the things that are gone
    while true do
        Wait(15000)
        for key, target in pairs(targets) do
            if target.net and not DoesEntityExist(NetworkGetEntityFromNetworkId(target.net)) or target.placed and not ScarlettGetPlaced(target.placed) then forget(key) end
        end
    end
end)

-- ---------------------------------------------------------------- what a player chose

local function free(player)
    return GetEntityHealth(GetPlayerPed(player)) > 0 and not (GetResourceState('scarlett') == 'started' and exports.scarlett:IsHeld(player))
end

local function fits(target, entity)
    if target.net then return NetworkGetNetworkIdFromEntity(entity) == target.net end
    if target.kind then return GetEntityType(entity) == KINDS[target.kind] and not IsPedAPlayer(entity) end
    for _, model in ipairs(target.models) do if GetEntityModel(entity) == model then return true end end
    return false
end

RegisterNetEvent('target:use', function(key, index, thing, at)
    local player = tonumber(source)
    local target = type(key) == 'string' and targets[key]
    if not target or math.type(index) ~= 'integer' or not target.options[index] or math.type(thing) ~= 'integer' or not free(player) then return end
    local what, where, size = { id = target.id }, nil, 0.0
    if target.at then where, size = target.at, target.size
    elseif target.placed then
        local there, bucket = ScarlettGetPlaced(target.placed)
        if not there or bucket ~= GetPlayerRoutingBucket(player) then return end
        what.placed, where, size = target.placed, there, 1.5
    elseif target.kind == 'player' then
        if thing == player or not GetPlayerName(thing) or GetPlayerRoutingBucket(thing) ~= GetPlayerRoutingBucket(player) then return end
        if target.dead and GetEntityHealth(GetPlayerPed(thing)) > 0 then return end
        what.player = thing
        where = GetEntityCoords(GetPlayerPed(thing))
    elseif thing > 0 then
        local entity = NetworkGetEntityFromNetworkId(thing)
        if not entity or entity == 0 or not DoesEntityExist(entity) or GetEntityRoutingBucket(entity) ~= GetPlayerRoutingBucket(player) or not fits(target, entity) then return end
        if target.dead and GetEntityHealth(entity) > 0 then return end
        what.entity, where = entity, GetEntityCoords(entity)
        size = GetEntityType(entity) == KINDS.vehicle and 4.0 or 0.5  -- from its middle to where it is touched
    elseif (target.models or target.kind == 'object') and type(at) == 'vector3' then where = at  -- of the map: only the game of the player knows it
    else return end
    if not (#(GetEntityCoords(GetPlayerPed(player)) - where) <= target.reach + size + SPARE) then return TriggerClientEvent('target:far', player) end
    what.at = where
    TriggerEvent('scarlett:targetUsed', target.resource, player, target.id, index, what)
end)

TriggerEvent('scarlett:targetReady')
