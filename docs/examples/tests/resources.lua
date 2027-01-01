-- ES: Lo que presta otro recurso
test('What another resource lends', function()
    equal(exports.examples:double(21), 42)
end)

-- ES: Prestar algo, y saber quién lo pide
test('Lend something, and know who asks for it', function()
    exports('who', function() return GetInvokingResource() end)
    equal(exports[GetCurrentResourceName()]:who(), GetCurrentResourceName())
end)

-- ES: Qué recursos hay y qué dicen de sí mismos
test('Which resources there are, and what they say of themselves', function()
    local found
    for i = 0, GetNumResources() - 1 do if GetResourceByFindIndex(i) == 'examples' then found = true end end
    equal(found, true)
    equal(GetResourceState('examples'), 'started')
    equal(GetResourceState('nothing'), 'missing')
    equal(GetResourceMetadata('examples', 'version', 0), '1.0.0')
    equal(GetNumResourceMetadata('examples', 'server_script'), 2)
end)

-- ES: Los sonidos que trae uno y cuánto duran
test('The sounds that one brings, and how long they are', function()
    local sounds = ScarlettGetSounds('examples')  -- without a name, its own
    equal(#sounds, 1)
    equal(sounds[1].file, 'bell.wav')
    equal(sounds[1].seconds, 0.5)
end)

-- ES: Cuánto gasta uno
test('How much one spends', function()
    local usage = GetResourceUsage('examples')
    equal(usage.memory > 0, true)  -- in KB
    equal(usage.errors, 0)
end)

-- ES: Parar uno y volver a iniciarlo
test('Stop one and start it again', function()
    equal(StopResource('examples'), true)
    Wait(50)
    equal(GetResourceState('examples'), 'stopped')
    equal(StartResource('examples'), true)
    Wait(50)
    equal(EnsureResource('examples'), true)  -- starts it, or starts it again
    Wait(50)
    equal(GetResourceState('examples'), 'started')
end)
