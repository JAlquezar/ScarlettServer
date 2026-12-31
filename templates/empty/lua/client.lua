-- The side of the player. It runs in the game of each one, and anybody can change it: it asks, it does not decide.
RegisterCommand('my-resource', function() TriggerServerEvent('my-resource:hello') end, false)

RegisterNetEvent('my-resource:hello', function(name, many)
    TriggerEvent('chat:addMessage', { args = { 'my-resource', Config.hello:format(name, many) } })
end)
