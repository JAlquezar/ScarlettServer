-- Another resource for the examples to talk with.
exports('double', function(n) return n * 2 end)
AddEventHandler('examples:refuse', function() CancelEvent() end)
RegisterCommand('examples', function(source) TriggerClientEvent('examples:here', source) end, false)
