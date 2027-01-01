-- Scarlett (Apache-2.0). The names that ox_target, qtarget and qb-target give to the same things, so that a resource that was written for
-- them needs no change. Our own code; the names and what they take are theirs. See NOTICE.md.
local function caller() return GetInvokingResource() or GetCurrentResourceName() end
local function each(of) return ipairs(type(of) == 'table' and of or { of }) end
local function hash(model) return tonumber(model) or joaat(model) end

-- ---------------------------------------------------------------- ox_target

local function ox(options)
    if type(options) ~= 'table' then error('options: a table was expected, and not ' .. type(options), 3) end
    return options[1] == nil and options.label and { options } or options
end

exports('addSphereZone', function(data) return AddZone(Shapes.ball(data.coords, data.radius or 2.0), ox(data.options), caller(), data.name) end)
exports('addBoxZone', function(data)
    local turn = data.rotation
    return AddZone(Shapes.box(data.coords, data.size or vector3(2.0, 2.0, 2.0), type(turn) == 'vector3' and turn.z or tonumber(turn)), ox(data.options), caller(), data.name)
end)
exports('addPolyZone', function(data)
    local half = (data.thickness or 4.0) / 2
    return AddZone(Shapes.ground(data.points, data.points[1].z - half, data.points[1].z + half), ox(data.options), caller(), data.name)
end)
exports('removeZone', function(id, quiet)
    if not RemoveZone(id) and not quiet then print(('^3there is no zone %s to remove^7'):format(tostring(id))) end
end)
exports('zoneExists', function(id)
    for number, zone in pairs(Zones) do if number == id or zone.name == id then return true end end
    return false
end)

for name, kind in pairs({ Ped = 'ped', Vehicle = 'vehicle', Object = 'object', Player = 'player', Option = 'any' }) do
    exports('addGlobal' .. name, function(options) Put(Kinds[kind], ox(options), caller()) end)
    exports('removeGlobal' .. name, function(names) Take(Kinds[kind], names or {}, caller()) end)
end

local function copies(options)  -- the same ones on several things: each keeps its own
    local all = {}
    for i, option in ipairs(options) do all[i] = {} for key, value in pairs(option) do all[i][key] = value end end
    return all
end
exports('addModel', function(models, options) for _, model in each(models) do PutAt(Models, hash(model), copies(ox(options)), caller()) end end)
exports('removeModel', function(models, names) for _, model in each(models) do TakeAt(Models, hash(model), names, names and caller()) end end)
exports('addEntity', function(ids, options) for _, id in each(ids) do PutAt(Nets, id, copies(ox(options)), caller()) end end)
exports('removeEntity', function(ids, names) for _, id in each(ids) do TakeAt(Nets, id, names, names and caller()) end end)
exports('addLocalEntity', function(handles, options) for _, handle in each(handles) do PutAt(Handles, handle, copies(ox(options)), caller()) end end)
exports('removeLocalEntity', function(handles, names) for _, handle in each(handles) do TakeAt(Handles, handle, names, names and caller()) end end)

exports('getTargetOptions', function(entity, kind, model)
    if not entity then return { __global = Kinds.any } end
    if IsPedAPlayer(entity) then return { global = Kinds.player } end
    kind = kind or GetEntityType(entity)
    return { global = Kinds[kind == 1 and 'ped' or kind == 2 and 'vehicle' or 'object'], model = Models[model or GetEntityModel(entity)],
        entity = NetworkGetEntityIsNetworked(entity) and Nets[NetworkGetNetworkIdFromEntity(entity)] or nil, localEntity = Handles[entity] }
end)
exports('disableTargeting', function(off) Allow(off ~= true) end)
exports('isActive', function() return IsLooking() end)

-- ---------------------------------------------------------------- qtarget and qb-target

local EVENTS = { server = 'serverEvent', command = 'command', qbcommand = 'qbcommand' }

local function qb(given)
    if type(given) ~= 'table' then error('a table with options was expected, and not ' .. type(given), 3) end
    local all = {}
    for _, one in pairs(given.options or {}) do
        local option = {}
        for key, value in pairs(one) do option[key] = value end
        option.qb, option.name, option.distance = true, option.name or option.label, option.distance or given.distance
        option.items, option.onSelect = option.item or option.required_item, option.action
        option.event = nil
        if one.event then option[EVENTS[one.type] or 'event'] = one.event end
        option.place = one.num or math.huge
        all[#all + 1] = option
    end
    table.sort(all, function(a, b)
        if a.place ~= b.place then return a.place < b.place end
        return tostring(a.label) < tostring(b.label)
    end)
    for _, option in ipairs(all) do option.place = nil end
    return all
end

local function span(options, z) return options.minZ or z - 100.0, options.maxZ or z + 100.0 end

local function again(name, shape, targets) RemoveZone(name) return AddZone(shape, qb(targets), caller(), name) end
exports('AddCircleZone', function(name, middle, radius, options, targets)
    return again(name, Shapes.ball(vector3(middle.x, middle.y, middle.z or 0.0), radius), targets)
end)
exports('AddBoxZone', function(name, middle, length, width, options, targets)
    options = options or {}
    local low, high = span(options, middle.z)
    return again(name, Shapes.box(vector3(middle.x, middle.y, (low + high) / 2), vector3(width, length, high - low), options.heading), targets)
end)
exports('AddPolyZone', function(name, points, options, targets)
    local low, high = span(options or {}, points[1].z or 0.0)
    return again(name, Shapes.ground(points, low, high), targets)
end)
exports('RemoveZone', function(name) RemoveZone(name) end)

-- Of this game, or of everybody: a thing that is on the network may have another number tomorrow.
local function thing(entity)
    if NetworkGetEntityIsNetworked(entity) then return Nets, NetworkGetNetworkIdFromEntity(entity) end
    return Handles, entity
end
exports('AddTargetEntity', function(entities, targets)
    for _, entity in each(entities) do local all, key = thing(entity) PutAt(all, key, qb(targets), caller()) end
end)
exports('AddEntityZone', function(_, entity, _, targets) local all, key = thing(entity) PutAt(all, key, qb(targets), caller()) end)
exports('RemoveTargetEntity', function(entities, names)
    for _, entity in each(entities) do TakeAt(Handles, entity, names) TakeAt(Nets, select(2, thing(entity)), names) end
end)
exports('AddTargetModel', function(models, targets) for _, model in each(models) do PutAt(Models, hash(model), qb(targets), caller()) end end)
exports('RemoveTargetModel', function(models, names) for _, model in each(models) do TakeAt(Models, hash(model), names) end end)
exports('AddTargetBone', function(bones, targets)
    local options = qb(targets)
    for _, option in ipairs(options) do option.bones = type(bones) == 'table' and bones or { bones } end
    Put(Kinds.vehicle, options, caller())
end)
exports('RemoveTargetBone', function(_, names) Take(Kinds.vehicle, names or {}) end)

local TYPES = { 'ped', 'vehicle', 'object' }
exports('AddGlobalType', function(kind, targets) Put(Kinds[TYPES[kind]], qb(targets), caller()) end)
exports('RemoveGlobalType', function(kind, names) Take(Kinds[TYPES[kind]], names or {}) end)
for name, kind in pairs({ Ped = 'ped', Vehicle = 'vehicle', Object = 'object', Player = 'player' }) do
    local function add(targets) Put(Kinds[kind], qb(targets), caller()) end
    local function remove(names) Take(Kinds[kind], names or {}) end
    exports(name, add) exports('Remove' .. name, remove)                     -- qtarget
    exports('AddGlobal' .. name, add) exports('RemoveGlobal' .. name, remove)  -- qb-target
end
exports('AllowTargeting', function(on) Allow(on ~= false) end)
exports('DisableTarget', function() StopLooking() end)
exports('IsTargetActive', function() return IsLooking() end)
exports('IsTargetSuccess', function() return HasFound() end)
exports('RaycastCamera', function() local at, metres, entity = Look() return at, metres, entity, GetEntityType(entity) end)
