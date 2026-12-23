-- Development tool: what the native test programs expect from a server with client scripts.
local car = CreateVehicle(0xE35F4C932B2E9C3F, -30.0, 30.0, 0.0, 90.0, true, true)
Entity(car).state.owner = 'probe'
GlobalState.car = NetworkGetNetworkIdFromEntity(car)

RegisterNetEvent('probe:hello', function(text, list)
    TriggerClientEvent('probe:answer', source, source, text, list)
end)
