-- Scarlett Builder (Apache-2.0). Shows the map, and the thing that is being put before it is.
local NAME, K = 'builder', Config.keys
local lines, revision = {}, -1
local holding, solid = nil, true

local function text(key, ...)
    local language = Config.language == 'auto' and GetPlayerLanguage() or Config.language
    return ((Texts[language] or Texts.en)[key] or Texts.en[key] or key):format(...)
end

local function say(...) TriggerEvent('chat:addMessage', { args = { text('title'), text(...) } }) end
RegisterNetEvent('scarlett-builder:tell', say)

local function show()
    if not ScarlettMapPut then return end
    if #lines == 0 then return ScarlettMapRemove(NAME) end
    local _, why = ScarlettMapPut(NAME, 'scarlett-map 1\n' .. table.concat(lines, '\n'))
    if why then print(why) end
end

RegisterNetEvent('scarlett-builder:all', function(number, all)
    lines, revision = {}, number
    for line in all:gmatch('[^\n]+') do lines[#lines + 1] = line end
    show()
end)

RegisterNetEvent('scarlett-builder:one', function(number, at, line)
    if revision < 0 then return end  -- all of them are on their way
    if number ~= revision + 1 then revision = -1 return TriggerServerEvent('scarlett-builder:ready') end
    revision = number
    if line then lines[at] = line else table.remove(lines, at) end
    show()
end)

RegisterNetEvent('scarlett-builder:solid', function() solid = not solid say(solid and 'solid' or 'air') end)

RegisterNetEvent('scarlett-builder:count', function(count)
    local near, _, lights = 0, 0, 0
    if ScarlettMapState then near, _, lights = ScarlettMapState() end
    say('count', count, near, lights)
end)

RegisterNetEvent('scarlett-builder:nearest', function()
    local me, best, which = GetEntityCoords(PlayerPedId()), 8.0, nil
    for i, line in ipairs(lines) do
        local x, y, z = line:match('^object %S+ (%S+) (%S+) (%S+)')
        if not x then x, y, z = line:match('^light (%S+) (%S+) (%S+)') end
        if not x then x, y, z = line:match('^hide %S+ (%S+) (%S+) (%S+)') end
        local far = x and #(me - vector3(tonumber(x) + 0.0, tonumber(y) + 0.0, tonumber(z) + 0.0))
        if far and far < best then best, which = far, i end
    end
    if which then TriggerServerEvent('scarlett-builder:remove', which, lines[which]) else say('nothing_near') end
end)

RegisterNetEvent('scarlett-builder:ahead', function(radius)
    if not ScarlettPieceInFront then return say('old') end
    local what, at, size = ScarlettPieceInFront(40.0)
    if not what then return say('no_piece') end
    if math.max(size.x, size.y, size.z) > Config.biggest then return say('too_big', size.x, size.y, size.z) end
    TriggerServerEvent('scarlett-builder:hide', what, at.x, at.y, at.z, radius)
end)

RegisterNetEvent('scarlett-builder:part', function(name) if IsIplActive(name) then say('seen', name) end end)

local function held(code) return IsRawKeyDown(code) end

-- What: the name of a model, or the colour of a light.
RegisterNetEvent('scarlett-builder:hold', function(what)
    if not ScarlettMapPut then return say('old') end
    local mine = {}
    holding = mine
    Wait(0)
    local light = type(what) == 'table'
    local ahead, height, turn, thing = light and 2.0 or 3.0, light and 2.0 or 0.0, 0.0, 0
    local me = GetEntityCoords(PlayerPedId())
    if not light then
        thing = CreateObject(what, me.x, me.y, me.z + 30.0, false, false, false)
        if thing == 0 then if holding == mine then holding = nil end return say('not_made', what) end
        FreezeEntityPosition(thing, true)
        SetEntityCollision(thing, false, false)
    end
    say('keys')
    while holding == mine do
        local step = math.min(GetFrameTime(), 0.1) * (held(K.slow) and 0.25 or 1.0)
        if held(K.left) then turn = turn + 90.0 * step end
        if held(K.right) then turn = turn - 90.0 * step end
        if held(K.far) then ahead = math.min(20.0, ahead + 4.0 * step) end
        if held(K.near) then ahead = math.max(0.5, ahead - 4.0 * step) end
        if held(K.up) then height = math.min(20.0, height + 2.0 * step) end
        if held(K.down) then height = math.max(-5.0, height - 2.0 * step) end
        local at, side = GetEntityCoords(PlayerPedId()), math.rad(GetEntityHeading(PlayerPedId()))
        local x, y, z = at.x - math.sin(side) * ahead, at.y + math.cos(side) * ahead, at.z - 1.0 + height
        local heading = (math.deg(side) + turn) % 360.0
        if light then
            DrawLightWithRange(x, y, z, what[1], what[2], what[3], 10.0, 5.0)
            DrawMarker(28, x, y, z, 0.0, 0.0, 0.0, 0.0, 0.0, 0.0, 0.15, 0.15, 0.15, what[1], what[2], what[3], 200, false, false, 2, false)
        else
            SetEntityCoordsNoOffset(thing, x, y, z, false, false, false)
            SetEntityHeading(thing, heading)
        end
        if IsRawKeyPressed(K.put) then TriggerServerEvent('scarlett-builder:put', light and what or { what }, x, y, z, heading, solid) end
        if IsRawKeyPressed(K.leave) then holding = nil end
        Wait(0)
    end
    if thing ~= 0 then DeleteEntity(thing) end
end)

TriggerServerEvent('scarlett-builder:ready')
