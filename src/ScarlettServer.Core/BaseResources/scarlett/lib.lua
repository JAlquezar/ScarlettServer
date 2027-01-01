-- Scarlett (Apache-2.0). What a resource needs so that it does not have to write it again. In your fxmanifest.lua:
--
--   dependency 'scarlett'
--   shared_script '@scarlett/lib.lua'
--
-- On the server the first thing that every function takes is the player. On the client there is only one, and it is not written.
-- The guide is docs/RESOURCES.md. The resources that work also without "scarlett" have a copy of this file: do not change only one.
Scarlett = {}

local server = IsDuplicityVersion()
local me = GetCurrentResourceName()

local function core() return GetResourceState('scarlett') == 'started' and exports.scarlett or nil end

-- What is written by others may fail: it is said, and the rest goes on.
local function try(f, ...)
    local all = table.pack(pcall(f, ...))
    if all[1] then return table.unpack(all, 2, all.n) end
    print('^1' .. tostring(all[2]) .. '^7')
end

-- ---------------------------------------------------------------- texts: one, or one for each language

-- The other languages, by the English text: words/pt.json is { "It costs %s": "Custa %s" }. Put files { 'words/*.json' } in your manifest.
-- What is not in them is read in English.
local words
local function learn(resource)
    for _, name in ipairs(server and (ListResourceFiles(resource, 'words') or {}) or { GetPlayerLanguage() .. '.json' }) do
        local language = name:match('^([%w_-]+)%.json$')
        local raw = language and LoadResourceFile(resource, 'words/' .. name)
        local ok, all = pcall(json.decode, raw or '{}')
        if not ok or type(all) ~= 'table' then print(('^1%s/words/%s: %s^7'):format(resource, name, ok and 'it is not a list of texts' or tostring(all)))
        elseif raw then
            local known = words[language] or {}
            for en, said in pairs(all) do known[en] = known[en] or said end
            words[language] = known
        end
    end
end
local function dictionaries()
    if not words then
        words = {}
        learn(me)
        if me ~= 'scarlett' then learn('scarlett') end  -- the texts of this file
    end
    return words
end

-- As it is read here: by this player, or in the language of the server.
local mine
function Scarlett.read(text, language)
    mine = mine or (server and GetConvar('scarlett_language', 'en') or not server and GetPlayerLanguage())
    if type(text) == 'table' then
        local wanted = language or mine
        text = text[wanted] or (dictionaries()[wanted] or {})[text.en] or text.en
    end
    return text == nil and '' or tostring(text)
end

-- { en = 'Water', es = 'Agua' }, also inside of other tables, gets the languages of words/ before it leaves for who does not have them.
local function whole(text)
    if type(text) ~= 'table' then return text end
    if type(text.en) == 'string' then
        for language, all in pairs(dictionaries()) do text[language] = text[language] or all[text.en] end
    else
        for _, inside in pairs(text) do whole(inside) end
    end
    return text
end

-- Scarlett.text('It costs %s', 'Cuesta %s', Scarlett.cash(500)): each player reads it in their language.
function Scarlett.text(en, es, ...)
    local text, values, forms = {}, table.pack(...), { en = en, es = es }
    for language, all in pairs(dictionaries()) do forms[language] = forms[language] or all[en] end
    forms.es = forms.es or en
    for language, form in pairs(forms) do
        local now = {}
        for i = 1, values.n do now[i] = type(values[i]) == 'table' and Scarlett.read(values[i], language) or values[i] end
        text[language] = values.n > 0 and form:format(table.unpack(now, 1, values.n)) or form
    end
    return text
end

-- The same with the texts apart, one file for each language: locales/en.json, locales/es.json... Put files { 'locales/*.json' } in your manifest.
--   { "found": "You found %s", "apples": { "one": "%d apple", "other": "%d apples" }, "shop": { "title": "Shop" } }
-- Scarlett.t('shop.title'), Scarlett.t('apples', 3). Where a text is not in a language, English is read.
local files
local function open(language)
    local raw = LoadResourceFile(me, ('locales/%s.json'):format(language))
    if not raw then return end
    local ok, all = pcall(json.decode, raw)
    if ok and type(all) == 'table' then files[language] = all else print(('^1locales/%s.json: %s^7'):format(language, ok and 'it is not a list of texts' or tostring(all))) end
end
local function form(language, key, count)
    local found = files[language]
    for word in key:gmatch('[^.]+') do found = type(found) == 'table' and found[word] or nil end
    if type(found) == 'table' then found = count == 1 and found.one or found.other end
    return type(found) == 'string' and found or nil
end
function Scarlett.t(key, ...)
    if not files then
        files = {}
        for _, name in ipairs(server and (ListResourceFiles(me, 'locales') or {}) or { 'en.json', GetPlayerLanguage() .. '.json' }) do
            local language = name:match('^([%w_-]+)%.json$')
            if language and not files[language] then open(language) end
        end
    end
    local text, values = {}, table.pack(...)
    for language in pairs(files) do
        local said = form(language, key, (...))
        if said then
            local now = {}
            for i = 1, values.n do now[i] = type(values[i]) == 'table' and Scarlett.read(values[i], language) or values[i] end
            local ok, whole = pcall(string.format, said, table.unpack(now, 1, values.n))
            text[language] = ok and whole or said
        end
    end
    text.en = text.en or select(2, next(text)) or key
    return text
end

function Scarlett.cash(amount)
    local digits, sign = ('%d'):format(math.floor(math.abs(amount))), amount < 0 and '-' or ''
    local function by(mark) return (digits:reverse():gsub('(%d%d%d)', '%1' .. mark):reverse():gsub('^%' .. mark, '')) end
    return { en = sign .. '$' .. by(','), es = sign .. by('.') .. ' $', pt = sign .. '$ ' .. by('.') }
end

-- ---------------------------------------------------------------- notices. tone: 'good', 'bad' or nothing

function Scarlett.notify(player, text, tone)
    if not server then
        if core() then core():notify(whole(player), text) else TriggerEvent('chat:addMessage', { args = { me, Scarlett.read(player) } }) end
    elseif tonumber(player) == 0 then print(Scarlett.read(text))
    elseif core() then core():notify(player, whole(text), tone)
    else TriggerClientEvent('chat:addMessage', player, { args = { me, Scarlett.read(text) } }) end
end

-- ---------------------------------------------------------------- menus
-- A menu is { title, note, options = { { label, note, value, action, menu, choices, chosen, ask, danger }, ... } }, or a function that makes it
-- each time that it is drawn. What an action answers decides what comes next: a menu opens on top, false closes everything, and
-- anything else draws the same one again.

local menus = {}  -- player -> { stack, token, options, at, reach }
local draw

-- On the client nobody has to say who.
local function run(f, player, ...) if server then return try(f, player, ...) end return try(f, ...) end

local function forget(player)
    local was = menus[player]
    menus[player] = nil
    if was and core() then if server then core():closeMenu(player) else core():closeMenu() end end
end

local function label(choice) return type(choice) == 'table' and (choice.label or choice.value) or choice end
local function worth(choice) if type(choice) == 'table' and choice.value ~= nil then return choice.value end return choice end

-- What the page needs to know. The functions stay here.
local function plain(option)
    local one = { label = option.label, note = option.note, value = option.value, danger = option.danger, ask = option.ask, more = option.menu ~= nil }
    one.off = option.off or not (option.action or option.menu) or nil
    if option.choices then
        one.choices, one.chosen = {}, 1
        for i, choice in ipairs(option.choices) do
            one.choices[i] = type(choice) == 'table' and choice.en and choice or label(choice)
            if worth(choice) == option.chosen then one.chosen = i end
        end
    end
    return one
end

function draw(player, state)
    local menu = state.stack[#state.stack]
    if menu == nil then return forget(player) end
    if type(menu) == 'function' then
        menu = run(menu, player)
        if menus[player] ~= state then return end
    end
    if type(menu) ~= 'table' then  -- there is nothing in it any more
        table.remove(state.stack)
        return draw(player, state)
    end
    local options, sent = {}, {}
    for _, option in ipairs(menu.options or {}) do  -- "false" is one that is not here this time
        if option then options[#options + 1], sent[#sent + 1] = option, plain(option) end
    end
    state.options, state.at, state.reach = options, state.at or menu.at, state.reach or menu.reach
    local data = whole({ title = menu.title, note = menu.note, empty = menu.empty, asks = menu.asks, options = sent, depth = #state.stack, at = state.at, reach = state.reach })
    if server then state.token = core():openMenu(player, data) else state.token = core():openMenu(data) end
    if not state.token then menus[player] = nil end
end

-- at, reach: from farther than that nothing can be chosen.
function Scarlett.menu(player, menu)
    if not server then player, menu = 0, player end
    if not core() then
        Scarlett.notify(player, Scarlett.text('This menu needs the resource "scarlett"', 'Este menú necesita el recurso "scarlett"'), 'bad')
        return false
    end
    local first = type(menu) == 'table' and menu or {}
    menus[player] = { stack = { menu }, at = first.at, reach = first.reach }
    draw(player, menus[player])
    return menus[player] ~= nil
end

function Scarlett.close(player) forget(server and player or 0) end

-- One question: { title, note, type = 'text' or 'number', min, max, length, value }. The answer comes checked.
function Scarlett.ask(player, question, answer)
    if not server then player, question, answer = 0, player, question end
    local menu = { title = question.title, note = question.note, at = question.at, reach = question.reach, asks = true, options = { { label = question.title, ask = question, action = answer } } }
    if server then return Scarlett.menu(player, menu) end
    return Scarlett.menu(menu)
end

-- index: which one. 0 is back, and -1 that it was closed.
AddEventHandler('scarlett:picked', function(resource, player, token, index, value)
    local state = resource == me and menus[player]
    if not state or not token or state.token ~= token then return end  -- without a token it is still doing the last one
    state.token = nil
    if index == -1 then menus[player] = nil return end
    if index == 0 then table.remove(state.stack) return draw(player, state) end
    local option, answer = state.options[index], nil
    if option.menu then answer = option.menu
    else
        if option.choices then value = worth(option.choices[value]) end
        answer = run(option.action, player, value)
    end
    if menus[player] ~= state then return end  -- it opened another one, or closed it
    if answer == false then menus[player] = nil if server then core():closeMenu(player) else core():closeMenu() end return end
    if type(answer) == 'table' or type(answer) == 'function' then state.stack[#state.stack + 1] = answer end
    draw(player, state)
end)

-- ---------------------------------------------------------------- what is chosen by looking at it, with Alt held
-- Scarlett.target('oven', { at = vector3(1.0, 2.0, 3.0), label = 'Oven', use = function(player, what) return { title = 'Oven', options = ... } end })
-- Instead of at (with size): entity, placed (what ScarlettPlaceObject or ScarlettPlacePed gave), model (one or several) or kind ('player', 'vehicle', 'ped' or 'object'). reach: from how near, in metres. dead = true, with a kind: only those who are dead.
-- Several things to do: options = { { label, note, use }, ... }. what: { id, at, entity, placed, player }. Without a table it is taken away.

local targets = {}
local function aim() return GetResourceState('target') == 'started' and exports.target or nil end
local function aimed(target)
    local one = { at = target.at, size = target.size or 1.0, entity = target.entity, placed = target.placed, kind = target.kind, dead = target.dead, reach = target.reach or 2.0, options = {} }
    if target.model then one.models = type(target.model) == 'table' and target.model or { target.model } end
    for i, option in ipairs(target.options or { target }) do one.options[i] = whole({ label = option.label, note = option.note }) end
    return one
end
function Scarlett.target(id, target)
    if aim() then aim():declare(id, target and aimed(target) or nil) end  -- it complains here of what is not right
    targets[id] = target or nil
end
AddEventHandler('scarlett:targetReady', function() for id, target in pairs(targets) do try(function() aim():declare(id, aimed(target)) end) end end)
AddEventHandler('scarlett:targetUsed', function(resource, player, id, index, what)
    local target = resource == me and targets[id]
    local option = target and (target.options or { target })[index]
    local menu = option and option.use and run(option.use, player, what)
    if type(menu) ~= 'table' and type(menu) ~= 'function' or not core() then return end
    menus[player] = { stack = { menu }, at = what.at, reach = (target.reach or 2.0) + 4.0 }
    draw(player, menus[player])
end)

if not server then
    -- Something that is full or empty: Scarlett.bar('fuel', { label = 'Fuel', full = 0.4 }), and nil to take it away.
    -- Only words, that stay: Scarlett.bar('place', { label = 'Ocean Drive', line = true }).
    function Scarlett.bar(id, bar) if core() then core():bar(id, whole(bar)) end end
    return
end

AddEventHandler('playerDropped', function() menus[tonumber(source)] = nil end)

-- ---------------------------------------------------------------- the players

function Scarlett.name(player) return core() and core():GetName(player) or GetPlayerName(player) end
-- Who plays: the license, or the character of ESX and QBCore. Nothing while they choose one.
function Scarlett.owner(player) if core() then return core():GetOwner(player) end return GetPlayerIdentifierByType(player, 'license') end

-- By number, by name or by how the name begins, when only one does.
function Scarlett.find(text)
    local number = math.tointeger(tonumber(text))
    if number and number > 0 and GetPlayerName(number) then return number end
    local wanted, same, start = tostring(text or ''):lower(), {}, {}
    for _, player in ipairs(GetPlayers()) do
        local name = GetPlayerName(player):lower()
        if name == wanted then same[#same + 1] = tonumber(player) end
        if name:sub(1, #wanted) == wanted then start[#start + 1] = tonumber(player) end
    end
    local found = #same > 0 and same or start
    if #found == 1 and wanted ~= '' then return found[1] end
    if #found == 0 then return nil, Scarlett.text('There is no player %s', 'No hay ningún jugador %s', tostring(text)) end
    return nil, Scarlett.text('There are several: use the number of /players', 'Hay varios: usa el número de /players')
end

-- Where a player is, or nothing if it is not known yet.
function Scarlett.where(player)
    local at = GetEntityCoords(GetPlayerPed(player))
    return at and (at.x ~= 0 or at.y ~= 0) and at or nil
end

-- The others that are this near, the nearest one first: { player, name, metres }.
function Scarlett.near(player, metres)
    local all, at, world = {}, Scarlett.where(player), GetPlayerRoutingBucket(player)
    for _, id in ipairs(at and GetPlayers() or {}) do
        local other = tonumber(id)
        local there = other ~= tonumber(player) and GetPlayerRoutingBucket(other) == world and Scarlett.where(other)
        local far = there and #(there - at)
        if far and far <= metres then all[#all + 1] = { player = other, name = Scarlett.name(other), metres = far } end
    end
    table.sort(all, function(a, b) return a.metres < b.metres end)
    return all
end

-- ---------------------------------------------------------------- the money: the one of Scarlett, ESX or QBCore

Scarlett.money = {
    -- Cash and bank.
    get = function(player) if core() then return core():GetMoney(player) end return GetPlayerMoney(player) end,
    -- From the cash first and the rest from the bank. False if there is not enough, and then nothing is taken.
    take = function(player, amount, why) if core() then return core():TakeMoney(player, amount, why) end return TakePlayerMoney(player, amount, why) end,
    -- to: 'bank', or in cash.
    give = function(player, amount, why, to)
        if core() then return core():GiveMoney(player, amount, why, to) end
        return (to == 'bank' and GivePlayerBankMoney or GivePlayerMoney)(player, amount, why)
    end,
}

-- ---------------------------------------------------------------- what is kept of each player. The names are of everybody: put yours in front

Scarlett.data = {
    get = function(player, key) return core() and core():GetData(player, key) end,
    set = function(player, key, value) return core() and core():SetData(player, key, value) or false end,
}

-- ---------------------------------------------------------------- things for the bag, and places of the map

local items, places = {}, {}

local function without(all, field)
    local one = {}
    for key, value in pairs(all) do if key ~= field then one[key] = value end end
    one.usable = all[field] ~= nil
    return whole(one)
end

-- Scarlett.item('water', { label = 'Water', note = 'Takes away the thirst', most = 5, use = function(player) ... end })
-- One less each time that it is used, unless "use" answers false.
function Scarlett.item(id, item)
    items[id] = item
    if core() then core():declareItem(id, without(item, 'use')) end
end

-- Still, and without using, giving or buying anything: handcuffs. Again with false, or when your resource stops, and they are free.
function Scarlett.hold(player, on)
    if core() then return core():HoldPlayer(player, on == true) end
    FreezeEntityPosition(GetPlayerPed(player), on == true)
end

Scarlett.bag = {
    count = function(player, id) return core() and core():CountItem(player, id) or 0 end,
    -- False, and why, if it does not fit.
    give = function(player, id, many) if core() then return core():GiveItem(player, id, many or 1) end return false end,
    take = function(player, id, many) return core() and core():TakeItem(player, id, many or 1) or false end,
    -- Everything: { id, label, many }.
    all = function(player) return core() and core():GetBag(player) or {} end,
}

-- Scarlett.place('bakery', { label = 'Bakery', use = function(player, place) return { title = 'Bakery', options = ... } end })
-- The owner of the server puts as many as they want with /place bakery, where they are.
function Scarlett.place(kind, place)
    places[kind] = place
    if core() then core():declarePlace(kind, without(place, 'use')) end
end

AddEventHandler('scarlett:use', function(resource, player, id)
    if resource == me and items[id] and items[id].use and try(items[id].use, player) == false then core():GiveItem(player, id, 1) end
end)

AddEventHandler('scarlett:placeUsed', function(resource, player, place)
    local kind = resource == me and places[place.kind]
    local menu = kind and kind.use and try(kind.use, player, place)
    if type(menu) ~= 'table' and type(menu) ~= 'function' or not core() then return end
    menus[player] = { stack = { menu }, at = place.at, reach = (kind.reach or 2.0) + 4.0 }
    draw(player, menus[player])
end)

-- ---------------------------------------------------------------- orders, that the chat explains and completes while they are written
-- Scarlett.command('car', { help = 'Gives you a car', admin = true, args = { { name = 'model', type = 'word' } } }, function(player, model) ... end)
-- The function only runs with what is asked for: type is 'player', 'number', 'choice' (with options), 'word' or 'text', the rest of the line.
-- check: your own function instead of the type. It answers the value, or nothing and why not. The chat goes on completing by the type.
-- admin: only for who has permission. console: it can also be written in the console of the server, and then the player is 0.

local commands = {}
local kinds = {}

function kinds.player(word) return Scarlett.find(word) end
function kinds.word(word) return word end
kinds.text = kinds.word

function kinds.number(word, arg)
    local n = tonumber(word)
    n = n and (math.tointeger(n) or n)
    if n and n == n and n >= (arg.min or -1e9) and n <= (arg.max or 1e9) then return n end
    if arg.min and arg.max then return nil, Scarlett.text('%s: a number from %s to %s', '%s: un número de %s a %s', arg.name, arg.min, arg.max) end
    return nil, Scarlett.text('%s: a number', '%s: un número', arg.name)
end

local function optionsOf(arg) return type(arg.options) == 'function' and try(arg.options) or arg.options or {} end

function kinds.choice(word, arg)
    local names = {}
    for i, option in ipairs(optionsOf(arg)) do
        names[i] = tostring(worth(option))
        if names[i]:lower() == word:lower() then return worth(option) end
    end
    return nil, Scarlett.text('%s: one of these: %s', '%s: uno de estos: %s', arg.name, table.concat(names, ', '))
end

local function usage(name, args)
    local language, every = {}, { en = true, es = true }
    for at in pairs(dictionaries()) do every[at] = true end
    for at in pairs(every) do
        local all = { '/' .. name }
        for _, arg in ipairs(args) do all[#all + 1] = (arg.optional and '[%s]' or '<%s>'):format(Scarlett.read(arg.name, at)) end
        language[at] = table.concat(all, ' ')
    end
    return language
end

local function explain(name)
    local command, params = commands[name], {}
    for i, arg in ipairs(command.args or {}) do
        params[i] = { name = arg.name, help = arg.help, type = arg.type, min = arg.min, max = arg.max, optional = arg.optional }
        if arg.type == 'choice' then
            params[i].options = {}
            for k, option in ipairs(optionsOf(arg)) do params[i].options[k] = { value = worth(option), help = type(option) == 'table' and option.label or nil } end
        end
    end
    TriggerEvent('chat:describe', name, whole(command.help), whole(params))
end
function Scarlett.explain() for name in pairs(commands) do explain(name) end end  -- again, when what can be chosen is not the same

function Scarlett.command(name, command, act)
    commands[name] = command
    local args = command.args or {}
    RegisterCommand(name, function(player, words)
        if player == 0 and not command.console then return print(Scarlett.read(Scarlett.text('/%s is for inside the game', '/%s es para dentro del juego', name))) end
        local values = {}
        for i, arg in ipairs(args) do
            -- A text takes the rest of the line, and so does a name at the end: some have spaces.
            local rest = arg.type == 'text' or arg.type == 'player' and i == #args
            local word = rest and table.concat(words, ' ', i) or words[i]
            if word == nil or word == '' then
                if not arg.optional then return Scarlett.notify(player, usage(name, args), 'bad') end
            else
                local value, problem = (arg.check or kinds[arg.type or 'word'])(word, arg)
                if value == nil then return Scarlett.notify(player, problem, 'bad') end
                values[i] = value
            end
        end
        act(player, table.unpack(values, 1, #args))
    end, command.admin == true)
    explain(name)
end
AddEventHandler('chat:ready', Scarlett.explain)

-- "scarlett" may start again by itself, or after this one.
AddEventHandler('scarlett:ready', function()
    menus = {}
    for id, item in pairs(items) do core():declareItem(id, without(item, 'use')) end
    for kind, place in pairs(places) do core():declarePlace(kind, without(place, 'use')) end
end)
