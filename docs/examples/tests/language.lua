-- ES: Hacer algo mientras lo demás sigue
test('Do something while the rest goes on', function()
    local order = {}
    CreateThread(function() Wait(20) order[#order + 1] = 'later' end)
    CreateThreadNow(function() order[#order + 1] = 'at once' end)
    Wait(60)
    equal(order, { 'at once', 'later' })
    Citizen.CreateThread(function() Citizen.Wait(0) end)  -- the same with the long name
end)

-- ES: Dentro de un rato, una vez o muchas
test('In a while, once or many times', function()
    local times = 0
    local late = SetTimeout(20, function() times = times + 100 end)
    ClearTimeout(late)
    local each = SetInterval(function() times = times + 1 end, 10)
    Wait(80)
    ClearInterval(each)
    equal(times >= 2 and times < 100, true)
end)

-- ES: Esperar una respuesta que llega más tarde
test('Wait for an answer that comes later', function()
    local answer = promise.new()
    SetTimeout(20, function() answer:resolve('here') end)
    equal(Await(answer), 'here')
end)

-- ES: La hora: la del servidor, la del juego y la que mide cuánto pasa
test('The time: of the server, of the game, and the one that measures', function()
    local began = GetGameTimer()
    Wait(20)
    equal(GetGameTimer() - began >= 20, true)
    equal(math.abs(GetCloudTimeAsInt() - os.time()) <= 2, true)
    equal(math.abs(GetVimpServerTime() // 1000 - os.time()) <= 2, true)
    local year, month, day, hour, minute, second = GetLocalTime()
    equal(year, os.date('*t').year)
    equal({ GetClockHours(), GetClockMinutes(), GetClockSeconds() }, { 12, 0, 0 })
end)

-- ES: El número de un nombre, y el de un modelo de este juego
test('The number of a name, and of a model of this game', function()
    equal(GetHashKey('adder'), `adder`)
    equal(GetModelKey('player_story000_00'), 0x6B13B6B43F959856)
end)

-- ES: Una palabra que nadie adivina
test('A word that nobody guesses', function()
    equal(#GetRandomToken(), 32)
    equal(#GetRandomToken(64), 64)
end)

-- ES: En qué lado y en qué servidor está un script
test('On which side and in which server a script is', function()
    equal(IsDuplicityVersion(), true)  -- true in the server, false in the game
    equal(IsScarlett(), true)
    equal(IsVimp(), false)
    equal(GetGameName(), 'fivem')  -- what the resources of FiveM compare with
    equal(GetGameBuildNumber(), 1021)
end)

-- ES: Saber desde dónde se llamó
test('Know where it was called from', function()
    equal(type(FormatStackTrace()), 'string')
end)

-- ES: Lo que no existe aquí contesta que no, para que un recurso de FiveM siga
test('What does not exist here says no, so that a resource of FiveM goes on', function(player)
    LoadPlayerCommerceData(player.number)
    LoadPlayerCommerceDataExt(player.number)
    RequestPlayerCommerceSession(player.number, 1)
    equal(CanPlayerStartCommerceSession(player.number), false)
    equal(IsPlayerCommerceInfoLoaded(player.number), false)
    equal(IsPlayerCommerceInfoLoadedExt(player.number), false)
    equal(DoesPlayerOwnSku(player.number, 1), false)
    equal(DoesPlayerOwnSkuExt(player.number, 1), false)
    equal(GetPlayerTokens(player.number), {})
    equal(GetNumPlayerTokens(player.number), 0)
    equal(GetPlayerToken(player.number, 0), nil)
    ProfilerEnterScope('work')
    ProfilerExitScope()
    equal(ProfilerIsRecording(), false)
    EnableEnhancedHostSupport(true)
    FlagServerAsPrivate(true)
    ScheduleResourceTick('examples')
    RegisterResourceAsEventHandler('x')
    equal(GetInstanceId(), 0)
    equal(GetHostId(), '0')
    local f = DuplicateFunctionReference('x')
    DeleteFunctionReference(f)
end)
