-- Scarlett Safe Zones (Apache-2.0). The server is who refuses the hits: from inside nobody hurts another player, and nobody inside is hurt.
-- Whoever has just hurt somebody is not protected until a minute goes by, so it is not a way out of a fight.
local T, notify = Scarlett.text, Scarlett.notify

local zones = Scarlett.zones('safezone', {
    help = T('The places where nobody is hurt', 'Los sitios donde nadie se hace daño'), reach = Config.metres,
    look = function(zone) return T('Safe zone: %s', 'Zona segura: %s', zone.name), Config.colour end,
    enter = function(player)
        ScarlettSetPlayerSafe(player, true)
        TriggerClientEvent('scarlett-safezones:inside', player, true)
        notify(player, T('Safe zone: here nobody is hurt', 'Zona segura: aquí nadie se hace daño'), 'good')
    end,
    leave = function(player)
        ScarlettSetPlayerSafe(player, false)
        if not GetPlayerName(player) then return end
        TriggerClientEvent('scarlett-safezones:inside', player, false)
        notify(player, T('You leave the safe zone', 'Sales de la zona segura'))
    end,
})
RegisterNetEvent('scarlett-safezones:here', function() if zones.of(source) then TriggerClientEvent('scarlett-safezones:inside', source, true) end end)

exports('IsInSafeZone', function(player) local zone = zones.of(player) return zone and zone.name or false end)
