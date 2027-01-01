-- Scarlett (Apache-2.0). What can be done, and with which things. An option is a table with its label, whoever wrote it: names.lua knows the
-- ways of each one, and here all of them are equal.
Kinds = { ped = {}, vehicle = {}, object = {}, player = {}, any = {} }
Models, Nets, Handles, Placed = {}, {}, {}, {}  -- by model, by number on the network, by number in this game and by the one of ScarlettPlaceObject -> options
Zones = {}                          -- id -> { id, name, resource, shape, options }
local lastZone = 0

-- names: one, several, or nothing for all. owner: nothing for the ones of anybody.
function Take(list, names, owner)
    local wanted = names ~= nil and {} or nil
    for _, name in pairs(type(names) == 'table' and names or { names }) do wanted[name] = true end
    for i = #list, 1, -1 do
        if (not owner or list[i].resource == owner) and (not wanted or wanted[list[i].name]) then table.remove(list, i) end
    end
end

function Put(list, options, owner)
    for _, option in ipairs(options) do
        if option.name then Take(list, option.name, owner) end
        option.resource = owner
        list[#list + 1] = option
    end
end

-- The same for what has a list for each key.
function PutAt(all, key, options, owner)
    all[key] = all[key] or {}
    Put(all[key], options, owner)
end
function TakeAt(all, key, names, owner)
    if not all[key] then return end
    Take(all[key], names, owner)
    if #all[key] == 0 then all[key] = nil end
end

function AddZone(shape, options, owner, name)
    lastZone = lastZone + 1
    for _, option in ipairs(options) do option.resource = owner end
    Zones[lastZone] = { id = lastZone, name = name, resource = owner, shape = shape, options = options }
    return lastZone
end
function RemoveZone(id)
    local found = Zones[id] ~= nil
    Zones[id] = nil
    for other, zone in pairs(Zones) do if zone.name == id then Zones[other], found = nil, true end end
    return found
end

function ForgetOwner(owner)
    for _, list in pairs(Kinds) do Take(list, nil, owner) end
    for _, all in ipairs({ Models, Nets, Handles, Placed }) do for key in pairs(all) do TakeAt(all, key, nil, owner) end end
    for id, zone in pairs(Zones) do if zone.resource == owner then Zones[id] = nil end end
end

CreateThread(function()  -- the things that are gone
    while true do
        Wait(30000)
        for handle in pairs(Handles) do if not DoesEntityExist(handle) then Handles[handle] = nil end end
    end
end)
