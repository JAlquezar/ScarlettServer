-- Scarlett Contacts (Apache-2.0). The calls: one rings, the other one answers, and from there they hear each other wherever they are. What they say
-- goes by the voice of the server, and only between the two of them: SetPlayerCall(player, number).
local phone = exports['scarlett-phone']
local tell = PhoneTell
local calls, last = {}, 0  -- player -> { from, to, me, other, number, since }, the same table for the two of them

local function say(player, what, number, name) TriggerClientEvent('scarlett-contacts:call', player, what, number, name) end
local function nameFor(player, number, other)
    return Store.nameIn(Store.book(phone:GetNumber(player) or ''), number) or phone:SeesEverybody() and other and phone:GetName(other) or nil
end

-- What the page of this player draws, or nothing.
function CallOf(player)
    local call = calls[player]
    if not call then return nil end
    local mine = call.from == player
    local number, other = mine and call.other or call.me, mine and call.to or call.from
    return { number = number, name = nameFor(player, number, other), mine = mine, talking = call.since ~= nil, seconds = call.since and (GetGameTimer() - call.since) // 1000 or 0 }
end

function CallOrders(orders, how)
    local function finish(call, why)
        for _, player in ipairs({ call.from, call.to or nil }) do
            if calls[player] == call then
                calls[player] = nil
                if call.since then SetPlayerCall(player, 0) end
                if GetPlayerName(player) then
                    say(player, why, player == call.from and call.other or call.me, nameFor(player, player == call.from and call.other or call.me, player == call.from and call.to or call.from))
                    how.show(player)
                end
            end
        end
        -- Who did not answer finds it in their messages.
        if not call.since and Config.messages ~= false then how.missed(call.from, call.me, call.other) end
    end

    function orders.call(player, about)
        local to, me = how.number(player, about.number)
        if not to or Config.calls == false then return end
        if calls[player] then return tell(player, 'calling', false) end
        local other = phone:GetPlayerByNumber(to)
        if not other then return tell(player, 'not_here', false) end
        if calls[other] then return tell(player, 'busy', false) end
        -- Somebody who blocked them is not told, and for who calls it only rings.
        local hears = not Store.blocked(to)[me]
        last = last % 400000 + 1
        local call = { from = player, to = hears and other or nil, me = me, other = to, number = 1000000 + last }
        calls[player] = call
        say(player, 'rings', to, nameFor(player, to, other))
        if hears then
            calls[other] = call
            say(other, 'asks', me, nameFor(other, me, player))
            how.show(other)
        end
        SetTimeout((Config.rings or 30) * 1000, function() if calls[player] == call and not call.since then finish(call, 'nobody') end end)
        return true
    end

    function orders.answer(player)
        local call = calls[player]
        if not call or call.since or call.to ~= player then return end
        call.since = GetGameTimer()
        SetPlayerCall(call.from, call.number)
        SetPlayerCall(call.to, call.number)
        say(call.from, 'talks', call.other, nameFor(call.from, call.other, call.to))
        say(call.to, 'talks', call.me, nameFor(call.to, call.me, call.from))
        how.show(call.from)
    end

    function orders.hang(player)
        local call = calls[player]
        if call then finish(call, 'ends') end
    end

    for _, name in ipairs({ 'answer', 'hang' }) do
        RegisterCommand(name, function(player)
            if player == 0 then return end
            orders[name](player)
            how.show(player)
        end, false)
    end
    local function explain()
        TriggerEvent('chat:describe', 'answer', { en = 'Answers the phone', es = 'Contesta al teléfono', pt = 'Atende o telefone' }, {})
        TriggerEvent('chat:describe', 'hang', { en = 'Hangs up the phone', es = 'Cuelga el teléfono', pt = 'Desliga o telefone' }, {})
    end
    AddEventHandler('chat:ready', explain)
    explain()

    AddEventHandler('playerDropped', function() orders.hang(source) end)
    AddEventHandler('scarlett-phone:character', function(player) orders.hang(player) end)
    AddEventHandler('onResourceStop', function(name)
        if name ~= GetCurrentResourceName() then return end
        for player, call in pairs(calls) do if call.since then SetPlayerCall(player, 0) end end
    end)
end

-- For the other resources: exports['scarlett-contacts']:GetCall(player) is the player they talk to, or nil.
exports('GetCall', function(player)
    local call = calls[tonumber(player)]
    return call and call.since and (call.from == tonumber(player) and call.to or call.from) or nil
end)
