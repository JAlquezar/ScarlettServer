-- Scarlett Postals (Apache-2.0). Which codes there are, where each one is, and the nearest one to a place. The same on both sides.
-- The ones of Scarlett come from the place: the map is cut in squares of 256 metres, and the code is the column and the row, with two digits
-- each. So the next one to the east is 100 more, and the next one to the north 1 more. Only where the game has streets there are codes.
Postals = {}

local SIDE, WEST, SOUTH, ACROSS, DOWN = 512, -11776, -10240, 45, 50  -- the squares of the streets of the game. Each one has four codes
local STEP, FIRST, MOST = 256, 10, 10000
Postals.grid = { WEST, SOUTH, SIDE, ACROSS, DOWN }  -- for ScarlettGetStreetGrid

local all, byCode, near = {}, {}, {}

local function add(x, y, code)
    if byCode[code] or #all >= MOST then return end  -- of two that are the same, the first one
    local one = { x, y, code }
    all[#all + 1], byCode[code] = one, one
    local column = near[x // SIDE] or {}
    near[x // SIDE] = column
    column[y // SIDE] = column[y // SIDE] or {}
    table.insert(column[y // SIDE], one)
end
local function clear() all, byCode, near = {}, {}, {} end

-- One letter for each square, by rows from the south west: 1 if it has streets.
function Postals.good(streets) return type(streets) == 'string' and #streets == ACROSS * DOWN and not streets:find('[^01]') and streets:find('1') ~= nil end
function Postals.fromStreets(streets)
    clear()
    for column = 0, ACROSS * 2 - 1 do
        for row = 0, DOWN * 2 - 1 do
            local at = row // 2 * ACROSS + column // 2 + 1
            if streets:byte(at) == 49 then add(WEST + column * STEP + 128.0, SOUTH + row * STEP + 128.0, tostring((FIRST + column) * 100 + row)) end
        end
    end
end

-- The ones of a file. What is not a code is left out. It answers how many there are, and how many were left out.
local function number(value) local n = tonumber(value) return n and n == n and math.abs(n) < 20000 and n + 0.0 or nil end
function Postals.fromList(list)
    clear()
    local out = 0
    for _, one in ipairs(type(list) == 'table' and list or {}) do
        local said = type(one) == 'table' and (one.code or one[3])
        local x, y = type(one) == 'table' and number(one.x or one[1]), type(one) == 'table' and number(one.y or one[2])
        local code = said and tostring(math.tointeger(said) or said):upper()
        if x and y and code and code:find('^[%w%-]+$') and #code <= 5 then add(x, y, code) else out = out + 1 end
    end
    return #all, out
end

function Postals.all() return all end
function Postals.find(code) return byCode[tostring(code):upper()] end

-- { x, y, code } and how many metres there are to it, or nothing. Farther and farther squares, until none of the ones left can be nearer.
function Postals.nearest(x, y)
    if #all == 0 then return end
    local column, row, best, metres = math.floor(x / SIDE), math.floor(y / SIDE), nil, math.huge
    for ring = 0, 80 do
        for c = column - ring, column + ring do
            local there = near[c]
            local edge = c == column - ring or c == column + ring
            for r = row - ring, row + ring, (edge or ring == 0) and 1 or ring * 2 do
                for _, one in ipairs(there and there[r] or {}) do
                    local far = math.sqrt((one[1] - x) ^ 2 + (one[2] - y) ^ 2)
                    if far < metres then best, metres = one, far end
                end
            end
        end
        if metres <= ring * SIDE then break end
    end
    return best, metres
end

function Postals.on() return GetConvar('scarlett_postals', 'on') ~= 'off' end

-- ---------------------------------------------------------------- for the other resources, on both sides. Nothing when they are off

local function place(at) return at and number(at.x or at[1]), at and number(at.y or at[2]) end
-- { code, x, y, metres } of the one that is nearest to a place.
function Postals.near(at)
    local x, y = place(at)
    if not x or not y or not Postals.on() then return nil end
    local one, metres = Postals.nearest(x, y)
    return one and { code = one[3], x = one[1], y = one[2], metres = metres } or nil
end
exports('FindPostal', function(code)
    local one = code ~= nil and Postals.on() and Postals.find(code)
    return one and { code = one[3], x = one[1], y = one[2] } or nil
end)
