-- Scarlett Events (Apache-2.0). What happens, when and where, and who wins. The games of the players only draw it on the map.
local T, notify = Scarlett.text, Scarlett.notify
local now            -- { kind, label, x, y, z, reach, zone, starts, ends, there = { player -> seconds }, came, far }
local nextAt = GetGameTimer() + 2 * 60000  -- the first one, a little after the server starts
local turn = 0
local zones

local function everybody(text) for _, player in ipairs(GetPlayers()) do notify(tonumber(player), text) end end
local function mark(target) TriggerClientEvent('scarlett-events:mark', target, now and { label = now.label, x = now.x, y = now.y, z = now.z, reach = now.reach } or nil) end
local function minutes(many) return many * 60000 end

local function finish(text)
    now = nil
    mark(-1)
    if text then everybody(text) end
end

local function win(player, prize, why)
    if prize > 0 and Scarlett.money.give(player, prize, 'event: ' .. why) then notify(player, T('You win %s', 'Ganas %s', Scarlett.cash(prize)), 'good') end
    TriggerEvent('scarlett-events:won', player, why, prize)
end

-- ---------------------------------------------------------------- the kinds. open: false if it cannot be now

local kinds = {}
local function somewhere()
    local zone = zones.all[math.random(#zones.all)]
    return { zone = zone, x = zone.x, y = zone.y, z = zone.z, reach = zone.reach, there = {} }
end

kinds.meeting = {
    open = function(about)
        now = somewhere()
        now.label, now.starts = T('Meeting: %s', 'Quedada: %s', now.zone.name), GetGameTimer() + minutes(about.notice)
        now.ends = now.starts + minutes(about.lasts)
        everybody(T('Meeting at %s in %s minutes: it is on your map. Whoever stays gets %s', 'Quedada en %s dentro de %s minutos: está en tu mapa. Quien se quede gana %s', now.zone.name, about.notice, Scarlett.cash(about.prize)))
    end,
    second = function(about)
        if GetGameTimer() < now.starts then return end
        for _, player in ipairs(zones.inside(now.zone)) do now.there[player] = (now.there[player] or 0) + 1 end
        if GetGameTimer() < now.ends then return end
        local won = 0
        for _, player in ipairs(zones.inside(now.zone)) do
            if (now.there[player] or 0) >= about.lasts * 30 then won = won + 1 win(player, about.prize, 'meeting') end
        end
        finish(T('The meeting is over: %d were there', 'La quedada ha terminado: han estado %d', won))
    end,
}

kinds.first = {
    open = function(about)
        now = somewhere()
        now.label, now.ends, now.came, now.far = T('Get there first: %s', 'Llega el primero: %s', now.zone.name), GetGameTimer() + minutes(about.lasts), 0, {}
        for _, id in ipairs(GetPlayers()) do
            local at = Scarlett.where(id)
            now.far[tonumber(id)] = at ~= nil and #(at - vector3(now.x, now.y, now.z)) > about.from
        end
        everybody(T('Get to %s first: it is on your map. The first one wins %s', 'Llega el primero a %s: está en tu mapa. El primero gana %s', now.zone.name, Scarlett.cash(about.prizes[1] or 0)))
    end,
    second = function(about)
        for _, player in ipairs(zones.inside(now.zone)) do
            if now.far[player] and not now.there[player] and now.came < #about.prizes then
                now.came = now.came + 1
                now.there[player] = now.came
                everybody(T('%s gets there: number %d', '%s llega: número %d', Scarlett.name(player), now.came))
                win(player, math.tointeger(about.prizes[now.came]) or 0, 'first')
            end
        end
        if now.came >= #about.prizes or GetGameTimer() >= now.ends then finish(now.came == 0 and T('Nobody got there in time', 'Nadie ha llegado a tiempo') or nil) end
    end,
}

kinds.race = {
    open = function(about)
        if GetResourceState('scarlett-races') ~= 'started' then return false end
        local races = exports['scarlett-races']
        local tracks = races:GetTracks('road')
        local one = #tracks > 0 and races:OpenRace(tracks[math.random(#tracks)], about.laps, about.notice * 60, Scarlett.read(T('The server', 'El servidor')))
        if not one then return false end
        now = { label = T('Race: %s', 'Carrera: %s', one.track), x = one.x, y = one.y, z = one.z, reach = 20, ends = GetGameTimer() + minutes(about.notice) }
        everybody(T('Race on %s in %s minutes: go to its start, it is on your map, and write /race join', 'Carrera en %s dentro de %s minutos: ve a la salida, está en tu mapa, y escribe /race join', one.track, about.notice))
    end,
    second = function() if GetGameTimer() >= now.ends then finish() end end,  -- from here on it is of scarlett-races
}
local ORDER = { 'meeting', 'first', 'race' }

local function start(kind)
    local about = Config[kind]
    if not about then return false end
    local fine, answer = pcall(kinds[kind].open, about)
    if not fine then print(('^1%s: %s^7'):format(kind, tostring(answer))) end
    if not fine or answer == false then now = nil return false end
    now.kind = kind
    mark(-1)
    return true
end

-- The one that comes, or the next one that can be.
local function startAny()
    for i = 1, #ORDER do
        local kind = ORDER[(turn + i - 1) % #ORDER + 1]
        if start(kind) then turn = (turn + i) % #ORDER return true end
    end
    return false
end

-- ---------------------------------------------------------------- the orders

local function order(player, kind)
    if #zones.all == 0 then return notify(player, T('First put a place: /event add <name>', 'Primero pon un sitio: /event add <nombre>'), 'bad') end
    if now then return notify(player, T('There is one now: %s', 'Ahora hay uno: %s', now.label), 'bad') end
    if kind and not kinds[kind] then return notify(player, T('One of these: %s', 'Uno de estos: %s', table.concat(ORDER, ', ')), 'bad') end
    local fine
    if kind then fine = start(kind) else fine = startAny() end
    if not fine then return notify(player, T('That one cannot be now', 'Ese no puede ser ahora'), 'bad') end
    nextAt = GetGameTimer() + minutes(Config.every)
end

zones = Scarlett.zones('event', {
    help = T('The places of the events, and starting one now', 'Los sitios de los eventos, y empezar uno ya'), reach = Config.metres, least = 10, look = function() end,
    removed = function(zone) if now and now.zone == zone then finish() end end,
    orders = {
        now = { help = T('Starts one now: meeting, first or race', 'Empieza uno ya: meeting, first o race'), act = order },
        stop = { help = T('Ends the one that there is', 'Termina el que hay'), act = function(player)
            if now then finish(T('The event was called off', 'El evento se ha cancelado')) else notify(player, T('There is none now', 'Ahora no hay ninguno'), 'bad') end
        end },
    },
})

Scarlett.command('events', { help = T('What is happening, and when the next one is', 'Qué hay ahora, y cuándo es el siguiente') }, function(player)
    if now then return notify(player, T('%s. It is on your map', '%s. Está en tu mapa', now.label)) end
    if #zones.all == 0 then return notify(player, T('This server has no events', 'Este servidor no tiene eventos')) end
    notify(player, T('The next one, in %d minutes', 'El siguiente, dentro de %d minutos', math.max(1, math.ceil((nextAt - GetGameTimer()) / 60000))))
end)

RegisterNetEvent('scarlett-events:here', function() if now then mark(source) end end)

CreateThread(function()
    while true do
        Wait(1000)
        if now then
            local fine, why = pcall(kinds[now.kind].second, Config[now.kind])
            if not fine then print('^1' .. tostring(why) .. '^7') finish() end
            if not now then nextAt = GetGameTimer() + minutes(Config.every) end
        elseif GetGameTimer() >= nextAt then
            -- With few people it is looked at again in a minute.
            local fine = #zones.all > 0 and #GetPlayers() >= Config.people and startAny()
            nextAt = GetGameTimer() + minutes(fine and Config.every or 1)
        end
    end
end)
