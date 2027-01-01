-- Scarlett Phone (Apache-2.0). Whose each phone is: their number, their name and their money. The applications ask here, and so they are the
-- same with the money of Scarlett and with the one of a framework. framework.lua says where it all comes from.
--
-- For the resources, all of it on the side of the server. The player is their number in the server, and the number of a phone is a text:
--   exports['scarlett-phone']:GetOwner(player)               who is behind, or nil if they have not chosen their character yet
--   exports['scarlett-phone']:GetNumber(player)              '5550142'. Always the same one
--   exports['scarlett-phone']:GetPlayerByNumber(number)      the player that has it now, or nil if they are not here
--   exports['scarlett-phone']:HasOwner(number)               whether somebody has it, also if they are not here
--   exports['scarlett-phone']:GetName(player)
--   exports['scarlett-phone']:GetPeople(player)              { { number, name, near }, ... }: who they may write to without having their number
--   exports['scarlett-phone']:SeesEverybody()                whether those are all the ones that are playing, and not only the ones that are near
--   exports['scarlett-phone']:GetMoney(player)               cash, bank
--   exports['scarlett-phone']:SendMoney(from, to, amount, why)       from bank to bank, all of it or nothing. Returns whether it was done
--   exports['scarlett-phone']:DepositMoney(player, amount, why)      from the cash to the bank
--   event 'scarlett-phone:moneyMoved'                        every movement of the money of a player: framework.lua says how
--   event 'scarlett-phone:character' (player)                they have chosen a character of ESX or QBCore
local people = {}  -- player -> { owner, number, name, at }

local function owner(player) return Framework().owner(player) end

-- Seven digits that nobody else has. It is of the person, not of the session.
local function numberOf(who)
    local number = GetResourceKvpString('number:' .. who)
    if number then return number end
    repeat number = ('%d%06d'):format(math.random(2, 9), math.random(0, 999999)) until not GetResourceKvpString('owner:' .. number)
    SetResourceKvp('number:' .. who, number)
    SetResourceKvp('owner:' .. number, who)
    return number
end

local function look(player)
    player = tonumber(player)
    local who = player and GetPlayerName(player) and owner(player)
    if not who then people[player or 0] = nil return nil end
    local one = people[player]
    if not one or one.owner ~= who then
        local own = Framework().number
        local given = own and own(player)
        if given and GetResourceKvpString('owner:' .. given) ~= who then SetResourceKvp('owner:' .. given, who) end
        one = { owner = who, number = given or numberOf(who) }
        people[player] = one
        FollowMoney(player)
    end
    one.name, one.at = Framework().name(player), GetGameTimer()
    return one
end

-- The same, for the lists of people: what was seen a moment ago is enough, and with a framework asking for each one again is slow.
local function glance(player)
    local one = people[player]
    return one and GetGameTimer() - one.at < 2000 and GetPlayerName(player) and one or look(player)
end

local function playerOf(number)
    if type(number) ~= 'string' or number == '' then return nil end
    for _, player in ipairs(GetPlayers()) do
        player = tonumber(player)
        local one = glance(player)
        if one and one.number == number then
            one = look(player)  -- now that it matters, who they are at this moment
            if one and one.number == number then return player end
        end
    end
end

local function near(one, other)
    if GetPlayerRoutingBucket(one) ~= GetPlayerRoutingBucket(other) then return false end
    return #(GetEntityCoords(GetPlayerPed(one)) - GetEntityCoords(GetPlayerPed(other))) <= (Config.near or 8.0)
end

-- With characters, who somebody is has to be found out by talking to them: only the ones that are near.
local function everybody()
    local who = Config.people or 'auto'
    if who == 'auto' then return not Framework().characters end
    return who == 'all'
end

exports('GetOwner', function(player) local one = look(player) return one and one.owner end)
exports('GetNumber', function(player) local one = look(player) return one and one.number end)
exports('GetPlayerByNumber', playerOf)
exports('HasOwner', function(number) return type(number) == 'string' and #number <= 20 and GetResourceKvpString('owner:' .. number) ~= nil end)
exports('GetName', function(player) local one = look(player) return one and one.name end)
exports('GetPeople', function(player)
    player = tonumber(player)
    local list, all = {}, everybody()
    if not look(player) then return list end
    for _, other in ipairs(GetPlayers()) do
        other = tonumber(other)
        local one = other ~= player and glance(other)
        local close = one and near(player, other)
        if one and (all or close) then list[#list + 1] = { number = one.number, name = one.name, near = close } end
    end
    table.sort(list, function(a, b)
        if a.near ~= b.near then return a.near end
        return a.name:lower() < b.name:lower()
    end)
    return list
end)

exports('SeesEverybody', everybody)

exports('GetMoney', function(player)
    if not look(player) then return nil end
    return Framework().money(tonumber(player))
end)

local function whole(amount) return type(amount) == 'number' and amount >= 1 and amount <= 1000000000 and amount == math.floor(amount) and math.tointeger(amount) or nil end

exports('SendMoney', function(from, to, amount, why)
    from, to, amount = tonumber(from), tonumber(to), whole(amount)
    if not amount or from == to or not look(from) or not look(to) then return false end
    return Framework().send(from, to, amount, tostring(why or '')) == true
end)

exports('DepositMoney', function(player, amount, why)
    player, amount = tonumber(player), whole(amount)
    if not amount or not look(player) then return false end
    return Framework().deposit(player, amount, tostring(why or '')) == true
end)

exports('WithdrawMoney', function(player, amount, why)
    player, amount = tonumber(player), whole(amount)
    if not amount or not look(player) then return false end
    return Framework().withdraw(player, amount, tostring(why or '')) == true
end)

AddEventHandler('scarlett-phone:character', look)
AddEventHandler('playerDropped', function() people[tonumber(source)] = nil end)
