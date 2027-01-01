-- Voice (Apache-2.0). /radio: the channel of each player. Who is not in a channel does not receive what is said there.
-- From 900 on they are for the resources: the police and the ambulances of scarlett-roleplay, with SetPlayerRadio(player, channel[, { others that they hear }]).
local LAST = 899

local function state(player)
    local channel = GetPlayerRadio(player)
    TriggerClientEvent('voice:radio', player, channel == 0 and 'off' or channel > LAST and 'work' or 'in', channel)
end

RegisterCommand('radio', function(player, args)
    if player == 0 then return end
    local what = args[1]
    if not what then return state(player) end
    local channel = what == 'off' and 0 or math.tointeger(tonumber(what))
    if not channel or channel < 0 or channel > LAST then return TriggerClientEvent('voice:radio', player, 'how', LAST) end
    SetPlayerRadio(player, channel)
    state(player)
end, false)

-- ---------------------------------------------------------------- how loud each one is: who it is, is known here

local function find(me, text)
    local found, several
    text = text:lower()
    for _, player in ipairs(GetPlayers()) do
        local name = GetPlayerName(player) or ''
        if tonumber(player) ~= me then
            if player == text or name:lower() == text then return tonumber(player), name end
            if name:lower():find(text, 1, true) then
                several = found ~= nil
                found = found or { tonumber(player), name }
            end
        end
    end
    if several then return nil, 'several' end
    if found then return found[1], found[2] end
    return nil, 'nobody'
end

RegisterCommand('volume', function(player, args)
    if player == 0 then return end
    local loud = #args > 1 and tonumber(args[#args]) or nil
    local who = table.concat(args, ' ', 1, loud and #args - 1 or #args)
    if who == '' then return TriggerClientEvent('voice:volume', player, 'how') end
    local id, name = find(player, who)
    if not id then return TriggerClientEvent('voice:volume', player, name, who) end
    TriggerClientEvent('voice:volume', player, 'set', name, id, loud)
end, false)

local function explain()
    TriggerEvent('chat:describe', 'radio', { en = 'Your channel of the radio', es = 'Tu canal de la radio', pt = 'O seu canal do rádio' }, { { name = { en = 'channel', es = 'canal', pt = 'canal' }, help = { en = 'from 1 to 899, or off', es = 'del 1 al 899, u off', pt = 'de 1 a 899, ou off' }, type = 'text', optional = true } })
    TriggerEvent('chat:describe', 'volume', { en = 'How loud you hear a player', es = 'Cómo de alto oyes a un jugador', pt = 'Com que volume você ouve um jogador' }, {
        { name = { en = 'player', es = 'jugador', pt = 'jogador' }, type = 'player' }, { name = { en = 'volume', es = 'volumen', pt = 'volume' }, help = { en = '100 is the usual', es = '100 es lo normal', pt = '100 é o normal' }, type = 'number', min = 0, max = 200, optional = true },
    })
    TriggerEvent('chat:describe', 'voicerange', { en = 'Whisper, speak or shout', es = 'Susurrar, hablar o gritar', pt = 'Sussurrar, falar ou gritar' }, {})
end
AddEventHandler('chat:ready', explain)  -- the chat may start after this one
explain()
