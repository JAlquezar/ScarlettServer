-- Scarlett Phone (Apache-2.0). It draws the phone and its icons. What each icon does belongs to the resource that added it.
--
-- For the resources, all of it on the side of the player:
--   exports['scarlett-phone']:AddApp({ id, label, icon, color, bar, event })   an icon. Returns whether it was added
--   exports['scarlett-phone']:RemoveApp(id)
--   exports['scarlett-phone']:Back()                                      the application ends: the icons again
--   exports['scarlett-phone']:Close()                                     the application ends, and the phone goes away
--   event 'scarlett-phone:ready'     the phone has just started: add your icon now
--   event of the application         somebody touched the icon. It receives where to draw: { right, bottom, width, height }
--   event 'scarlett-phone:closed'    the phone went away by itself, with the id of the application that was on it
local HOME = nil
local apps = {}           -- in the order in which they came: { id, label, icon, color, bar, event or command, owner }
local shown = false       -- whether the phone is on the screen
local inside = HOME       -- the application that is on it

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
    shown, inside = false, HOME
    SetNuiFocus(false, false)
    paint()
    if was ~= HOME then TriggerEvent('scarlett-phone:closed', was) end
end

local function home()
    if not shown then return end
    inside = HOME
    SetNuiFocus(true, true)
    paint()
end

local function open()
    if shown or IsNuiFocused() then return end  -- another page has the keyboard
    shown = true
    home()
    CreateThread(function() while shown do Wait(2000) paint() end end)  -- the clock
end

local function touch(id)
    local _, app = find(id)
    if not app or not shown or inside ~= HOME then return end
    if app.command then
        close()
        return ExecuteCommand(app.command)
    end
    inside = id
    SetNuiFocus(false, false)  -- the keyboard and the mouse are for the page of the application now
    paint()
    TriggerEvent(app.event, hole)
end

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
        bar = text(app.bar) or '#20262B', event = app.event, command = app.command, owner = owner,
    }
    if shown then paint() end
    return true
end

local function remove(id)
    local at = find(id)
    if not at then return end
    table.remove(apps, at)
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
RegisterCommand(command, function() if shown then close() else open() end end, false)
RegisterKeyMapping(command, words.key, 'keyboard', other and 'F6' or Config.key)

shortcuts()
TriggerEvent('scarlett-phone:ready')
