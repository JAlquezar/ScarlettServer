-- Scarlett (Apache-2.0). /admin, or its key: the same orders, chosen in a menu. Each one is only there for who may use it.
local T = Scarlett.text
local STARS = { { value = 0, label = '0' }, { value = 1, label = '1' }, { value = 2, label = '2' }, { value = 3, label = '3' }, { value = 4, label = '4' }, { value = 5, label = '5' }, { value = 6, label = '6' } }

-- As /ban takes them, and as they are read.
local TIMES = { { '30m', T('30 minutes', '30 minutos') }, { '2h', T('2 hours', '2 horas') }, { '1d', T('1 day', '1 día') }, { '7d', T('7 days', '7 días') }, { '30d', T('30 days', '30 días') } }

local function away(player, who)
    return function()
        if not GetPlayerName(who) then return nil end
        local options = {}
        for i, time in ipairs(TIMES) do
            options[i] = { label = time[2], danger = true, ask = { type = 'text', note = T('What for', 'Por qué') }, action = function(_, why)
                if GetPlayerName(who) then Act(player, 'ban', who, time[1] .. ' ' .. why) end
            end }
        end
        return { title = T('Take out for a time', 'Echar por un tiempo'), note = Scarlett.name(who), options = options }
    end
end

local function one(player, who)
    local function can(order, label, more)
        if not May(player, order) then return false end
        more.label = label
        return more
    end
    local function does(order, ...) local given = table.pack(...) return function() if GetPlayerName(who) then Act(player, order, table.unpack(given, 1, given.n)) end end end
    local function asks(order, ...)
        local given = table.pack(...)
        return function(_, value) if GetPlayerName(who) then given[given.n + 1] = value Act(player, order, table.unpack(given, 1, given.n + 1)) end end
    end
    return function()
        if not GetPlayerName(who) then return nil end
        local at, mine, self = Scarlett.where(who), Scarlett.where(player), who == player
        local cash, bank = Scarlett.money.get(who)
        return { title = Scarlett.name(who), note = T('Number %s, %s ms. In hand %s, in the bank %s%s', 'Número %s, %s ms. Encima %s, en el banco %s%s', who, GetPlayerPing(who), Scarlett.cash(cash or 0), Scarlett.cash(bank or 0),
            not self and at and mine and T('. At %d m', '. A %d m', math.floor(#(at - mine))) or ''), options = {
            not self and can('tp', T('Go there', 'Ir hasta allí'), { action = does('tp', who) }),
            not self and can('bring', T('Bring here', 'Traer aquí'), { action = does('bring', who) }),
            not self and can('spectate', T('Watch without being seen', 'Mirar sin que te vea'), { value = Watched(player) == who and T('Yes', 'Sí') or 'No', action = function() if GetPlayerName(who) then Act(player, 'spectate', Watched(player) ~= who and who or nil) end return false end }),
            can('heal', T('Heal', 'Curar'), { action = does('heal', who) }),
            can('god', T('Nothing hurts them', 'Nada le hace daño'), { value = IsGod(who) and T('Yes', 'Sí') or 'No', action = does('god', who) }),
            can('nopolice', T('The police does not look for them', 'La policía no le busca'), { value = IsCalm(who) and T('Yes', 'Sí') or 'No', action = does('nopolice', who) }),
            can('wanted', T('Stars', 'Estrellas'), { choices = STARS, action = function(_, stars) if GetPlayerName(who) then Act(player, 'wanted', stars, who) end end }),
            can('fix', T('Repair the vehicle', 'Reparar el vehículo'), { action = does('fix', who) }),
            not self and can('freeze', T('Cannot move', 'No puede moverse'), { value = IsFrozen(who) and T('Yes', 'Sí') or 'No', action = does('freeze', who) }),
            can('give', T('Give', 'Dar'), { choices = Config.things, action = asks('give', who) }),
            can('money', T('Give money', 'Dar dinero'), { ask = { type = 'number', max = 100000000 }, action = asks('money', who, 'give') }),
            can('money', T('Take money', 'Quitar dinero'), { ask = { type = 'number', max = 100000000 }, action = asks('money', who, 'take') }),
            not self and can('mute', IsPlayerChatMuted(who) and T('Let them write', 'Dejar que escriba') or T('Mute', 'Silenciar'), { action = does(IsPlayerChatMuted(who) and 'unmute' or 'mute', who) }),
            not self and can('warn', T('Warn', 'Avisar'), { ask = { type = 'text', note = T('What for', 'Por qué') }, action = asks('warn', who) }),
            not self and can('kick', T('Take out of the server', 'Echar del servidor'), { danger = true, ask = { type = 'text', note = T('What for', 'Por qué') }, action = asks('kick', who) }),
            not self and can('ban', T('Take out for a time', 'Echar por un tiempo'), { danger = true, menu = away(player, who) }),
            not self and can('ban', T('Take out for good', 'Echar para siempre'), { danger = true, ask = { type = 'text', note = T('What for', 'Por qué') }, action = function(_, why) if GetPlayerName(who) then Act(player, 'ban', who, 'perm ' .. why) end end }),
        } }
    end
end

local function everybody(player)
    return function()
        local options, mine = {}, Scarlett.where(player)
        for _, id in ipairs(GetPlayers()) do
            local who, at = tonumber(id), Scarlett.where(id)
            options[#options + 1] = { label = Scarlett.name(who), value = who == player and T('you', 'tú') or at and mine and ('%d m'):format(math.floor(#(at - mine))) or '', menu = one(player, who) }
        end
        return { title = T('Players', 'Jugadores'), options = options }
    end
end

local function cars(player)
    return function()
        local options = {
            May(player, 'fix') and { label = T('Repair the one where I am', 'Reparar en el que voy'), action = function() Act(player, 'fix') end },
            May(player, 'dv') and { label = T('Remove the nearest one', 'Quitar el más cercano'), action = function() Act(player, 'dv') end },
            May(player, 'clearcars') and { label = T('Remove the empty ones near me', 'Quitar los vacíos de alrededor'), choices = { { value = 25, label = '25 m' }, { value = 50, label = '50 m' }, { value = 100, label = '100 m' }, { value = 500, label = '500 m' } }, chosen = 50, action = function(_, metres) Act(player, 'clearcars', metres) end },
        }
        if May(player, 'car') then
            options[#options + 1] = { label = T('Write the model', 'Escribir el modelo'), ask = { type = 'text', length = 48 }, action = function(_, model) Act(player, 'car', model) return false end }
            for _, model in ipairs(Config.cars) do options[#options + 1] = { label = model, action = function() Act(player, 'car', model) return false end } end
        end
        return { title = T('Vehicles', 'Vehículos'), options = options }
    end
end

local function world(player)
    return function()
        local hours = {}
        for h = 0, 23 do hours[h + 1] = { value = h, label = ('%02d:00'):format(h) } end
        return { title = T('The world', 'El mundo'), options = {
            May(player, 'weather') and { label = T('Weather', 'Tiempo'), choices = Config.weather, action = function(_, weather) Act(player, 'weather', weather) end },
            May(player, 'time') and { label = T('Time', 'Hora'), choices = hours, chosen = 12, action = function(_, hour) Act(player, 'time', hour) end },
            May(player, 'announce') and { label = T('Say something to everybody', 'Decir algo a todos'), ask = { type = 'text', length = 150 }, action = function(_, text) Act(player, 'announce', text) end },
        } }
    end
end

local function open(player)
    Scarlett.menu(player, function()
        return { title = T('Administration', 'Administración'), options = {
            { label = T('Players', 'Jugadores'), value = #GetPlayers(), menu = everybody(player) },
            { label = T('Myself', 'Yo'), menu = one(player, player) },
            Watched(player) and { label = T('Stop watching', 'Dejar de mirar'), action = function() Act(player, 'spectate') return false end },
            May(player, 'tpm') and { label = T('Go to the mark on the map', 'Ir a la marca del mapa'), action = function() Act(player, 'tpm') return false end },
            May(player, 'back') and { label = T('Go back to where I was', 'Volver a donde estaba'), action = function() Act(player, 'back') return false end },
            May(player, 'fly') and { label = T('Fly', 'Volar'), value = IsFlying(player) and T('Yes', 'Sí') or 'No', note = T('W A S D where you look, Space and Ctrl for up and down, Shift faster. /fly to come down', 'W A S D hacia donde miras, Espacio y Ctrl para subir y bajar, Mayús más rápido. /fly para bajar'), action = function() Act(player, 'fly') return false end },
            { label = T('Vehicles', 'Vehículos'), menu = cars(player) },
            { label = T('The world', 'El mundo'), menu = world(player) },
            May(player, 'place') and { label = T('Shops and other places', 'Tiendas y otros sitios'), action = function() exports.scarlett:PlacesMenu(player) return false end },
        } }
    end)
end

Scarlett.command('admin', { admin = true, help = T('Everything to run the server, in a menu. Its key is %s', 'Todo para llevar el servidor, en un menú. Su tecla es %s', Config.key) }, open)

-- The key. Whoever presses it without permission sees nothing.
RegisterNetEvent('admin:open', function()
    local player = tonumber(source)
    if May(player, 'admin') then open(player) end
end)
