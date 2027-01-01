-- Scarlett Heists (Apache-2.0). To search who is dead: a part of what they had in their pocket and some of their bag. Once each time that they die.
local T, notify = Scarlett.text, Scarlett.notify
local how = Config.bodies
local LOOKS = 4

local busy, rests = {}, {}  -- the one that searches, and the one that is searched -> true; who was searched -> until when

local function near(player, other)
    if not Alive(player) or not GetPlayerName(other) or Alive(other) then return false end
    local at, there = Scarlett.where(player), Scarlett.where(other)
    return at and there and GetPlayerRoutingBucket(player) == GetPlayerRoutingBucket(other) and #(at - there) <= how.near + 1.0
end

local function take(player, other)
    local cash, things = math.min(math.floor((Scarlett.money.get(other) or 0) * how.part), how.most), {}
    if cash > 0 and Scarlett.money.take(other, cash, 'heists: searched') then
        if not Scarlett.money.give(player, cash, 'heists: body') then Scarlett.money.give(other, cash, 'heists: back') cash = 0 end
    else cash = 0 end
    local all = Scarlett.bag.all(other)
    while #things < how.things and #all > 0 do
        local it = table.remove(all, math.random(#all))
        if Scarlett.bag.take(other, it.id, 1) then
            if Scarlett.bag.give(player, it.id, 1) then things[#things + 1] = it.label else Scarlett.bag.give(other, it.id, 1) end
        end
    end
    return cash, things
end

local function search(player, other)
    local owner = Scarlett.owner(other)
    if busy[player] or busy[other] or not owner or not near(player, other) then return end
    if (rests[owner] or 0) > GetGameTimer() then return notify(player, T('Somebody has already searched here', 'Aquí ya ha registrado alguien'), 'bad') end
    busy[player], busy[other] = true, true
    notify(player, T('You are searching. Stay near', 'Estás registrando. Quédate cerca'))
    notify(other, T('%s is searching you', '%s te está registrando', Scarlett.name(player)), 'bad')
    CreateThread(function()
        local still = true
        for _ = 1, LOOKS do
            Wait(math.floor(how.seconds * MINUTE / 60 / LOOKS))
            still = near(player, other) and Scarlett.owner(other) == owner
            if not still then break end
        end
        busy[player], busy[other] = nil, nil
        if not still then return GetPlayerName(player) and notify(player, T('You have stopped searching', 'Has dejado de registrar'), 'bad') end
        rests[owner] = GetGameTimer() + how.rest * MINUTE
        local cash, things = take(player, other)
        if cash == 0 and #things == 0 then return notify(player, T('There is nothing here', 'No lleva nada')) end
        notify(player, T('You find %s', 'Encuentras %s', Scarlett.cash(cash)), 'good')
        notify(other, T('They take %s from you', 'Te quitan %s', Scarlett.cash(cash)), 'bad')
        for _, label in ipairs(things) do
            notify(player, T('And this: %s', 'Y esto: %s', label), 'good')
            notify(other, T('They take away: %s', 'Te quitan: %s', label), 'bad')
        end
    end)
end

local function offer()
    local on = how.on == true or how.on == 'roleplay' and Roleplay() ~= nil
    Scarlett.target('body', on and { kind = 'player', dead = true, reach = how.near, label = T('Search the body', 'Registrar el cuerpo'), use = function(player, what) search(player, what.player) end } or nil)
end
AddEventHandler('onResourceStart', function(name) if name == 'scarlett-roleplay' then SetTimeout(0, offer) end end)
AddEventHandler('onResourceStop', function(name) if name == 'scarlett-roleplay' then SetTimeout(500, offer) end end)
offer()
