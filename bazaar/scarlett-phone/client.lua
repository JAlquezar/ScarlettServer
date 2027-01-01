-- Scarlett Phone (Apache-2.0). It draws the phone and its icons. What each icon does belongs to the resource that added it.
--
-- For the resources, all of it on the side of the player:
--   exports['scarlett-phone']:AddApp({ id, label, icon, color, bar, picture, order, keys, event })   an icon, here and in the phone of the game
--                                                                 picture: its drawing in the one of the game: a PNG of your resource, as
--                                                                 'img/taxi.png', or one of the game. Without it, one that goes
--                                                                 with its icon. order: the lower ones go first, and without it, at the
--                                                                 end. keys: true if your page can be used with the arrows and Enter:
--                                                                 then the player can walk while it is open in the phone of the game.
--                                                                 Without it, it has a cursor. Returns whether it was added
--   exports['scarlett-phone']:Dot(id, many)                               how many new things there are in it: a number, or 0 for none
--   exports['scarlett-phone']:Open(id, about)                             from an application, another one. False if there is no such one
--   exports['scarlett-phone']:RemoveApp(id)
--   exports['scarlett-phone']:Back()                                      the application ends: the icons again
--   exports['scarlett-phone']:Close()                                     the application ends, and the phone goes away
--   event 'scarlett-phone:ready'     the phone has just started: add your icon now
--   event of the application         somebody touched the icon. It receives where to draw: { right, bottom, width, height, round }, in vh,
--                                    and what Open was told, if it was opened from another application.
--                                    keys = { back = 'R', pick = 'ENTER' } is also there if it is used while the player walks: these are
--                                    the names of the keys, to write them. Your page receives the arrows, Enter, and Escape for back, and
--                                    nothing else. While the player writes in a field, all the keyboard
--                                    It is the same when it was touched in the phone of the game: what is drawn there is seen in its screen
--   event 'scarlett-phone:closed'    the phone went away by itself, with the id of the application that was on it
local HOME = nil
local game = Config.game or {}
local apps = {}           -- as they are seen: { id, label, icon, color, bar, picture, order, keys, event or command, owner, dot }
local shown = false       -- whether the phone is on the screen
local inside = HOME       -- the application that is on it
local alone = false       -- it was touched in the phone of the game, and there it goes back
local inGame = false      -- what is drawn here is seen in the screen of the phone of the game, and nowhere else

local language = Config.language == 'auto' and GetPlayerLanguage() or Config.language
local words = Texts[language] or Texts.en

-- The phone, and the hole that an application has: under the bar of the clock. Both in hundredths of the height of the screen (vh).
local frame = { right = Config.right, bottom = Config.bottom, height = Config.height, width = Config.height * 0.48, edge = 1.1, bar = 3.6, round = 3.4 }
-- The same for the phone of the game: no edge, because it has its own, and the shape of its screen, 9 x 16, so that nothing is stretched.
local glass = { right = 4, bottom = 4, height = 34 * 16 / 9, width = 34, edge = 0, bar = 3.2, round = 0 }

-- In the phone of the game it is used as that phone: with its keys, and walking. 'setr scarlett_phone_walk off' in the server goes back to the
-- cursor. An old launcher does not know how to do it.
local function walks(app)
    return inGame and (app == nil or app.keys) and ScarlettPhoneKeys ~= nil and GetConvar('scarlett_phone_walk', 'on') ~= 'off'
end
local function keys(app)
    if not walks(app) then return end
    local back, pick = ScarlettPhoneKeys()
    return { back = back, pick = pick }
end

local function hole(app)
    local f = inGame and glass or frame
    return { right = f.right + f.edge, bottom = f.bottom + f.edge, width = f.width - 2 * f.edge, height = f.height - 2 * f.edge - f.bar, round = f.round, keys = keys(app) }
end

local function find(id) for i, app in ipairs(apps) do if app.id == id then return i, app end end end

-- The page never receives more than it draws.
local function paint()
    local icons = {}
    for i, app in ipairs(apps) do icons[i] = { id = app.id, label = app.label, icon = app.icon, color = app.color, dot = app.dot } end
    local _, app = find(inside)
    SendNUIMessage({
        type = 'phone', shown = shown, inside = inside ~= HOME, icons = icons, words = words, language = language,
        frame = inGame and glass or frame, glass = inGame,
        keys = keys(), bar = app and app.bar, hour = GetClockHours(), minute = GetClockMinutes(),
    })
end

-- What is drawn in that place of the screen is seen in the phone of the game, if the launcher can do it.
local why, waiting  -- the last reason that was told, and whether it is still being tried
local function enter(app)
    if game.inside == false or not ScarlettPhoneGlass then return end
    inGame = true
    local done, reason = ScarlettPhoneGlass(glass.right, glass.bottom, glass.width, glass.height, walks(app))
    inGame = done
    if not done and reason ~= why and not waiting then
        why = reason
        print(('the page is on the screen, and not in the phone of the game: %s'):format(reason))
    end
end

local function close()
    if not shown then return end
    local was = inside
    if inGame then ScarlettPhoneGlass() end
    shown, inside, alone, inGame = false, HOME, false, false
    SetNuiFocus(false, false)
    paint()
    if was ~= HOME then TriggerEvent('scarlett-phone:closed', was) end
end

local function home()
    if not shown then return end
    if alone then return close() end
    inside = HOME
    if inGame then enter() end  -- the application may have asked for the cursor
    SetNuiFocus(true, true)
    paint()
end

local function appear()
    shown = true
    CreateThread(function() while shown do Wait(2000) paint() end end)  -- the clock
end

local function open()
    if shown or IsNuiFocused() then return end  -- another page has the keyboard
    appear()
    home()
end

local function start(app, about)
    if app.command then
        close()
        return ExecuteCommand(app.command)
    end
    inside = app.id
    if inGame then enter(app) end
    SetNuiFocus(false, false)  -- the keyboard and the mouse are for the page of the application now
    paint()
    TriggerEvent(app.event, hole(app), about)
end

local function touch(id)
    local _, app = find(id)
    if app and shown and inside == HOME then start(app) end
end

-- From an application to another. The first one hears that it is not there any more, as when the phone goes away.
local function go(id, about)
    local _, app = find(id)
    if not shown or not app or not app.event or inside == id then return false end
    local was = inside
    inside = HOME
    if was ~= HOME then TriggerEvent('scarlett-phone:closed', was) end
    start(app, about)
    return true
end

-- ---- the phone of the game ----
-- Our icons come with its own the next time that it is taken out. What the player touches there is opened in its screen. If the launcher
-- cannot do it, it is opened on this one.
local MORE = 'scarlett-phone:more'
local placed = {}  -- the icons that it has of ours

-- Its own icons, as they were read in the game, build 1.0.2.1: these names, or their numbers, are the ones of 'hide', 'lock' and 'replaces'.
local ICONS = {
    settings = 0xA4FEB6F7, social = 0xC55F9698, houses = 0x67158214, weather = 0x5E18DE2B, news = 0x6EAF6B7D, snapmatic = 0x590C3B27, gallery = 0x1A7E17BC,
    fitness = 0x00945AD8, bank = 0x0C727881, camera = 0x25584DB6, contacts = 0xDAAF4950, taxi = 0xC703DB5F, scooter = 0xBB08193C, messages = 0xDE4C1007,
}
-- A name, a number or a list of them, as a list of numbers.
local function iconsOf(which, owner)
    local all = {}
    for _, one in ipairs(type(which) == 'table' and which or { which }) do
        local id = ICONS[one] or math.tointeger(tonumber(one))
        if id then all[#all + 1] = id else print(("%s: '%s' is not an icon of the phone of the game"):format(owner, one)) end
    end
    return all
end
local hidden = iconsOf(game.hide, 'config.lua')
local gone, many = {}, 0  -- the ones that nobody wants there now
-- The ones that were not there the last time that the game counted the room. One that comes back does it the next time that the phone is out.
local absent
local function size(set) local n = 0 for _ in pairs(set) do n = n + 1 end return n end

-- The ones of config.lua, and the ones that an application of ours replaces while it is there. 'setr scarlett_phone_game all' in the server
-- brings them all back.
local function hide()
    if not ScarlettPhoneHide or game.icons == false then return end
    local want, all = {}, 0
    if GetConvar('scarlett_phone_game', '') ~= 'all' then
        for _, id in ipairs(hidden) do want[id] = true end
        for _, app in ipairs(apps) do for _, id in ipairs(app.replaces) do want[id] = true end end
    end
    for id in pairs(gone) do if not want[id] then ScarlettPhoneHide(id, false) end end
    for id in pairs(want) do
        all = all + 1
        if not gone[id] then ScarlettPhoneHide(id, true) end
    end
    gone, many = want, all
    local _, out = ScarlettPhoneState()
    if not out then return end
    absent = absent or {}
    for id in pairs(gone) do absent[id] = true end
end

-- The drawings of the applications of the game, for the icons of html/app.js that go with them. The rest have the one of its settings.
-- They were read in the game, build 1.0.2.1.
local DRAWINGS = {
    car = 0xDA894B11C537CEA3, people = 0x904F71E17BE02FFC, flag = 0x45A89A7F0A26424B, chat = 0xCD6D915AFE40B53A, money = 0x16449CA7523986A1,
    group = 0xF697BDD61881D527, house = 0x60DED01BD56F4A89, sun = 0x45259314ED0862B0, news = 0x7B83E24910C3369E, camera = 0xC25D6A6B7CA1E49F,
    photos = 0xFBC21C2FEC307055, sport = 0x69DAF42E4BEC0869, gear = 0x6FC7906F07CE87BA,
}

-- It takes 40 bytes, and reads orders between some signs.
local function short(label)
    label = label:gsub('[%c~<>]', '')
    while #label > 40 do label = label:sub(1, utf8.offset(label, -1) - 1) end
    return label
end

-- The icon that opens the rest has the dot of any of them.
local function dots()
    if not ScarlettPhoneDot then return end
    local there, rest = {}, false
    for _, id in ipairs(placed) do there[id] = true end
    for _, app in ipairs(apps) do
        if there[app.id] then ScarlettPhoneDot(app.id, app.dot > 0) else rest = rest or app.dot > 0 end
    end
    if there[MORE] then ScarlettPhoneDot(MORE, rest) end
end

local function place()
    if game.icons == false or not ScarlettPhoneAdd then return end
    local _, out, room = ScarlettPhoneState()
    if out then return end  -- the player has it in the hand: when it is put away
    -- Until it has been out once there are two. The ones that went since then left theirs.
    room = room and math.max(1, room + many - (absent and size(absent) or many)) or 2 + many
    local want = {}
    -- With none yet, the icon is there too: it opens the phone of the screen, that says where they come from.
    if #apps > room or #apps == 0 then want[1] = { id = MORE, label = words.apps } end
    for i = 1, math.min(#apps, room - #want) do want[#want + 1] = apps[i] end
    for _, id in ipairs(placed) do ScarlettPhoneRemove(id) end
    placed = {}
    for _, app in ipairs(want) do
        local ok, done, why = pcall(ScarlettPhoneAdd, app.id, short(app.label), 'scarlett-phone:touched', app.picture)
        if ok and done then placed[#placed + 1] = app.id
        else print(("'%s' is not in the phone of the game: %s"):format(app.id, ok and why or done)) end
    end
    dots()
end

-- With 'whole' in config.lua, or 'setr scarlett_phone whole' in the server, our icons are on its screen from the moment that the player takes
-- it out. To go back from them shows the ones of the game: its camera is still there.
local out = false
local function whole() return (game.whole or GetConvar('scarlett_phone', '') == 'whole') and game.icons ~= false and game.inside ~= false end
local function fill()
    if not whole() or not ScarlettPhoneGlass or waiting then return end
    waiting = true
    CreateThread(function()
        -- Its screen is there some moments after the phone. In a call, or with its camera, it is left as it is.
        for _ = 1, 60 do
            if not out or shown or IsNuiFocused() then break end
            if GetMobilePhoneStateForPed(PlayerPedId()) == 9 then enter() end
            if inGame then
                appear()
                home()
                break
            end
            Wait(50)
        end
        waiting = false
    end)
end

AddEventHandler('scarlett:gamePhone', function(now)
    out = now
    if out then
        absent = {}
        for id in pairs(gone) do absent[id] = true end
        return fill()
    end
    if inGame then close() end  -- it was put away with a page in it
    place()
end)
AddEventHandler('scarlett-phone:touched', function(id)
    if shown or IsNuiFocused() then return end
    if id == MORE then
        inGame = true
        return open()
    end
    local _, app = find(id)
    if not app then return end
    if app.event then
        inGame = true
        appear()
        alone = true
    end
    start(app)
end)

if ScarlettPhoneAdd and game.icons ~= false then
    for _, id in ipairs(iconsOf(game.lock, 'config.lua')) do ScarlettPhoneLock(id, true) end
    hide()
    AddConvarChangeListener('scarlett_phone_game', function() hide() place() end)
end

-- ---- the icons ----

local dropShortcuts
local function text(value) return type(value) == 'string' and #value > 0 and value end

-- A PNG is of the resource that adds the icon.
local function drawing(app, owner)
    local own = text(app.picture)
    if own and own:lower():match('%.png$') and own:sub(1, 1) ~= '@' then return ('@%s/%s'):format(owner, own) end
    return app.picture or DRAWINGS[app.icon]
end

local function add(app, owner)
    if type(app) ~= 'table' or not (text(app.id) and text(app.label) and (text(app.event) or text(app.command))) then
        print(('%s: an application needs id, label and event'):format(owner))
        return false
    end
    local at, before = find(app.id)
    if before and before.owner ~= owner then
        print(("%s: '%s' is already an application of %s"):format(owner, app.id, before.owner))
        return false
    end
    if at then table.remove(apps, at) end
    local order, last = tonumber(app.order) or 100, #apps
    while last > 0 and apps[last].order > order do last = last - 1 end
    table.insert(apps, at and before.order == order and at or last + 1, {
        id = app.id, label = app.label, icon = text(app.icon) or 'square', color = text(app.color) or '#5B6770',
        bar = text(app.bar) or '#20262B', picture = drawing(app, owner), event = app.event, command = app.command, owner = owner,
        order = order, keys = app.keys == true, dot = before and before.dot or 0, replaces = iconsOf(app.replaces, owner),
    })
    hide()
    if owner ~= GetCurrentResourceName() then dropShortcuts(owner) end
    place()
    if shown then paint() end
    return true
end

local function remove(id)
    local at = find(id)
    if not at then return end
    table.remove(apps, at)
    if ScarlettPhoneRemove then ScarlettPhoneRemove(id) end  -- now, also if it is in the hand
    hide()
    place()
    if inside == id then home() elseif shown then paint() end
end

-- The groups and the races had an icon from config.lua before they had their own page, and the owner may still have that file.
function dropShortcuts(resource)
    for i, one in ipairs(Config.shortcuts or {}) do if one.needs == resource then remove('shortcut-' .. i) end end
end

exports('AddApp', function(app) return add(app, GetInvokingResource() or GetCurrentResourceName()) end)
exports('RemoveApp', remove)
exports('Back', home)
exports('Close', close)
exports('Open', go)
exports('Dot', function(id, many)
    local _, app = find(id)
    many = many == true and 1 or math.tointeger(tonumber(many)) or 0
    if not app or app.dot == many then return end
    app.dot = many
    dots()
    if shown then paint() end
end)

RegisterNUICallback('touch', function(data, cb) cb(true) touch(data.id) end)
RegisterNUICallback('close', function(_, cb) cb(true) close() end)

-- Shift+Escape takes the control from any page. What is on the screen has to follow it.
AddEventHandler('scarlett:focusTaken', function(name)
    local _, app = find(inside)
    if name == GetCurrentResourceName() or (app and app.owner == name) then close() end
end)

-- The icons of a resource come and go with it, also the ones of config.lua.
local function hasOwn(resource) for _, app in ipairs(apps) do if app.owner == resource then return true end end return false end
local function shortcuts()
    for i, one in ipairs(Config.shortcuts or {}) do
        local id, on = 'shortcut-' .. i, not one.needs or (GetResourceState(one.needs) == 'started' and not hasOwn(one.needs))
        if on and not find(id) then
            local label = type(one.label) == 'table' and (one.label[language] or one.label.en) or one.label
            add({ id = id, label = label, icon = one.icon, color = one.color, command = one.command }, GetCurrentResourceName())
        elseif not on then
            remove(id)
        end
    end
end
AddEventHandler('onClientResourceStart', shortcuts)
AddEventHandler('onClientResourceStop', function(name)
    if name == GetCurrentResourceName() then return close() end
    for i = #apps, 1, -1 do if apps[i] and apps[i].owner == name then remove(apps[i].id) end end
    dropShortcuts(name)
end)

-- Two phones with the same order would open at once. These are the ones that open with /phone.
local other
for _, name in ipairs({ 'vimp-phone', 'qb-phone', 'npwd', 'lb-phone', 'qs-smartphone', 'gksphone' }) do
    if GetResourceState(name) ~= 'missing' then other = name break end
end
local command = other and 'apps' or 'phone'
if other then TriggerEvent('chat:addMessage', { args = { words.twice:format(other, command) } }) end
local told = false
-- Whether the phone that is drawn on the screen is for something: the one of the game cannot have our icons, or the owner wants the two.
local function needed() return game.icons == false or game.both == true or not ScarlettPhoneAdd or not ScarlettPhoneState() end
RegisterCommand(command, function()
    if shown then return close() end
    if needed() then return open() end
    if told then return end  -- the key may be of another resource too: once is enough
    told = true
    TriggerEvent('chat:addMessage', { args = { words.there } })
end, false)
TriggerEvent('chat:addSuggestion', '/' .. command, words.key)
-- M was its key until 1.11, and the config.lua of many servers still says it. In this game it is the one of the map, that pauses it.
local key = type(Config.key) == 'string' and Config.key or 'auto'
if key:lower() == 'auto' or key:upper() == 'M' then key = needed() and 'F6' or '' end
RegisterKeyMapping(command, words.key, 'keyboard', other and 'F6' or key)

shortcuts()
TriggerEvent('scarlett-phone:ready')
place()
