-- The character of this player (Apache-2.0): the place, the camera, the body and the clothes. The page chooses, and here the game does it.
-- Whoever is here can always leave: if the page dies, the player dies or somebody takes the control, they go back to where they were.
local ME = GetCurrentResourceName()
local WORDS = Texts[GetPlayerLanguage()] or Texts.en
local JASON, LUCIA = 0xFBF1DAE41545B75D, 0xCBBE9E407F67D2CC
local FEET = 1.05        -- a character is held by its middle
local SILENT = 30000     -- milliseconds without a word from the page
local FREE, TRIES = 3000, 15
-- Metres ahead, to the side, over the middle of the body, where it looks, and how wide. The side leaves room for the page.
local SHOTS = {
    body = { 2.55, 0.42, 0.28, 0.05, 42.0 }, face = { 0.92, 0.16, 0.66, 0.62, 33.0 },
    upper = { 1.62, 0.28, 0.40, 0.25, 38.0 }, lower = { 1.80, 0.30, -0.25, -0.45, 40.0 },
}

local page = false
local now                -- what is open: { first, at, yaw, turned, shot, zoom, alive, seen }
local making, world      -- the places of the server

local function say(text, tone)
    if GetResourceState('scarlett') == 'started' then TriggerEvent('scarlett:notify', text, tone) else TriggerEvent('chat:addMessage', { args = { 'Scarlett', text } }) end
end
local function untilTrue(done, limit)
    local till = GetGameTimer() + limit
    while not done() and GetGameTimer() < till do Wait(50) end
    return done()
end
local function free()
    local me = PlayerPedId()
    return me ~= 0 and DoesEntityExist(me) and not IsEntityDead(me) and not IsPedInAnyVehicle(me, false) and not IsNuiFocused() and not IsPauseMenuActive()
        and IsScreenFadedIn() and not (VimpIsLoadingScreenShown and VimpIsLoadingScreenShown()) and not (ScarlettGetCameraOwner and ScarlettGetCameraOwner())
end
local function bodyNow()
    local model = GetEntityModel(PlayerPedId())
    return model == JASON and 'jason' or model == LUCIA and 'lucia' or 'ped', model
end
local function worn()
    local list = {}
    for i, piece in ipairs(GetPlayerOutfit and GetPlayerOutfit() or {}) do list[i] = piece.hash end
    return list
end

-- ---------------------------------------------------------------- the place

local function put(at, heading, high)
    local me = PlayerPedId()
    FreezeEntityPosition(me, true)
    SetEntityCoordsNoOffset(me, at.x, at.y, at.z, false, false, false)
    if heading then SetEntityHeading(me, heading) end
    untilTrue(function() RequestCollisionAtCoord(at.x, at.y, at.z) return HasCollisionLoadedAroundEntity(PlayerPedId()) end, 6000)
    local found, ground = GetGroundZFor_3dCoord(at.x, at.y, at.z + (high or 1.0), false)
    if found and math.abs(ground + FEET - at.z) < 4.0 then at = vector3(at.x, at.y, ground + FEET) end
    SetEntityCoordsNoOffset(PlayerPedId(), at.x, at.y, at.z, false, false, false)
    return at
end

local function look(mine, step)
    local shot, c = SHOTS[mine.shot], mine.camera
    for i = 1, 5 do mine.view[i] = mine.view[i] + (shot[i] * (i <= 2 and mine.zoom or 1.0) - mine.view[i]) * step end
    local ahead, side, up, at, wide = table.unpack(mine.view)
    local yaw = math.rad(mine.yaw)
    local fx, fy = -math.sin(yaw), math.cos(yaw)
    local x, y = mine.at.x + fy * side, mine.at.y - fx * side  -- what the camera looks at is beside the character
    SetCamCoord(c, x + fx * ahead, y + fy * ahead, mine.at.z + up)
    PointCamAtCoord(c, x, y, mine.at.z + at)
    SetCamFov(c, wide)
end

-- What the player gets back, whatever happens.
local function release(mine)
    SetNuiFocus(false, false)
    SendNUIMessage({ type = 'close' })
    if mine.camera then
        if not ScarlettGetCameraOwner or ScarlettGetCameraOwner() == ME then RenderScriptCams(false, false, 0, true, true) end
        DestroyCam(mine.camera, false)
        mine.camera = nil
    end
    if ScarlettHideHud then ScarlettHideHud('all', false) end
    if mine.first then
        NetworkClearClockTimeOverride()
        ClearWeatherTypePersist()
        SetPoliceIgnorePlayer(PlayerId(), false)
        SetEntityInvincible(PlayerPedId(), false)
    end
    FreezeEntityPosition(PlayerPedId(), false)
end

-- to: 'world' when it is made, 'back' when it is not.
local function leave(mine, to)
    if now ~= mine or mine.leaving then return end
    mine.leaving = true
    if mine.first and mine.from then
        DoScreenFadeOut(500)
        untilTrue(IsScreenFadedOut, 1500)
    end
    release(mine)
    if mine.first and mine.from then
        local home = to == 'world' and world or nil
        put(home and vector3(home[1], home[2], home[3]) or mine.from, home and home[4] or nil)
        FreezeEntityPosition(PlayerPedId(), false)
        mine.from = nil
    end
    if to ~= 'world' then TriggerServerEvent('character:out') end
    now = nil
    if mine.first then
        if to == 'world' and GetConvar('scarlett_sky', 'on') ~= 'off' and GetResourceState('scarlett') == 'started' then ExecuteCommand('sky') Wait(400) end
        DoScreenFadeIn(800)
    end
end

-- ---------------------------------------------------------------- open

local function hold(mine)
    local still, asked, lost = 0, 0, nil
    while now == mine and not mine.leaving do
        local time, me = GetGameTimer(), PlayerPedId()
        if IsEntityDead(me) then return leave(mine, 'back') end
        if IsPauseMenuActive() then mine.alive = time end
        if time - mine.alive > SILENT then say(WORDS.no_page, 'bad') return leave(mine, 'back') end
        if IsNuiFocused() then lost = nil
        else  -- the player took the control back with the key for that, or another page has closed
            lost = lost or time
            if time - lost > FREE then return leave(mine, 'back') end
            if time - asked > 500 then asked = time SetNuiFocus(true, true) end
        end
        if me ~= mine.ped or time - still > 500 then  -- another body is another character
            still, mine.ped = time, me
            FreezeEntityPosition(me, true)
            if mine.first then SetEntityInvincible(me, true) SetPoliceIgnorePlayer(PlayerId(), true) end
            local at = GetEntityCoords(me)
            if #(at - mine.at) > 0.35 then SetEntityCoordsNoOffset(me, mine.at.x, mine.at.y, mine.at.z, false, false, false) end
        end
        if mine.first and time - (mine.noon or -5000) > 4000 then
            mine.noon = time
            NetworkOverrideClockTime(13, 0, 0)
            SetWeatherTypeNowPersist('CLEAR')
        end
        SetEntityHeading(me, (mine.yaw + mine.turned) % 360.0)
        look(mine, math.min(1.0, GetFrameTime() * 7.0))
        Wait(0)
    end
end

local function open(first)
    if now then
        if not first and not now.camera then say(WORDS.not_now, 'bad') end  -- the first one waits for its moment
        return
    end
    if not page then if not first then say(WORDS.no_page, 'bad') end return end
    if not first and not free() then return say(WORDS.not_now, 'bad') end
    local mine = { first = first, shot = 'body', zoom = 1.0, turned = 0.0, alive = GetGameTimer() }
    now = mine
    while now == mine and not free() do Wait(200) end
    if now ~= mine then return end
    local body, model = bodyNow()
    mine.before = { body = body, model = model, worn = GetPlayerOutfit and GetPlayerOutfit() or {} }
    for _ = 1, TRIES do  -- nobody goes anywhere until the page is on the screen
        SendNUIMessage({ type = 'open', words = WORDS, language = GetPlayerLanguage(), first = first })
        if untilTrue(function() return mine.seen or now ~= mine end, 1000) then break end
    end
    if now ~= mine then return end
    if not mine.seen then
        now = nil
        SendNUIMessage({ type = 'close' })
        TriggerServerEvent('character:out')
        return say(WORDS.no_page, 'bad')
    end
    SetNuiFocus(true, true)
    if first then
        TriggerServerEvent('character:in')
        DoScreenFadeOut(500)
        untilTrue(IsScreenFadedOut, 1500)
        mine.from = GetEntityCoords(PlayerPedId())
        mine.yaw = making[4] + 0.0
        mine.at = put(vector3(making[1], making[2], making[3]), mine.yaw, 8.0)
    else
        mine.yaw, mine.at = GetEntityHeading(PlayerPedId()), GetEntityCoords(PlayerPedId())
    end
    mine.view = { table.unpack(SHOTS.body) }
    mine.camera = CreateCam('DEFAULT_SCRIPTED_CAMERA', true)
    look(mine, 1.0)
    RenderScriptCams(true, false, 0, true, true)
    if ScarlettHideHud then ScarlettHideHud('all') end
    if first then DoScreenFadeIn(600) end
    mine.alive = GetGameTimer()
    SendNUIMessage({ type = 'start', body = body, worn = worn() })
    hold(mine)
end

-- ---------------------------------------------------------------- what the page asks for

-- One thing at a time: the game begins each change from what the character had on before the last one.
local function change(mine, act)
    while mine.busy and now == mine do Wait(50) end
    if now ~= mine then return { ok = false } end
    mine.busy = true
    local ran, answer = pcall(act)
    mine.busy = false
    if not ran then print('character: ' .. tostring(answer)) return { ok = false, worn = worn() } end
    return answer
end

local function piece(hash, off)
    for _ = 1, 8 do
        local fine, why = SetPlayerOutfitPiece(hash, 0, off)
        if fine or why ~= 'busy' then return fine, why end
        Wait(250)
    end
    return false, 'busy'
end

local function become(model)
    if GetEntityModel(PlayerPedId()) == GetModelKey(model) then return true end
    if not SetPlayerModel(PlayerId(), model) then return false end
    untilTrue(function() return GetPlayerModelChangeState() ~= 1 and GetEntityModel(PlayerPedId()) == GetModelKey(model) end, 12000)
    return GetEntityModel(PlayerPedId()) == GetModelKey(model)
end

local function on(name, act)
    RegisterNUICallback(name, function(data, cb)
        local mine = now
        if mine then mine.alive = GetGameTimer() end
        cb(mine and act(mine, type(data) == 'table' and data or {}) or {})
    end)
end
RegisterNUICallback('ready', function(_, cb)
    page = true
    cb({})
    TriggerServerEvent('character:hello')
end)
on('seen', function(mine) mine.seen = true end)
on('alive', function() end)
on('look', function(mine, data)
    if SHOTS[data.shot] then mine.shot = data.shot end
    if tonumber(data.zoom) then mine.zoom = math.max(0.6, math.min(1.5, data.zoom + 0.0)) end
    if tonumber(data.turn) then mine.turned = (mine.turned + data.turn) % 360.0 end
end)
on('wear', function(mine, data)
    return change(mine, function()
        local hash = math.tointeger(tonumber(data.piece))
        if not hash or not SetPlayerOutfitPiece then return { ok = false, worn = worn() } end
        local fine, why = piece(hash, data.off == true)
        Wait(500)  -- until it is on
        return { ok = fine == true, why = why, worn = worn() }
    end)
end)
on('body', function(mine, data)
    return change(mine, function()
        local fine = type(data.model) == 'string' and become(data.model == 'jason' and JASON or data.model == 'lucia' and LUCIA or data.model)
        Wait(300)
        return { ok = fine, body = bodyNow(), worn = worn() }
    end)
end)
on('done', function(mine, data)
    while mine.busy do Wait(50) end
    if now ~= mine or mine.leaving then return end
    local body, model = bodyNow()
    TriggerServerEvent('character:done', body, body == 'ped' and ('0x%X'):format(model) or nil, type(data.pieces) == 'table' and body ~= 'ped' and data.pieces or {})
    CreateThread(function() leave(mine, 'world') end)
end)
on('cancel', function(mine)
    if mine.first or mine.leaving then return end
    CreateThread(function()
        change(mine, function()
            local was, styles, list = mine.before, {}, {}
            if become(was.model) and SetPlayerOutfit and #was.worn > 0 then
                for i, one in ipairs(was.worn) do list[i], styles[i] = one.hash, one.variant end
                Wait(400)
                for _ = 1, 8 do local _, why = SetPlayerOutfit(list, styles) if why ~= 'busy' then break end Wait(250) end
            end
        end)
        leave(mine, 'back')
    end)
end)

-- ---------------------------------------------------------------- who asks

RegisterNetEvent('character:make', function(where, home)
    making, world = where, home
    CreateThread(function() open(true) end)
end)
RegisterNetEvent('character:kept', function(fine) say(fine and WORDS.kept or WORDS.lost, fine and 'good' or 'bad') end)

RegisterCommand('character', function()
    if GetConvar('scarlett_character_edit', 'on') == 'off' then return say(WORDS.no_edit, 'bad') end
    open(false)
end, false)
TriggerEvent('chat:addSuggestion', '/character', WORDS.help)

AddEventHandler('onClientResourceStop', function(name)
    if name ~= ME or not now then return end
    local mine = now
    now = nil
    release(mine)
    if mine.from then SetEntityCoordsNoOffset(PlayerPedId(), mine.from.x, mine.from.y, mine.from.z, false, false, false) DoScreenFadeIn(0) end
end)
