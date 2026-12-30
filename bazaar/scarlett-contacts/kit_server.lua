-- The kit of the applications of Scarlett Phone (Apache-2.0), on the side of the server: what the page asks for arrives here. See kit.lua.
--
--   PhoneOrders(orders, { state = function(player), pause = 400, free = { look = true } })
--       orders.name(player, about)   about is always a table, and anything may be in it. It returns true if it was done, and then the same
--                                    request does not do it again if it arrives twice
--       state(player)                how everything is for them: it goes to their page after each order. nil sends nothing
--       pause                        the milliseconds between two orders of a player. The ones of "free" do not count: they change nothing
--   PhoneShow(player)                sends them the state now
--   PhoneTell(player, key, good, ...)
--   PhoneClean(text, most)           a text of a player in one line, with so many letters at most
local ME = GetCurrentResourceName()
local lately, done, state = {}, {}, nil

function PhoneTell(player, key, good, ...) TriggerClientEvent(ME .. ':page:tell', player, key, good, ...) end

function PhoneShow(player)
    local now = state(player)
    if now then TriggerClientEvent(ME .. ':page:state', player, now) end
end

function PhoneClean(text, most)
    if type(text) ~= 'string' then return '' end
    text = text:sub(1, most * 4)
    while #text > 0 and not utf8.len(text) do text = text:sub(1, -2) end  -- cut in the middle of a letter
    text = text:gsub('%c', ' '):match('^%s*(.-)%s*$')
    local after = utf8.offset(text, most + 1)
    return after and text:sub(1, after - 1) or text
end

function PhoneOrders(orders, how)
    state = how.state
    RegisterNetEvent(ME .. ':page:order', function(name, about, mark)
        local player = source  -- who sent it, said by the server. Never take it from what comes inside
        local order = type(name) == 'string' and orders[name]
        if not order then return end
        about = type(about) == 'table' and about or {}
        if how.free and how.free[name] then
            order(player, about)
            return PhoneShow(player)
        end
        if type(mark) ~= 'string' or #mark < 4 or #mark > 64 then return end
        local mine = done[player] or {}
        done[player] = mine
        if mine[mark] then return PhoneShow(player) end
        if GetGameTimer() - (lately[player] or -10000) < (how.pause or 400) then
            PhoneTell(player, 'later', false)
            return PhoneShow(player)
        end
        lately[player] = GetGameTimer()
        if order(player, about) then
            mine[mark], mine[#mine + 1] = true, mark
            if #mine > 50 then mine[table.remove(mine, 1)] = nil end
        end
        PhoneShow(player)
    end)
end

AddEventHandler('playerDropped', function() lately[source], done[source] = nil, nil end)
