-- Scarlett Contacts (Apache-2.0). Who may do what. The page says which number and which text: who asks, whether that number exists, whether they
-- are silenced and where they are is known here.
local phone = exports['scarlett-phone']
local looking = {}  -- player -> the number of the conversation that they have open, or '' with the page open on something else
local tell = PhoneTell

local function count(player)
    local number = phone:GetNumber(player)
    TriggerClientEvent('scarlett-contacts:count', player, number and Store.unread(number) or 0)
end

-- What the page draws. A conversation only goes to who has it open.
local function state(player)
    local me = phone:GetNumber(player)
    if not me then return nil end
    local book, blocked, contacts, chats, names, here = Store.book(me), Store.blocked(me), {}, {}, {}, {}
    local people = phone:GetPeople(player)
    for _, one in ipairs(people) do names[one.number], here[one.number] = one.name, true end
    for i, one in ipairs(book) do
        names[one.number] = one.name
        contacts[i] = { number = one.number, name = one.name, here = here[one.number] or phone:GetPlayerByNumber(one.number) ~= nil }
    end
    for number, one in pairs(Store.chats(me)) do
        chats[#chats + 1] = { number = number, name = names[number], unread = one.u or 0, text = one.x, kind = one.k, mine = one.m or false, t = one.t, here = here[number] or false }
    end
    table.sort(chats, function(a, b) return a.t > b.t end)
    local open, chat = looking[player], nil
    if open and open ~= '' then chat = { number = open, name = names[open], here = here[open] or phone:GetPlayerByNumber(open) ~= nil, list = Store.talk(me, open) } end
    -- Of a place, the page only learns how far it is.
    local ped = chat and GetPlayerPed(player)
    for _, message in ipairs(chat and chat.list or {}) do
        local at = message.p
        message.p = nil
        if at and DoesEntityExist(ped) then message.d = math.floor(#(GetEntityCoords(ped) - vector3(at[1], at[2], at[3]))) end
    end
    local no = {}
    for number in pairs(blocked) do no[#no + 1] = number end
    return {
        number = me, contacts = contacts, people = people, chats = chats, chat = chat, blocked = no, longest = Config.longest or 240,
        messages = Config.messages ~= false, places = Config.places ~= false, logged = Config.log == true, bank = GetResourceState('scarlett-bank') == 'started',
        calls = Config.calls ~= false and SetPlayerCall ~= nil, call = CallOf(player),
    }
end

-- The number that comes from a page, if it belongs to somebody else.
local function numberIn(player, value)
    local me = phone:GetNumber(player)
    if not me then return tell(player, 'not_ready', false) end
    if type(value) ~= 'string' or not value:find('^%d+$') or not phone:HasOwner(value) then return tell(player, 'bad_number', false) end
    if value == me then return tell(player, 'yourself', false) end
    return value, me
end

local function send(player, me, to, message)
    local arrived = Store.write(me, to, message)
    if Config.log then print(('%s (%s) to %s: %s'):format(GetPlayerName(player), me, to, message.x or message.k)) end
    if looking[player] == to then Store.seen(me, to) end
    local other = arrived and phone:GetPlayerByNumber(to)
    if not other then return end
    if looking[other] == me then Store.seen(to, me) end
    if looking[other] then PhoneShow(other) end
    count(other)
    if looking[other] ~= me and Config.notice ~= false then
        TriggerClientEvent('scarlett-contacts:arrived', other, Store.nameIn(Store.book(to), me) or (phone:SeesEverybody() and phone:GetName(player)) or nil, me, message.k, message.x or '')
    end
end

local orders = {}
CallOrders(orders, {
    number = numberIn, show = function(player) if looking[player] then PhoneShow(player) end end,
    missed = function(from, me, to) send(from, me, to, { k = 'missed' }) end,
})

-- The page opened, or shows something else: { chat = number } when it is a conversation.
function orders.look(player, about)
    local me = phone:GetNumber(player)
    if not me then return tell(player, 'not_ready', false) end
    local chat = type(about.chat) == 'string' and about.chat:find('^%d+$') and #about.chat <= 20 and about.chat or ''
    looking[player] = chat
    if chat ~= '' then
        Store.seen(me, chat)
        count(player)
    end
end

function orders.closed(player) looking[player] = nil end
function orders.count(player) count(player) end
AddEventHandler('scarlett-phone:character', function(player) looking[player] = nil count(player) end)  -- another character, another phone

function orders.send(player, about)
    local to, me = numberIn(player, about.to)
    if not to or Config.messages == false then return end
    if IsPlayerChatMuted(player) then return tell(player, 'muted', false) end
    local text = PhoneClean(about.text, Config.longest or 240)
    if text == '' then return tell(player, 'empty_text', false) end
    send(player, me, to, { x = text })
    return true
end

-- Where they are is what the server knows, and not what their page says.
function orders.place(player, about)
    local to, me = numberIn(player, about.to)
    if not to or Config.messages == false or Config.places == false then return end
    if IsPlayerChatMuted(player) then return tell(player, 'muted', false) end
    local at = GetEntityCoords(GetPlayerPed(player))
    send(player, me, to, { k = 'place', p = { math.floor(at.x), math.floor(at.y), math.floor(at.z) } })
    return true
end

function orders.mark(player, about)
    local with, me = numberIn(player, about.number)
    local message = with and Store.find(me, with, about.i)
    if not message or not message.p then return end
    TriggerClientEvent('scarlett-contacts:mark', player, message.p[1], message.p[2], message.p[3], Store.nameIn(Store.book(me), with) or with)
    tell(player, 'marked', true)
end

function orders.share(player)
    local me = phone:GetNumber(player)
    if not me or Config.messages == false then return tell(player, 'not_ready', false) end
    if IsPlayerChatMuted(player) then return tell(player, 'muted', false) end
    local names = {}
    for _, one in ipairs(phone:GetPeople(player)) do
        if one.near and #names < 8 then
            names[#names + 1] = one.name
            send(player, me, one.number, { k = 'card', name = phone:GetName(player) })
        end
    end
    if #names == 0 then return tell(player, 'shared_none', false) end
    tell(player, 'shared', true, table.concat(names, ', '))
    return true
end

function orders.keep(player, about)
    local number, me = numberIn(player, about.number)
    if not number then return end
    local name = PhoneClean(about.name, 32)
    if name == '' then return tell(player, 'bad_name', false) end
    if not Store.keep(me, number, name) then return tell(player, 'full', false) end
    tell(player, 'saved', true, name)
    return true
end

function orders.remove(player, about)
    local number, me = numberIn(player, about.number)
    local name = number and Store.nameIn(Store.book(me), number)
    if not name then return end
    Store.drop(me, number)
    tell(player, 'removed', true, name)
    return true
end

function orders.block(player, about)
    local number, me = numberIn(player, about.number)
    if not number then return end
    Store.block(me, number, about.on == true)
    tell(player, about.on == true and 'blocked' or 'unblocked', true)
    return true
end

function orders.clear(player, about)
    local number, me = numberIn(player, about.number)
    if not number then return end
    Store.clear(me, number)
    if looking[player] == number then looking[player] = '' end
    count(player)
    tell(player, 'cleared', true)
    return true
end

PhoneOrders(orders, { state = function(player) if looking[player] then return state(player) end end, pause = Config.pause or 500, free = { look = true, closed = true, count = true, mark = true, answer = true, hang = true } })

-- For the other resources:
--   exports['scarlett-contacts']:GetContacts(player)              { { number, name }, ... }
--   exports['scarlett-contacts']:SendMessage(from, to, text)      from one player to a number, as if they had written it. Returns whether it could be
exports('GetContacts', function(player)
    local number = phone:GetNumber(player)
    return number and Store.book(number) or {}
end)
exports('SendMessage', function(from, to, text)
    from = tonumber(from)
    local me = from and phone:GetNumber(from)
    text = PhoneClean(text, Config.longest or 240)
    if not me or text == '' or me == to or not phone:HasOwner(to) then return false end
    send(from, me, to, { x = text })
    return true
end)

AddEventHandler('playerDropped', function() looking[source] = nil end)
