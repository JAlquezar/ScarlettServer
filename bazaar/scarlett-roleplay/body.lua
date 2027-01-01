-- Scarlett Roleplay (Apache-2.0). Hunger, thirst and wounds. The server counts what each one has eaten; their game takes the health away.
--   set scarlett_needs auto      hunger and thirst when there is a food shop on the map (this is how it comes)
--   set scarlett_needs on|off    always, or never
--   setr scarlett_injuries off   nobody bleeds
local fed = {}  -- player -> { food, drink }, from 0 to 100

local function on()
    local how = GetConvar('scarlett_needs', 'auto')
    if how == 'on' or how == 'off' then return how == 'on' end
    return GetResourceState('scarlett') == 'started' and exports.scarlett:CountPlaces('food') > 0
end

-- At nothing the bars go away.
local function tell(player)
    local mine = on() and not Aside() and fed[player]
    if mine then TriggerClientEvent('scarlett-roleplay:needs', player, math.floor(mine.food), math.floor(mine.drink)) else TriggerClientEvent('scarlett-roleplay:needs', player) end
end

local function load(player)
    local owner = Owner(player)
    if not owner then return nil end
    local file = File(owner)
    fed[player] = { food = tonumber(file.food) or 100, drink = tonumber(file.drink) or 100, owner = owner }
    return fed[player]
end

local function add(player, food, drink)
    local mine = fed[player]
    if not mine or mine.owner ~= Owner(player) then mine = load(player) end
    if not mine then return end
    mine.food, mine.drink = math.max(0, math.min(100, mine.food + food)), math.max(0, math.min(100, mine.drink + drink))
    local file = File(mine.owner)
    file.food, file.drink = mine.food, mine.drink
    KeepFile(mine.owner)
end

local was = {}  -- player -> whether they were told that there is hunger here
function Hunger(player)
    if not on() or GetEntityHealth(GetPlayerPed(player)) <= 0 then
        if was[player] and not on() then was[player] = nil tell(player) end
        return
    end
    was[player] = true
    add(player, -100 / Config.food, -100 / Config.drink)
    tell(player)
end

RegisterNetEvent('scarlett-roleplay:here', function()
    local player = tonumber(source)
    if Aside() or not load(player) then return end
    was[player] = on() or nil
    tell(player)
end)
AddEventHandler('playerDropped', function() local player = tonumber(source) fed[player], was[player] = nil, nil end)

-- What is eaten: { food, drink, stops }. scarlett-city says it, and any other resource may.
AddEventHandler('scarlett:consumed', function(player, what)
    if Aside() then return end
    player = tonumber(player)
    add(player, tonumber(what.food) or 0, tonumber(what.drink) or 0)
    tell(player)
    if what.stops then TriggerClientEvent('scarlett-roleplay:closed', player) end
end)
-- And what is bought in the shops of the game: it says each bite and each sip.
AddEventHandler('scarlett:itemConsumed', function(player, kind)
    TriggerEvent('scarlett:consumed', player, { food = kind == 'food' and Config.bite or 0, drink = kind ~= 'food' and Config.sip or 0 })
end)
AddEventHandler('scarlett:healed', function(player) if not Aside() then TriggerClientEvent('scarlett-roleplay:closed', tonumber(player)) end end)
