-- Scarlett (Apache-2.0). Who killed you, seen from in front of them for a few seconds. It ends before you get up, whatever happens.
local GOES, STAYS = 900, 4000     -- milliseconds to get there, and there
local WAITS = 2000                -- what it waits for their body, when they are so far that they are not here yet
local AWAY, UP, ABOVE = 2.1, 0.62, 0.15  -- metres: in front of them, up to their shoulders, and how much higher the camera is
local HEAD = 0x796E               -- a bone

local showing, cam = nil, nil
local told = false

local function close(quick)
    showing = nil
    if not cam then return end
    local old = cam
    cam = nil
    RenderScriptCams(false, not quick, quick and 0 or 500, true, false)
    SetCamActive(old, false)
    DestroyCam(old, false)
end

local function up() return not IsEntityDead(PlayerPedId()) end

-- The screen goes black when the game, or a resource, is about to put the player somewhere else.
local function over(mine) return showing ~= mine or up() or IsScreenFadedOut() or IsScreenFadingOut() end

local function bodyOf(killer, mine)
    local last = GetGameTimer() + WAITS
    repeat
        local who = GetPlayerFromServerId(killer)
        local ped = who ~= -1 and GetPlayerPed(who) or 0
        if ped ~= 0 and DoesEntityExist(ped) then return ped end
        Wait(50)
    until over(mine) or GetGameTimer() > last
end

-- From in front, a bit to one side: what is between both does not cover them.
local function spot(ped)
    local at, face = GetEntityCoords(ped), math.rad(GetEntityHeading(ped))
    local ahead = vector3(-math.sin(face), math.cos(face), 0.0)
    local side = vector3(ahead.y, -ahead.x, 0.0)
    local head = GetPedBoneCoords(ped, HEAD, 0.0, 0.0, 0.0)
    if #(head - at) > 3.0 then head = at + vector3(0.0, 0.0, UP) end
    return at + ahead * AWAY + side * 0.5 + vector3(0.0, 0.0, UP + ABOVE), head - vector3(0.0, 0.0, 0.12)
end

-- Once in each visit, for whoever reads the log: not every start of the game lets a resource move the camera.
local function check(from)
    if told then return end
    told = true
    local seen = GetFinalRenderedCamCoord()
    print(('killcam: the camera is %.1f m from where it was put'):format(#(seen - from)))
end

RegisterNetEvent('killcam:show', function(killer)
    if showing then return end
    local mine = {}
    showing = mine
    -- The word of the server may come before this game knows that its player is dead.
    local last = GetGameTimer() + 1000
    while up() and GetGameTimer() < last do Wait(50) end
    local ped = not over(mine) and bodyOf(killer, mine)
    if not ped or over(mine) then return close(true) end
    cam = CreateCam('DEFAULT_SCRIPTED_CAMERA', false)
    if not cam or cam == -1 or cam == 0 then cam = nil return close(true) end
    local began = GetGameTimer()
    local shown = false
    while not over(mine) and DoesEntityExist(ped) and GetGameTimer() - began < GOES + STAYS do
        local from, to = spot(ped)
        SetCamCoord(cam, from.x, from.y, from.z)
        PointCamAtCoord(cam, to.x, to.y, to.z)
        if not shown then
            shown = true
            SetCamFov(cam, 45.0)
            SetCamActive(cam, true)
            RenderScriptCams(true, true, GOES, true, false)
        elseif GetGameTimer() - began > GOES + 300 then
            check(from)
        end
        Wait(0)
    end
    if showing == mine then close(up() or IsScreenFadedOut()) end
end)

AddEventHandler('onClientResourceStop', function(name) if name == GetCurrentResourceName() then close(true) end end)
