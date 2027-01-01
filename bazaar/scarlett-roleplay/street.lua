-- Scarlett Roleplay (Apache-2.0). The people of the street: the police stops their cars, and who is dead or gave up can be searched.
--   set scarlett_street_stops off    nobody stops them
--   set scarlett_street_bodies off   nobody searches them
local T, notify = Scarlett.text, Scarlett.notify
local stops, bodies = Config.stops, Config.bodies
local AMBIENT = 5  -- of GetEntityPopulationType: the game made it, and not a resource

local function on(what) return not Aside() and GetConvar('scarlett_street_' .. what, 'on') ~= 'off' end
local function alive(entity) return GetEntityHealth(entity) > 0 end

-- ---------------------------------------------------------------- to search somebody

local searched, busy, found = {}, {}, {}  -- character -> true; player or character -> true; who plays -> { till, cash, times }

local function ofTheStreet(ped) return DoesEntityExist(ped) and GetEntityType(ped) == 1 and not IsPedAPlayer(ped) and GetEntityPopulationType(ped) == AMBIENT end
local function gaveUp(ped) local task = ScarlettGetPedTask(ped) return task == 'hands' or task == 'cower' end
local function reaches(player, ped)
    local at, me = Scarlett.where(player), GetPlayerPed(player)
    return at ~= nil and DoesEntityExist(ped) and alive(me) and not IsCuffed(player) and not IsCarried(player) and GetVehiclePedIsIn(me, false) == 0
        and GetEntityRoutingBucket(ped) == GetPlayerRoutingBucket(player) and #(at - GetEntityCoords(ped)) <= bodies.near + 1.0 and (not alive(ped) or gaveUp(ped))
end

-- What each player has found lately: this is not a way to earn a living.
local function lately(owner)
    local now = GetGameTimer()
    for other, one in pairs(found) do if one.till < now then found[other] = nil end end
    found[owner] = found[owner] or { till = now + bodies.minutes * MINUTE, cash = 0, times = 0 }
    return found[owner]
end

local function take(player, mine)
    local cash, things = 0, {}
    if math.random() < bodies.chance then cash = math.min(math.random(bodies.cash[1], bodies.cash[2]), bodies.most - mine.cash) end
    if cash <= 0 or not Scarlett.money.give(player, cash, 'body of the street') then cash = 0 end
    mine.cash = mine.cash + cash
    for _, one in ipairs(bodies.things) do
        if math.random() < one.chance and Scarlett.bag.give(player, one.thing, 1) then
            for _, it in ipairs(Scarlett.bag.all(player)) do if it.id == one.thing then things[#things + 1] = it.label end end
        end
    end
    return cash, things
end

-- True if it begins. If not, false and why: off, busy, who, far, searched or enough.
function SearchBody(player, ped)
    local owner = Owner(player)
    if not on('bodies') then return false, 'off' end
    if not owner or busy[player] or busy[ped] then return false, 'busy' end
    if not ofTheStreet(ped) then return false, 'who' end
    if not reaches(player, ped) then return false, 'far' end
    if searched[ped] then notify(player, T('Somebody has already searched here', 'Aquí ya ha registrado alguien'), 'bad') return false, 'searched' end
    local mine = lately(owner)
    if mine.times >= bodies.times then notify(player, T('You have searched enough for now', 'Por ahora ya has registrado bastante'), 'bad') return false, 'enough' end
    mine.times = mine.times + 1
    busy[player], busy[ped] = true, true
    notify(player, T('You are searching. Stay near', 'Estás registrando. Quédate cerca'))
    TriggerClientEvent('scarlett-roleplay:searching', player, true)
    CreateThread(function()
        local still = true
        for _ = 1, 4 do
            Wait(math.floor(bodies.seconds * MINUTE / 240))
            still = GetPlayerName(player) ~= nil and reaches(player, ped)
            if not still then break end
        end
        busy[player], busy[ped] = nil, nil
        if not GetPlayerName(player) then return end
        TriggerClientEvent('scarlett-roleplay:searching', player, false)
        if not still then return notify(player, T('You have stopped searching', 'Has dejado de registrar'), 'bad') end
        searched[ped] = true
        local cash, things = take(player, mine)
        if cash > 0 then notify(player, T('You find %s', 'Encuentras %s', Scarlett.cash(cash)), 'good') end
        for _, label in ipairs(things) do notify(player, T('And this: %s', 'Y esto: %s', label), 'good') end
        if cash == 0 and #things == 0 then notify(player, T('There is nothing here', 'No lleva nada')) end
        TriggerEvent('scarlett:bodySearched', player, ped, cash, things)
    end)
    return true
end
exports('SearchBody', function(player, ped) return SearchBody(tonumber(player), tonumber(ped)) end)
AddEventHandler('entityRemoved', function(ped) searched[ped], busy[ped] = nil, nil end)
AddEventHandler('playerDropped', function() busy[tonumber(source)] = nil end)

-- The nearest one that can be searched.
function SearchNear(player)
    if not on('bodies') then return notify(player, T('This is off in this server', 'Esto está apagado en este servidor'), 'bad') end
    local at, best, least = Scarlett.where(player), nil, bodies.near + 1.0
    for _, ped in ipairs(at and GetAllPeds() or {}) do
        local far = #(GetEntityCoords(ped) - at)
        if far <= least and not searched[ped] and ofTheStreet(ped) and reaches(player, ped) then best, least = ped, far end
    end
    if not best then return notify(player, T('There is nobody to search near', 'No hay nadie a quien registrar cerca'), 'bad') end
    SearchBody(player, best)
end

-- ---------------------------------------------------------------- the police stops a car

local stopped = {}  -- driver -> { car, by, plate, waits }

local function letGo(driver)
    if not stopped[driver] then return end
    stopped[driver] = nil
    ScarlettFreeStreetCar(driver)
end

-- Who was stopped is forgotten when nobody is there any more.
local watching = false
local function watch()
    if watching then return end
    watching = true
    CreateThread(function()
        while next(stopped) do
            Wait(2000)
            for driver, one in pairs(stopped) do
                local at = GetPlayerName(one.by) and PoliceAt(one.by) and Scarlett.where(one.by)
                if not on('stops') or not at or #(at - GetEntityCoords(driver)) > stops.leave then letGo(driver) end
            end
        end
        watching = false
    end)
end

local function orders(player, driver)
    return function()
        local one = stopped[driver]
        if not one then return nil end
        local function again(act)
            return function()
                local at = Scarlett.where(player)
                if stopped[driver] ~= one or not PoliceAt(player) or not at then return false end
                if #(at - GetEntityCoords(driver)) > stops.near + 4.0 then return notify(player, T('They are too far away', 'Está demasiado lejos'), 'bad') end
                return act()
            end
        end
        local function told(last)
            return again(function()
                local done = ScarlettPedTasks(driver, { { leave = true }, last })
                if not done then notify(player, T('It cannot be done now', 'Ahora no se puede'), 'bad') end
            end)
        end
        local options = {
            { label = T('Out of the car', 'Que baje del coche'), action = told({ stay = true }) },
            { label = T('Hands up', 'Manos arriba'), action = told({ hands = true }) },
            { label = T('On the ground', 'Al suelo'), action = told({ cower = true }) },
        }
        if on('bodies') then options[#options + 1] = { label = T('Search', 'Registrar'), note = T('With their hands up or on the ground', 'Con las manos arriba o en el suelo'), off = not gaveUp(driver), action = again(function() SearchBody(player, driver) return false end) } end
        options[#options + 1] = { label = T('Let them go', 'Dejar que siga'), action = again(function()
            letGo(driver)
            notify(player, T('They go on their way', 'Sigue su camino'), 'good')
            return false
        end) }
        return { title = T('Stopped car', 'Coche parado'), note = one.plate ~= '' and one.plate or nil, options = options }
    end
end

local function stopCar(player, car)
    if not on('stops') then return notify(player, T('This is off in this server', 'Esto está apagado en este servidor'), 'bad') end
    if not PoliceAt(player) then return notify(player, T('Only who is working as police', 'Solo quien está trabajando de policía'), 'bad') end
    local at, many = Scarlett.where(player), 0
    if not at or not DoesEntityExist(car) or GetEntityRoutingBucket(car) ~= GetPlayerRoutingBucket(player) or #(at - GetEntityCoords(car)) > stops.reach + 5.0 then return notify(player, T('They are too far away', 'Está demasiado lejos'), 'bad') end
    for driver, one in pairs(stopped) do
        if one.car == car then return Scarlett.menu(player, orders(player, driver)) end
        if one.by == player then many = many + 1 end
    end
    if many >= stops.most then return notify(player, T('First let go the one that you have stopped', 'Antes deja marchar al que tienes parado'), 'bad') end
    local done, driver = ScarlettStopStreetCar(car)
    if not done then return notify(player, T('Nobody of the street drives that car', 'Ese coche no lo lleva nadie de la calle'), 'bad') end
    stopped[driver] = { car = car, by = player, plate = GetVehicleNumberPlateText(car) or '' }
    watch()
    notify(player, T('You tell them to stop at the side of the street', 'Le haces señas para que pare a un lado de la calle'))
end

-- The one that is waiting next to them, or the one that they have in front.
function StopAhead(player)
    local at, me = Scarlett.where(player), GetPlayerPed(player)
    if not at then return end
    for driver, one in pairs(stopped) do
        if one.by == player and one.waits and #(at - GetEntityCoords(driver)) <= stops.near and PoliceAt(player) then return Scarlett.menu(player, orders(player, driver)) end
    end
    local ride = GetVehiclePedIsIn(me, false)
    local turn = math.rad(GetEntityHeading(ride ~= 0 and ride or me))
    for _, one in ipairs(on('stops') and PoliceAt(player) and ScarlettGetStreetCars(at, stops.reach, GetPlayerRoutingBucket(player)) or {}) do
        local to = one.at - at
        if to.y * math.cos(turn) - to.x * math.sin(turn) >= one.distance * 0.7 and not stopped[one.driver] then return stopCar(player, one.car) end
    end
    if on('stops') and PoliceAt(player) then return notify(player, T('There is no car of the street in front', 'No tienes ningún coche de la calle delante'), 'bad') end
    stopCar(player, 0)  -- it says why not
end

AddEventHandler('scarlett:task', function(driver, what, _, step)
    local one = stopped[driver]
    if not one then return end
    if what == 'step' and step == 'pull' then
        one.waits = true
        notify(one.by, T('It has stopped. What they have to do, with /pullover', 'Ha parado. Lo que tiene que hacer, con /pullover'), 'good')
    elseif what == 'dead' or what == 'failed' then
        stopped[driver] = nil
        if what == 'failed' then notify(one.by, T('The driver goes away', 'El conductor se va'), 'bad') end
    end
end)
RegisterNetEvent('scarlett-roleplay:pullover', function(net) if math.type(net) == 'integer' and net > 0 then stopCar(tonumber(source), NetworkGetEntityFromNetworkId(net)) end end)
SetNetEventLimit('scarlett-roleplay:pullover', 2, 4)

-- ---------------------------------------------------------------- when each part is there

-- With a player alone the server only knows what is in the street if somebody asks for it: it is asked for while there is something to do with it.
local function offer()
    local searching, working = on('bodies'), false
    for _, id in ipairs(GetPlayers()) do
        local police = on('stops') and PoliceAt(tonumber(id)) ~= nil
        working = working or police
        TriggerClientEvent('scarlett-roleplay:police', tonumber(id), police and stops.touch or nil)
    end
    Scarlett.target('street', searching and { kind = 'ped', dead = true, reach = bodies.near, label = T('Search the body', 'Registrar el cuerpo'), use = function(player, what) SearchBody(player, what.entity) end } or nil)
    ScarlettWatchStreet(searching or working)
end
AddEventHandler('scarlett:job', offer)
RegisterNetEvent('scarlett-roleplay:here', offer)
for _, part in ipairs({ 'scarlett_street_stops', 'scarlett_street_bodies' }) do AddConvarChangeListener(part, offer) end
AddEventHandler('scarlett-roleplay:ready', offer)
