-- /resource test my-resource runs this in the server: without the game, and with players that do not exist. The players do not receive this file
test('it greets whoever asks', function(player)
    player:emits('my-resource:hello')
    local name, many = player:hears('my-resource:hello')
    equal(name, player.name)
    equal(many, 1)
end)
