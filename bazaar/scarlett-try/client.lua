local now  -- who asked for the line that runs, for what it prints later
local place = Place({ me = PlayerPedId, car = function() return GetVehiclePedIsIn(PlayerPedId(), false) end, at = function() return GetEntityCoords(PlayerPedId()) end })
rawset(place, 'print', function(...) TriggerServerEvent('scarlett-try:said', now, 'print', Written(...)) end)

-- Only the server sends this one, and it has looked at who asks.
RegisterNetEvent('scarlett-try:run', function(ask, code)
    now = ask
    Try(code, place, function(fine, text) TriggerServerEvent('scarlett-try:said', ask, fine and 'fine' or 'wrong', text) end)
end)
