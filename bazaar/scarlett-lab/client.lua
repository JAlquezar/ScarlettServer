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

-- The buttons of the game itself: one in the corner, and one that stands in front of the player.
function shows.button(test)
    if not ScarlettPrompt then return note(test, 'button_old') end
    local place = GetOffsetFromEntityInWorldCoords(PlayerPedId(), 0.0, 1.5, 0.3)
    local asked = { corner = ScarlettPrompt(text('button_corner')), place = ScarlettPrompt(text('button_place'), place) }
    local came = {}
    for _, name in ipairs({ 'corner', 'place' }) do came[#came + 1] = name .. (asked[name] and ' +' or ' -') end
    note(test, 'button_came', table.concat(came, ', '))
    while now == test do
        for name, id in pairs(asked) do
            if id and ScarlettPromptPressed(id) then note(test, 'button_pressed', name) end
        end
        Wait(0)
    end
    for _, id in pairs(asked) do if id then ScarlettRemovePrompt(id) end end
end

-- The list of the game itself: first in the middle of the screen, and standing in front of the player after the first row is taken.
function shows.rows(test)
    if not ScarlettGameList then return note(test, 'button_old') end
    local rows = { text('rows_one'), text('rows_two'), text('rows_three') }
    if not ScarlettGameList(rows, 2) then return note(test, 'rows_no') end
    local stands = false
    while now == test do
        local took = ScarlettGameListAnswer()
        if took then note(test, 'rows_took', rows[took]) end
        if took and not stands then
            stands = true
            ScarlettGameList(rows, 1, GetOffsetFromEntityInWorldCoords(PlayerPedId(), 0.0, 1.5, 0.3))
        elseif took == false then
            note(test, 'rows_back')
        end
        Wait(0)
    end
    ScarlettGameList()
end

-- A movement of a file, made outside of the game: twice, and the second time only from the waist up, so that the player can walk meanwhile.
function shows.motion(test)
    if not ScarlettPlayMotion then return note(test, 'button_old') end
    local file, from, is = 'motions/check.bvh', GetGameTimer()
    repeat
        is = ScarlettMotion(file)
        Wait(0)
    until is ~= nil or now ~= test or GetGameTimer() - from > 8000
    if now ~= test then return end
    if not is then return note(test, 'motion_no') end
    local me = PlayerPedId()
    later(test, function() ScarlettStopMotion(me, 200) end)
    for _, only in ipairs({ 'all', 'upper' }) do
        if not ScarlettPlayMotion(me, file, { only = only ~= 'all' and only or nil }) then return note(test, 'motion_no') end
        note(test, 'motion_came', only)
        Wait(300)
        while now == test and ScarlettMotionNow(me) do Wait(50) end
        if now ~= test then return end
        Wait(1200)
    end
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

-- A map of objects, as the ones that a resource carries in a file. The last line is wrong on purpose.
function shows.postals(test)
    local near = exports['scarlett-postals']:NearestPostal()
    local _, squares = (ScarlettGetStreetGrid and ScarlettGetStreetGrid(-11776, -10240, 512, 45, 50) or ''):gsub('[^0]', '')
    note(test, 'postals_info', ('%s, %d squares with streets'):format(near and near.code or 'none', squares))
end

function shows.places(test)
    if not ScarlettMapPut then return note(test, 'places_failed', 'this launcher is older than the test') end
    local side, lines = GetEntityHeading(PlayerPedId()), { 'scarlett-map 1' }
    local function put(what, meters, right, up, rest)
        local x, y, z = ahead(meters)
        local a = math.rad(side)
        lines[#lines + 1] = ('%s %.2f %.2f %.2f %s'):format(what, x + math.cos(a) * right, y + math.sin(a) * right, z - 1.0 + up, rest)
    end
    for i = 0, 2 do put('object prop_am_roadcone_01a', 4.0, (i - 1) * 1.5, 0.0, '') end
    put('object prop_am_bench_01a', 6.0, -2.0, 0.0, ('heading %.1f'):format(side % 360.0))
    put('object prop_am_crate_wood_01a', 6.0, 2.0, 0.0, 'solid no')
    put('light', 5.0, -2.0, 2.0, 'color 255 60 40 range 8 power 8')
    put('light', 5.0, 2.0, 2.0, 'color 60 90 255 range 8 power 8')
    put('object there_is_no_such_thing', 5.0, 0.0, 0.0, '')
    later(test, function() ScarlettMapRemove('lab') end)
    local ok, why = ScarlettMapPut('lab', table.concat(lines, '\n'))
    if not ok then return note(test, 'places_failed', why) end
    Wait(4000)
    note(test, 'places_info', ('%d of %d, %d of %d'):format(ScarlettMapState()))
end

-- Three models of this resource: the script puts the arrow, and a map has the cube and the ramp.
function shows.model(test)
    local arrow = GetHashKey('lab_arrow')
    if not ScarlettMapPut or not IsModelInCdimage(arrow) then return note(test, 'model_failed', 'this launcher is older than the test, or its models are off: /models') end
    local start, side = GetGameTimer(), GetEntityHeading(PlayerPedId())
    RequestModel(arrow)
    while now == test and not HasModelLoaded(arrow) and GetGameTimer() - start < 25000 do Wait(50) end
    if now ~= test then return end
    if not HasModelLoaded(arrow) then return note(test, 'model_failed', 'it did not come. The log of this player says why, in the lines of "models"') end
    local ms = GetGameTimer() - start
    local x, y, z = ahead(4.0)
    local object = CreateObject(arrow, x, y, z - 1.0, false, false, false)
    SetModelAsNoLongerNeeded(arrow)
    if object == 0 then return note(test, 'model_failed', 'its object was not created') end
    later(test, function() if DoesEntityExist(object) then DeleteEntity(object) end end)
    SetEntityCoordsNoOffset(object, x, y, z - 1.0, false, false, false)
    SetEntityHeading(object, side)
    FreezeEntityPosition(object, true)
    local a = math.rad(side)
    later(test, function() ScarlettMapRemove('lab-model') end)
    local function beside(name, right) return ('object %s %.2f %.2f %.2f heading %.1f'):format(name, x + math.cos(a) * right, y + math.sin(a) * right, z - 1.0, side % 360.0) end
    ScarlettMapPut('lab-model', table.concat({ 'scarlett-map 1', beside('lab_cube', 2.5), beside('lab_ramp', -3.5) }, '\n'))
    Wait(6000)
    note(test, 'model_info', ('the arrow in %d ms, %d of %d of the map'):format(ms, ScarlettMapState()))
end

-- What is in the middle of the view goes away, and comes back with the next test.
function shows.piece(test)
    if not ScarlettPieceInFront then return note(test, 'piece_none', 'this launcher is older than the test') end
    Wait(8000)
    if now ~= test then return end
    local model, at, size = ScarlettPieceInFront(30.0)
    if not model then return note(test, 'piece_none', '') end
    local said = ('%s, %.1f x %.1f x %.1f'):format(model, size.x, size.y, size.z)
    if math.max(size.x, size.y, size.z) > 40.0 then return note(test, 'piece_big', said) end
    CreateModelHide(at.x, at.y, at.z, 0.5, tonumber(model), false)
    later(test, function() RemoveModelHide(at.x, at.y, at.z, 0.5, tonumber(model), false) end)
    note(test, 'piece_info', said)
end

-- A bell that goes around the player, and then far away.
function shows.sound(test)
    if not ScarlettPlaySound then return note(test, 'sound_failed', 'this launcher is older than the test') end
    local me = GetEntityCoords(PlayerPedId())
    local a = math.rad(GetEntityHeading(PlayerPedId()))
    local function around(right, front) return vector3(me.x + math.cos(a) * right - math.sin(a) * front, me.y + math.sin(a) * right + math.cos(a) * front, me.z) end
    local bell = ScarlettPlaySound('sounds/bell.wav', { at = around(6.0, 0.0), range = 40.0, loop = true })
    if not bell then return note(test, 'sound_failed', '') end
    later(test, function() ScarlettStopSound(bell, 200) end)
    Wait(500)
    local state = ScarlettSoundState(bell)
    note(test, state and 'sound_info' or 'sound_failed', state and ('%s, %.1f s, %s'):format(state.state, state.length, state.heard and 'heard' or 'not heard') or '')
    for _, place in ipairs({ { 6.0, 0.0 }, { 0.0, 6.0 }, { -6.0, 0.0 }, { 0.0, 30.0 } }) do
        ScarlettChangeSound(bell, { at = around(place[1], place[2]) })
        Wait(3000)
        if now ~= test then return end
    end
end

-- A photo of the game, in the corner of the screen. The page that shows it must not be in it.
function shows.photo(test)
    if not ScarlettTakePhoto then return note(test, 'photo_failed', 'this launcher is older than the test') end
    Wait(600)
    local number, why = ScarlettTakePhoto({ width = 960, quality = 0.8 })
    local photo
    while number and not photo do Wait(0) photo = ScarlettPhoto(number, 'uri') end
    if now ~= test then return end
    if not photo or not photo.data then return note(test, 'photo_failed', why or photo.why) end
    SendNUIMessage({ photo = photo.data })
    later(test, function() SendNUIMessage({ photo = false }) end)
    note(test, 'photo_info', ('%d x %d, %d KB'):format(photo.width, photo.height, #photo.data * 3 // 4096))
end

-- A page of this resource on the screen of an object: a phone of the game, that turns in the air so that its screen is seen whatever side it has.
function shows.board(test)
    if not ScarlettDuiOnObject then return note(test, 'board_failed', 'this launcher is older than the test') end
    local model = 0x27FF07A669B198F4
    RequestModel(model)
    for _ = 1, 100 do if HasModelLoaded(model) then break end Wait(50) end
    local x, y, z = ahead(0.9)
    local object = CreateObject(model, x, y, z + 0.5, false, false, false)
    SetModelAsNoLongerNeeded(model)
    if object == 0 then return note(test, 'board_failed', 'its model does not load') end
    FreezeEntityPosition(object, true)
    local page = CreateDui('html/board.html', 542, 1174)
    later(test, function()  -- the page before its object
        DestroyDui(page)
        if DoesEntityExist(object) then DeleteEntity(object) end
    end)
    local on, why
    for _ = 1, 100 do
        on, why = ScarlettDuiOnObject(page, object)
        if on or now ~= test then break end
        Wait(50)
    end
    if now ~= test then return end
    if not on then return note(test, 'board_failed', why) end
    SendDuiMessage(page, json.encode({ words = text('board_words') }))
    local start, told = GetGameTimer(), false
    while now == test do
        local ms = GetGameTimer() - start
        SetEntityRotation(object, ms // 8000 % 2 == 0 and 0.0 or 90.0, 0.0, ms * 0.045 % 360.0, 2, true)
        if not told and ms > 9000 then
            told = true
            local s = ScarlettDuiState(page)
            note(test, 'board_info', ('near %s, page %s, drawn %d'):format(s.near, s.loaded, s.drawn))
        end
        Wait(0)
    end
end

-- A drawing of this resource in an icon of the phone, and its shape in a mark of the map.
function shows.drawing(test)
    local x, y, z = ahead(30.0)
    local mark = AddBlipForCoord(x, y, z)
    SetBlipSprite(mark, 'drawings/star.png')
    SetBlipColour(mark, 5)
    local added = ScarlettPhoneAdd and ScarlettPhoneAdd('star', 'Star', 'scarlett-lab:star', 'drawings/star.png')
    later(test, function()
        RemoveBlip(mark)
        if ScarlettPhoneAdd then ScarlettPhoneRemove('star') end
    end)
    Wait(1500)
    if now ~= test then return end
    note(test, 'drawing_info', ('mark %s, icon %s'):format(GetBlipSprite(mark), added and 'asked' or 'no'))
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
    local language = Config.language == 'auto' and GetPlayerLanguage() or Config.language
    say(text('test', at, of, look and ('%s. %s'):format(table.concat(look.functions, ', '), look[language] or look.en) or text(id)))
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

-- ---- the clothes, for whoever writes the table of ScarlettSetClothesNumbers

local BASE = GetHashKey('base') & 0xFFFFFFFF  -- the look that a piece has when nobody says another one
local ROWS = 24

local function hex(number) return ('0x%08X'):format(number & 0xFFFFFFFF) end

-- As it goes in the table. A piece without a number has a question mark: the owner chooses one.
local function row(piece, category)
    local is, look = hex(piece.hash), (piece.variant or BASE) & 0xFFFFFFFF
    if look ~= 0 and look ~= BASE then is = ('{ item = %s, variant = %s }'):format(is, hex(look)) end
    if not piece.component and not piece.prop then return ('%s: %s'):format(category, text('clothes_nowhere', is)) end
    return ('%s: %s[%d][%s] = %s'):format(category, piece.component and 'components' or 'props', piece.component or piece.prop, piece.drawable or '?', is)
end

-- The chat takes ten lines in a second, and each one is short.
local function slowly(lines)
    for i, line in ipairs(lines) do
        if i > 1 and i % 8 == 1 then Wait(1100) end
        say(line)
    end
end

-- The chat has the first ones, and the log of the player has them all.
local function rows(list, category)
    local lines = {}
    for i, piece in ipairs(list) do
        local line = row(piece, category or piece.category or '?')
        print(line)
        if i <= ROWS then lines[i] = line end
    end
    if #list > ROWS then lines[#lines + 1] = text('clothes_more', #list - ROWS) end
    return lines
end

-- All the categories, in lines that fit in the chat.
local function categories(first, kinds)
    local lines, line = { first }, ''
    for _, kind in ipairs(kinds) do
        local name = ('%s (%d)'):format(kind.category, kind.count)
        if #line + #name > 180 then lines[#lines + 1], line = line, '' end
        line = line == '' and name or line .. ', ' .. name
    end
    lines[#lines + 1] = line
    return lines
end

RegisterNetEvent('scarlett-lab:clothes', function(which, number)
    if not ScarlettGetClothes then return say(text('clothes_old')) end
    local kinds, known = ScarlettGetClothes(), false
    if not kinds then return say(text('clothes_wait')) end
    for _, kind in ipairs(kinds) do known = known or kind.category == which end
    if which == '' then
        slowly(rows(ScarlettGetClothes('worn')))
        Wait(1100)
        return slowly(categories(text('clothes_kinds'), kinds))
    end
    if not known then return slowly(categories(text('clothes_unknown', which), kinds)) end
    local list = ScarlettGetClothes(which)
    if number == '' then return slowly(rows(list, which)) end
    for _, piece in ipairs(list) do
        if piece.drawable == tonumber(number) then
            if piece.component then SetPedComponentVariation(PlayerPedId(), piece.component, piece.drawable, 0, 0)
            else SetPedPropIndex(PlayerPedId(), piece.prop, piece.drawable, 0, true) end
            return slowly(rows({ piece }, which))
        end
    end
    say(text('clothes_no_number', number, which, list[1].drawable, list[#list].drawable))
end)

-- The report is in the server. This leaves the answers also in the log of the player.
RegisterNetEvent('scarlett-lab:answered', function(id, result, words) print(('%s: %s %s'):format(id, result, words)) end)

AddEventHandler('onClientResourceStop', function(name) if name == GetCurrentResourceName() then stop() end end)
