-- The orders of the console, written in the chat by who has permission: the roles admin and owner have them all, and mod has
-- /kick, /warn and /mute. For anybody else:  add_ace identifier.license:... command.tp allow
local spanish = GetConvar('scarlett_language', 'en') == 'es'
local function tr(english, translated) return spanish and translated or english end

local function say(player, text)
    if player == 0 then print(text) else TriggerClientEvent('chat:addMessage', player, { args = { 'admin', text } }) end
end

-- By number, by name or by how the name begins, when only one does.
local function find(text)
    if not text then return nil, tr('Say who: a number or a name', 'Di quién: un número o un nombre') end
    local number = math.tointeger(tonumber(text))
    if number and GetPlayerName(number) then return number end
    local wanted, same, start = text:lower(), {}, {}
    for _, player in ipairs(GetPlayers()) do
        local name = GetPlayerName(player):lower()
        if name == wanted then same[#same + 1] = tonumber(player) end
        if name:sub(1, #wanted) == wanted then start[#start + 1] = tonumber(player) end
    end
    local found = #same > 0 and same or start
    if #found == 1 then return found[1] end
    return nil, #found == 0 and tr('There is no player ', 'No hay ningún jugador ') .. text or tr('There are several: use the number of /players', 'Hay varios: usa el número de /players')
end

local function license(player) return (GetPlayerIdentifierByType(player, 'license'):gsub('^license:', '')) end
local function where(player)
    local at = GetEntityCoords(GetPlayerPed(player))
    if at.x == 0 and at.y == 0 then return nil end
    return at
end

RegisterCommand('players', function(player)
    local mine = player ~= 0 and where(player)
    local all = GetPlayers()
    say(player, ('%d/%s'):format(#all, GetConvar('sv_maxclients', '?')))
    for _, id in ipairs(all) do
        local at, line = where(id), ('%s  %s  %d ms'):format(id, GetPlayerName(id), GetPlayerPing(id))
        if mine and at and tonumber(id) ~= player then line = ('%s  %.0f m'):format(line, #(at - mine)) end
        say(player, line)
    end
end, true)

local function move(player, who, to)
    local at = where(to)
    if not at then say(player, tr('It is not known yet where that player is', 'Todavía no se sabe dónde está ese jugador')) return end
    RunServerCommand(('tp %s %.2f %.2f %.2f'):format(license(who), at.x + 1.0, at.y + 1.0, at.z + 0.3))
end

local function between(name, act)
    RegisterCommand(name, function(player, args)
        if player == 0 then print(tr('Only from inside the game', 'Solo desde dentro del juego')) return end
        local other, why = find(args[1] and table.concat(args, ' '))
        if not other then say(player, why) return end
        act(player, other)
    end, true)
end
between('tp', function(player, other) move(player, player, other) end)
between('bring', function(player, other) move(player, other, player) end)

RegisterCommand('announce', function(player, args)
    if #args == 0 then say(player, '/announce ...') return end
    RunServerCommand('announce ' .. table.concat(args, ' '))
end, true)

for _, name in ipairs({ 'kick', 'ban', 'warn', 'mute', 'unmute' }) do
    RegisterCommand(name, function(player, args)
        local other, why = find(args[1])
        if not other then say(player, why) return end
        local reason = table.concat(args, ' ', 2)
        print(('%s: /%s %s %s'):format(player == 0 and 'console' or GetPlayerName(player), name, GetPlayerName(other), reason))
        if name == 'mute' or name == 'unmute' then SetPlayerChatMuted(other, name == 'mute') end
        RunServerCommand(('%s %s %s'):format(name, license(other), reason))
        say(player, ('%s: %s'):format(name, GetPlayerName(other)))
    end, true)
end

-- What the chat shows while they are written. Each player only sees the ones that they may use.
local WHO = { name = { en = 'player', es = 'jugador' }, help = { en = 'A name, how it begins, or a number', es = 'Un nombre, cómo empieza o un número' }, type = 'player' }
local WHY = { name = { en = 'reason', es = 'motivo' }, optional = true }
local function explain()
    for _, order in ipairs({
        { 'players', { en = 'Who is playing, with their numbers', es = 'Quién está jugando, con sus números' } },
        { 'tp', { en = 'Takes you to a player', es = 'Te lleva hasta un jugador' }, { WHO } },
        { 'bring', { en = 'Brings a player to you', es = 'Trae a un jugador hasta ti' }, { WHO } },
        { 'announce', { en = 'Says something to everybody', es = 'Dice algo a todos' }, { { name = { en = 'text', es = 'texto' } } } },
        { 'kick', { en = 'Takes a player out of the server', es = 'Echa a un jugador del servidor' }, { WHO, WHY } },
        { 'ban', { en = 'Takes a player out, and they cannot come back', es = 'Echa a un jugador, y no puede volver' }, { WHO, WHY } },
        { 'warn', { en = 'Gives a player a warning', es = 'Da un aviso a un jugador' }, { WHO, WHY } },
        { 'mute', { en = 'Nobody reads what that player writes', es = 'Nadie lee lo que escribe ese jugador' }, { WHO } },
        { 'unmute', { en = 'That player can write again', es = 'Ese jugador puede volver a escribir' }, { WHO } },
    }) do TriggerEvent('chat:describe', table.unpack(order)) end
end
AddEventHandler('chat:ready', explain)  -- the chat may start after this one
explain()
