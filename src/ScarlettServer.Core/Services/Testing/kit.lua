-- The kit of /resource test (Apache-2.0). It goes before the tests of a resource, and none of this is in a server.
local tests, here = {}, {}
local host = ScarlettTest
-- The ones that may ask and answer: the resource that is being tried, and the tests themselves.
local asking = { (GetResourceMetadata(GetCurrentResourceName(), 'tries', 0)), GetCurrentResourceName() }
local Player = {}
Player.__index = Player

--- test('what has to happen', function(player) ... end). Each one begins with a player inside, that leaves when it ends.
function test(name, run) tests[#tests + 1] = { name = tostring(name), run = run } end

--- Somebody else comes in. The role is the one of the server: 'admin', 'mod'... Without it they are a player like any other.
function join(name, role)
    local ticket, number, why = host('knock', name or 'Ana', role or ''), nil, nil
    local till = GetGameTimer() + 10000
    repeat
        Wait(10)
        number, why = host('enter', ticket)
    until number or GetGameTimer() > till
    if not number then error(('%s is still at the door: who listens to playerConnecting did not call done()'):format(name or 'Ana'), 2) end
    if number == 0 then error(('%s was not let in: %s'):format(name or 'Ana', why), 2) end
    Wait(30)
    local player = setmetatable({ number = number, name = name or 'Ana' }, Player)
    here[#here + 1] = player
    return player
end

--- An order in the chat: player:says('/shop bread').
function Player:says(line)
    host('says', self.number, (tostring(line):gsub('^/', '')))
    Wait(30)
end

--- What their game sends with TriggerServerEvent.
function Player:emits(event, ...)
    host('emits', self.number, event, ...)
    Wait(30)
end

--- Waits until the server sends them that event, and returns what comes with it. Each one is heard once. It fails if it does not come.
function Player:hears(event, ms)
    local till = GetGameTimer() + (ms or 2000)
    repeat
        local came = table.pack(host('heard', self.number, event))
        if came[1] then return table.unpack(came, 2, came.n) end
        Wait(20)
    until GetGameTimer() > till
    error(("%s did not hear '%s'"):format(self.name, event), 2)
end

--- Fails if the server sends them that event in the time that is said.
function Player:hearsNothing(event, ms)
    Wait(ms or 300)
    if host('heard', self.number, event) then error(("%s heard '%s'"):format(self.name, event), 2) end
end

--- Where they are. Angles in degrees.
function Player:goes(x, y, z, heading)
    if type(x) ~= 'number' then x, y, z, heading = x.x, x.y, x.z, y end
    host('goes', self.number, x, y, z or 0.0, heading or 0.0)
    Wait(10)
end

--- In a vehicle that a script made, in the seat of the driver (-1) if no other is said. Without a vehicle they get out.
function Player:sits(vehicle, seat)
    host('sits', self.number, vehicle or 0, seat or -1)
    Wait(10)
end

function Player:leaves()
    for i = #here, 1, -1 do if here[i] == self then table.remove(here, i) end end
    host('leaves', self.number)
    Wait(30)
end

--- The scripts believe that this time has passed.
function skip(ms)
    host('skip', ms)
    Wait(30)
end

local function same(a, b)
    if a == b then return true end
    if type(a) ~= 'table' or type(b) ~= 'table' then return false end
    for key, value in pairs(a) do if not same(value, b[key]) then return false end end
    for key in pairs(b) do if a[key] == nil then return false end end
    return true
end

local function shown(value) return type(value) == 'table' and json.encode(value) or tostring(value) end

--- Two values, or two tables with the same inside.
function equal(got, want, what)
    if not same(got, want) then error(('%s%s was expected, and it is %s'):format(what and what .. ': ' or '', shown(want), shown(got)), 2) end
end

local ASK, REPLY, asked = '__scarlett_ask:', '__scarlett_reply:', 0

--- What their game answers when the server asks with TriggerClientCallback.
function Player:answers(name, answer)
    if self.can then self.can[name] = answer return end
    self.can = { [name] = answer }
    CreateThread(function()
        while true do
            for _, resource in ipairs(asking) do
                local ok, came = pcall(function() return table.pack(host('heard', self.number, ASK .. resource)) end)
                if not ok then return end  -- they left
                if came[1] then
                    local reply = self.can[came[2]]
                    if reply then host('emits', self.number, REPLY .. resource, came[3], 'ok', reply(table.unpack(came, 4, came.n)))
                    else host('emits', self.number, REPLY .. resource, came[3], 'not_found') end
                end
            end
            Wait(10)
        end
    end)
end

--- What their game gets from TriggerServerCallbackAwait: what the server answers, or nil and why not.
function Player:asks(name, ...)
    asked = asked + 1
    for _, resource in ipairs(asking) do host('emits', self.number, ASK .. resource, name, asked, ...) end
    local till, why = GetGameTimer() + 2000, 'timeout'
    repeat
        Wait(10)
        for _, resource in ipairs(asking) do
            local came = table.pack(host('heard', self.number, REPLY .. resource))
            if came[1] and came[2] == asked then
                if came[3] == 'ok' then return table.unpack(came, 4, came.n) end
                why = came[3]
            end
        end
    until GetGameTimer() > till or why == 'handler_error'
    return nil, why
end

--- Somebody asks for http://<server>:<port>/my-shop/list. Returns the number and the text of the answer: 404 when the resource does not answer.
function visit(address, method, body)
    local resource, path = address:match('^/?([^/]+)(.*)$')
    local number, status, text = host('visit', resource, method or 'GET', path == '' and '/' or path, body or ''), nil, nil
    repeat Wait(10) status, text = host('visited', number) until status
    return status, text
end

-- After every file of the tests has been read.
function ScarlettRunTests()
    CreateThread(function()
        Wait(50)
        -- A resource without tests: somebody comes in, is there for a while and leaves. What it complains about is heard anyway.
        if #tests == 0 then tests[1] = { name = '', run = function() Wait(1000) end } end
        for _, one in ipairs(tests) do
            host('begins', one.name)
            local ok, why = pcall(function() one.run(join('Ana')) end)
            for i = #here, 1, -1 do here[i]:leaves() end
            host('ended', one.name, ok, ok and '' or tostring(why))
        end
        Wait(200)
        host('finished')
    end)
end
