-- The side of the server. It runs once, and the players cannot read this file: what matters is decided here.
RegisterNetEvent('my-resource:hello', function()
    local player = source  -- who sent it, said by the server. Never take it from what comes inside the message
    TriggerClientEvent('my-resource:hello', player, GetPlayerName(player), #GetPlayers())
end)
