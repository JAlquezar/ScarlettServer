-- Scarlett Try (Apache-2.0). Both sides: runs a line, and says what it answered as somebody reads it.
local MOST_LETTERS, MOST_THINGS = 900, 30

local function written(value, deep, seen)
    local kind = type(value)
    if kind == 'string' then return ('%q'):format(value):gsub('\\\n', '\\n') end
    if kind ~= 'table' then return tostring(value) end
    if seen[value] then return '(the same table)' end
    if deep > 3 then return '{...}' end
    seen[value] = true
    local parts, list = {}, #value
    for i = 1, math.min(list, MOST_THINGS) do parts[i] = written(value[i], deep + 1, seen) end
    local names = {}
    for key in pairs(value) do if not (math.type(key) == 'integer' and key >= 1 and key <= list) then names[#names + 1] = key end end
    table.sort(names, function(a, b) return tostring(a) < tostring(b) end)
    for i = 1, math.min(#names, MOST_THINGS) do
        local key = names[i]
        local name = type(key) == 'string' and key:match('^[%a_][%w_]*$') or '[' .. written(key, deep + 1, seen) .. ']'
        parts[#parts + 1] = name .. ' = ' .. written(value[key], deep + 1, seen)
    end
    if list > MOST_THINGS or #names > MOST_THINGS then parts[#parts + 1] = '...' end
    seen[value] = nil
    return #parts == 0 and '{}' or '{ ' .. table.concat(parts, ', ') .. ' }'
end

function Written(...)
    local all = table.pack(...)
    for i = 1, all.n do all[i] = written(all[i], 0, {}) end
    local text = table.concat(all, ', ', 1, all.n)
    return #text > MOST_LETTERS and text:sub(1, MOST_LETTERS):gsub('[\xC0-\xFF]?[\x80-\xBF]*$', '') .. '...' or text
end

-- What a line leaves without "local" is there for the next one, and not in the rest of this resource.
function Place(words)
    return setmetatable({}, { __index = function(_, name)
        if words[name] then return words[name]() end
        return _G[name]
    end })
end

-- answer(fine, text). A line may wait: it runs in a thread of its own.
function Try(code, place, answer)
    local run = load('return ' .. code, '=line', 't', place)
    local wrong
    if not run then run, wrong = load(code, '=line', 't', place) end
    if not run then return answer(false, tostring(wrong)) end
    CreateThread(function()
        local all = table.pack(pcall(run))
        if not all[1] then return answer(false, tostring(all[2])) end
        answer(true, all.n > 1 and Written(table.unpack(all, 2, all.n)) or '')
    end)
end
