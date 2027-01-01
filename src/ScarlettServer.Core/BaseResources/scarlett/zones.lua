-- Scarlett (Apache-2.0). Circles of the map that the owner of the server puts where they are, and who is inside of each one. In your fxmanifest.lua:
--
--   dependency 'scarlett'
--   shared_script '@scarlett/lib.lua'
--   server_scripts { '@scarlett/zones.lua', 'server.lua' }
--   client_script '@scarlett/zones_client.lua'
--
--   local parks = Scarlett.zones('park', { help = 'The parks', enter = function(player, zone) end, leave = function(player, zone) end })
--
-- From then on there is /park add <name> [metres], /park remove <name> and /park list, for who has permission. There are none until then.
-- A zone is { name, x, y, z, reach, world }, and whatever else you write in it: parks.save() keeps it, and shows the map again to everybody.
-- help: for the chat. reach: the metres, if nobody says them. least, most: how many metres may be asked for. height: metres up and down.
-- look = function(zone) return label, colour end: how it is on the map. Without a label it is not there. orders = { now = { help, act } }: more words for the order.
local EVERY = 500  -- ms
local me = GetCurrentResourceName()

local function name(text)
    text = tostring(text or ''):lower()
    return text:match('^[%w_%-]+$') and #text <= 24 and text or nil
end

function Scarlett.zones(order, about)
    local T, notify = Scarlett.text, Scarlett.notify
    local key, event = 'zones:' .. order, ('%s:zones:%s'):format(me, order)
    local least, most, height = about.least or 5, about.most or 500, about.height or 40.0
    local kept = json.decode(GetResourceKvpString(key) or '[]')
    local set = { all = type(kept) == 'table' and kept or {} }
    local where, told, version = {}, {}, 0  -- player -> zone, and what their map shows

    function set.save()
        SetResourceKvp(key, json.encode(set.all))
        version = version + 1
    end
    function set.find(wanted)
        wanted = tostring(wanted or ''):lower()
        for i, zone in ipairs(set.all) do if zone.name == wanted then return zone, i end end
    end
    function set.of(player) return where[tonumber(player)] end
    function set.inside(zone)
        local all = {}
        for player, one in pairs(where) do if one == zone then all[#all + 1] = player end end
        table.sort(all)
        return all
    end

    -- With several, the one whose middle is nearest.
    local function at(player)
        local here, best, metres = Scarlett.where(player), nil, nil
        if not here then return nil end
        local world = GetPlayerRoutingBucket(player)
        for _, zone in ipairs(set.all) do
            local away = #(vector2(here.x, here.y) - vector2(zone.x, zone.y))
            if zone.world == world and away <= zone.reach and math.abs(here.z - zone.z) <= height and (not metres or away < metres) then best, metres = zone, away end
        end
        return best
    end

    local function move(player, zone)
        local was = where[player]
        if was == zone then return end
        where[player] = zone
        if was and about.leave then about.leave(player, was) end
        if zone and about.enter then about.enter(player, zone) end
    end

    local function show(player)
        local world = GetPlayerRoutingBucket(player)
        local now = ('%d %d'):format(version, world)
        if told[player] == now then return end
        local all = {}
        for _, zone in ipairs(set.all) do
            if zone.world == world then
                local label, colour = (about.look or function(one) return one.name end)(zone)
                if label then all[#all + 1] = { label = label, colour = colour, x = zone.x, y = zone.y, z = zone.z, reach = zone.reach } end
            end
        end
        if #all > 0 or told[player] then TriggerClientEvent(event, player, all) end
        told[player] = now
    end
    RegisterNetEvent(event .. ':here', function() told[tonumber(source)] = nil end)

    CreateThread(function()
        while true do
            for _, id in ipairs(GetPlayers()) do
                local player = tonumber(id)
                move(player, at(player))
                show(player)
            end
            Wait(EVERY)
        end
    end)
    AddEventHandler('playerDropped', function()
        local player = tonumber(source)
        move(player, nil)
        told[player] = nil
    end)
    AddEventHandler('onResourceStop', function(stopped)
        if stopped == me then for player in pairs(where) do move(player, nil) end end
    end)

    -- ---------------------------------------------------------------- the order of the owner

    local orders = {}
    function orders.add(player, wanted, metres)
        wanted = name(wanted)
        if not wanted then return notify(player, T('The name: up to 24 letters, numbers, - and _, without spaces', 'El nombre: hasta 24 letras, números, - y _, sin espacios'), 'bad') end
        if player == 0 then return notify(player, T('It is put where you are: from inside the game', 'Se pone donde estás: desde dentro del juego'), 'bad') end
        local here = Scarlett.where(player)
        if not here then return notify(player, T('It is not known yet where you are', 'Todavía no se sabe dónde estás'), 'bad') end
        local zone, i = set.find(wanted)
        if not zone and #set.all >= 64 then return notify(player, T('There are 64 already', 'Ya hay 64'), 'bad') end
        zone = zone or { name = wanted }
        zone.x, zone.y, zone.z, zone.reach, zone.world = here.x, here.y, here.z, metres or about.reach or 50, GetPlayerRoutingBucket(player)
        if not i then set.all[#set.all + 1] = zone end
        set.save()
        notify(player, T('%s: here, %d metres around you', '%s: aquí, %d metros a tu alrededor', wanted, math.floor(zone.reach)), 'good')
    end
    function orders.remove(player, wanted)
        local zone, i = set.find(wanted)
        if not zone then return notify(player, T('There is none called %s', 'No hay ninguno que se llame %s', tostring(wanted or '?')), 'bad') end
        for _, one in ipairs(set.inside(zone)) do move(one, nil) end
        if about.removed then about.removed(zone) end
        table.remove(set.all, i)
        set.save()
        notify(player, T('Removed: %s', 'Quitado: %s', zone.name), 'good')
    end
    function orders.list(player)
        if #set.all == 0 then return notify(player, T('There are none. Go to a place and write /%s add <name>', 'No hay ninguno. Ve a un sitio y escribe /%s add <nombre>', order)) end
        for _, zone in ipairs(set.all) do notify(player, T('%s: %d m, at %d, %d', '%s: %d m, en %d, %d', zone.name, math.floor(zone.reach), math.floor(zone.x), math.floor(zone.y))) end
    end
    for word, more in pairs(about.orders or {}) do orders[word] = more.act end

    local function words()
        local all = {
            { value = 'add', label = T('Puts one where you are, or moves it here', 'Pone uno donde estás, o lo trae aquí') }, { value = 'remove', label = T('Removes it', 'Lo quita') },
            { value = 'list', label = T('The ones that there are', 'Los que hay') },
        }
        for word, more in pairs(about.orders or {}) do all[#all + 1] = { value = word, label = more.help } end
        return all
    end
    Scarlett.command(order, { admin = true, console = true, help = about.help, args = {
        { name = T('what', 'qué'), type = 'choice', options = words, optional = true },
        { name = T('name', 'nombre'), type = 'word', optional = true },
        { name = T('metres', 'metros'), type = 'number', min = least, max = most, optional = true },
    } }, function(player, what, ...) orders[what or 'list'](player, ...) end)
    return set
end
