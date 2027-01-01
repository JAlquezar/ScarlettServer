-- Scarlett Gestures (Apache-2.0). The gestures for two. Each one has two movements, motions/<name>_a.bvh and motions/<name>_b.bvh, that were made in the
-- same place: where the second person begins, seen from the first one, is in the files. The one who asks stays, and the other one goes to their side.
local T = Scarlett.text
Two = {}            -- what client.lua asks for
local mine          -- { gesture, side, ped, began }
local waits = 0     -- until when a question can be answered

local WHY = {
    late = T('It took too long to begin', 'Ha tardado demasiado en empezar'),
    cannot = T('One of you two cannot do it now', 'Uno de los dos no puede hacerlo ahora'),
    left = T('The other one has left', 'La otra persona se ha ido'),
}
local function file(side) return ('%s_%s.bvh'):format(mine.gesture.two, side) end

function Two.ask(g)
    if type(ScarlettPlayMotion) ~= 'function' then
        Scarlett.notify(T('Update your launcher to do that one', 'Actualiza tu launcher para hacer ese'), 'bad')
        return false
    end
    TriggerServerEvent('scarlett-gestures:two', g.id)
    return true
end
-- False when nobody has asked anything.
function Two.answer(yes)
    if GetGameTimer() > waits then return false end
    waits = 0
    TriggerServerEvent('scarlett-gestures:answer', yes)
    return true
end
function Two.on() return mine ~= nil end
function Two.stop() if mine then TriggerServerEvent('scarlett-gestures:end') end end

local function over()
    local was = mine
    mine = nil
    if was and DoesEntityExist(was.ped) then
        ScarlettStopMotion(was.ped, 350)
        if was.walks then ClearPedTasks(was.ped) end
    end
    if was and was.began then TriggerEvent('scarlett-gestures:changed', nil) end
end

-- What both files have, or false. They are read in another thread of the game.
local function read(this)
    local till = GetGameTimer() + 6000
    local a, b
    repeat
        a, b = ScarlettMotion(file('a')), ScarlettMotion(file('b'))
        if a == false or b == false or mine ~= this then return false end
        if a and b then return a, b end
        Wait(0)
    until GetGameTimer() > till
    return false
end

local function go(this, at)
    local ped = this.ped
    TaskGoToCoordAnyMeans(ped, at.x, at.y, at.z, 1.0, 0, false, 786603, 0.0)
    this.walks = true
    local till = GetGameTimer() + 2500
    while mine == this and GetGameTimer() < till do
        local here = GetEntityCoords(ped)
        if #(vector3(here.x, here.y, 0.0) - vector3(at.x, at.y, 0.0)) < 0.12 then break end
        Wait(0)
    end
    if mine ~= this then return end
    this.walks = nil
    ClearPedTasks(ped)
    local here = GetEntityCoords(ped)
    if #(vector3(here.x, here.y, 0.0) - vector3(at.x, at.y, 0.0)) < 2.5 then SetEntityCoordsNoOffset(ped, at.x, at.y, here.z, false, false, false) end
end

RegisterNetEvent('scarlett-gestures:asked', function(ms) waits = GetGameTimer() + ms end)

RegisterNetEvent('scarlett-gestures:prepare', function(id, side, at, heading)
    local g
    for _, one in ipairs(Gestures) do if one.id == id and one.two then g = one end end
    local this = { gesture = g, side = side, ped = PlayerPedId() }
    TriggerEvent('scarlett-gestures:two', id)  -- what was being done alone ends
    mine = this
    if not g or IsEntityDead(this.ped) or IsPedInAnyVehicle(this.ped, true) then return TriggerServerEvent('scarlett-gestures:ready', false) end
    local a, b = read(this)
    if mine ~= this then return end
    if not a then return TriggerServerEvent('scarlett-gestures:ready', false) end
    if side == 'b' then
        -- From how the first one is in the file to how they are here.
        local turn = math.rad(heading - a.heading)
        local x, y = b.x - a.x, b.y - a.y
        at = vector3(at.x + x * math.cos(turn) - y * math.sin(turn), at.y + x * math.sin(turn) + y * math.cos(turn), at.z)
        heading = (heading + b.heading - a.heading) % 360
        go(this, at)
        if mine ~= this then return end
    end
    SetEntityHeading(this.ped, heading + 0.0)
    Wait(150)
    if mine == this then TriggerServerEvent('scarlett-gestures:ready', true) end
end)

RegisterNetEvent('scarlett-gestures:begin', function()
    local this = mine
    if not this then return end
    if not ScarlettPlayMotion(this.ped, file(this.side), { again = this.gesture.again or false, fade = 250 }) then return TriggerServerEvent('scarlett-gestures:end') end
    this.began = true
    TriggerEvent('scarlett-gestures:changed', this.gesture.id)
    Wait(300)
    while mine == this do
        if PlayerPedId() ~= this.ped or not ScarlettMotionNow(this.ped) or (not IsNuiFocused() and Two.leaves()) then return TriggerServerEvent('scarlett-gestures:end') end
        Wait(0)
    end
end)

RegisterNetEvent('scarlett-gestures:over', function(word)
    over()
    if word and WHY[word] then Scarlett.notify(WHY[word], 'bad') end
end)
AddEventHandler('onClientResourceStop', function(name) if name == GetCurrentResourceName() then over() end end)
