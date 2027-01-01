-- Scarlett (Apache-2.0). The server is who knows who killed whom: no game is asked.
AddEventHandler('scarlett:playerKilled', function(victim, killer)
    if killer and killer ~= victim then TriggerClientEvent('killcam:show', victim, killer) end
end)
