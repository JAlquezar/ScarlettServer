-- ES: Pedir algo a una página de internet. En una prueba nunca sale: contesta 0 y por qué
test('Ask a page of the internet. In a test nothing goes out: it answers 0, and why', function()
    local status
    PerformHttpRequest('https://example.com/list', function(code, body, headers, problem) status = code end, 'GET', '', { ['Accept'] = 'application/json' })
    Wait(50)
    equal(status, 0)
    equal(PerformHttpRequestAwait('https://example.com/list', 'POST', json.encode({ a = 1 })), 0)
end)

-- ES: Contestar a quien abre http://servidor:puerto/mi-recurso/...
test('Answer whoever opens http://server:port/my-resource/...', function()
    SetHttpHandler(function(request, response)
        if request.path ~= '/list' then response.writeHead(404) return response.send('not here') end
        response.writeHead(200, { ['Content-Type'] = 'application/json' })
        response.send(json.encode({ players = #GetPlayers() }))
    end)
    local status, body = visit(GetCurrentResourceName() .. '/list')
    equal(status, 200)
    equal(json.decode(body).players, 1)
end)

-- ES: Una conexión que queda abierta
test('A line that stays open', function()
    local closed
    local socket = ConnectWebSocket('wss://example.com/live', {
        open = function(line) line.send('hello') end,
        message = function(_, text) print(text) end,
        close = function(_, code) closed = code end,
    })
    Wait(50)
    equal(socket.state, 'closed')  -- a test does not go out
    equal(closed, 1006)
end)
