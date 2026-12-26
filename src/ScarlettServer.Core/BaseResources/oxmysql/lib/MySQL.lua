-- The database of the server with the names that the resources of FiveM use. Each resource loads this file in its manifest,
-- '@oxmysql/lib/MySQL.lua' or '@mysql-async/lib/MySQL.lua', and speaks with the database without passing through anybody else.

local function firstCell(rows, columns)
    local row = rows[1]
    return row and row[columns[1]]
end

-- What one query gives when nobody said what was expected of it.
local function guess(value, columns)
    if not columns then return value.insertId ~= 0 and value.insertId or value.affectedRows end
    if #value > 1 then return value end
    if #columns == 1 then return firstCell(value, columns) end
    return value[1]
end

local shapes = {
    query = function(value) return value end,
    single = function(rows) return rows[1] end,
    scalar = firstCell,
    insert = function(done) return done.insertId end,
    update = function(done) return done.affectedRows end,
    prepare = guess,
    rawExecute = function(value) return value end,
}

local function complain(what, why, sql)
    local line = type(sql) == 'string' and sql:gsub('%s+', ' '):sub(1, 200) or 'several queries'
    print(('^1MySQL.%s: %s^7 (%s)'):format(what, why, line))
end

-- MySQL.name(sql, values, function(result) end) goes on without waiting, and MySQL.name.await(sql, values) waits.
local function offer(name, ask, onError)
    return setmetatable({
        await = function(sql, values) return ask(sql, values) end,
    }, {
        __call = function(_, sql, values, done)
            if type(values) == 'function' then values, done = nil, values end
            ask(sql, values, function(ok, result)
                if not ok then
                    complain(name, result, sql)
                    if onError == nil then return end
                    result = onError
                end
                if done then done(result) end
            end)
        end,
    })
end

local function asker(name)
    local shape, severalAtOnce = shapes[name], name == 'prepare' or name == 'rawExecute'
    return function(sql, values, done)
        local many = severalAtOnce and type(values) == 'table' and type(values[1]) == 'table'
        local function give(value, columns)
            if not many then return shape(value, columns) end
            local all = {}
            for i, one in ipairs(value) do all[i] = shape(one[1], one[2]) end
            return all
        end
        local what = many and 'many' or 'query'
        if not done then return give(ScarlettDb(what, sql, values)) end
        ScarlettDb(what, sql, values, function(ok, value, columns)
            if ok then done(true, give(value, columns)) else done(false, value) end
        end)
    end
end

local function transaction(queries, shared, done)
    if done then return ScarlettDb('transaction', queries, shared, done) end
    local ok, why = pcall(ScarlettDb, 'transaction', queries, shared)
    if not ok then complain('transaction', why) end
    return ok
end

MySQL = MySQL or {}
for name in pairs(shapes) do MySQL[name] = offer(name, asker(name)) end
MySQL.transaction = offer('transaction', transaction, false)
MySQL.execute, MySQL.fetch = MySQL.query, MySQL.query

-- MySQL.startTransaction(function(query) ... end): what the function does through `query` stays only if it ends well and does
-- not return false.
function MySQL.startTransaction(work)
    local held = ScarlettDb('begin')
    local ok, answer = pcall(work, function(sql, values) return (ScarlettDb('query', sql, values, nil, held)) end)
    local keep = ok and answer ~= false
    ScarlettDb(keep and 'keep' or 'undo', nil, nil, nil, held)
    if not ok then complain('startTransaction', answer) end
    return keep
end

local function waitForIt()
    while not pcall(ScarlettDb, 'ping') do Wait(2000) end
    return true
end
MySQL.ready = setmetatable({ await = waitForIt }, { __call = function(_, start) CreateThread(function() waitForIt(); start() end) end })
MySQL.awaitConnection = waitForIt
function MySQL.isReady() return (pcall(ScarlettDb, 'ping')) end
function MySQL.store(sql, done) if done then done(sql) end return sql end

-- The names of mysql-async.
MySQL.Async = {
    fetchAll = MySQL.query, fetchSingle = MySQL.single, fetchScalar = MySQL.scalar, execute = MySQL.update,
    insert = MySQL.insert, prepare = MySQL.prepare, transaction = MySQL.transaction, store = MySQL.store,
}
MySQL.Sync = { store = MySQL.store }
for name, call in pairs(MySQL.Async) do
    if type(call) == 'table' then MySQL.Sync[name] = call.await end
end
