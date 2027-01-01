-- ES: Un aviso, un menú y una pregunta
test('A notice, a menu and a question', function(player)
    Scarlett.notify(player.number, { en = 'Still warm', es = 'Todavía está caliente' }, 'good')
    player:hears('scarlett:notify')
    equal(Scarlett.menu(player.number, { title = 'Bakery', options = { { label = 'Bread', value = Scarlett.cash(3), action = function() return false end } } }), true)
    Scarlett.close(player.number)
    equal(Scarlett.ask(player.number, { title = 'How many?', type = 'number', min = 1, max = 5 }, function(many) print(many) end), true)
    Scarlett.close(player.number)
end)

-- ES: Un texto en cada idioma
test('A text in each language', function()
    local text = Scarlett.text('It costs %s', 'Cuesta %s', Scarlett.cash(1500))
    equal(Scarlett.read(text, 'en'), 'It costs $1,500')
    equal(Scarlett.read(text, 'es'), 'Cuesta 1.500 $')
end)

-- ES: Los textos en un archivo por idioma
test('The texts in a file for each language', function()
    local me = GetCurrentResourceName()
    SaveResourceFile(me, 'locales/en.json', '{ "apples": { "one": "%d apple", "other": "%d apples" } }', -1)
    SaveResourceFile(me, 'locales/es.json', '{ "apples": { "one": "%d manzana", "other": "%d manzanas" } }', -1)
    equal(Scarlett.t('apples', 3), { en = '3 apples', es = '3 manzanas' })
    equal(Scarlett.t('apples', 1).en, '1 apple')
end)

-- ES: El dinero, también con ESX o QBCore
test('The money, also with ESX or QBCore', function(player)
    local before = Scarlett.money.get(player.number)
    equal(Scarlett.money.take(player.number, 3, 'bread'), true)
    equal(Scarlett.money.give(player.number, 3, 'bread'), true)
    equal(Scarlett.money.get(player.number), before)
end)

-- ES: Lo que se guarda de cada jugador, y quién es
test('What is kept of each player, and who they are', function(player)
    equal(Scarlett.owner(player.number) ~= nil, true)
    Scarlett.data.set(player.number, 'bakery:visits', 4)
    equal(Scarlett.data.get(player.number, 'bakery:visits'), 4)
    equal(Scarlett.name(player.number), 'Ana')
    equal(Scarlett.find('An'), player.number)  -- by number, by name or by how it begins
end)

-- ES: Quién está cerca
test('Who is near', function(player)
    local leo = join('Leo')
    player:goes(100.0, 50.0, 8.0)
    leo:goes(103.0, 50.0, 8.0)
    equal(Scarlett.where(player.number), vector3(100.0, 50.0, 8.0))
    equal(Scarlett.near(player.number, 5.0)[1].name, 'Leo')
end)

-- ES: Cosas para la bolsa
test('Things for the bag', function(player)
    Scarlett.item('bread', { label = { en = 'Bread', es = 'Pan' }, most = 5, use = function(who) print(who) end })
    equal(Scarlett.bag.give(player.number, 'bread', 2), true)
    equal(Scarlett.bag.take(player.number, 'bread', 1), true)
    equal(Scarlett.bag.count(player.number, 'bread'), 1)
    equal(#Scarlett.bag.all(player.number), 1)
end)

-- ES: Un sitio que el dueño pone con /place, y algo que se elige mirándolo
test('A place that the owner puts with /place, and something that is chosen by looking at it', function()
    Scarlett.place('bakery', { label = 'Bakery', use = function(player) return { title = 'Bakery', options = {} } end })
    equal(exports.scarlett:CountPlaces('bakery'), 0)
    Scarlett.target('oven', { at = vector3(100.0, 20.0, 5.0), label = 'Oven', use = function(player) print(player) end })
    Scarlett.target('oven')  -- without the table it is taken away
end)

-- ES: Una orden que el chat explica, con lo que se escribe ya comprobado
test('An order that the chat explains, with what is written already checked', function(player)
    local args = { { name = 'player', type = 'player' }, { name = 'loaves', type = 'number', min = 1, max = 5 } }
    Scarlett.command('bread', { help = 'Gives bread', args = args }, function(_, other, loaves) TriggerClientEvent('bread', other, loaves) end)
    player:says('/bread Ana 3')
    equal(player:hears('bread'), 3)
    player:says('/bread Ana 90')
    player:hears('scarlett:notify')  -- loaves: a number from 1 to 5
    Scarlett.explain()  -- again, when what can be chosen is not the same
end)

-- ES: Dejar quieto a alguien, como unas esposas
test('Keep somebody still, as handcuffs do', function(player)
    Scarlett.hold(player.number, true)
    equal(exports.scarlett:IsHeld(player.number), true)
    Scarlett.hold(player.number, false)
    equal(exports.scarlett:IsHeld(player.number), false)
end)

-- ES: Zonas que el dueño pone donde está
test('Zones that the owner puts where they are', function(player)
    local last
    Scarlett.zones('park', { help = 'The parks', enter = function(who, zone) last = zone.name end, leave = function() last = nil end })
    local boss = join('Eva', 'admin')
    boss:goes(300.0, 300.0, 8.0)
    boss:says('/park add green 20')
    player:goes(305.0, 300.0, 8.0)
    Wait(800)
    equal(last, 'green')
end)
