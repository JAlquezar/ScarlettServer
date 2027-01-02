-- Scarlett, the core (Apache-2.0). The screen of the game of this player: which of its panels are seen, and the camera that comes down from
-- the sky when they enter.
local ME = GetCurrentResourceName()
local function T(en, es, ...) return Scarlett.read(Scarlett.text(en, es, ...), GetPlayerLanguage()) end

-- ---------------------------------------------------------------- /hidehud: the panels of the game, one by one. It is kept in this PC

local KEY = 'hud'
local PANELS = {
    { 'minimap', T('Map in the corner', 'Mapa de la esquina') }, { 'compass', T('Compass', 'Brújula') }, { 'clock', T('Clock', 'Reloj') },
    { 'health', T('Health', 'Vida') }, { 'stamina', T('Stamina', 'Resistencia') }, { 'focus', T('Focus', 'Concentración') },
    { 'money', T('Money', 'Dinero') }, { 'weapon', T('Weapon', 'Arma') }, { 'ammo', T('Ammunition', 'Munición') },
    { 'stars', T('Wanted stars', 'Estrellas de búsqueda') }, { 'vehicle', T('Vehicle', 'Vehículo') },
    { 'profile', T('Relationship and criminal profile', 'Relación y perfil criminal') }, { 'parachute', T('Parachute', 'Paracaídas') },
}
local hidden = {}
for name in (GetResourceKvpString(KEY) or ''):gmatch('%w+') do hidden[name] = true end

local function put()
    if not ScarlettHideHud then return end  -- an old launcher
    local can = true
    for _, panel in ipairs(PANELS) do can = ScarlettHideHud(panel[1], hidden[panel[1]] == true) end
    return can
end
local function choose(name, on)
    hidden[name] = on or nil
    local all = {}
    for _, panel in ipairs(PANELS) do if hidden[panel[1]] then all[#all + 1] = panel[1] end end
    SetResourceKvp(KEY, table.concat(all, ' '))
    put()
end
local function panels()
    local options = {}
    for i, panel in ipairs(PANELS) do
        local out = hidden[panel[1]]
        options[i] = { label = panel[2], value = out and T('Hidden', 'Escondido') or T('Shown', 'A la vista'), action = function() choose(panel[1], not out) end }
    end
    options[#options + 1] = { label = T('Show all of them', 'Enseñarlos todos'), action = function() for _, panel in ipairs(PANELS) do choose(panel[1], false) end end }
    return { title = T('Panels of the screen', 'Paneles de la pantalla'), note = T('Only on your screen. The game still decides when each one is needed', 'Solo en tu pantalla. El juego sigue decidiendo cuándo hace falta cada uno'), options = options }
end
RegisterCommand('hidehud', function()
    if not put() then return Scarlett.notify(T('The panels of this game cannot be hidden', 'Los paneles de este juego no se pueden esconder'), 'bad') end
    Scarlett.menu(panels)
end, false)
TriggerEvent('chat:addSuggestion', '/hidehud', T('Hides the panels of the game that you choose', 'Esconde los paneles del juego que elijas'))
if next(hidden) then put() end

-- ---------------------------------------------------------------- from the sky. `setr scarlett_sky off` leaves it out

local STEPS = { 1000.0, 550.0, 300.0, 45.0 }  -- metres over the player. In each one the camera still comes down a little
local EACH, BACK, LONGEST = 1100, 1500, 180000
local SKIPS = { 22, 32, 33, 34, 35 }  -- whoever wants to walk or to jump does not wait
local falling = false

local function skipped()
    for _, control in ipairs(SKIPS) do if IsControlJustPressed(0, control) then return true end end
    return false
end

-- stays: while it says yes, the camera waits at the top.
local function fromTheSky(stays)
    if falling or not ScarlettGetCameraOwner or ScarlettGetCameraOwner() then return end
    local cam = CreateCam('DEFAULT_SCRIPTED_CAMERA', true)
    if not cam or cam <= 0 and not DoesCamExist(cam) then return end
    falling = true
    local function look(up)
        local me = PlayerPedId()
        local at = GetEntityCoords(me)
        SetCamCoord(cam, at.x, at.y, at.z + up)
        SetCamRot(cam, -89.0, 0.0, GetEntityHeading(me), 2)  -- straight down there would be no north
    end
    look(STEPS[1])
    SetCamFov(cam, 50.0)
    RenderScriptCams(true, false, 0, true, true)
    if ScarlettHideHud then ScarlettHideHud('all') end
    local function mine() return ScarlettGetCameraOwner() == ME end
    local last = GetGameTimer() + LONGEST
    while mine() and stays and stays() and GetGameTimer() < last do look(STEPS[1]) Wait(0) end
    local began = GetGameTimer()
    while mine() and not skipped() do
        local gone = (GetGameTimer() - began) / EACH
        local step = STEPS[math.floor(gone) + 1]
        if not step then break end
        look(step * (1 - 0.1 * (gone % 1)))
        Wait(0)
    end
    if mine() then  -- if somebody else shows theirs now, that one stays
        RenderScriptCams(false, true, BACK, true, true)
        Wait(BACK)
    end
    DestroyCam(cam, false)
    put()
    falling = false
end

AddEventHandler('onClientResourceStop', function(name) if name == ME and falling and ScarlettGetCameraOwner() == ME then RenderScriptCams(false, false, 0, true, true) end end)

CreateThread(function()
    local entering = VimpIsLoadingScreenShown
    if not entering or not entering() then return end  -- it was started again in the middle of the game
    while entering() and not (IsScreenFadedIn() and DoesEntityExist(PlayerPedId())) do Wait(50) end
    if GetConvar('scarlett_sky', 'on') == 'off' or IsEntityDead(PlayerPedId()) then return end
    if LocalPlayer.state['scarlett:making'] then return end  -- they are going to make their character: it comes down at the end
    fromTheSky(entering)
end)
RegisterCommand('sky', function() CreateThread(function() fromTheSky() end) end, false)
TriggerEvent('chat:addSuggestion', '/sky', T('The camera of the entrance, again', 'La cámara de la entrada, otra vez'))
