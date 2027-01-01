-- Scarlett (Apache-2.0). Alt, held: a point in the middle of the screen, and what can be done with what is under it. The wheel goes from one
-- to another, and a click does it. It does not take the mouse: one goes on walking and looking.
local EVERY, SIGHT, REACH = 80, 12.0, 7.0  -- milliseconds, metres from the eyes, and metres when nobody says how near
local HANDS = { 16, 17, 19, 24, 25, 45, 140, 141, 142, 257, 263, 264 }  -- the wheel, the characters, to shoot, to aim, to reload and to hit
local ATTACK, NEXT, PREVIOUS = 24, 16, 17
local OTHERS = { ['ox_target'] = true, ['qtarget'] = true, ['qb-target'] = true }
local LANGUAGE = GetPlayerLanguage()
local WORDS = ({
    es = { key = 'Mirar y elegir', pick = 'Elegir', click = 'Clic', wheel = 'Rueda', change = 'Cambiar', back = 'Atrás', far = 'Estás demasiado lejos',
        no_pages = 'Para mirar y elegir hacen falta las páginas, y aquí están apagadas' },
    pt = { key = 'Olhar e escolher', pick = 'Escolher', click = 'Clique', wheel = 'Roda', change = 'Mudar', back = 'Voltar', far = 'Você está longe demais',
        no_pages = 'Para olhar e escolher são precisas as páginas, e aqui elas estão desligadas' },
})[LANGUAGE] or { key = 'Look and choose', pick = 'Choose', click = 'Click', wheel = 'Wheel', change = 'Change', back = 'Back', far = 'You are too far away',
    no_pages = 'To look and choose, the pages are needed, and here they are off' }

local page, allowed = false, true
local now            -- while the key is held: { found, on, menu, past, entity, at, metres }
local declared = {}  -- of Scarlett.target: key -> where it was put

local function say(text, tone)
    if GetResourceState('scarlett') == 'started' then exports.scarlett:notify(text, tone) else TriggerEvent('chat:addMessage', { args = { text } }) end
end
RegisterNetEvent('target:far', function() say(WORDS.far, 'bad') end)

function Allow(on) allowed = on if not on then StopLooking() end end
function IsLooking() return now ~= nil end
function HasFound() return now ~= nil and #now.found > 0 end

-- ---------------------------------------------------------------- what is in front

-- Where the look ends, how far from the player, which thing is there, and where it began.
function Look()
    local from, turn, me = GetGameplayCamCoord(), GetGameplayCamRot(2), PlayerPedId()
    local up, side = math.rad(turn.x), math.rad(turn.z)
    local to = from + vector3(-math.sin(side) * math.cos(up), math.cos(side) * math.cos(up), math.sin(up)) * SIGHT
    local _, hit, at, _, entity = GetShapeTestResult(StartExpensiveSynchronousShapeTestLosProbe(from.x, from.y, from.z, to.x, to.y, to.z, -1, me, 7))
    if not hit or hit == 0 then at, entity = to, 0 end
    if not entity or entity == 0 or not DoesEntityExist(entity) then entity = 0 end
    return at, #(GetEntityCoords(me) - at), entity, from
end

-- Somebody thin, or a small thing, next to the line: only among the ones that have something to do.
local function beside(from, to)
    local best, least = 0, 0.6
    local way = to - from
    local length = math.max(#way, 0.01)
    local function try(entity)
        if not entity or entity == 0 or not DoesEntityExist(entity) then return end
        local d = GetEntityCoords(entity) - from
        local along = (d.x * way.x + d.y * way.y + d.z * way.z) / length
        local off = along > 0 and along < length and #(d - way * (along / length)) or 99.0
        if off < least then best, least = entity, off end
    end
    for handle in pairs(Handles) do try(handle) end
    for id in pairs(Nets) do try(NetworkDoesNetworkIdExist(id) and NetworkGetEntityFromNetworkId(id)) end
    for id in pairs(Placed) do try(ScarlettPlacedEntity(id)) end
    return best
end

-- The part of the thing that the option is for, or false when another one is looked at.
local function bone(option, entity, at)
    local best, least = false, type(option.bones) == 'table' and 1.0 or 2.0
    for _, name in ipairs(type(option.bones) == 'table' and option.bones or { option.bones }) do
        local index = GetEntityBoneIndexByName(entity, name)
        local far = index ~= -1 and #(at - GetWorldPositionOfEntityBone(entity, index)) or 99.0
        if far <= least then best, least = index, far end
    end
    return best
end

local function spot(option, entity, at)
    local o = option.offset or option.offsetAbsolute
    if not option.offsetAbsolute and not option.absoluteOffset then
        local low, high = GetModelDimensions(GetEntityModel(entity))
        o = vector3(low.x + (high.x - low.x) * o.x, low.y + (high.y - low.y) * o.y, low.z + (high.z - low.z) * o.z)
    end
    return #(at - GetOffsetFromEntityInWorldCoords(entity, o.x, o.y, o.z)) <= (option.offsetSize or 1.0)
end

local function fits(option, entity, at, metres)
    if option.menuName ~= now.menu or metres > (option.distance or REACH) then return false end
    if not IsOf(option.groups) or not IsOf(option.job) or not IsOf(option.gang) or not IsCitizen(option.citizenid) or not Carries(option.items, option.anyItem) then return false end
    if option.dead and (entity == 0 or not IsEntityDead(entity)) then return false end
    local part
    if option.bones then
        part = entity ~= 0 and bone(option, entity, at)
        if not part then return false end
    end
    if (option.offset or option.offsetAbsolute) and (entity == 0 or not spot(option, entity, at)) then return false end
    if not option.canInteract then return true end
    local ok, answer
    if option.qb then ok, answer = pcall(option.canInteract, entity, metres, option) else ok, answer = pcall(option.canInteract, entity, metres, at, option.name, part) end
    if not ok and not option.failed then option.failed = true print(('^1%s, canInteract of "%s": %s^7'):format(option.resource, tostring(option.label), tostring(answer))) end
    return ok and answer and answer ~= 0
end

local function scan()
    local at, metres, entity, from = Look()
    if entity == 0 then
        entity = beside(from, at)
        if entity ~= 0 then at = GetEntityCoords(entity) metres = #(GetEntityCoords(PlayerPedId()) - at) end
    end
    if entity ~= now.entity then now.menu, now.past = nil, {} end
    now.entity, now.at, now.metres = entity, at, metres
    local found = {}
    local function add(list, metres, zone)
        for _, option in ipairs(list or {}) do if fits(option, entity, at, metres) then found[#found + 1] = { option = option, zone = zone } end end
    end
    if entity ~= 0 then
        local kind = GetEntityType(entity)
        if kind == 1 and IsPedAPlayer(entity) then if entity ~= PlayerPedId() then add(Kinds.player, metres) end
        else
            add(Handles[entity], metres)
            if next(Placed) then add(Placed[ScarlettPlacedId(entity)], metres) end
            add(NetworkGetEntityIsNetworked(entity) and Nets[NetworkGetNetworkIdFromEntity(entity)], metres)
            add(Models[GetEntityModel(entity)], metres)
            add(kind == 1 and Kinds.ped or kind == 2 and Kinds.vehicle or kind == 3 and Kinds.object, metres)
        end
    end
    local me = GetEntityCoords(PlayerPedId())
    for _, zone in pairs(Zones) do
        if #(zone.shape.middle - me) < zone.shape.far + SIGHT then
            local point = zone.shape.inside(at) and at or not zone.shape.inside(me) and zone.shape.cross(from, at) or nil
            if point then add(zone.options, #(me - point), zone) end
        end
    end
    add(Kinds.any, 0.0)
    if now.menu then table.insert(found, 1, { option = { label = WORDS.back, back = true } }) end
    return found
end

-- ---------------------------------------------------------------- to choose

local function draw(found)
    local same = #found == #now.found
    for i, one in ipairs(found) do same = same and now.found[i].option == one.option end
    now.found = found
    if same and not now.again then return end
    now.on, now.again = math.max(1, math.min(now.on, #found)), nil
    local rows = {}
    for i, one in ipairs(found) do rows[i] = { label = Read(one.option.label), note = one.option.note and Read(one.option.note) } end
    SendNUIMessage({ type = 'options', options = rows, on = now.on })
end

function Read(text)
    if type(text) == 'table' then text = text[LANGUAGE] or text.en end
    return tostring(text or '')
end

-- What the one that wrote the option is told: what they wrote, without its functions, and what was chosen.
local function told(option, zone, was, server)
    local data = {}
    for key, value in pairs(option) do if type(value) ~= 'function' and key ~= 'qb' and key ~= 'failed' and not (type(value) == 'table' and getmetatable(value)) then data[key] = value end end
    data.icon, data.groups, data.items = option.qb and option.icon or nil, nil, nil
    data.entity, data.zone, data.coords, data.distance = was.entity, zone and zone.id, was.at, was.metres
    if server and not option.qb then data.entity = was.entity ~= 0 and NetworkGetEntityIsNetworked(was.entity) and NetworkGetNetworkIdFromEntity(was.entity) or 0 end
    return data
end

local function act(one, was)
    local option, zone = one.option, one.zone
    if option.declared then return option.declared(option, was) end
    if option.onSelect then option.onSelect(option.qb and was.entity or told(option, zone, was))
    elseif option.export then
        local from, name = tostring(option.export):match('^(.-)%.(.+)$')
        exports[from or option.resource][name or option.export](nil, told(option, zone, was))
    elseif option.event then TriggerEvent(option.event, told(option, zone, was))
    elseif option.serverEvent then TriggerServerEvent(option.serverEvent, told(option, zone, was, true))
    elseif option.command then ExecuteCommand(option.command)
    elseif option.qbcommand then TriggerServerEvent('QBCore:CallCommand', option.qbcommand, told(option, zone, was)) end
end

local function choose()
    local one = now.found[now.on]
    if not one then return end
    local option = one.option
    if option.back then now.menu = table.remove(now.past) now.found, now.again = {}, true return end
    if option.openMenu then
        if now.menu then now.past[#now.past + 1] = now.menu end
        now.menu, now.on, now.found, now.again = option.openMenu ~= 'home' and option.openMenu or nil, 1, {}, true
        if not (option.onSelect or option.event or option.serverEvent or option.export or option.command) then return end
        return act(one, now)
    end
    local was = now
    StopLooking()
    act(one, was)
end

-- Somebody put another one in the server: that one has the key, unless there is something that only this one knows.
local function another()
    if next(declared) then return false end
    for i = 0, GetNumResources() - 1 do
        local name = GetResourceByFindIndex(i)
        if OTHERS[name] and GetResourceState(name) == 'started' then return true end
    end
    return false
end

function StopLooking()
    if not now then return end
    now = nil
    SendNUIMessage({ type = 'close' })
end

local function start()
    if now or not allowed or IsNuiFocused() or IsPauseMenuActive() or another() then return end
    if not page then return say(WORDS.no_pages, 'bad') end
    local mine = { found = {}, on = 1, past = {} }
    now = mine
    AskWho()
    SendNUIMessage({ type = 'open' })
    CreateThread(function()
        while now == mine do
            for _, control in ipairs(HANDS) do DisableControlAction(0, control, true) end
            if IsNuiFocused() or IsPauseMenuActive() then StopLooking()
            elseif IsDisabledControlJustPressed(0, ATTACK) then choose()
            elseif #mine.found > 1 then
                local step = IsDisabledControlJustPressed(0, NEXT) and 1 or IsDisabledControlJustPressed(0, PREVIOUS) and -1 or 0
                if step ~= 0 then
                    mine.on = (mine.on - 1 + step) % #mine.found + 1
                    SendNUIMessage({ type = 'on', on = mine.on })
                end
            end
            Wait(0)
        end
        Wait(0)
        for _, control in ipairs(HANDS) do EnableControlAction(0, control, true) end
    end)
    while now == mine do
        local found = scan()
        if now == mine then draw(found) end
        Wait(EVERY)
    end
end

RegisterCommand('+target', start, false)
RegisterCommand('-target', StopLooking, false)
RegisterKeyMapping('+target', WORDS.key, 'keyboard', 'LMENU')

RegisterNUICallback('ready', function(_, cb) page = true cb(WORDS) end)

-- ---------------------------------------------------------------- Scarlett.target: of the server, or of a script of this side

local function undo(key)
    local was = declared[key]
    declared[key] = nil
    if not was then return end
    if was.zone then RemoveZone(was.zone) else for _, place in ipairs(was) do
        if place.key then TakeAt(place.all, place.key, nil, key) else Take(place.all, nil, key) end
    end end
end

-- An option knows its target by the owner that it says: "bakery/oven" and not "bakery", so that nobody else touches it.
local function declare(key, target, act)
    undo(key)
    if not target then return end
    local function options()
        local all = {}
        for i, option in ipairs(target.options) do all[i] = { label = option.label, note = option.note, dead = target.dead, distance = target.reach, declared = function(_, was) act(i, was) end } end
        return all
    end
    local where = {}
    if target.at then where.zone = AddZone(Shapes.ball(target.at, target.size), options(), key)
    elseif target.net or target.placed or target.entity then
        where[1] = target.net and { all = Nets, key = target.net } or target.placed and { all = Placed, key = target.placed } or { all = Handles, key = target.entity }
    elseif target.models then for i, model in ipairs(target.models) do where[i] = { all = Models, key = tonumber(model) or joaat(model) } end
    else where[1] = { all = Kinds[target.kind] } end
    for _, place in ipairs(where) do if place.key then PutAt(place.all, place.key, options(), key) else Put(place.all, options(), key) end end
    declared[key] = where
end

local function fromServer(key)
    return function(index, was)
        local entity, thing = was.entity, 0
        if entity ~= 0 and IsPedAPlayer(entity) then thing = GetPlayerServerId(NetworkGetPlayerIndexFromPed(entity))
        elseif entity ~= 0 and NetworkGetEntityIsNetworked(entity) then thing = NetworkGetNetworkIdFromEntity(entity) end
        TriggerServerEvent('target:use', key, index, thing, was.at)
    end
end
RegisterNetEvent('target:some', function(all, first)
    if first then for key in pairs(declared) do if key:sub(1, 2) ~= '@/' then undo(key) end end end
    for _, one in ipairs(all) do declare(one.key, one.target, fromServer(one.key)) end
end)

exports('declare', function(id, target)
    local resource = GetInvokingResource() or GetCurrentResourceName()
    declare(('@/%s/%s'):format(resource, id), target, function(index, was)
        TriggerEvent('scarlett:targetUsed', resource, 0, id, index, { id = id, entity = was.entity ~= 0 and was.entity or nil, at = was.at })
    end)
end)

AddEventHandler('onClientResourceStop', function(name)
    ForgetOwner(name)
    for key in pairs(declared) do if key:sub(1, #name + 3) == '@/' .. name .. '/' then undo(key) end end
end)
TriggerServerEvent('target:here')
TriggerEvent('scarlett:targetReady')
