-- Scarlett Phone (Apache-2.0). It draws the phone and its icons. What each icon does belongs to the resource that added it.
--
-- For the resources, all of it on the side of the player:
--   exports['scarlett-phone']:AddApp({ id, label, icon, color, bar, picture, event })   an icon, here and in the phone of the game
--                                                                 picture: its drawing in the one of the game. Returns whether it was added
--   exports['scarlett-phone']:RemoveApp(id)
--   exports['scarlett-phone']:Back()                                      the application ends: the icons again
--   exports['scarlett-phone']:Close()                                     the application ends, and the phone goes away
--   event 'scarlett-phone:ready'     the phone has just started: add your icon now
--   event of the application         somebody touched the icon. It receives where to draw: { right, bottom, width, height }
--   event 'scarlett-phone:closed'    the phone went away by itself, with the id of the application that was on it
local HOME = nil
local apps = {}           -- in the order in which they came: { id, label, icon, color, bar, picture, event or command, owner }
local shown = false       -- whether the phone is on the screen
local inside = HOME       -- the application that is on it
local alone = false       -- it was touched in the phone of the game, and there it goes back

local language = Config.language == 'auto' and GetPlayerLanguage() or Config.language
local words = Texts[language] or Texts.en

-- The phone, and the hole that an application has: under the bar of the clock. Both in hundredths of the height of the screen (vh).
local frame = { right = Config.right, bottom = Config.bottom, height = Config.height, width = Config.height * 0.48, edge = 1.1, bar = 3.6 }
local hole = {
    right = frame.right + frame.edge, bottom = frame.bottom + frame.edge,
    width = frame.width - 2 * frame.edge, height = frame.height - 2 * frame.edge - frame.bar,
}

local function find(id) for i, app in ipairs(apps) do if app.id == id then return i, app end end end

-- The page never receives more than it draws.
local function paint()
    local icons = {}
    for i, app in ipairs(apps) do icons[i] = { id = app.id, label = app.label, icon = app.icon, color = app.color } end
    local _, app = find(inside)
    SendNUIMessage({
        type = 'phone', shown = shown, inside = inside ~= HOME, icons = icons, frame = frame, words = words, language = language,
        bar = app and app.bar, hour = GetClockHours(), minute = GetClockMinutes(),
    })
end

local function close()
    if not shown then return end
    local was = inside
    shown, inside, alone = false, HOME, false
    SetNuiFocus(false, false)
    paint()
    if was ~= HOME then TriggerEvent('scarlett-phone:closed', was) end
end

local function home()
    if not shown then return end
    if alone then return close() end
    inside = HOME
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

local function start(app)
    if app.command then
        close()
        return ExecuteCommand(app.command)
    end
    inside = app.id
    SetNuiFocus(false, false)  -- the keyboard and the mouse are for the page of the application now
    paint()
    TriggerEvent(app.event, hole)
end

local function touch(id)
    local _, app = find(id)
    if app and shown and inside == HOME then start(app) end
end

-- ---- the phone of the game ----
-- Our icons come with its own the next time that it is taken out. What the player touches there is opened here.
local MORE = 'scarlett-phone:more'
local game = Config.game or {}
local placed = {}  -- the icons that it has of ours

-- It takes 40 bytes, and reads orders between some signs.
local function short(label)
    label = label:gsub('[%c~<>]', '')
    while #label > 40 do label = label:sub(1, utf8.offset(label, -1) - 1) end
    return label
end

local function place()
    if game.icons == false or not ScarlettPhoneAdd then return end
    local _, out, room = ScarlettPhoneState()
    if out then return end  -- the player has it in the hand: when it is put away
    room = room or 2 + #(game.hide or {})  -- until it has been out once
    local want = {}
    -- With none yet, the icon is there too: it opens the phone of the screen, that says where they come from.
    if #apps > room or #apps == 0 then want[1] = { id = MORE, label = #apps == 0 and words.apps or words.more } end
    for i = 1, math.min(#apps, room - #want) do want[#want + 1] = apps[i] end
    for _, id in ipairs(placed) do ScarlettPhoneRemove(id) end
    placed = {}
    for _, app in ipairs(want) do
        local ok, done, why = pcall(ScarlettPhoneAdd, app.id, short(app.label), 'scarlett-phone:touched', app.picture)
        if ok and done then placed[#placed + 1] = app.id
        else print(("'%s' is not in the phone of the game: %s"):format(app.id, ok and why or done)) end
    end
end

AddEventHandler('scarlett:gamePhone', function(out) if not out then place() end end)
AddEventHandler('scarlett-phone:touched', function(id)
    if shown or IsNuiFocused() then return end
    if id == MORE then return open() end
    local _, app = find(id)
    if not app then return end
    if app.event then
        appear()
        alone = true
    end
    start(app)
end)

if ScarlettPhoneAdd and game.icons ~= false then
    for _, id in ipairs(game.hide or {}) do ScarlettPhoneHide(id, true) end
    for _, id in ipairs(game.lock or {}) do ScarlettPhoneLock(id, true) end
end

-- ---- the icons ----

local function text(value) return type(value) == 'string' and #value > 0 and value end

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
    apps[at or #apps + 1] = {
        id = app.id, label = app.label, icon = text(app.icon) or 'square', color = text(app.color) or '#5B6770',
        bar = text(app.bar) or '#20262B', picture = app.picture, event = app.event, command = app.command, owner = owner,
    }
    place()
    if shown then paint() end
    return true
end

local function remove(id)
    local at = find(id)
    if not at then return end
    table.remove(apps, at)
    if ScarlettPhoneRemove then ScarlettPhoneRemove(id) end  -- now, also if it is in the hand
    place()
    if inside == id then home() elseif shown then paint() end
end

exports('AddApp', function(app) return add(app, GetInvokingResource() or GetCurrentResourceName()) end)
exports('RemoveApp', remove)
exports('Back', home)
exports('Close', close)

RegisterNUICallback('touch', function(data, cb) cb(true) touch(data.id) end)
RegisterNUICallback('close', function(_, cb) cb(true) close() end)

-- Shift+Escape takes the control from any page. What is on the screen has to follow it.
AddEventHandler('scarlett:focusTaken', function(name)
    local _, app = find(inside)
    if name == GetCurrentResourceName() or (app and app.owner == name) then close() end
end)

-- The icons of a resource come and go with it, also the ones of config.lua.
local function shortcuts()
    for i, one in ipairs(Config.shortcuts or {}) do
        local id, on = 'shortcut-' .. i, not one.needs or GetResourceState(one.needs) == 'started'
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
    for i, one in ipairs(Config.shortcuts or {}) do if one.needs == name then remove('shortcut-' .. i) end end
end)

-- Two phones with the same key and the same order would open at once.
local other = GetResourceState('vimp-phone') ~= 'missing'
local command = other and 'apps' or 'phone'
if other then TriggerEvent('chat:addMessage', { args = { words.twice:format(command) } }) end
local told = false
RegisterCommand(command, function()
    if shown then return close() end
    if game.icons == false or game.both or not ScarlettPhoneAdd or not ScarlettPhoneState() then return open() end
    if told then return end  -- the key may be of another resource too: once is enough
    told = true
    TriggerEvent('chat:addMessage', { args = { words.there } })
end, false)
RegisterKeyMapping(command, words.key, 'keyboard', other and 'F6' or Config.key)

shortcuts()
TriggerEvent('scarlett-phone:ready')
place()
