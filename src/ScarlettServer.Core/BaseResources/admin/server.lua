-- The orders of the console, written in the chat by who has permission: the roles admin and owner have them all, and mod has
-- /kick, /warn and /mute. For anybody else:  add_ace identifier.license:... command.tp allow
-- The menu (menu.lua) ends in these same functions, and each one is asked again whether that player may do it.
local T, notify = Scarlett.text, Scarlett.notify
local acts, gods, flying, frozen, calm = {}, {}, {}, {}, {}  -- calm: the ones that the police does not look for
local before = {}  -- player -> where they were before the last time that they were moved

function May(player, order) return player == 0 or IsPlayerAceAllowed(player, 'command.' .. order) end

-- From the menu: the permission may have gone since it was opened.
function Act(player, order, ...)
    if not May(player, order) then return notify(player, T('You may not use /%s', 'No puedes usar /%s', order), 'bad') end
    return acts[order](player, ...)
end

local function order(name, command, act)
    acts[name] = act
    command.admin = true
    Scarlett.command(name, command, act)
end

local function license(player) return (GetPlayerIdentifierByType(player, 'license'):gsub('^license:', '')) end
-- Whether it was given. If this resource may not, the console of the server says what is missing.
local function console(player, line)
    print(('%s: /%s'):format(player == 0 and 'console' or GetPlayerName(player), line))
    if RunServerCommand(line) then return true end
    notify(player, T('The server has not done it: its console says why', 'El servidor no lo ha hecho: su consola dice por qué'), 'bad')
    return false
end
local function names(player, what) return ('%s: %s'):format(what, GetPlayerName(player)) end

local WHO = { name = T('player', 'jugador'), help = T('A name, how it begins, or a number', 'Un nombre, cómo empieza o un número'), type = 'player' }
local OTHER = { name = WHO.name, help = T('Without a name, yourself', 'Sin nombre, tú'), type = 'player', optional = true }
local WHY = { name = T('reason', 'motivo'), type = 'text', optional = true }

-- ---------------------------------------------------------------- who is here, and moving

order('players', { console = true, help = T('Who is playing, with their numbers', 'Quién está jugando, con sus números') }, function(player)
    local function say(text) if player == 0 then print(text) else TriggerClientEvent('chat:addMessage', player, { args = { 'admin', text } }) end end
    local mine, all = player ~= 0 and Scarlett.where(player), GetPlayers()
    say(('%d/%s'):format(#all, GetConvar('sv_maxclients', '?')))
    for _, id in ipairs(all) do
        local at, line = Scarlett.where(id), ('%s  %s  %d ms'):format(id, GetPlayerName(id), GetPlayerPing(id))
        if mine and at and tonumber(id) ~= player then line = ('%s  %.0f m'):format(line, #(at - mine)) end
        say(line)
    end
end)

local function take(player, who, at)
    local was = Scarlett.where(who)
    if not console(player, ('tp %s %.2f %.2f %.2f'):format(license(who), at.x, at.y, at.z)) then return end
    before[who] = was
end
local function beside(player, who, to)
    local at = Scarlett.where(to)
    if not at then return notify(player, T('It is not known yet where that player is', 'Todavía no se sabe dónde está ese jugador'), 'bad') end
    take(player, who, at + vector3(1.0, 1.0, 0.3))
end

-- A player, or three numbers.
local function somewhere(text)
    local x, y, z = text:match('^(-?%d+%.?%d*)[ ,]+(-?%d+%.?%d*)[ ,]+(-?%d+%.?%d*)$')
    if x then return vector3(tonumber(x) + 0.0, tonumber(y) + 0.0, tonumber(z) + 0.0) end
    return Scarlett.find(text)
end
order('tp', { help = T('Takes you to a player, or to a point of the map', 'Te lleva hasta un jugador, o a un punto del mapa'), args = {
    { name = T('player, or x y z', 'jugador, o x y z'), help = WHO.help, type = 'player', check = somewhere },
} }, function(player, to)
    if type(to) == 'number' then return beside(player, player, to) end
    take(player, player, to)
end)
order('bring', { help = T('Brings a player to you', 'Trae a un jugador hasta ti'), args = { WHO } }, function(player, who) beside(player, who, player) end)

order('tpm', { help = T('Takes you to the mark that you have put on the map', 'Te lleva a la marca que has puesto en el mapa') }, function(player)
    before[player] = Scarlett.where(player)
    VimpAllowTeleport(player, 15000)
    TriggerClientEvent('admin:mark', player)
end)
order('back', { help = T('Takes you, or that player, back to where they were', 'Te devuelve, a ti o a ese jugador, a donde estaba'), args = { OTHER } }, function(player, who)
    who = who or player
    if not before[who] then return notify(player, T('There is nowhere to go back to', 'No hay ningún sitio al que volver'), 'bad') end
    take(player, who, before[who])
end)

order('coords', { help = T('Where you are, to write it somewhere', 'Dónde estás, para apuntarlo') }, function(player)
    local at = Scarlett.where(player)
    if not at then return end
    local text = ('%.2f, %.2f, %.2f  (%.1f)'):format(at.x, at.y, at.z, GetEntityHeading(GetPlayerPed(player)))
    TriggerClientEvent('chat:addMessage', player, { args = { 'admin', text } })
    print(text)
end)

-- ---------------------------------------------------------------- what is done to a player

order('god', { help = T('Nothing hurts you, or that player. Again, and everything is as before', 'Nada te hace daño, a ti o a ese jugador. Otra vez, y todo como antes'), args = { OTHER } }, function(player, who)
    who = who or player
    local on = not gods[who]
    if not console(player, ('god %s %s'):format(license(who), on and 'on' or 'off')) then return end
    gods[who] = on or nil
    TriggerClientEvent('admin:god', who, gods[who] == true)
    local text = gods[who] and T('Nothing can hurt %s', 'Nada puede dañar a %s', GetPlayerName(who)) or T('%s can be hurt again', '%s vuelve a recibir daño', GetPlayerName(who))
    notify(player, text, gods[who] and 'good' or nil)
    if who ~= player then notify(who, text) end
end)
function IsGod(player) return gods[player] == true end

order('heal', { help = T('Heals you, or that player', 'Te cura, a ti o a ese jugador'), args = { OTHER } }, function(player, who)
    who = who or player
    if not console(player, 'heal ' .. license(who)) then return end
    TriggerEvent('scarlett:healed', who)
    notify(player, names(who, 'heal'), 'good')
end)

order('freeze', { help = T('That player cannot move. Again, and they can', 'Ese jugador no puede moverse. Otra vez, y puede'), args = { WHO } }, function(player, who)
    frozen[who] = not frozen[who] or nil
    TriggerClientEvent('admin:freeze', who, frozen[who] == true)
    notify(player, names(who, frozen[who] and 'freeze' or 'unfreeze'))
end)
function IsFrozen(player) return frozen[player] == true end

-- The police of the game. Each game has its own, so it is asked to the one of that player.
order('nopolice', { help = T('The police does not look for you, or for that player. Again, and it does', 'La policía no te busca, a ti o a ese jugador. Otra vez, y sí'), args = { OTHER } }, function(player, who)
    who = who or player
    local on = not calm[who]
    if not console(player, ('nopolice %s %s'):format(license(who), on and 'on' or 'off')) then return end
    calm[who] = on or nil
    local text = on and T('The police does not look for %s', 'La policía no busca a %s', GetPlayerName(who)) or T('The police may look for %s again', 'La policía puede volver a buscar a %s', GetPlayerName(who))
    notify(player, text, on and 'good' or nil)
    if who ~= player then notify(who, text) end
end)
function IsCalm(player) return calm[player] == true end

order('wanted', { help = T('How many stars you have, or that player: from 0 to 6', 'Cuántas estrellas tienes, tú o ese jugador: de 0 a 6'), args = { { name = T('stars', 'estrellas'), type = 'number', min = 0, max = 6 }, OTHER } }, function(player, stars, who)
    who, stars = who or player, math.floor(stars)
    if not console(player, ('wanted %s %d'):format(license(who), stars)) then return end
    if stars > 0 then calm[who] = nil end  -- their game forgets it, too
    notify(player, ('wanted: %s, %d'):format(GetPlayerName(who), stars), 'good')
end)

-- One of the list, or any weapon by its whole name.
local function thingOf(word)
    for _, one in ipairs(Config.things) do if one.value:lower() == word:lower() then return one.value end end
    if #word <= 48 and word:lower():match('^weapon[%w_]+$') then return word:lower() end
    return nil, T('That is none of the things of the list, nor a weapon (weapon_...)', 'Eso no es ninguno de los objetos de la lista, ni un arma (weapon_...)')
end
local function things() return Config.things end
order('give', { help = T('Gives a player a weapon, ammunition or something to heal', 'Da a un jugador un arma, munición o algo para curarse'), args = { WHO, { name = T('thing', 'objeto'), type = 'choice', options = things, check = thingOf }, { name = T('how many', 'cuántos'), type = 'number', min = 1, max = 9999, optional = true } } }, function(player, who, thing, many)
    if not console(player, ('give %s %s %d'):format(license(who), thing, many or (thing == 'ammo' and 120 or 1))) then return end
    notify(player, ('%s: %s'):format(thing, GetPlayerName(who)), 'good')
end)

local GIVE = { { value = 'give', label = T('Give', 'Dar') }, { value = 'bank', label = T('Into the bank', 'En el banco') }, { value = 'take', label = T('Take', 'Quitar') } }
order('money', { help = T('Gives or takes money', 'Da o quita dinero'), args = { WHO, { name = 'give, bank, take', type = 'choice', options = GIVE }, { name = T('amount', 'cantidad'), type = 'number', min = 1, max = 100000000 } } }, function(player, who, what, amount)
    amount = math.floor(amount)
    local why, done = ('admin: %s'):format(GetPlayerName(player)), nil
    if what == 'take' then done = Scarlett.money.take(who, amount, why) else done = Scarlett.money.give(who, amount, why, what == 'bank' and 'bank' or nil) end
    if not done then return notify(player, T('%s does not have that much', '%s no tiene tanto', GetPlayerName(who)), 'bad') end
    print(('%s: /money %s %s %d'):format(GetPlayerName(player), GetPlayerName(who), what, amount))
    notify(player, T('%s %s: %s', '%s %s: %s', what == 'take' and '-' or '+', Scarlett.cash(amount), GetPlayerName(who)), 'good')
end)

order('announce', { console = true, help = T('Says something to everybody', 'Dice algo a todos'), args = { { name = T('text', 'texto'), type = 'text' } } }, function(player, text)
    console(player, 'announce ' .. text:gsub('%c', ' '))
end)

for name, help in pairs({
    kick = T('Takes a player out of the server', 'Echa a un jugador del servidor'), ban = T('Takes a player out, and they cannot come back. With 30m, 2h or 7d before the reason, only for that time', 'Echa a un jugador, y no puede volver. Con 30m, 2h o 7d antes del motivo, solo durante ese tiempo'),
    warn = T('Gives a player a warning', 'Da un aviso a un jugador'), mute = T('Nobody reads what that player writes', 'Nadie lee lo que escribe ese jugador'),
    unmute = T('That player can write again', 'Ese jugador puede volver a escribir'),
}) do
    local quiet = name == 'mute' or name == 'unmute'
    order(name, { console = true, help = help, args = quiet and { WHO } or { WHO, WHY } }, function(player, who, reason)
        reason = (reason or ''):gsub('%c', ' ')
        local text = names(who, name)
        print(('%s: /%s %s %s'):format(player == 0 and 'console' or GetPlayerName(player), name, GetPlayerName(who), reason))
        if quiet then SetPlayerChatMuted(who, name == 'mute') end
        if not RunServerCommand(('%s %s %s'):format(name, license(who), reason)) then return notify(player, T('The server has not done it: its console says why', 'El servidor no lo ha hecho: su consola dice por qué'), 'bad') end
        notify(player, text)
    end)
end

-- ---------------------------------------------------------------- vehicles

local function carOf(player) local car = GetVehiclePedIsIn(GetPlayerPed(player), false) return car ~= 0 and car or nil end

order('car', { help = T('Gives you a vehicle', 'Te da un vehículo'), args = { { name = T('model', 'modelo'), type = 'word', help = T('For example sultan', 'Por ejemplo sultan') } } }, function(player, model)
    if not model:match('^[%w_%-]+$') or #model > 48 then return notify(player, T('That is not the name of a model', 'Eso no es el nombre de un modelo'), 'bad') end
    if not console(player, ('car %s %s'):format(license(player), model)) then return end
    notify(player, ('car: %s'):format(model))
end)

order('fix', { help = T('Repairs the vehicle where you are, or the one of that player', 'Repara el vehículo donde vas, o el de ese jugador'), args = { OTHER } }, function(player, who)
    who = who or player
    if not carOf(who) then return notify(player, T('There is no vehicle', 'No hay ningún vehículo'), 'bad') end
    if not console(player, 'fix ' .. license(who)) then return end
    notify(player, names(who, 'fix'), 'good')
end)

order('dv', { help = T('Removes the vehicle where you are, or the nearest one', 'Quita el vehículo donde vas, o el más cercano') }, function(player)
    local car, at = carOf(player), Scarlett.where(player)
    if not car and at then
        local best = 8.0
        for _, one in ipairs(GetAllVehicles()) do
            local far = #(GetEntityCoords(one) - at)
            if far < best then car, best = one, far end
        end
    end
    if not car then return notify(player, T('There is no vehicle', 'No hay ningún vehículo'), 'bad') end
    DeleteEntity(car)
    notify(player, T('Vehicle removed', 'Vehículo quitado'))
end)

-- The ones where nobody is. The ones that somebody owns are in their garage all the same.
order('clearcars', { help = T('Removes the empty vehicles that are near', 'Quita los vehículos vacíos que haya cerca'), args = { { name = T('metres', 'metros'), type = 'number', min = 5, max = 500, optional = true } } }, function(player, metres)
    local at, used, many = Scarlett.where(player), {}, 0
    if not at then return notify(player, T('It is not known yet where you are', 'Todavía no se sabe dónde estás'), 'bad') end
    for _, id in ipairs(GetPlayers()) do local car = carOf(tonumber(id)) if car then used[car] = true end end
    for _, car in ipairs(GetAllVehicles()) do
        if not used[car] and #(GetEntityCoords(car) - at) <= (metres or 50) then
            DeleteEntity(car)
            many = many + 1
        end
    end
    notify(player, T('%d vehicles removed', '%d vehículos quitados', many), many > 0 and 'good' or nil)
end)

-- ---------------------------------------------------------------- the world

local function weathers() return Config.weather end
order('weather', { help = T('The weather for everybody', 'El tiempo que hace, para todos'), args = { { name = T('weather', 'tiempo'), type = 'choice', options = weathers } } }, function(player, weather)
    if not console(player, 'weather ' .. weather) then return end
    notify(player, ('weather: %s'):format(weather))
end)
order('time', { help = T('What time it is, for everybody', 'Qué hora es, para todos'), args = { { name = T('hour', 'hora'), type = 'number', min = 0, max = 23 }, { name = T('minute', 'minuto'), type = 'number', min = 0, max = 59, optional = true } } }, function(player, hour, minute)
    if not console(player, ('time %d %d'):format(math.floor(hour), math.floor(minute or 0))) then return end
    notify(player, ('time: %02d:%02d'):format(math.floor(hour), math.floor(minute or 0)))
end)

-- ---------------------------------------------------------------- flying: their game moves them, and only while the server says so

local function fly(player, on)
    flying[player] = on and {} or nil
    TriggerClientEvent('admin:fly', player, on)
    if not on then return VimpAllowTeleport(player, 8000) end
    local mine = flying[player]
    CreateThread(function()
        while flying[player] == mine do
            if not May(player, 'fly') then return fly(player, false) end
            VimpAllowTeleport(player, 15000)  -- what the anti-cheat would call an impossible jump
            Wait(5000)
        end
    end)
end
order('fly', { help = T('You fly where you look, through everything. Again, and you come down', 'Vuelas hacia donde miras y lo atraviesas todo. Otra vez, y bajas') }, function(player) fly(player, not flying[player]) end)
function IsFlying(player) return flying[player] ~= nil end

-- ---------------------------------------------------------------- watching: they go with that player, and nobody sees them nor hears them near

local watching = {}  -- player -> { who, from, bucket }

local function unwatch(player)
    local was = watching[player]
    if not was then return end
    watching[player] = nil
    VimpSpectate(player, nil)
    SetPlayerRoutingBucket(player, was.bucket)
    VimpAllowTeleport(player, 15000)
    TriggerClientEvent('admin:spectate', player, false, was.from)
    SetTimeout(1500, function() if not watching[player] then ScarlettHidePlayer(player, false) end end)  -- when they are back where they were
end

local function watch(player, who)
    local was = watching[player]
    if flying[player] then fly(player, false) end
    local mine = { who = who, from = was and was.from or Scarlett.where(player), bucket = was and was.bucket or GetPlayerRoutingBucket(player) }
    watching[player] = mine
    ScarlettHidePlayer(player, true)
    VimpSpectate(player, who)
    notify(player, T('You are watching %s. They do not know. /spectate to come back', 'Estás mirando a %s. No lo sabe. /spectate para volver', GetPlayerName(who)))
    CreateThread(function()
        while watching[player] == mine do
            if not GetPlayerName(who) then notify(player, T('That player has left', 'Ese jugador se ha ido')) return unwatch(player) end
            if not May(player, 'spectate') then return unwatch(player) end
            local bucket = GetPlayerRoutingBucket(who)
            if GetPlayerRoutingBucket(player) ~= bucket then SetPlayerRoutingBucket(player, bucket) end
            VimpAllowTeleport(player, 15000)
            TriggerClientEvent('admin:spectate', player, who, Scarlett.where(who))
            Wait(1000)
        end
    end)
end

order('spectate', { help = T('You go with a player, and nobody sees you. Without a name, you come back', 'Vas con un jugador y nadie te ve. Sin nombre, vuelves'), args = { { name = WHO.name, help = WHO.help, type = 'player', optional = true } } }, function(player, who)
    if not who or who == player then
        if not watching[player] then return notify(player, T('Write who you want to watch: /spectate name', 'Escribe a quién quieres mirar: /spectate nombre'), 'bad') end
        return unwatch(player)
    end
    if not watching[player] and GetVehiclePedIsIn(GetPlayerPed(player), false) ~= 0 then return notify(player, T('Get out of the vehicle first', 'Baja antes del vehículo'), 'bad') end
    if not Scarlett.where(who) then return notify(player, T('It is not known yet where that player is', 'Todavía no se sabe dónde está ese jugador'), 'bad') end
    watch(player, who)
end)
function Watched(player) return watching[player] ~= nil and watching[player].who end

AddEventHandler('playerDropped', function()
    local player = tonumber(source)
    gods[player], flying[player], frozen[player], calm[player], before[player], watching[player] = nil, nil, nil, nil, nil, nil
end)
AddEventHandler('onResourceStop', function(name)
    if name ~= GetCurrentResourceName() then return end
    for player in pairs(gods) do RunServerCommand(('god %s off'):format(license(player))) end
    for player, was in pairs(watching) do SetPlayerRoutingBucket(player, was.bucket) VimpSpectate(player, nil) end
    for player in pairs(calm) do RunServerCommand(('nopolice %s off'):format(license(player))) end
end)
