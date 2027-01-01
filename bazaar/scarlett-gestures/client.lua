-- Scarlett Gestures (Apache-2.0). What the character of this player does. The others see it: the game of each one already tells what its
-- player is doing, with what they have in the hand.
--   /e <word>    does it      /e stop    ends it      /e or F3    the menu      /e seat    the nearest bench or chair of the city
--   /e hug     asks whoever is beside you, who says /e yes or /e no: two.lua
local T = Scarlett.text
local now          -- what is being done: { gesture, ped }
local last         -- the last one, to do it again
local byWord = {}

-- "Hablar por el Móvil" and "hablarporelmovil" are the same.
local LETTERS = { ['á'] = 'a', ['é'] = 'e', ['í'] = 'i', ['ó'] = 'o', ['ú'] = 'u', ['ü'] = 'u', ['ñ'] = 'n', ['Á'] = 'a', ['É'] = 'e', ['Í'] = 'i', ['Ó'] = 'o', ['Ú'] = 'u', ['Ñ'] = 'n',
    ['ã'] = 'a', ['â'] = 'a', ['à'] = 'a', ['ê'] = 'e', ['ô'] = 'o', ['õ'] = 'o', ['ç'] = 'c', ['Ã'] = 'a', ['Â'] = 'a', ['À'] = 'a', ['Ê'] = 'e', ['Ô'] = 'o', ['Õ'] = 'o', ['Ç'] = 'c' }
local function bare(text)
    for from, to in pairs(LETTERS) do text = text:gsub(from, to) end
    return (text:lower():gsub('[^%w]', ''))
end
-- How it is asked for in the language of this player. The one of words/ has the "/e " too: "/e sit" is not the "sit" of a sentence.
local function asked(g) return Scarlett.read(T('/e ' .. g.id, '/e ' .. (g.es_id or g.id))) end
for _, g in ipairs(Gestures) do
    g.label = T(g.en or g.id, g.es or g.en or g.id)
    for _, word in ipairs({ g.id, g.es_id or g.id, asked(g):sub(4), g.en or g.id, g.es or g.id, Scarlett.read(g.label) }) do
        word = bare(word)
        if not byWord[word] then byWord[word] = g end
    end
end

-- The whole word, or the only ones that begin like that.
local function find(text)
    local word = bare(text)
    if byWord[word] then return byWord[word] end
    local found, several = nil, {}
    for other, g in pairs(byWord) do
        if word ~= '' and other:sub(1, #word) == word then
            if found ~= g then several[#several + 1] = other end
            found = found or g
        end
    end
    if #several == 1 then return found end
    table.sort(several)
    return nil, several
end

local function stop(quick)
    local was = now
    now = nil
    if was and was.seat then ScarlettLeaveSeat(quick)
    elseif was and DoesEntityExist(was.ped) then ClearPedTasks(was.ped, not quick) end
    if was then TriggerEvent('scarlett-gestures:changed', nil) end
end

local STICK = { 30, 31 }  -- to the sides and ahead
local LEAVE = { 32, 33, 34, 35, 21, 22, 24, 25, 23 }  -- the keys to walk; run, jump, attack, aim, get into a vehicle
local function leaves()
    for _, control in ipairs(STICK) do if math.abs(GetControlNormal(0, control) or 0.0) > 0.35 then return true end end
    for _, control in ipairs(LEAVE) do if IsControlPressed(0, control) then return true end end
    return false
end

Two.leaves = leaves
AddEventHandler('scarlett-gestures:two', function() stop(true) end)

local function watch(mine)
    local since = GetGameTimer()
    Wait(300)  -- the key that chose it may still be down
    while now == mine do
        local ped = PlayerPedId()
        if ped ~= mine.ped or IsEntityDead(ped) then now = nil return TriggerEvent('scarlett-gestures:changed', nil) end
        if Config.walking_ends ~= false and not IsNuiFocused() and leaves() then return stop(true) end
        if mine.seat then mine.seen = true
        elseif mine.scene and not mine.seen then
            if IsPedUsingScenarioHash(ped, mine.scene) then mine.seen = true
            elseif GetGameTimer() - since > 2500 then
                stop(true)
                return Scarlett.notify(T('Your character does not know how to do that, or there is no room for it here', 'Tu personaje no sabe hacer eso, o aquí no hay sitio'), 'bad')
            end
        elseif mine.scene and not IsPedUsingScenarioHash(ped, mine.scene) then  -- the game ended it: a hit, a fall
            now = nil
            return TriggerEvent('scarlett-gestures:changed', nil)
        end
        Wait(mine.seen and 0 or 50)
    end
end

local function load(set)
    if not DoesAnimDictExist(set) then return false end
    local since = GetGameTimer()
    RequestAnimDict(set)
    while not HasAnimDictLoaded(set) do
        if GetGameTimer() - since > 4000 then return false end
        Wait(0)
    end
    return true
end

local NO_SEAT = {
    none = T('There is no free place for that near you', 'No hay ningún sitio libre para eso cerca de ti'),
    taken = T('Somebody has just taken it', 'Alguien acaba de ocuparlo'),
    off = T('This is off in this server', 'Esto está apagado en este servidor'),
    other = T('Your character cannot get there', 'Tu personaje no puede llegar hasta ahí'),
}
local function noSeat(why) Scarlett.notify(NO_SEAT[why] or NO_SEAT.other, 'bad') end
-- It is over by itself: a hit, somebody else who was quicker, or the server.
AddEventHandler('scarlett:seat', function(what, _, why)
    if what == 'using' or why == 'another' or not (now and now.seat) then return end
    now = nil
    if what == 'failed' or why == 'server' then noSeat(why == 'server' and 'off' or why) end
    TriggerEvent('scarlett-gestures:changed', nil)
end)

local function play(g)
    if Two.on() then Two.stop() end
    if g.two then
        local asks = Two.ask(g)
        if asks then last = g end
        return asks
    end
    local ped = PlayerPedId()
    if IsEntityDead(ped) or IsPedInAnyVehicle(ped, true) then
        Scarlett.notify(T('Not now: you have to be on your feet', 'Ahora no: tienes que estar a pie'), 'bad')
        return false
    end
    local man = IsPedMale(ped)
    if g.only and (g.only == 'm') ~= man then
        Scarlett.notify(T('Your character does not have that one in this game', 'Tu personaje no tiene ese gesto en este juego'), 'bad')
        return false
    end
    local mine = { gesture = g, ped = ped, seat = g.seat }
    if g.seat then
        local seat, why = ScarlettUseSeat(nil, g.seat)
        if not seat then noSeat(why) return false end
    end
    now, last = mine, g
    if g.seat then -- the character is on its way
    elseif g.set then
        if not load(g.set) or now ~= mine or not ScarlettPlayClip(ped, g.set, g.clip, g.flags or 1) then if now == mine then now = nil end return false end
    elseif g.scene == 'hands' then TaskHandsUp(ped, -1)
    else
        mine.scene = not man and g.other or g.scene
        if type(mine.scene) == 'string' then mine.scene = GetHashKey(mine.scene) & 0xFFFFFFFF end
        TaskStartScenarioInPlaceHash(ped, mine.scene, -1, true)
    end
    TriggerEvent('scarlett-gestures:changed', g.id)
    CreateThread(function() watch(mine) end)
    return true
end

-- ---------------------------------------------------------------- the menu and the chat

local function has(g) return not g.only or (g.only == 'm') == IsPedMale(PlayerPedId()) end
-- False closes the menu: what it does has to be seen.
local function option(g) return { label = g.label, value = asked(g), action = function() play(g) return false end } end

local function menu()
    local options = {
        (now or Two.on()) and { label = T('Stop', 'Parar'), note = now and now.gesture.label, action = function() Two.stop() stop() return false end } or false,
        last and not now and has(last) and { label = T('Again', 'Otra vez'), note = last.label, action = function() play(last) return false end } or false,
    }
    for _, group in ipairs(Groups) do
        local all = {}
        for _, g in ipairs(Gestures) do if g.group == group.id and has(g) then all[#all + 1] = option(g) end end
        if #all > 0 then options[#options + 1] = { label = T(group.en, group.es), value = tostring(#all), menu = { title = T(group.en, group.es), note = T('Walk to stop', 'Camina para parar'), options = all } } end
    end
    return { title = T('Gestures', 'Gestos'), note = T('Everybody near you sees them', 'Los ve todo el que esté cerca'), options = options }
end
local function open() Scarlett.menu(menu) end

local YES, NO = { yes = true, y = true, si = true, sim = true }, { no = true, n = true, nao = true }
local STOP = { stop = true, parar = true, para = true, x = true, c = true, cancel = true, cancelar = true }
local function order(_, words)
    if #words == 0 then return open() end
    local text = table.concat(words, ' ')
    if STOP[bare(text)] then Two.stop() return stop() end
    if (YES[bare(text)] or NO[bare(text)]) and Two.answer(YES[bare(text)] or false) then return end
    local g, several = find(text)
    if g then return play(g) end
    if #several == 0 then return Scarlett.notify(T('There is no gesture called "%s". F3 or /e shows them all', 'No hay ningún gesto que se llame "%s". F3 o /e los enseña todos', text), 'bad') end
    Scarlett.notify(T('Which one? %s', '¿Cuál de estos? %s', table.concat(several, ', ', 1, math.min(#several, 8))), 'bad')
end
RegisterCommand('e', order, false)
RegisterCommand('emote', order, false)
RegisterCommand('gestures', open, false)
RegisterCommand('gestos', open, false)
RegisterKeyMapping('gestures', Scarlett.read(T('Gestures of your character', 'Gestos de tu personaje')), 'keyboard', Config.key or 'F3')

if Config.together ~= false then
    RegisterCommand('gestures_yes', function() Two.answer(true) end, false)
    RegisterKeyMapping('gestures_yes', Scarlett.read(T('Say yes to a gesture for two', 'Decir que sí a un gesto de dos')), 'keyboard', Config.together_key or 'Y')
end

local function explain()
    TriggerEvent('chat:addSuggestion', '/e', Scarlett.read(T('Your character sits, smokes, dances... Without a word, the menu', 'Tu personaje se sienta, fuma, baila... Sin palabra, el menú')),
        { { name = Scarlett.read(T('gesture', 'gesto')), help = Scarlett.read(T('sit, arms, smoke, dance, phone... or stop', 'sentarse, brazos, fumar, bailar, movil... o parar')) } })
end
AddEventHandler('chat:ready', explain)
explain()

-- ---------------------------------------------------------------- for other resources

exports('play', function(word)
    local g = find(tostring(word))
    return g ~= nil and play(g)
end)
exports('stop', function() stop() end)
exports('current', function() return now and now.gesture.id or nil end)
AddEventHandler('onClientResourceStop', function(name) if name == GetCurrentResourceName() then stop(true) end end)
