-- ES: Quién está dentro
test('Who is inside', function(player)
    join('Leo')
    equal(#GetPlayers(), 2)
    equal(GetNumPlayerIndices(), 2)
    equal(GetPlayerFromIndex(0), tostring(player.number))
    equal(DoesPlayerExist(player.number), true)
    equal(DoesPlayerExist(999), false)
    equal(GetPlayerName(player.number), 'Ana')
end)

-- ES: Quién es, siempre el mismo aunque cambie de nombre
test('Who somebody is, always the same even with another name', function(player)
    local license = GetPlayerIdentifierByType(player.number, 'license')
    equal(GetPlayerIdentifier(player.number, 0), license)
    equal(GetPlayerIdentifiers(player.number)[1], license)
    equal(GetNumPlayerIdentifiers(player.number) >= 3, true)
    equal(GetPlayerGuid(player.number), license)
end)

-- ES: Cómo va su conexión y cuánto lleva dentro
test('How their connection is, and how long they have been here', function(player)
    equal(GetPlayerPing(player.number) >= 0, true)
    equal(GetPlayerEndpoint(player.number), '127.0.0.1')
    equal(GetPlayerEP(player.number), '127.0.0.1')
    equal(GetPlayerLastMsg(player.number), 0)
    skip(60000)
    equal(GetPlayerTimeOnline(player.number) >= 60, true)
end)

-- ES: Echar a alguien, o no dejar que vuelva en diez minutos
test('Put somebody out, or for ten minutes', function(player)
    local leo = join('Leo')
    DropPlayer(player.number, 'The round is over')
    TempBanPlayer(leo.number, 'Ten minutes')
    equal(#GetPlayers(), 0)
end)

-- ES: Decidir quién entra, antes de que entre
test('Decide who comes in, before they do', function()
    local handler = AddEventHandler('playerConnecting', function(name, _, deferrals)
        deferrals.defer()
        Wait(0)
        deferrals.update('One moment...')
        deferrals.done(name == 'Bad' and 'You are not on the list' or nil)
    end)
    equal(pcall(join, 'Bad'), false)
    equal(join('Good').name, 'Good')
    RemoveEventHandler(handler)
end)

-- ES: Otra dimensión: solo ven a quien está en la suya
test('Another dimension: they only see who is in theirs', function(player)
    equal(GetPlayerRoutingBucket(player.number), 0)
    SetPlayerRoutingBucket(player.number, 7)
    equal(GetPlayerRoutingBucket(player.number), 7)
end)

-- ES: Qué puede hacer cada uno, y cada recurso
test('What each one may do, and each resource', function(player)
    equal(IsPlayerAceAllowed(player.number, 'command.kick'), false)
    equal(IsPlayerAceAllowed(join('Eva', 'admin').number, 'command.kick'), true)
    equal(IsPrincipalAceAllowed('group.admin', 'command.kick'), true)
    equal(IsAceAllowed('files.examples'), false)  -- this resource may not write in the files of that one
end)

-- ES: Callar a alguien en el chat y en la voz
test('Silence somebody in the chat and in the voice', function(player)
    SetPlayerChatMuted(player.number, true)
    equal(IsPlayerChatMuted(player.number), true)
    equal(VimpModeratePlayerChat(nil, player.number, false), true)
    equal(IsPlayerChatMuted(player.number), false)
    MumbleSetPlayerMuted(player.number, true)
    equal(MumbleIsPlayerMuted(player.number), true)
end)

-- ES: La radio y las llamadas: quién oye a quién
test('The radio and the calls: who hears whom', function(player)
    SetPlayerRadio(player.number, 5, { 1, 2 })
    equal(GetPlayerRadio(player.number), 5)
    SetPlayerCall(player.number, 31)
    equal(GetPlayerCall(player.number), 31)
end)

-- ES: Mirar a otro jugador, y avisar de que alguien va a aparecer lejos
test('Watch another player, and say that somebody is about to appear far away', function(player)
    local boss = join('Eva', 'admin')
    VimpSpectate(boss.number, player.number)
    VimpSpectate(boss.number, nil)
    equal(VimpAllowTeleport(player.number, 5000), true)
end)
