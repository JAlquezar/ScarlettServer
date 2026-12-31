-- Scarlett City (Apache-2.0). What only the game of the player can do: a part of their life, and their clothes.
RegisterNetEvent('scarlett-city:health', function(part)
    local me = PlayerPedId()
    local now, most = GetEntityHealth(me), GetEntityMaxHealth(me)
    if now <= 0 or now >= most then return end
    SetEntityHealth(me, math.floor(math.min(most, now + most * part)))
end)

-- The game takes a moment for each piece, and says "busy" until it is ready.
RegisterNetEvent('scarlett-city:wear', function(piece)
    local fine, why
    for _ = 1, 6 do
        fine, why = SetPlayerOutfitPiece(piece, 0)
        if fine or why ~= 'busy' then break end
        Wait(400)
    end
    TriggerServerEvent('scarlett-city:worn', piece, fine == true)
end)
