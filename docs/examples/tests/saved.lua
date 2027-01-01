-- ES: Guardar cosas sin base de datos: textos, números y todos los que empiezan igual
test('Keep things without a database: texts, numbers, and all that begin the same', function()
    SetResourceKvp('owner', 'Ana')
    SetResourceKvpInt('level:1', 7)
    SetResourceKvpFloat('level:2', 0.5)
    equal(GetResourceKvpString('owner'), 'Ana')
    equal(GetResourceKvpInt('level:1'), 7)
    equal(GetResourceKvpFloat('level:2'), 0.5)
    local search, names = StartFindKvp('level:'), {}
    repeat
        local name = FindKvp(search)
        names[#names + 1] = name
    until not name
    EndFindKvp(search)
    equal(#names, 2)
    DeleteResourceKvp('owner')
    equal(GetResourceKvpString('owner'), nil)
end)

-- ES: Lo mismo con los nombres que no esperan al disco: aquí siempre queda guardado
test('The same with the names that do not wait for the disk: here it is always saved', function()
    SetResourceKvpNoSync('a', 'text')
    SetResourceKvpIntNoSync('b', 3)
    SetResourceKvpFloatNoSync('c', 1.5)
    FlushResourceKvp()
    equal(GetResourceKvpInt('b'), 3)
    DeleteResourceKvpNoSync('a')
    equal(GetResourceKvpString('a'), nil)
end)

-- ES: Los archivos de un recurso
test('The files of a resource', function()
    local me = GetCurrentResourceName()
    equal(SaveResourceFile(me, 'notes/one.txt', 'hello', -1), true)
    equal(LoadResourceFile(me, 'notes/one.txt'), 'hello')
    equal(RenameResourceFile(me, 'notes/one.txt', 'notes/two.txt'), true)
    equal(ListResourceFiles(me, 'notes'), { 'two.txt' })
    equal(DeleteResourceFile(me, 'notes/two.txt'), true)
    equal(GetResourcePath(me):match('[^/]+$'), me)
end)

-- ES: Ajustes que el dueño escribe en la configuración
test('Settings that the owner writes', function()
    SetConvar('shop_price', '12')
    SetConvar('shop_open', 'true')
    equal(GetConvar('shop_price', '5'), '12')
    equal(GetConvarInt('shop_price', 5), 12)
    equal(GetConvarFloat('shop_price', 5.0), 12.0)
    equal(GetConvarBool('shop_open', false), true)
    equal(GetConvar('not_there', 'nothing'), 'nothing')
    SetConvarReplicated('shop_name', 'Bakery')  -- the games read it too
    SetConvarServerInfo('tags', 'roleplay')
    SetMapName('Leonida')
    SetGameType('Roleplay')
    equal(GetConvar('mapname', ''), 'Leonida')
end)

-- ES: Enterarse de que un ajuste cambia
test('Know that a setting changes', function()
    local changed
    local listener = AddConvarChangeListener('shop_*', function(name) changed = name end)
    SetConvar('shop_price', '20')
    Wait(50)
    equal(changed, 'shop_price')
    RemoveConvarChangeListener(listener)
end)

-- ES: La base de datos, en una línea o en varias que van juntas
test('The database, one line or several that go together', function()
    VimpDbQuery('CREATE TABLE IF NOT EXISTS bread (id INTEGER PRIMARY KEY, name TEXT, price INTEGER)')
    equal(VimpDbTransaction({
        { query = 'INSERT INTO bread (name, price) VALUES (?, ?)', values = { 'loaf', 3 } },
        { query = 'INSERT INTO bread (name, price) VALUES (?, ?)', values = { 'bun', 1 } },
    }), true)
    local rows = VimpDbQuery('SELECT name FROM bread WHERE price > ?', { 2 })
    equal(rows[1].name, 'loaf')
end)
