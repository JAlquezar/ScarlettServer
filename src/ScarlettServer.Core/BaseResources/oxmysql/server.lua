-- For the resources that call exports.oxmysql, exports['mysql-async'] or exports.ghmattimysql and do not load lib/MySQL.lua.
load(LoadResourceFile(GetCurrentResourceName(), 'lib/MySQL.lua'), '@oxmysql/lib/MySQL.lua')()

local function offer(name, call)
    exports(name, function(sql, values, done) call(sql, values, done) end)
    exports(name .. '_async', call.await)
    exports(name .. 'Sync', call.await)
end

for _, name in ipairs({ 'query', 'single', 'scalar', 'insert', 'update', 'prepare', 'rawExecute', 'transaction', 'execute', 'fetch' }) do offer(name, MySQL[name]) end
for old, call in pairs({ mysql_fetch_all = MySQL.query, mysql_execute = MySQL.update, mysql_fetch_scalar = MySQL.scalar, mysql_insert = MySQL.insert, mysql_transaction = MySQL.transaction }) do offer(old, call) end
exports('mysql_store', MySQL.store)
exports('startTransaction', MySQL.startTransaction)
exports('isReady', MySQL.isReady)
exports('is_ready', MySQL.isReady)
exports('awaitConnection', MySQL.awaitConnection)
