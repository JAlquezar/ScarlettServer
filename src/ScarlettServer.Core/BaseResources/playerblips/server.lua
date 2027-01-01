-- With playerblips_global, where everybody is, twice in five seconds. Without it, nothing leaves the server.
CreateThread(function()
    local told = false
    while true do
        Wait(2500)
        local on = GetConvar('playerblips_global', 'false') == 'true'
        if on or told then
            local places = {}
            if on then
                for _, player in ipairs(GetPlayers()) do
                    local at = GetEntityCoords(GetPlayerPed(player))
                    if not ScarlettIsPlayerHidden(player) then places[#places + 1] = { tonumber(player), at.x, at.y, at.z, GetPlayerRoutingBucket(player) } end
                end
            end
            TriggerClientEvent('scarlett:playerblips', -1, places)
            told = on
        end
    end
end)
