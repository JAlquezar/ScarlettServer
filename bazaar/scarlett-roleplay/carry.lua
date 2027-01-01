-- Scarlett Roleplay (Apache-2.0). To carry somebody, if they say yes, and to lead by the arm somebody in handcuffs. Who cannot answer, because they
-- are dead, is carried without asking.
local T, notify = Scarlett.text, Scarlett.notify
local REACH = 3.0
local carried, carries = {}, {}  -- who is carried -> { by, led }, and who carries them -> whom

local function alive(player) return GetEntityHealth(GetPlayerPed(player)) > 0 end
function IsCarried(player) return carried[player] ~= nil end
exports('GetCarrier', function(player) local c = carried[tonumber(player)] return c and c.by end)

local function letGo(other) return ScarlettDetachPlayer(other) end

-- Until who carries them dies, or who was carried dead lives again.
local watching = false
local function watch()
    if watching then return end
    watching = true
    CreateThread(function()
        while next(carried) do
            for other, c in pairs(carried) do if not alive(c.by) or (c.dead and alive(other)) then letGo(other) end end
            Wait(500)
        end
        watching = false
    end)
end

-- How: { at, turn } of config.lua. Why not, to whoever asked.
local function take(player, other, led)
    local how = led and Config.lead or Config.carry
    local done, why = ScarlettAttachPlayer(other, GetPlayerPed(player), 0, how.at, how.turn)
    if not done then
        notify(player, why == 'in a vehicle' and T('Not in a vehicle', 'En un vehículo no') or why == 'too far away' and T('They are too far away', 'Está demasiado lejos') or T('It cannot be done now', 'Ahora no se puede'), 'bad')
        return false
    end
    carried[other], carries[player] = { by = player, led = led, dead = not alive(other) }, other
    watch()
    Scarlett.hold(other, true)
    notify(player, led and T('You lead %s. To let go, /carry', 'Llevas a %s del brazo. Para soltar, /carry', Scarlett.name(other)) or T('You carry %s. To put them down, /carry', 'Cargas con %s. Para bajarle, /carry', Scarlett.name(other)))
    if not led and alive(other) then notify(other, T('%s carries you. To get down, /carry', '%s te lleva en brazos. Para bajarte, /carry', Scarlett.name(player))) end
    return true
end

AddEventHandler('scarlett:playerDetached', function(other)
    local c = carried[other]
    if not c then return end
    carried[other], carries[c.by] = nil, nil
    if GetPlayerName(other) then Scarlett.hold(other, IsCuffed(other)) end
    if GetPlayerName(c.by) then notify(c.by, T('You are no longer carrying anybody', 'Ya no llevas a nadie')) end
end)
AddEventHandler('onResourceStop', function(name)
    if name ~= GetCurrentResourceName() then return end
    for other in pairs(carried) do Scarlett.hold(other, false) end
end)

local function may(player) return not carried[player] and not IsCuffed(player) and alive(player) end

local function ask(player, other)
    if not may(player) or carries[player] then return notify(player, T('You cannot do that now', 'Ahora no puedes hacer eso'), 'bad') end
    if carried[other] or carries[other] then return notify(player, T('It cannot be done now', 'Ahora no se puede'), 'bad') end
    if not alive(other) then return take(player, other) end
    local answered = MayAsk(player, other)
    if not answered then return end
    local done = false
    local function answers(yes)
        return function()
            if done then return false end
            done = true
            answered(yes)
            if not yes then notify(player, T('%s does not want to', '%s no quiere', Scarlett.name(other)), 'bad')
            elseif GetPlayerName(player) and may(player) and not carries[player] then take(player, other) end
            return false
        end
    end
    notify(player, T('Asked', 'Pedido'))
    Scarlett.menu(other, { title = Scarlett.name(player), note = T('%s wants to carry you', '%s quiere llevarte en brazos', Scarlett.name(player)), options = {
        { label = T('Accept', 'Aceptar'), action = answers(true) }, { label = T('No', 'No'), action = answers(false) },
    } })
end

Scarlett.target('carry', { kind = 'player', reach = REACH, label = T('Carry', 'Llevar en brazos'), use = function(player, what) ask(player, what.player) end })

-- To let go, to get down, or to ask whoever is next to them.
RegisterCommand('carry', function(source)
    local player = tonumber(source)
    if player == 0 then return end
    if carries[player] then return letGo(carries[player]) end
    if carried[player] then
        if carried[player].led or IsCuffed(player) then return notify(player, T('You cannot do that now', 'Ahora no puedes hacer eso'), 'bad') end
        return letGo(player)
    end
    local near = Scarlett.near(player, REACH)[1]
    if not near then return notify(player, T('There is nobody near', 'No hay nadie cerca'), 'bad') end
    ask(player, near.player)
end, false)

-- For the menu of the police: work.lua.
function Lead(player, other)
    if carries[player] then return letGo(carries[player]) end
    if may(player) and IsCuffed(other) and not carried[other] then take(player, other, true) end
end
-- Handcuffs go on or off: nobody carries anybody with them on, and nobody is led without them.
function EndCarrying(player, off)
    if carries[player] then letGo(carries[player]) end
    if off and carried[player] and carried[player].led then letGo(player) end
end
function LedBy(player, other) return carried[other] ~= nil and carried[other].by == player end
