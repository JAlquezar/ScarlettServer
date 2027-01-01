-- Scarlett Safe Zones (Apache-2.0). The hands of this player. That nobody is hurt does not depend on this: the server decides it.
local HANDS = { 24, 69, 70, 92, 114, 140, 141, 142, 257, 263, 264, 331 }  -- to shoot and to hit, on foot and from a vehicle
local inside = false

Scarlett.zones('safezone')
RegisterNetEvent('scarlett-safezones:inside', function(now) inside = now end)
TriggerServerEvent('scarlett-safezones:here')

CreateThread(function()
    while true do
        if inside and Config.hands_down then
            for _, control in ipairs(HANDS) do DisableControlAction(0, control, true) end
            Wait(0)
        else
            Wait(300)
        end
    end
end)
