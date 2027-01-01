-- Scarlett Garage (Apache-2.0). The server decides everything: what somebody has, what they pay and which car is theirs.
local outside = {}  -- player -> { car = entity, number = place in the garage, name, locked }
local marked = {}   -- player -> where the map of that player says that it is
local lately = {}   -- player -> when they asked for something, so that nobody does it a hundred times a second

local function tell(player, key, ...) TriggerClientEvent('scarlett-garage:tell', player, key, ...) end

local function owner(player) return GetPlayerIdentifierByType(player, 'license') or GetPlayerIdentifier(player, 0) end

local function load(player)
    local saved = GetResourceKvpString('cars:' .. owner(player))
    return saved and json.decode(saved) or {}
end

local function save(player, cars) SetResourceKvp('cars:' .. owner(player), json.encode(cars)) end

local function offered(model)
    for _, one in ipairs(Config.shop) do if one.model == model then return one end end
end

-- Three on each side of the badge that the plates of this game have in the middle, that no other car of this garage has.
local function plate()
    local symbols, out = 'ABCDEFGHJKLMNPRSTUVWXYZ23456789', nil
    local function three()
        local s = ''
        for _ = 1, 3 do local n = math.random(#symbols) s = s .. symbols:sub(n, n) end
        return s
    end
    repeat out = three() .. ' ' .. three() until not GetResourceKvpString('plate:' .. out)
    return out
end

-- What its owner put on it in a workshop: its paint and its parts. An older server does not know it, and then it comes out as it was bought.
local function keep(player)
    local mine = outside[player]
    local look = mine and type(ScarlettGetVehicleLook) == 'function' and DoesEntityExist(mine.car) and ScarlettGetVehicleLook(mine.car)
    if not look or look == mine.look then return end
    local cars = load(player)
    if not cars[mine.number] then return end
    mine.look, cars[mine.number].look = look, look
    save(player, cars)
end

-- Its mark on the map of its owner. Not while they are in it: their own is there.
local function show(player)
    local mine, at = outside[player], nil
    if mine and DoesEntityExist(mine.car) and GetVehiclePedIsIn(GetPlayerPed(player), false) ~= mine.car then at = GetEntityCoords(mine.car) end
    local was = marked[player]
    if at == was or (at and was and #(at - was) < 3.0) then return end
    marked[player] = at
    if at then TriggerClientEvent('scarlett-garage:where', player, mine.name, at.x, at.y, at.z)
    else TriggerClientEvent('scarlett-garage:where', player) end
end

-- The car that a player has outside. One that the game lost, or that was wrecked, is back in the garage.
local function current(player)
    local mine = outside[player]
    if not mine then return nil end
    if DoesEntityExist(mine.car) and GetEntityHealth(mine.car) > 0 then return mine end
    keep(player)
    if DoesEntityExist(mine.car) then DeleteEntity(mine.car) end
    outside[player] = nil
    show(player)
    tell(player, 'wrecked', mine.name)
end

local function takeBack(player)
    keep(player)
    local mine = outside[player]
    outside[player] = nil
    if not mine or not DoesEntityExist(mine.car) then return end
    local cars = load(player)
    if cars[mine.number] then  -- with the fuel that it has left, and always enough to get somewhere
        cars[mine.number].fuel = math.max(5, math.floor(GetVehicleFuelLevel(mine.car)))
        save(player, cars)
    end
    DeleteEntity(mine.car)
end

local function distance(player, car) return #(GetEntityCoords(GetPlayerPed(player)) - GetEntityCoords(car)) end

local function somebodyInside(car)
    for _, player in ipairs(GetPlayers()) do if GetVehiclePedIsIn(GetPlayerPed(player), false) == car then return true end end
    return false
end

-- What a page needs to draw the garage of somebody. The page only shows it: each order is checked again here.
local function look(player)
    local mine, cars = current(player), {}
    for i, car in ipairs(load(player)) do
        local out = mine ~= nil and mine.number == i
        cars[i] = { name = car.name, model = car.model, plate = car.plate, back = math.floor(car.price * Config.resale), out = out, locked = out and mine.locked }
    end
    local cash, bank = Money.get(player)
    return { cash = cash, bank = bank, most = Config.most, cars = cars }
end

local function open(player, view) TriggerClientEvent('scarlett-garage:open', player, view, look(player)) end

-- One function for each order. The chat and the page end in the same ones, so there is only one place with the rules.
local orders = {}

function orders.help(player) tell(player, 'help') end

function orders.cars(player)
    if Config.page == false then return orders.list(player) end
    open(player, 'cars')
end

function orders.list(player)
    local cars, mine = load(player), current(player)
    if #cars == 0 then return tell(player, 'empty') end
    for i, car in ipairs(cars) do tell(player, 'car', i, car.name, car.plate, mine and mine.number == i and { key = 'car_out' } or '') end
end

function orders.shop(player)
    if Config.page == false then return orders.prices(player) end
    open(player, 'shop')
end

function orders.prices(player)
    for _, one in ipairs(Config.shop) do tell(player, 'shop', one.name, one.price, one.model) end
    tell(player, 'money', Money.get(player))
end

function orders.buy(player, model)
    local one, cars = offered(model:lower()), load(player)
    if not one then return tell(player, 'unknown', model:sub(1, 24)) end
    if #cars >= Config.most then return tell(player, 'full', #cars) end
    if not Money.take(player, one.price, 'garage: ' .. one.model) then return tell(player, 'poor', one.price) end
    cars[#cars + 1] = { model = one.model, name = one.name, price = one.price, plate = plate() }
    SetResourceKvp('plate:' .. cars[#cars].plate, owner(player))
    save(player, cars)
    tell(player, 'bought', one.name, #cars)
end

function orders.out(player, which)
    local number, cars = math.tointeger(tonumber(which)), load(player)
    local car = number and cars[number]
    if not car then return tell(player, 'which') end
    if current(player) then return tell(player, 'already') end
    local ped = GetPlayerPed(player)
    if GetVehiclePedIsIn(ped, false) ~= 0 then return tell(player, 'on_foot') end
    local at, heading = GetEntityCoords(ped), GetEntityHeading(ped)
    local side = math.rad(heading)
    local made = CreateVehicle(car.model, at.x + math.cos(side) * 3.5, at.y + math.sin(side) * 3.5, at.z + 0.5, heading, true, true)
    if made == 0 then return tell(player, 'failed') end
    SetVehicleNumberPlateText(made, car.plate)
    if car.fuel then SetVehicleFuelLevel(made, car.fuel) end
    if car.look and type(ScarlettSetVehicleLook) == 'function' then ScarlettSetVehicleLook(made, car.look) end
    ScarlettGiveVehicleKey(made, player)
    outside[player] = { car = made, number = number, name = car.name, locked = false, look = car.look }
    Entity(made).state:set('garage', { owner = tonumber(player), locked = false }, true)
    show(player)
    tell(player, 'is_out', car.name, car.plate)
end

function orders.store(player)
    local mine = current(player)
    if not mine then return tell(player, 'none_out') end
    if distance(player, mine.car) > Config.reach then return tell(player, 'far') end
    if somebodyInside(mine.car) then return tell(player, 'in_use') end
    takeBack(player)
    show(player)
    tell(player, 'stored', mine.name)
end

function orders.lock(player)
    local mine = current(player)
    if not mine then return tell(player, 'none_out') end
    if distance(player, mine.car) > Config.reach then return tell(player, 'far') end
    mine.locked = not mine.locked
    ScarlettLockVehicle(mine.car, mine.locked)  -- shut for everybody but whoever has its key
    Entity(mine.car).state:set('garage', { owner = tonumber(player), locked = mine.locked }, true)
    tell(player, mine.locked and 'locked' or 'unlocked')
end

function orders.find(player)
    local mine = current(player)
    if not mine then return tell(player, 'none_out') end
    show(player)
    TriggerClientEvent('scarlett-garage:way', player)
    tell(player, 'found', math.floor(distance(player, mine.car)))
end

function orders.sell(player, which)
    local number, cars, mine = math.tointeger(tonumber(which)), load(player), current(player)
    local car = number and cars[number]
    if not car then return tell(player, 'which') end
    if mine and mine.number == number then return tell(player, 'sell_in') end
    local back = math.floor(car.price * Config.resale)
    table.remove(cars, number)
    save(player, cars)
    DeleteResourceKvp('plate:' .. car.plate)
    if mine and mine.number > number then mine.number = mine.number - 1 end
    if back >= 1 then Money.give(player, back, 'garage: sold ' .. car.model) end
    tell(player, 'sold', car.name, back)
end

local function tooSoon(player)
    if GetGameTimer() - (lately[player] or -1000) < 250 then return true end
    lately[player] = GetGameTimer()
    return false
end

RegisterCommand('garage', function(player, args)
    if player == 0 then return print('/garage is for the players') end
    if tooSoon(player) then return tell(player, 'later') end
    local order = args[1] == nil and orders.cars or orders[args[1]:lower()] or orders.help
    order(player, args[2] or '')
end, false)

-- The same from the page. Anybody can send an event with anything inside of it: only these orders, and only text of a reasonable size.
-- 'look' does nothing but ask how the garage is.
local fromPage = { look = function() end, prices = orders.prices, list = orders.list, buy = orders.buy, out = orders.out, store = orders.store, lock = orders.lock, find = orders.find, sell = orders.sell }

RegisterNetEvent('scarlett-garage:order', function(name, about)
    local player = source  -- who sent it, said by the server. Never take it from what comes inside
    local order = type(name) == 'string' and fromPage[name]
    if not order then return end
    if tooSoon(player) then return tell(player, 'later') end
    order(player, type(about) == 'string' and about:sub(1, 24) or '')
    TriggerClientEvent('scarlett-garage:state', player, look(player))
end)

-- exports['scarlett-garage']:Open(player, 'shop' or 'cars'), for a place of the map or for another resource.
exports('Open', function(player, view)
    player = tonumber(player)
    if not player or not GetPlayerName(player) then return false end
    orders[view == 'shop' and 'shop' or 'cars'](player)
    return true
end)

-- The game or the server may go at any moment: what was put on a car is not lost with them.
CreateThread(function()
    while true do
        Wait(15000)
        for player in pairs(outside) do keep(player) end
    end
end)

CreateThread(function()
    while true do
        Wait(2000)
        for player in pairs(outside) do show(player) end
    end
end)

AddEventHandler('playerDropped', function()
    takeBack(source)
    marked[source] = nil
    lately[source] = nil
end)

AddEventHandler('onResourceStop', function(name)
    if name == GetCurrentResourceName() then for player in pairs(outside) do takeBack(player) end end
end)
