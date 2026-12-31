-- Scarlett (Apache-2.0). The bag of each player. What things there are is said by the resources that use them, with Scarlett.item: without
-- its resource a thing is still in the bag, and it is not seen.
local things = {}  -- id -> { label, note, most, usable, resource }
local FITS = 10    -- how many of the same thing, if the resource does not say it

local function bagOf(player) local all = Kept(player) return all and (type(all.bag) == 'table' and all.bag or {}) end
local function count(player, id) local bag = bagOf(player) return bag and math.tointeger(bag[id]) or 0 end
local function put(player, id, many)
    local bag = bagOf(player)
    if not bag then return false end
    bag[id] = many > 0 and many or nil
    return Keep(player, 'bag', next(bag) and bag or nil)
end

local function give(player, id, many)
    many = math.tointeger(tonumber(many))
    if not things[id] or not many or many < 1 then return false, 'unknown' end
    local now = count(player, id)
    if now + many > things[id].most then return false, 'full' end
    return put(player, id, now + many)
end

local function take(player, id, many)
    many = math.tointeger(tonumber(many))
    local now = count(player, id)
    if not many or many < 1 or now < many then return false end
    return put(player, id, now - many)
end

exports('CountItem', function(player, id) return count(tonumber(player), tostring(id)) end)
exports('GiveItem', function(player, id, many) return give(tonumber(player), tostring(id), many) end)
exports('TakeItem', function(player, id, many) return take(tonumber(player), tostring(id), many) end)
-- What somebody carries: { id, label, many }.
exports('GetBag', function(player)
    local list = {}
    for id, many in pairs(bagOf(tonumber(player)) or {}) do if things[id] then list[#list + 1] = { id = id, label = things[id].label, many = many } end end
    table.sort(list, function(a, b) return a.id < b.id end)
    return list
end)
exports('declareItem', function(id, item)
    things[tostring(id)] = { label = item.label or tostring(id), note = item.note, most = math.tointeger(item.most) or FITS, usable = item.usable, resource = GetInvokingResource() }
end)
AddEventHandler('onResourceStop', function(name)
    for id, thing in pairs(things) do if thing.resource == name then things[id] = nil end end
end)

local function use(player, id)
    if not things[id] or not things[id].usable or GetEntityHealth(GetPlayerPed(player)) <= 0 or IsHeld(player) then return end
    if take(player, id, 1) then TriggerEvent('scarlett:use', things[id].resource, player, id) end
end

local function hand(player, id)
    return function()
        local options = {}
        for _, other in ipairs(Scarlett.near(player, 4.0)) do
            options[#options + 1] = { label = other.name, action = function()
                if not things[id] or #(GetEntityCoords(GetPlayerPed(player)) - GetEntityCoords(GetPlayerPed(other.player))) > 6.0 then return end
                if IsHeld(player) or count(player, id) < 1 then return end
                if not give(other.player, id, 1) then return Scarlett.notify(player, Scarlett.text('%s has no room', '%s no tiene sitio', other.name), 'bad') end
                take(player, id, 1)
                Scarlett.notify(player, Scarlett.text('%s for %s', '%s para %s', things[id].label, other.name), 'good')
                Scarlett.notify(other.player, Scarlett.text('%s gives you: %s', '%s te da: %s', Scarlett.name(player), things[id].label), 'good')
            end }
        end
        return { title = things[id] and things[id].label, empty = Scarlett.text('There is nobody near', 'No hay nadie cerca'), options = options }
    end
end

local function one(player, id)
    return function()
        local thing, many = things[id], count(player, id)
        if not thing or many < 1 then return nil end
        return { title = thing.label, note = thing.note, options = {
            thing.usable and { label = Scarlett.text('Use', 'Usar'), action = function() use(player, id) end },
            { label = Scarlett.text('Give to somebody', 'Dar a alguien'), menu = hand(player, id) },
            { label = Scarlett.text('Throw one away', 'Tirar una unidad'), danger = true, action = function() if not IsHeld(player) then take(player, id, 1) end end },
        } }
    end
end

local function bag(player)
    return function()
        local list, mine = {}, bagOf(player) or {}
        for id, many in pairs(mine) do if things[id] then list[#list + 1] = { id = id, thing = things[id], many = many } end end
        table.sort(list, function(a, b) return Scarlett.read(a.thing.label) < Scarlett.read(b.thing.label) end)
        local options = {}
        for i, it in ipairs(list) do options[i] = { label = it.thing.label, value = ('%d / %d'):format(it.many, it.thing.most), menu = one(player, it.id) } end
        return { title = Scarlett.text('Your bag', 'Tu mochila'), empty = Scarlett.text('You carry nothing. The shops of the map sell things.', 'No llevas nada. Las tiendas del mapa venden cosas.'), options = options }
    end
end

Scarlett.command('bag', { help = Scarlett.text('What you carry: use it, or give it to somebody', 'Lo que llevas: úsalo o dáselo a alguien') }, function(player) Scarlett.menu(player, bag(player)) end)

-- The same without the menu, for who prefers to write it.
local function mine() local all = {} for id, thing in pairs(things) do if thing.usable then all[#all + 1] = { value = id, label = thing.label } end end return all end
Scarlett.command('useitem', { help = Scarlett.text('Uses something of your bag', 'Usa algo de tu mochila'), args = { { name = Scarlett.text('thing', 'cosa'), type = 'choice', options = mine } } }, function(player, id)
    if count(player, id) < 1 then return Scarlett.notify(player, Scarlett.text('You have none', 'No tienes'), 'bad') end
    use(player, id)
end)
