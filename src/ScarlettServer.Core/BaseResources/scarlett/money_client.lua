-- Scarlett (Apache-2.0). The money of this player: on the screen, and in the game.
-- The game has a wallet of its own, and its shops, its workshops and its cash machines charge there. Here both are the same one: the game always
-- has what the server says, and what is spent in it is told to the server, that charges it and answers with what is left.
--   setr scarlett_money_hud on        always on the screen (this is how it comes). left: at the other side. moves: only when it changes. off: never
--   setr scarlett_game_money off      the game goes on with its own money, apart from the one of the server
local EVERY = 250      -- milliseconds
local AGAIN = 1000     -- when the game has not taken what was put in it
local TIMES, LATER = 5, 30000  -- and after so many times, only now and then
local ANSWER = 4000    -- how long the server may take to say what is left
local AFTER_DEATH = 15000

local have             -- what the server says: { cash, bank }
local there            -- what the game had the last time
local first            -- what the game had before all this, to leave it as it was
local seen             -- a change that is not believed until it is still there the next time: the game moves cash and bank one after the other
local tried, asked, quiet, misses = 0, 0, 0, 0
local paused = false

local function can() return type(ScarlettGameMoney) == 'function' and type(ScarlettSetGameMoney) == 'function' end
local function on() return can() and GetConvar('scarlett_game_money', 'on') ~= 'off' end

local LOOKS = { on = true, left = true, moves = true, off = true }
local OTHERS = { 'qb-hud', 'esx_hud' }  -- they already draw the money of their framework
local function look()
    local wanted = GetConvar('scarlett_money_hud', 'on')
    if not LOOKS[wanted] then wanted = 'on' end
    if wanted == 'on' or wanted == 'left' then
        for _, name in ipairs(OTHERS) do if GetResourceState(name) == 'started' then return 'off' end end
    end
    return wanted
end

local shown
local function draw(inHand, saved, asks)
    shown = look()
    if have then SendNUIMessage({ type = 'money', money = { cash = have.cash, bank = have.bank, inHand = inHand, saved = saved }, look = shown, asks = asks, hidden = paused }) end
end
AddEventHandler('scarlett:pageReady', function() draw(0, 0) end)

RegisterNetEvent('scarlett:money', function(cash, bank, inHand, saved, asks)
    if not have or have.cash ~= cash or have.bank ~= bank then misses = 0 end
    have, asked = { cash = cash, bank = bank }, 0
    if misses < TIMES then tried = 0 end
    if HasPage() then return draw(inHand, saved, asks) end
    if asks then exports.scarlett:notify(Scarlett.text('In your pocket %s, in the bank %s', 'Encima %s, en el banco %s', Scarlett.cash(cash), Scarlett.cash(bank))) end
end)

-- ---------------------------------------------------------------- the wallet of the game

local function put(now)
    local cash, bank = ScarlettSetGameMoney(have.cash, have.bank)
    there, seen, tried = cash and { cash = cash, bank = bank } or nil, nil, now
    misses = cash and (cash ~= have.cash or bank ~= have.bank) and misses + 1 or 0
    if misses == TIMES then print(('the game does not take the money of the server: it has %s and %s, and it should have %s and %s'):format(cash, bank, have.cash, have.bank)) end
end

local function follow(now)
    local cash, bank = ScarlettGameMoney()
    if not cash then there, seen = nil, nil return end  -- the game is not ready
    first = first or { cash = cash, bank = bank }
    if IsEntityDead(PlayerPedId()) then quiet = now + AFTER_DEATH end
    if not there then return put(now) end
    local hand, saved = cash - there.cash, bank - there.bank
    if hand == 0 and saved == 0 then
        seen = nil
        if (cash ~= have.cash or bank ~= have.bank) and now - tried > (misses < TIMES and AGAIN or LATER) and now - asked > ANSWER then put(now) end
        return
    end
    if not seen or seen.cash ~= cash or seen.bank ~= bank then seen = { cash = cash, bank = bank } return end
    there, seen = seen, nil
    if cash == have.cash and bank == have.bank then misses = 0 return end  -- it is ours, that came late: an empty wallet takes the game a moment to make
    if now < quiet then return put(now) end  -- what the game takes from who dies is not a purchase
    asked = now
    if hand + saved == 0 then TriggerServerEvent('scarlett:game:moved', saved)
    elseif hand + saved < 0 then TriggerServerEvent('scarlett:game:spent', -(hand + saved), IsPedInAnyVehicle(PlayerPedId(), false))
    else TriggerServerEvent('scarlett:game:earned', hand + saved) end
end

local function leave()
    if first and can() then ScarlettSetGameMoney(first.cash, first.bank) end
    first, there, seen = nil, nil, nil
end

CreateThread(function()
    while true do
        Wait(EVERY)
        if have then
            local now, menu = GetGameTimer(), IsPauseMenuActive() == true
            if menu ~= paused or shown ~= look() then paused = menu draw(0, 0) end
            if on() then follow(now) elseif first then leave() end
        end
    end
end)
AddEventHandler('onClientResourceStop', function(name) if name == GetCurrentResourceName() then leave() end end)
