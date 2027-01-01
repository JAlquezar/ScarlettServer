-- Scarlett Territories (Apache-2.0). How much is left to take the one where this player is.
Scarlett.zones('territory')
RegisterNetEvent('scarlett-territories:progress', function(share, label)
    Scarlett.bar('territory', share and { label = Scarlett.read(label), full = share } or nil)
end)
AddEventHandler('onClientResourceStop', function(name) if name == GetCurrentResourceName() then Scarlett.bar('territory', nil) end end)
