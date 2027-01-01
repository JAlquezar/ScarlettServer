-- The server keeps the state of each player and answers in the chat. Take this resource out and the rule stays, without orders.
for _, name in ipairs({ 'passive', 'pvp', 'team' }) do
    RegisterCommand(name, function(player, args)
        if player ~= 0 then PlayerPvpCommand(player, name .. ' ' .. table.concat(args, ' ')) end
    end, false)
end

local SWITCH = { { name = 'on / off', type = 'choice', optional = true, options = { 'on', 'off', { value = 'status', help = { en = 'how it is now', es = 'cómo está ahora', pt = 'como está agora' } } } } }
local function explain()
    TriggerEvent('chat:describe', 'passive', { en = 'Nobody hurts you, and you hurt nobody', es = 'Nadie te hace daño, ni tú a nadie', pt = 'Ninguém machuca você, nem você a ninguém' }, SWITCH)
    TriggerEvent('chat:describe', 'pvp', { en = 'The players can hurt you, and you them', es = 'Los jugadores pueden hacerte daño, y tú a ellos', pt = 'Os jogadores podem machucar você, e você a eles' }, SWITCH)
    TriggerEvent('chat:describe', 'team', { en = 'Your team: the ones of a team do not hurt each other', es = 'Tu equipo: los de un equipo no se hacen daño', pt = 'O seu time: os de um mesmo time não se machucam' }, { { name = { en = 'number', es = 'número', pt = 'número' }, help = { en = '0 is without a team', es = '0 es sin equipo', pt = '0 é sem time' }, type = 'number', min = 0, max = 8 } })
end
AddEventHandler('chat:ready', explain)  -- the chat may start after this one
explain()
