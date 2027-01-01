-- Scarlett Lab (Apache-2.0). Puts in front of the player what has to be looked at, and takes it away afterwards.
local now  -- the test that is on: { id, tidy = { function, ... } }, and for a function also on(), later(undo) and wait(ms)

local function text(key, ...)
    local language = Config.language == 'auto' and GetPlayerLanguage() or Config.language
    return ((Texts[language] or Texts.en)[key] or Texts.en[key] or key):format(...)
end

local function say(what) TriggerEvent('chat:addMessage', { args = { text('title'), what } }) end

RegisterNetEvent('scarlett-lab:tell', function(key, ...) say(text(key, ...)) end)

-- The chat says it, and the server writes it in the report.
local function note(test, key, words)
    if now ~= test then return end
    say(text('noted', text(key, words)))
    print(('%s: %s'):format(test.id, text(key, words)))
    TriggerServerEvent('scarlett-lab:note', test.id, key, words)
end

-- Something to undo when the test ends. If it is already over, now.
local function later(test, undo) if now == test then test.tidy[#test.tidy + 1] = undo else undo() end end

local function stop()
    local test = now
    now = nil
    for _, undo in ipairs(test and test.tidy or {}) do
        local ok, why = pcall(undo)
        if not ok then print(('%s could not be tidied: %s'):format(test.id, tostring(why))) end
    end
end

local function ahead(meters)
    local at, side = GetEntityCoords(PlayerPedId()), math.rad(GetEntityHeading(PlayerPedId()))
    return at.x - math.sin(side) * meters, at.y + math.cos(side) * meters, at.z
end

local shows = {}

function shows.draw(test)
    while now == test do
        DrawVimpRect(660, 120, 600, 90, 0x10141C, 0.85)
        DrawVimpText('SCARLETT', 960, 140, 44, 'plain', 0xFFFFFF, 1, 1)
        Wait(0)
    end
end

function shows.map(test)
    -- A shop with its name, green, and the way to it. Around it, a red area.
    local at = ahead(60.0)
    local mark, area = AddBlipForCoord(at), AddBlipForRadius(at, 40.0)
    SetBlipSprite(mark, 52)
    SetBlipColour(mark, 2)
    SetBlipColour(area, 1)
    BeginTextCommandSetBlipName('STRING')
    AddTextComponentSubstringPlayerName('Scarlett')
    EndTextCommandSetBlipName(mark)
    SetBlipRoute(mark, true)
    later(test, function() RemoveBlip(mark) RemoveBlip(area) end)
end

function shows.ground(test)
    -- Three circles and an arrow that the game draws, one that is drawn over the picture because its colour is ours, and a point of a race.
    local side = math.rad(GetEntityHeading(PlayerPedId()))
    local rightX, rightY = math.cos(side), math.sin(side)
    local x, y, z = ahead(6.0)
    local point = CreateCheckpoint and { ahead(30.0) }
    point = point and CreateCheckpoint(0, point[1], point[2], point[3] - 1.0, 0.0, 0.0, 0.0, 5.0, 255, 205, 90, 200, 0) or 0
    later(test, function() if point ~= 0 then DeleteCheckpoint(point) end end)
    if point == 0 then note(test, 'ground_point') end
    local circles = { { 255, 0, 0, 1.0 }, { 90, 215, 110, 1.5 }, { 70, 140, 255, 2.0 }, { 255, 134, 180, 1.5 } }
    while now == test do
        for i, c in ipairs(circles) do
            local off = (i - 2.5) * 3.0
            DrawMarker(1, x + rightX * off, y + rightY * off, z - 1.0, 0.0, 0.0, 0.0, 0.0, 0.0, 0.0, c[4], c[4], 0.5, c[1], c[2], c[3], 160, false, false, 2, false)
        end
        DrawMarker(2, x, y, z + 1.0, 0.0, 0.0, 0.0, 0.0, 0.0, 0.0, 0.6, 0.6, 0.6, 250, 205, 70, 200, false, false, 2, false)
        Wait(0)
    end
end

function shows.notice(test)
    if not ScarlettGameNotice then return note(test, 'notice_old') end
    local came = {}
    for _, kind in ipairs({ 'big', 'band', 'card', 'tip', 'line' }) do
        if now ~= test then return end
        if ScarlettGameNotice(kind, 'Scarlett: ' .. kind, text('notice_line'), 4.0) then came[#came + 1] = kind end
        Wait(6000)
    end
    if now == test then note(test, 'notice_came', #came > 0 and table.concat(came, ', ') or '-') end
end

function shows.gesture(test)
    local me, came = PlayerPedId(), {}
    local function seen(name, is, done)
        local from = GetGameTimer()
        while now == test and GetGameTimer() - from < 7000 do
            if not came[name] and is() then came[name], came[#came + 1] = true, name end
            Wait(100)
        end
        done()
    end
    for _, one in ipairs({ { 'sit', 0xA1D77BBF }, { 'smoke', 0x53C5566F }, { 'phone', 0x924F0761 } }) do
        if now ~= test then break end
        TaskStartScenarioInPlaceHash(me, one[2], -1, true)
        seen(one[1], function() return IsPedUsingScenarioHash(me, one[2]) end, function() ClearPedTasks(me, false) end)
    end
    if now == test and ScarlettPlayClip then
        local set, clip, from = 'ambient@iteminteraction@cellphone@lh@portrait@hud', 'texting_portrait', GetGameTimer()
        RequestAnimDict(set)
        while not HasAnimDictLoaded(set) and GetGameTimer() - from < 4000 do Wait(0) end
        if ScarlettPlayClip(me, set, clip, 49) then seen('clip', function() return IsEntityPlayingAnim(me, set, clip, 3) end, function() ClearPedTasks(me, false) end) end
    end
    if now == test then note(test, 'gesture_came', #came > 0 and table.concat(came, ', ') or '-') end
end

local function page(open)
    SendNUIMessage({ open = open, title = text('title'), words = text('page'), button = text('yes') })
    SetNuiFocus(open, open)
end

function shows.page(test)
    page(true)
    later(test, function() page(false) end)
end

RegisterNUICallback('pressed', function(_, cb)
    cb(true)
    page(false)
    if now and now.id == 'page' then note(now, 'page_pressed') end
end)

AddEventHandler('scarlett:focusTaken', function(name)
    if name ~= GetCurrentResourceName() then return end
    page(false)
    if now and now.id == 'page' then note(now, 'page_taken') end
end)

RegisterCommand('lab-key', function() if now and now.id == 'key' then note(now, 'key_came') end end, false)
RegisterKeyMapping('lab-key', 'Scarlett Lab', 'keyboard', 'F7')

-- There are many functions: answering each one in the chat is slow.
for _, key in ipairs({ { 'yes', 'PAGEDOWN' }, { 'no', 'PAGEUP' } }) do
    RegisterCommand('lab-' .. key[1], function() if now then ExecuteCommand('lab ' .. key[1]) end end, false)
    RegisterKeyMapping('lab-' .. key[1], ('%s: %s'):format(text('title'), text(key[1])), 'keyboard', key[2])
end

local function made(test, entity, failed)
    if entity == 0 then return note(test, failed) end
    later(test, function() if DoesEntityExist(entity) then DeleteEntity(entity) end end)
end

function shows.thing(test)
    local x, y, z = ahead(2.0)
    made(test, CreateObject(Config.thing, x, y, z, false, false, false), 'thing_failed')
end

function shows.person(test)
    local x, y, z = ahead(3.0)
    made(test, CreatePed(4, GetEntityModel(PlayerPedId()), x, y, z, GetEntityHeading(PlayerPedId()) + 180.0, false, false), 'person_failed')
end

function shows.clothes(test)
    local worn, all, some, styles = GetPlayerOutfit(), {}, {}, {}
    for i, piece in ipairs(worn) do
        all[i], styles[i] = piece.hash, piece.variant
        if i < #worn then some[i] = piece.hash end
    end
    if #worn < 2 then return note(test, 'no_clothes') end
    later(test, function() SetPlayerOutfit(all, styles) end)
    SetPlayerOutfit(some, { table.unpack(styles, 1, #some) })
    Wait(6000)
    if now == test then SetPlayerOutfit(all, styles) end
end

function shows.zone(test)
    local x, y, z = ahead(8.0)
    test.zone = CreateColshapeSphere(x, y, z, 4.0)
    later(test, function() DeleteColshape(test.zone) end)
end

-- An icon of ours in the phone of the game.
AddEventHandler('scarlett-lab:touched', function() if now and (now.id == 'apps' or now.id == 'icons') then note(now, 'apps_touched') end end)

local function app(test, dot)
    if not ScarlettPhoneAdd then return note(test, 'apps_failed', 'this launcher is older than the test') end
    local ready, _, _, words = ScarlettPhoneState()
    if not ready then return note(test, 'apps_failed', words) end
    later(test, function() ScarlettPhoneRemove('lab') end)
    local ok, why = ScarlettPhoneAdd('lab', 'SCARLETT', 'scarlett-lab:touched', nil, dot)
    if not ok then return note(test, 'apps_failed', why) end
    return true
end

local function phoneOut(test)
    while now == test do
        local _, out = ScarlettPhoneState()
        if out then
            Wait(1500)  -- its icons come a little later, and their names one after another
            return now == test
        end
        Wait(200)
    end
end

function shows.apps(test)
    if not app(test, true) or not phoneOut(test) then return end
    local _, _, _, words = ScarlettPhoneState()
    note(test, 'apps_info', words)
end

function shows.icons(test)
    if not app(test, false) or not phoneOut(test) then return end
    local first, second = table.unpack(ScarlettPhoneIcons())
    if not second then return note(test, 'apps_failed', 'its icons are not known') end
    later(test, function()
        ScarlettPhoneHide(first.id, false)
        ScarlettPhoneLock(second.id, false)
    end)
    ScarlettPhoneHide(first.id, true)
    ScarlettPhoneLock(second.id, true)
    local function named(icon) return ('%s (0x%08X)'):format(icon.name, icon.id) end
    note(test, 'apps_gone', named(first))
    note(test, 'apps_locked', named(second))
end

-- The phone of the game, one step more in each test: if something fails, it is known where.
local function phone(test)
    local ok, why = Phone.open()
    later(test, Phone.close)
    if not ok then return note(test, 'phone_failed', why) end
    Wait(4000)
    Phone.raise()
    Wait(1500)
    return now == test
end

local function screen(test)
    local ok, words = Phone.screen()
    note(test, ok and 'phone_info' or 'phone_failed', words)
    return ok
end

function shows.phone(test) if phone(test) then note(test, 'phone_info', Phone.state()) end end

function shows.screen(test) if phone(test) then screen(test) end end

function shows.picture(test)
    if not phone(test) then return end
    local ok, why = Phone.paint(0)
    if not ok then return note(test, 'phone_failed', why) end
    Wait(500)
    if not screen(test) then return end
    local seconds = 0
    while now == test do
        seconds = seconds + 1
        Phone.paint(seconds)
        if seconds == 10 then
            local _, words = ScarlettScreenState()
            note(test, 'phone_info', words)
        end
        Wait(1000)
    end
end

AddEventHandler('onColshapeEnter', function(zone) if now and now.zone == zone then note(now, 'zone_in') end end)
AddEventHandler('onColshapeExit', function(zone) if now and now.zone == zone then note(now, 'zone_out') end end)

RegisterNetEvent('scarlett-lab:show', function(at, of, id)
    stop()
    if not id then return end
    local test = { id = id, tidy = {} }
    now = test
    local look = LookOf[id]
    local spanish = (Config.language == 'auto' and GetPlayerLanguage() or Config.language) == 'es'
    say(text('test', at, of, look and ('%s. %s'):format(table.concat(look.functions, ', '), spanish and look.es or look.en) or text(id)))
    say(text(look and 'answer_keys' or 'answer'))
    local run = shows[id]
    if look and look.side == 'client' then
        run = LookRun[look.functions[1]]
        function test.on() return now == test end
        function test.later(undo) later(test, undo) end
        function test.wait(ms)
            local till = GetGameTimer() + ms
            while now == test and GetGameTimer() < till do Wait(50) end
            return now == test
        end
    end
    if not run then return end
    CreateThread(function()
        local ok, why = pcall(run, test)
        if not ok then note(test, 'failed', tostring(why):sub(1, 200)) end
    end)
end)

-- The report is in the server. This leaves the answers also in the log of the player.
RegisterNetEvent('scarlett-lab:answered', function(id, result, words) print(('%s: %s %s'):format(id, result, words)) end)

AddEventHandler('onClientResourceStop', function(name) if name == GetCurrentResourceName() then stop() end end)
