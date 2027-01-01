-- Scarlett (Apache-2.0). What this player is and carries, for the options that are only for some: the job and the gang of QBCore and ESX,
-- and what ox_inventory counts. It only decides what is seen: who does the thing looks at it again on the server.
local groups, things, id  -- name -> grade, name -> how many

local function on(name) return GetResourceState(name) == 'started' end
local function grade(of) return type(of) == 'table' and tonumber(of.level) or tonumber(of) or 0 end

local function fromQb()
    local data = exports['qb-core']:GetCoreObject().Functions.GetPlayerData() or {}
    groups, things, id = {}, {}, data.citizenid
    for _, one in ipairs({ data.job or {}, data.gang or {} }) do if one.name then groups[one.name] = grade(one.grade) end end
    for _, item in pairs(data.items or {}) do things[item.name] = (things[item.name] or 0) + (item.amount or item.count or 1) end
end

local function fromEsx()
    local core = exports.es_extended:getSharedObject()
    local data = core.GetPlayerData and core.GetPlayerData() or core.PlayerData or {}
    groups, things, id = {}, {}, data.identifier
    for _, one in ipairs({ data.job or {}, data.job2 or {} }) do if one.name then groups[one.name] = grade(one.grade) end end
    for _, item in pairs(data.inventory or {}) do if type(item) == 'table' and item.name then things[item.name] = item.count or 0 end end
end

-- Each time that the key is pressed: the job may be another one.
function AskWho()
    groups, things, id = nil, nil, nil
    local read = on('qb-core') and fromQb or on('es_extended') and fromEsx
    if read then
        local ok, why = pcall(read)
        if not ok then print('^3' .. tostring(why) .. '^7') end
    end
    if on('ox_inventory') then
        things = setmetatable({}, { __index = function(all, name)
            local ok, many = pcall(function() return exports.ox_inventory:Search('count', name) end)
            all[name] = ok and tonumber(many) or 0
            return all[name]
        end })
    end
end

-- wanted: 'police', { 'police', 'mechanic' } or { police = 2 }, with the lowest grade. Without a framework there is nobody to ask.
function IsOf(wanted)
    if wanted == nil or not groups or wanted == 'all' then return true end
    if type(wanted) ~= 'table' then return groups[wanted] ~= nil end
    for key, value in pairs(wanted) do
        local name, least = type(key) == 'number' and value or key, type(key) == 'number' and 0 or grade(value)
        if name == 'all' or groups[name] and groups[name] >= least then return true end
    end
    return false
end

function IsCitizen(wanted)
    if wanted == nil or not id then return true end
    if type(wanted) ~= 'table' then return wanted == id end
    return wanted[id] ~= nil or (function() for _, one in pairs(wanted) do if one == id then return true end end return false end)()
end

-- wanted: 'water', { 'water', 'bread' } or { water = 2 }. any: one of them is enough.
function Carries(wanted, any)
    if wanted == nil then return true end
    if type(wanted) ~= 'table' then wanted = { wanted } end
    for key, value in pairs(wanted) do
        local name, least = type(key) == 'number' and value or key, type(key) == 'number' and 1 or tonumber(value) or 1
        local has = things ~= nil and (things[name] or 0) >= least
        if has == (any == true) then return has end
    end
    return not any
end
