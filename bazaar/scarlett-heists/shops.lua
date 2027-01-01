-- Scarlett Heists (Apache-2.0). The shops. The owner puts each one with /place register, standing where the one behind the counter will be and looking at
-- the customers. Who robs has to stay there, alive and with a weapon in their hand: the server looks at it all the time, and gives the money little by little.
local T, notify = Scarlett.text, Scarlett.notify
local EMPTY = { [0] = true, [0xA2719263] = true, [0x5595784F] = true }  -- nothing in the hand
local COWER = '0x087CD49C'  -- the scene of this game
local LOOKS = 4  -- times that it is looked at between one handful and the next

local keepers, rest, rests, busy = {}, {}, {}, 0  -- place -> { ped, at, robbed }, place -> until when, who plays -> until when, and how many now

local function keep()
    if GetResourceState('scarlett') ~= 'started' then return end
    local there = {}
    for _, place in ipairs(exports.scarlett:GetPlaces('register')) do
        there[place.id] = true
        if not keepers[place.id] then
            local models = Config.shop.keepers
            local ped = ScarlettPlacePed(models[place.id % #models + 1], place.at.x, place.at.y, place.at.z, place.heading)
            keepers[place.id] = { ped = ped, at = place.at }
            if ped ~= 0 then Scarlett.target('shop' .. place.id, { placed = ped, reach = 4.0, label = T('Rob the shop', 'Robar la tienda'), use = function(player) Rob(player, place.id) end }) end
        end
    end
    for id, keeper in pairs(keepers) do
        if not there[id] then
            Scarlett.target('shop' .. id)
            ScarlettRemovePlaced(keeper.ped)
            keepers[id] = nil
        end
    end
end
AddEventHandler('scarlett:placesChanged', keep)

-- Why a player cannot rob, or nothing.
local function cannot(player, keeper)
    local at = Scarlett.where(player)
    if not Alive(player) or not at then return T('You are dead', 'Estás muerto') end
    if GetPlayerRoutingBucket(player) ~= 0 or #(at - keeper.at) > Config.shop.near then return T('You have gone too far away', 'Te has alejado demasiado') end
    if GetVehiclePedIsIn(GetPlayerPed(player)) ~= 0 then return T('Not from a vehicle', 'Desde un vehículo no') end
    if EMPTY[GetSelectedPedWeapon(GetPlayerPed(player)) & 0xFFFFFFFF] then return T('With nothing in your hand nobody is afraid of you', 'Sin un arma en la mano no das miedo') end
end

local function alarm(player, keeper)
    if GetPlayerWantedLevel(player) < Config.shop.stars then SetPlayerWantedLevel(player, Config.shop.stars, false) end
    if Roleplay() then Roleplay():CallPolice(T('A shop is being robbed', 'Están robando una tienda'), keeper.at) end
end

function Rob(player, id)
    local keeper, owner, now, how = keepers[id], Scarlett.owner(player), GetGameTimer(), Config.shop
    if not keeper or not owner or keeper.robbed then return end
    local no = cannot(player, keeper)
    if not no and exports.scarlett:IsHeld(player) then return end
    if not no and (rest[id] or 0) > now then no = T('The till is empty. Come back in %d min', 'La caja está vacía. Vuelve en %d min', math.ceil((rest[id] - now) / MINUTE)) end
    if not no and (rests[owner] or 0) > now then no = T('They are looking for you. Wait %d min', 'Te están buscando. Espera %d min', math.ceil((rests[owner] - now) / MINUTE)) end
    if not no and busy >= how.at_once then no = T('There are too many robberies now', 'Ahora hay demasiados robos') end
    if not no and how.police > 0 and (not Roleplay() or Roleplay():CountPolice() < how.police) then no = T('There is not enough police working', 'No hay bastantes policías trabajando') end
    if no then return notify(player, no, 'bad') end

    keeper.robbed, busy, rest[id], rests[owner] = true, busy + 1, now + how.rest * MINUTE, now + how.player_rest * MINUTE
    ScarlettActPlaced(keeper.ped, { scenario = 'hands' })
    notify(player, T('Stay near, with the weapon in your hand, until the till is empty', 'Quédate cerca, con el arma en la mano, hasta vaciar la caja'))
    alarm(player, keeper)
    CreateThread(function()
        local left, total, why = math.random(how.till[1], how.till[2]), 0, nil
        for turn = 1, how.handfuls do
            TriggerClientEvent('scarlett-heists:bar', player, (turn - 1) / how.handfuls)
            for _ = 1, LOOKS do
                Wait(math.floor(how.seconds * MINUTE / 60 / LOOKS))
                why = not keepers[id] and T('The shop has closed', 'La tienda ha cerrado') or cannot(player, keeper)
                if why then break end
            end
            if why then break end
            local some = turn == how.handfuls and left or left // (how.handfuls - turn + 1)
            left, total = left - some, total + some
            Loot(player, some, keeper.at)
        end
        busy, keeper.robbed = busy - 1, nil
        ScarlettActPlaced(keeper.ped, { scenario = COWER })
        SetTimeout(math.floor(MINUTE / 2), function() if keepers[id] == keeper and not keeper.robbed then ScarlettActPlaced(keeper.ped) end end)
        TriggerEvent('scarlett-heists:robbed', player, id, total)
        if not GetPlayerName(player) then return end
        TriggerClientEvent('scarlett-heists:bar', player)
        if why then notify(player, why, 'bad') end
        if total > 0 and Alive(player) then
            notify(player, T('You have %s in the bag. Get %d m away from here and keep it for %d min, and it is yours', 'Llevas %s en la bolsa. Aléjate %d m de aquí y aguanta %d min con ella, y es tuyo', Scarlett.cash(total), math.floor(Config.bag.away), Config.bag.minutes))
        end
    end)
end

Scarlett.place('register', { label = Config.shop.label, colour = Config.shop.colour, icon = Config.shop.icon, reach = 3.0, use = function(player, place) Rob(player, place.id) end })
keep()
