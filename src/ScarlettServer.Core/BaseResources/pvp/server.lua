-- The server keeps the state of each player and answers in the chat. Take this resource out and the rule stays, without orders.
for _, name in ipairs({ 'passive', 'pvp', 'team' }) do
    RegisterCommand(name, function(player, args)
        if player ~= 0 then PlayerPvpCommand(player, name .. ' ' .. table.concat(args, ' ')) end
    end, false)
end
