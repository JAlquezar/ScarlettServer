-- Scarlett Heists (Apache-2.0). How much of the till is out. Everything else is of the server.
RegisterNetEvent('scarlett-heists:bar', function(full)
    Scarlett.bar('robbery', full and { label = Scarlett.text('The till', 'La caja'), full = full } or nil)
end)
