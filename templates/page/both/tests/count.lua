-- /resource test my-resource runs this in the server: without the game, and with players that do not exist. The players do not receive this file
test('each press adds one, and everybody sees it', function(player)
    local other = join('Leo')
    player:emits('my-resource:add')
    equal({ other:hears('my-resource:total') }, { 1, player.name })
end)

test('pressing very fast adds only one', function(player)
    player:emits('my-resource:add')
    player:emits('my-resource:add')
    player:hears('my-resource:total')
    player:hearsNothing('my-resource:total')
end)
