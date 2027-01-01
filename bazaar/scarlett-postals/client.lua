-- Scarlett Postals (Apache-2.0). The plates of the map, the way to a code, and the code of where this player is, in a corner of the screen.
local T = Scarlett.text
local HIDDEN, ARRIVED = 'hidden', 200.0
local way                 -- { code, x, y }
local shown, drawn        -- what the screen says, and whether the map has the plates
local mine                -- what the game of this player says of the streets

local function here()
    local ped = PlayerPedId()
    return DoesEntityExist(ped) and Postals.near(GetEntityCoords(ped)) or nil
end

-- ---------------------------------------------------------------- the map and the screen

local function plates(on)
    drawn = on
    if not ScarlettMapPlates then return end  -- an old launcher
    ScarlettMapPlates(on and #Postals.all() > 0 and Postals.all() or nil, { label = Scarlett.read(T('Postal code', 'Código postal')), apart = Config.apart or 1024 })
end

local function screen(code)
    if code == shown then return end
    shown = code
    Scarlett.bar('postal', code and { label = T('Postal %s', 'Postal %s', code), line = true } or nil)
end
RegisterNetEvent('scarlett-postals:screen', function(on)
    if on then DeleteResourceKvp(HIDDEN) else SetResourceKvp(HIDDEN, 'yes') end
    Scarlett.notify(on and T('The postal code is on the screen again', 'El código postal vuelve a la pantalla') or T('The postal code is no longer on the screen. /postal show brings it back', 'El código postal ya no sale en la pantalla. /postal show lo devuelve'))
end)
AddEventHandler('onClientResourceStart', function(name) if name == 'scarlett' then shown = nil end end)  -- its page is empty

-- ---------------------------------------------------------------- the way

-- Only if it is still this one: they may have put another mark since.
local function forget()
    local was = way
    way = nil
    if not was or not IsWaypointActive() then return was ~= nil end
    local at = GetWaypointCoords()
    if math.abs(at.x - was[2]) < 5 and math.abs(at.y - was[3]) < 5 then SetWaypointOff() end
    return true
end
RegisterNetEvent('scarlett-postals:way', function(code, x, y)
    if not code then return Scarlett.notify(forget() and T('The way is no longer on your map', 'La ruta ya no está en tu mapa') or T('You have no way to a postal code', 'No tienes ruta a ningún código postal')) end
    way = { code, x, y }
    SetNewWaypoint(x + 0.0, y + 0.0)
end)

-- ---------------------------------------------------------------- which codes

RegisterNetEvent('scarlett-postals:codes', function(own, streets)
    if own then Postals.fromList(own) elseif mine or streets then Postals.fromStreets(mine or streets) else Postals.fromList(nil) end
    drawn = nil
end)

CreateThread(function()
    for _ = 1, 15 do  -- while the city comes in, the game does not know it
        local grid = ScarlettGetStreetGrid and ScarlettGetStreetGrid(table.unpack(Postals.grid))
        mine = grid and grid:gsub('[^0]', '1') or nil
        if mine and not Postals.good(mine) then mine = nil end
        if mine or not ScarlettGetStreetGrid then break end
        Wait(2000)
    end
    TriggerServerEvent('scarlett-postals:here', mine or false)
    while true do
        local on = Postals.on()
        local wants = on and Config.map ~= false
        if drawn ~= wants then plates(wants) end
        local one = on and here()
        screen(one and Config.on_screen ~= false and not GetResourceKvpString(HIDDEN) and one.code or nil)
        if way and (not on or one and one.code == way[1] and one.metres < ARRIVED) then
            local code = way[1]
            forget()
            if on then Scarlett.notify(T('You are at %s', 'Estás en el %s', code), 'good') end
        end
        Wait(1000)
    end
end)
AddEventHandler('onClientResourceStop', function(name) if name == GetCurrentResourceName() then forget() end end)

-- ---------------------------------------------------------------- for the other resources

-- Without a place, the one of this player.
exports('NearestPostal', function(at) return at and Postals.near(at) or not at and here() or nil end)
-- As the scripts of nearest-postal ask for them.
exports('getPostal', function() local one = here() return one and one.code or nil end)
exports('getDistance', function() local one = here() return one and one.metres or nil end)
exports('getNearest', function() local one = here() return one and { code = one.code, dist = one.metres } or nil end)
