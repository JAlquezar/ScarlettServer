-- Scarlett Bank (Apache-2.0). The page only says to whom and how much. Who asks for it, whether there is enough and whether the other one is
-- here is looked at in this file, and scarlett-phone moves the money: it knows whether it is the one of Scarlett, of ESX or of QBCore.
local phone = exports['scarlett-phone']
local tell = PhoneTell
local sending  -- { from, to }: these two movements are written by whoever sends, with the names

local function dollars(amount) return { money = amount } end  -- the game of each player writes it in its language

-- ---------------------------------------------------------------- the movements: { t = when, a = how much, n = with whom, w = why, k = kind, b = what is left in the bank }

local function key(player)
    local owner = phone:GetOwner(player)
    return owner and 'moves:' .. owner
end

local function movements(player)
    local at = key(player)
    local saved = at and GetResourceKvpString(at)
    return saved and json.decode(saved) or {}
end

local function write(player, one)
    local at = key(player)
    if not at then return end
    local list = movements(player)
    local _, bank = phone:GetMoney(player)
    one.t, one.b = os.time(), bank
    table.insert(list, 1, one)
    while #list > (Config.movements or 40) do table.remove(list) end
    SetResourceKvp(at, json.encode(list))
end

-- Whom it can be sent to: the ones of their phone book, and the ones that the phone may show. Those that are not here are seen, but not offered.
local function people(player)
    local list, known = {}, {}
    if GetResourceState('scarlett-contacts') == 'started' then
        local ok, book = pcall(function() return exports['scarlett-contacts']:GetContacts(player) end)
        for _, one in ipairs(ok and book or {}) do
            known[one.number] = true
            list[#list + 1] = { number = one.number, name = one.name, mine = true, here = phone:GetPlayerByNumber(one.number) ~= nil }
        end
    end
    for _, one in ipairs(phone:GetPeople(player)) do
        if not known[one.number] then list[#list + 1] = { number = one.number, name = one.name, near = one.near, here = true } end
    end
    return list
end

-- ---------------------------------------------------------------- the cash machines

local REACH = 4.0  -- metres that they may move while they use it
local machines, asked = {}, {}  -- player -> where they stood when they began, and when they asked for the last time

function AtMachine(player)
    local at = machines[player]
    return at ~= nil and GetEntityHealth(GetPlayerPed(player)) > 0 and #(GetEntityCoords(GetPlayerPed(player)) - at) <= REACH
end

local function openMachine(player)
    player = tonumber(player)
    local me = player and GetPlayerPed(player) or 0
    if Config.machines == false or me == 0 or GetEntityHealth(me) <= 0 or GetVehiclePedIsIn(me, false) ~= 0 then return false end
    machines[player] = GetEntityCoords(me)
    TriggerClientEvent('scarlett-bank:machine', player)
    return true
end
-- For another resource with machines of its own. It answers whether the page is opened.
exports('OpenMachine', openMachine)

-- Their game says that they are in front of one of the map, that the server does not know. All that it opens is their own money.
RegisterNetEvent('scarlett-bank:machine', function()
    local player = tonumber(source)
    if GetGameTimer() - (asked[player] or -10000) < 1000 then return end
    asked[player] = GetGameTimer()
    openMachine(player)
end)
RegisterNetEvent('scarlett-bank:left', function() machines[tonumber(source)] = nil end)
-- The first time that their game finds one: what the game does in them goes, so that the same key does not open two things.
RegisterNetEvent('scarlett-bank:found', function() if Config.machines ~= false then ScarlettSetWorldSystem(tonumber(source), 'ATMs', false) end end)
AddEventHandler('playerDropped', function() machines[tonumber(source)], asked[tonumber(source)] = nil, nil end)

local function look(player)
    local cash, bank = phone:GetMoney(player)
    if not cash then return nil end
    return {
        cash = cash, bank = bank, number = phone:GetNumber(player), moves = movements(player), people = people(player),
        least = math.max(1, Config.least or 1), most = Config.most or 1000000, deposit = Config.deposit ~= false, machine = AtMachine(player),
    }
end

-- Every movement of the money comes here, also the ones of other resources: the garage, a race, a shop, the pay of a job.
AddEventHandler('scarlett-phone:moneyMoved', function(player, cash, bank, why, resource)
    if sending and (sending.from == player or sending.to == player) then return end
    if cash + bank == 0 then return write(player, { a = math.abs(bank), k = bank > 0 and 'in' or 'out' }) end
    write(player, { a = cash + bank, w = why ~= '' and why or resource })
end)

-- ---------------------------------------------------------------- what can be asked for

local function amountOf(value)
    value = math.tointeger(tonumber(value))
    if value and value >= math.max(1, Config.least or 1) and value <= (Config.most or 1000000) then return value end
end

local orders = {}

function orders.look(player) if not phone:GetOwner(player) then tell(player, 'not_ready', false) end end

function orders.send(player, about)
    local amount = amountOf(about.amount)
    if not amount then return tell(player, 'bad_amount', false, dollars(Config.least or 1), dollars(Config.most or 1000000)) end
    if type(about.to) ~= 'string' then return tell(player, 'gone', false) end
    if about.to == phone:GetNumber(player) then return tell(player, 'yourself', false) end
    local other = phone:GetPlayerByNumber(about.to)
    if not other then return tell(player, 'gone', false) end
    local _, bank = phone:GetMoney(player)
    if not bank then return tell(player, 'not_ready', false) end
    if bank < amount then return tell(player, 'poor', false) end
    local why, from, to = PhoneClean(about.why, 40), phone:GetName(player), phone:GetName(other)
    sending = { from = player, to = other }
    local ok, done = pcall(function() return phone:SendMoney(player, other, amount, why == '' and 'bank' or 'bank: ' .. why) end)
    sending = nil
    if not ok or not done then
        if not ok then print('the money was not sent: ' .. tostring(done)) end
        return tell(player, 'failed', false)
    end
    write(player, { a = -amount, n = to, w = why })
    write(other, { a = amount, n = from, w = why })
    tell(player, 'sent', true, dollars(amount), to)
    tell(other, 'got', true, dollars(amount), from)
    PhoneShow(other)  -- if they have the page open, they see it arrive
    return true
end

function orders.deposit(player, about)
    if Config.deposit == false and not AtMachine(player) then return tell(player, 'deposit_off', false) end
    local amount, cash = math.tointeger(tonumber(about.amount)), phone:GetMoney(player)
    if not cash then return tell(player, 'not_ready', false) end
    if not amount or amount < 1 or amount > cash then return tell(player, 'bad_amount', false, dollars(1), dollars(cash)) end
    if not phone:DepositMoney(player, amount, 'bank') then return tell(player, 'failed', false) end
    tell(player, 'deposited', true, dollars(amount))
    return true
end

function orders.withdraw(player, about)
    if not AtMachine(player) then return tell(player, 'no_machine', false) end
    local amount, _, bank = math.tointeger(tonumber(about.amount)), phone:GetMoney(player)
    if not bank then return tell(player, 'not_ready', false) end
    if not amount or amount < 1 or amount > bank then return tell(player, 'bad_amount', false, dollars(1), dollars(bank)) end
    if not phone:WithdrawMoney(player, amount, 'cash machine') then return tell(player, 'failed', false) end
    tell(player, 'withdrawn', true, dollars(amount))
    return true
end

PhoneOrders(orders, { state = look, free = { look = true } })
