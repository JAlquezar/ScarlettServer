-- Scarlett Contacts (Apache-2.0). What is kept, always by the number of the phone and not by the player: who is not here finds it when they
-- come back. Nothing here knows who asks: that is looked at in server.lua.
--   book:<number>        { { number, name }, ... }
--   blocked:<number>     { [number] = true }
--   chats:<number>       { [other] = { t = when, u = not read, x = the last text, k = its kind, m = whether it was mine, i = its place, s = the first place that is seen } }
--   chat:<one>:<other>   { n = how many there have been, list = { { i = place, f = who wrote it, x = text, k = kind, t = when, ... }, ... } }
Store = {}

local function read(key) local saved = GetResourceKvpString(key) return saved and json.decode(saved) or {} end
local function save(key, value) if next(value) == nil then DeleteResourceKvp(key) else SetResourceKvp(key, json.encode(value)) end end
local function pair(one, other) return one < other and one .. ':' .. other or other .. ':' .. one end

function Store.book(number) return read('book:' .. number) end

function Store.nameIn(book, number) for _, one in ipairs(book) do if one.number == number then return one.name end end end

-- Adds one or changes its name. False when there is no room.
function Store.keep(number, other, name)
    local book = Store.book(number)
    for i, one in ipairs(book) do if one.number == other then table.remove(book, i) break end end
    if #book >= (Config.most_contacts or 100) then return false end
    book[#book + 1] = { number = other, name = name }
    table.sort(book, function(a, b) return a.name:lower() < b.name:lower() end)
    save('book:' .. number, book)
    return true
end

function Store.drop(number, other)
    local book = Store.book(number)
    for i, one in ipairs(book) do if one.number == other then table.remove(book, i) break end end
    save('book:' .. number, book)
end

function Store.blocked(number) return read('blocked:' .. number) end
function Store.block(number, other, on)
    local all = Store.blocked(number)
    all[other] = on or nil
    save('blocked:' .. number, all)
end

function Store.chats(number) return read('chats:' .. number) end

-- What neither of the two sees any more is not kept.
local function tidy(one, other)
    if not Store.chats(one)[other] and not Store.chats(other)[one] then DeleteResourceKvp('chat:' .. pair(one, other)) end
end

local function note(number, other, message, mine)
    local chats, count, oldest = Store.chats(number), 0, nil
    local chat = chats[other] or { s = message.i }
    chat.t, chat.x, chat.k, chat.m, chat.i = message.t, message.x, message.k, mine or nil, message.i
    chat.u = not mine and (chat.u or 0) + 1 or nil
    chats[other] = chat
    for key, one in pairs(chats) do
        count = count + 1
        if key ~= other and (not oldest or one.t < chats[oldest].t) then oldest = key end
    end
    if count > (Config.most_chats or 60) then chats[oldest] = nil else oldest = nil end
    save('chats:' .. number, chats)
    if oldest then tidy(number, oldest) end
end

-- A message that was not wanted is kept for who wrote it, and the other one never hears of it.
function Store.write(from, to, message)
    local key = 'chat:' .. pair(from, to)
    local chat = read(key)
    chat.n, chat.list = (chat.n or 0) + 1, chat.list or {}
    message.i, message.f, message.t = chat.n, from, os.time()
    message.no = Store.blocked(to)[from] or nil
    chat.list[#chat.list + 1] = message
    while #chat.list > (Config.most_messages or 100) do table.remove(chat.list, 1) end
    save(key, chat)
    note(from, to, message, true)
    if message.no then return false end
    note(to, from, message, false)
    return true
end

-- What one of the two sees of a conversation.
function Store.talk(number, other)
    local since, list = (Store.chats(number)[other] or {}).s, {}
    if not since then return list end
    for _, message in ipairs(read('chat:' .. pair(number, other)).list or {}) do
        if message.i >= since and (message.f == number or not message.no) then
            list[#list + 1] = { i = message.i, mine = message.f == number, x = message.x, k = message.k, t = message.t, name = message.name, p = message.p }
        end
    end
    return list
end

function Store.find(number, other, i)
    for _, message in ipairs(read('chat:' .. pair(number, other)).list or {}) do
        if message.i == i and (message.f == number or not message.no) then return message end
    end
end

function Store.seen(number, other)
    local chats = Store.chats(number)
    if not chats[other] or not chats[other].u then return end
    chats[other].u = nil
    save('chats:' .. number, chats)
end

-- Out of the list of one. The other one still has it.
function Store.clear(number, other)
    local chats = Store.chats(number)
    chats[other] = nil
    save('chats:' .. number, chats)
    tidy(number, other)
end

function Store.unread(number)
    local all = 0
    for _, chat in pairs(Store.chats(number)) do all = all + (chat.u or 0) end
    return all
end
