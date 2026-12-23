-- A long text, so that it travels in many parts and some of them get lost.
local text = string.rep('scarlett ', 4000)

RegisterNetEvent('probe:answer', function(me, back, list)
    print('PROBE answer', me == GetPlayerServerId(PlayerId()), back == text, list[2].deep[1] == vector3(1.0, 2.0, 3.0))
end)

CreateThread(function()
    TriggerServerEvent('probe:hello', text, { 'one', { deep = { vector3(1.0, 2.0, 3.0) } } })
    while true do
        local car = GlobalState.car and NetworkDoesNetworkIdExist(GlobalState.car) and NetworkGetEntityFromNetworkId(GlobalState.car) or 0
        if car ~= 0 and DoesEntityExist(car) then
            print('PROBE car', Entity(car).state.owner, #(GetEntityCoords(car) - vector3(-30.0, 30.0, 0.0)) < 8.0)
            return
        end
        Wait(200)
    end
end)
