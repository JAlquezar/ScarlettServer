-- Scarlett Lab (Apache-2.0). The phone of the game in the hand of the player, with a picture of ours on its screen.
-- It is an experiment: the functions that begin with Scarlett are still going to change, so do not use them in your resource yet.
local MODEL, BUTTON = 0x27FF07A669B198F4, 0x4CF871D0  -- the phone of the game, and its button (INPUT_PHONE)
local OUT, UP, AWAY = 0, 9, -1                        -- its states: taken out, held up in front of the camera, put away
local WIDE, HIGH = 542, 1174                          -- the texture is known by its size, so nothing else in the game may have it

Phone = {}
local on  -- the one that is out: { ped, object, target }

local function wait(ms, done)
    local last = GetGameTimer() + ms
    while not done() do
        if GetGameTimer() > last then return false end
        Wait(50)
    end
    return true
end

function Phone.close()
    local phone = on
    if not phone then return end
    on = nil
    -- In this order: our picture leaves the texture, the texture leaves the phone, and only then they go.
    ScarlettScreenOff()
    if phone.target then
        if DoesEntityExist(phone.object) then SetScriptRenderTargetOnEntity(phone.object, 0, -1) end
        DeleteScriptRenderTarget(phone.target)
    end
    if DoesEntityExist(phone.ped) then DestroyMobilePhoneForPed(phone.ped, false, false) end
    SetModelAsNoLongerNeeded(MODEL)
end

-- Takes the phone out, and meanwhile its button does not open the one of the game. True, or nil and why.
function Phone.open()
    if not CreateMobilePhoneForPed or not ScarlettScreenCard then return nil, 'this launcher is older than the test' end
    Phone.close()
    local ped = PlayerPedId()
    -- There may be one that is still being put away.
    if not wait(3000, function() return GetMobilePhoneStateForPed(ped) == AWAY end) then DestroyMobilePhoneForPed(ped, false, false) end
    RequestModel(MODEL)
    if not wait(10000, function() return HasModelLoaded(MODEL) end) then return nil, 'its model does not load' end
    local phone = { ped = ped }
    on = phone
    CreateThread(function()
        while on == phone do
            for pad = 0, 2 do DisableControlAction(pad, BUTTON, true) end
            Wait(0)
        end
    end)
    CreateMobilePhoneForPed(ped, OUT, 0.0, false, MODEL, false)
    if not wait(5000, function() return on ~= phone or GetMobilePhoneStateForPed(ped) ~= AWAY end) then return nil, 'the game did not take it out' end
    return true
end

function Phone.raise() if on then SetMobilePhoneStateForPed(on.ped, UP) end end

function Phone.state()
    if not on then return 'closed' end
    local object, how = ScarlettCarried(MODEL)
    return ('state %d, model %016X, object %d: %s'):format(GetMobilePhoneStateForPed(on.ped), GetMobilePhoneModelForPed(on.ped), object, how)
end

function Phone.paint(line) return ScarlettScreenCard(WIDE, HIGH, tostring(line)) end

-- A texture of ours on the screen of the phone. True and what is known, or nil and why.
function Phone.screen()
    local phone, how = on, nil
    if not phone then return nil, 'closed' end
    local found = wait(5000, function()
        phone.object, how = ScarlettCarried(MODEL)
        return phone.object ~= 0 or on ~= phone
    end)
    if not found or on ~= phone then return nil, 'the phone is not found: ' .. how end
    local screen = GetRenderTargetHashOfEntity(phone.object, 0)
    if screen == 0 then return nil, 'the phone has no screen: ' .. how end
    local target, own = CreateScriptRenderTarget(WIDE, HIGH, 28, false), false
    if target < 0 then target, own = CreateScriptRenderTarget(WIDE, HIGH, 28, true), true end
    if target < 0 then return nil, 'the game does not give a texture' end
    phone.target = target
    SetScriptRenderTargetOnEntity(phone.object, 0, target)
    -- The game only draws on it in the frames in which somebody chooses it.
    CreateThread(function()
        while on == phone do
            SetTextRenderId(target)
            SetTextRenderId(0)
            Wait(0)
        end
    end)
    return true, ('%s, screen %08X, texture %d%s'):format(how, screen & 0xFFFFFFFF, target, own and ' of its own' or '')
end
