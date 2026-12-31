-- One number for everybody. The page only asks to add one: this file says who can, and how much there is.
local total, last = GetResourceKvpInt('total'), GetResourceKvpString('last')
local lately = {}

RegisterNetEvent('my-resource:look', function() TriggerClientEvent('my-resource:total', source, total, last) end)

RegisterNetEvent('my-resource:add', function()
    local player, now = source, GetGameTimer()
    if now - (lately[player] or -Config.pause) < Config.pause then return end
    lately[player] = now
    total, last = total + 1, GetPlayerName(player)
    SetResourceKvpInt('total', total)
    SetResourceKvp('last', last)
    TriggerClientEvent('my-resource:total', -1, total, last)  -- -1 is everybody
end)

AddEventHandler('playerDropped', function() lately[source] = nil end)
