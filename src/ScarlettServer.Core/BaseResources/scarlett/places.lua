-- Scarlett (Apache-2.0). The places of the map: shops, garages, and what each resource offers with Scarlett.place. There are none until the
-- owner of the server puts them, going to each one and writing /place: nobody knows better where they want them.
local kinds = {}  -- kind -> { label, note, reach, colour, icon, resource }
local points = json.decode(GetResourceKvpString('places') or '[]') or {}  -- { id, kind, x, y, z, h }
local KEY = 'places'

local function save() SetResourceKvp(KEY, json.encode(points)) end

local function seen()
    local all = {}
    for _, p in ipairs(points) do
        local kind = kinds[p.kind]
        if kind then all[#all + 1] = { id = p.id, label = kind.label, note = kind.note, reach = kind.reach, colour = kind.colour, icon = kind.icon, x = p.x, y = p.y, z = p.z } end
    end
    return all
end

-- Many resources start at once.
local telling = false
local function tellAll()
    if telling then return end
    telling = true
    SetTimeout(500, function()
        telling = false
        TriggerClientEvent('scarlett:places', -1, seen())
        Scarlett.explain()  -- the chat offers the kinds that there are now
        TriggerEvent('scarlett:placesChanged')
    end)
end

exports('declarePlace', function(kind, place)
    kinds[tostring(kind)] = { label = place.label or tostring(kind), note = place.note, reach = tonumber(place.reach) or 2.0, colour = place.colour, icon = math.tointeger(tonumber(place.icon)), resource = GetInvokingResource() }
    tellAll()
end)
AddEventHandler('onResourceStop', function(name)
    for kind, place in pairs(kinds) do if place.resource == name then kinds[kind] = nil tellAll() end end
end)

exports('CountPlaces', function(kind)
    local many = 0
    for _, p in ipairs(points) do if p.kind == kind and kinds[kind] then many = many + 1 end end
    return many
end)

-- The ones of a kind: { id, at, heading }, where heading is the way that whoever put it was looking.
exports('GetPlaces', function(kind)
    local all = {}
    for _, p in ipairs(points) do if p.kind == kind and kinds[kind] then all[#all + 1] = { id = p.id, at = vector3(p.x, p.y, p.z), heading = p.h or 0.0 } end end
    return all
end)

local function byId(id) for i, p in ipairs(points) do if p.id == id then return p, i end end end
local function far(player, p) return #(GetEntityCoords(GetPlayerPed(player)) - vector3(p.x, p.y, p.z)) end

RegisterNetEvent('scarlett:place:use', function(id)
    local player = tonumber(source)
    local p = byId(id)
    local kind = p and kinds[p.kind]
    if not kind or far(player, p) > kind.reach + 2.0 or GetEntityHealth(GetPlayerPed(player)) <= 0 or IsHeld(player) then return end
    TriggerEvent('scarlett:placeUsed', kind.resource, player, { id = p.id, kind = p.kind, at = vector3(p.x, p.y, p.z) })
end)

-- ---------------------------------------------------------------- /place

local function names()
    local all = {}
    for kind, place in pairs(kinds) do all[#all + 1] = { value = kind, label = place.label } end
    table.sort(all, function(a, b) return a.value < b.value end)
    return all
end

local function put(player, kind)
    local at = Scarlett.where(player)
    if not at then return Scarlett.notify(player, Scarlett.text('It is not known yet where you are', 'Todavía no se sabe dónde estás'), 'bad') end
    local id = 0
    for _, p in ipairs(points) do id = math.max(id, p.id) end
    points[#points + 1] = { id = id + 1, kind = kind, x = at.x, y = at.y, z = at.z, h = GetEntityHeading(GetPlayerPed(player)) }
    save()
    tellAll()
    Scarlett.notify(player, Scarlett.text('Here there is now: %s', 'Aquí hay ahora: %s', kinds[kind].label), 'good')
end

local function take(player, id)
    local p, i = byId(id)
    if not p then return end
    table.remove(points, i)
    save()
    tellAll()
    Scarlett.notify(player, Scarlett.text('Removed: %s', 'Quitado: %s', kinds[p.kind] and kinds[p.kind].label or p.kind), 'good')
end

local function near(player)
    local best, metres
    for _, p in ipairs(points) do local d = far(player, p) if not metres or d < metres then best, metres = p, d end end
    return best, metres
end

local function one(player, id)
    return function()
        local p = byId(id)
        if not p then return nil end
        return { title = kinds[p.kind] and kinds[p.kind].label or p.kind, note = Scarlett.text('%d m from you', 'A %d m de ti', math.floor(far(player, p))), options = {
            { label = Scarlett.text('Go there', 'Ir allí'), action = function()
                VimpAllowTeleport(player, 5000)
                SetEntityCoords(GetPlayerPed(player), p.x, p.y, p.z + 0.3)
                return false
            end },
            { label = Scarlett.text('Remove it', 'Quitarlo'), danger = true, action = function() take(player, id) end },
        } }
    end
end

local function list(player)
    return function()
        local all = {}
        for _, p in ipairs(points) do all[#all + 1] = { p = p, metres = far(player, p) } end
        table.sort(all, function(a, b) return a.metres < b.metres end)
        local options = {}
        for i, it in ipairs(all) do
            options[i] = { label = kinds[it.p.kind] and kinds[it.p.kind].label or it.p.kind, value = ('%d m'):format(math.floor(it.metres)), menu = one(player, it.p.id) }
        end
        return { title = Scarlett.text('Places of the map', 'Sitios del mapa'), empty = Scarlett.text('There are none yet', 'Todavía no hay ninguno'), options = options }
    end
end

function PlacesMenu(player)
    return function()
        local options = { { label = Scarlett.text('The ones that there are', 'Los que hay'), value = #points, menu = list(player) } }
        for _, kind in ipairs(names()) do
            local many = 0
            for _, p in ipairs(points) do if p.kind == kind.value then many = many + 1 end end
            options[#options + 1] = { label = kind.label, value = many, action = function() if kinds[kind.value] then put(player, kind.value) end end }
        end
        return { title = Scarlett.text('Put a place here', 'Poner un sitio aquí'), note = Scarlett.text('It goes where you are now. Go to the door of a shop, and choose what it is.', 'Queda donde estás ahora. Ve a la puerta de una tienda y elige qué es.'), options = options }
    end
end
exports('PlacesMenu', function(player) if IsPlayerAceAllowed(player, 'command.place') then Scarlett.menu(tonumber(player), PlacesMenu(tonumber(player))) end end)

local function choices()
    local all = names()
    all[#all + 1] = { value = 'remove', label = Scarlett.text('Removes the nearest one', 'Quita el más cercano') }
    return all
end
Scarlett.command('place', {
    admin = true, help = Scarlett.text('Puts a shop or another place where you are, or removes it', 'Pone una tienda u otro sitio donde estás, o lo quita'),
    args = { { name = Scarlett.text('what', 'qué'), type = 'choice', options = choices, optional = true } },
}, function(player, what)
    if not what then return Scarlett.menu(player, PlacesMenu(player)) end
    if what ~= 'remove' then return put(player, what) end
    local p, metres = near(player)
    if not p or metres > 10 then return Scarlett.notify(player, Scarlett.text('There is none at less than 10 m', 'No hay ninguno a menos de 10 m'), 'bad') end
    take(player, p.id)
end)

-- ---------------------------------------------------------------- who comes in

local reminded = {}
RegisterNetEvent('scarlett:here', function()
    local player = tonumber(source)
    TriggerClientEvent('scarlett:places', player, seen())
    if reminded[player] or #points > 0 or not next(kinds) or not IsPlayerAceAllowed(player, 'command.place') then return end
    reminded[player] = true
    SetTimeout(GetConvarInt('scarlett_place_hint', 20) * 1000, function()
        if #points > 0 or not GetPlayerName(player) then return end
        Scarlett.notify(player, Scarlett.text('This map has no shops yet. Go where you want one and write /place', 'Este mapa aún no tiene tiendas. Ve donde quieras una y escribe /place'))
    end)
end)
AddEventHandler('playerDropped', function() reminded[tonumber(source)] = nil end)

TriggerEvent('scarlett:ready')
