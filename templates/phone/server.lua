-- The notes of each character, and what can be asked for from the page. Whatever comes from there can be anything: it is looked at here.
local phone = exports['scarlett-phone']

local function key(player)
    local owner = phone:GetOwner(player)  -- the character, whether the server uses the ones of Scarlett, ESX or QBCore. nil until they choose it
    return owner and 'notes:' .. owner
end

local function read(player)
    local at = key(player)
    local saved = at and GetResourceKvpString(at)
    return saved and json.decode(saved) or {}
end

local function find(notes, id) for i, note in ipairs(notes) do if note.id == id then return i end end end

-- Each function is something that the page can ask for: order('add', { text = '...' }). It returns true if it was done.
local orders = {}

function orders.look(player) if not key(player) then PhoneTell(player, 'not_ready', false) end end

function orders.add(player, about)
    if not key(player) then return PhoneTell(player, 'not_ready', false) end
    local text, notes = PhoneClean(about.text, Config.longest), read(player)
    if text == '' then return PhoneTell(player, 'empty', false) end
    if #notes >= Config.most then return PhoneTell(player, 'full', false, Config.most) end
    local id = 1
    for _, note in ipairs(notes) do id = math.max(id, note.id + 1) end
    table.insert(notes, 1, { id = id, text = text, t = os.time() })
    SetResourceKvp(key(player), json.encode(notes))
    PhoneTell(player, 'added', true)
    return true
end

function orders.remove(player, about)
    local notes = read(player)
    local i = find(notes, about.id)
    if not i then return PhoneTell(player, 'gone', false) end
    table.remove(notes, i)
    SetResourceKvp(key(player), json.encode(notes))
    PhoneTell(player, 'removed', true)
    return true
end

PhoneOrders(orders, {
    state = function(player) if key(player) then return { notes = read(player), longest = Config.longest } end end,  -- what the page knows
    free = { look = true },
})
