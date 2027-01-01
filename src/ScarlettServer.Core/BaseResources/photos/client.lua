-- Photos (Apache-2.0). What the scripts ask screenshot-basic for, over ScarlettTakePhoto.
local PIECE, EVERY = 30000, 400        -- letters of each event, and milliseconds between two of them: the rest of the scripts need room too
local WIDTHS = { 1280, 960, 640, 320 } -- for the server, until it is small enough
local told = {}

local function once(text)
    if told[text] then return end
    told[text] = true
    print(text)
end

local function callable(value) return type(value) == 'function' or (type(value) == 'table' and (getmetatable(value) or {}).__call ~= nil) end

-- Waits for its turn: the game gives one each second. Returns the photo as a page takes it, or nothing and why.
local function take(width, quality)
    local number, why
    for _ = 1, 20 do
        number, why = ScarlettTakePhoto({ width = width, quality = quality })
        if number or not (why:find('each second', 1, true) or why:find('there are already', 1, true)) then break end
        Wait(250)
    end
    if not number then return nil, why end
    local photo
    repeat
        Wait(0)
        photo = ScarlettPhoto(number, 'uri')
    until photo
    return photo.data, photo.why
end

local function quality(options) return type(options.quality) == 'number' and math.max(0.1, math.min(1.0, options.quality)) or 0.9 end

-- (options, callback), and the options can be missing.
exports('requestScreenshot', function(options, callback)
    if callback == nil and callable(options) then options, callback = {}, options end
    options = type(options) == 'table' and options or {}
    CreateThread(function()
        local data, why = take(1920, quality(options))
        if not data then once('requestScreenshot: ' .. tostring(why)) end
        if callback then callback(data or '') end
    end)
end)

exports('requestScreenshotUpload', function(_, _, options, callback)
    if callback == nil then callback = options end
    once('requestScreenshotUpload: the game of a player does not send files to the internet. Ask for the photo from the server, with requestClientScreenshot, and send it from there with PerformHttpRequest')
    if callable(callback) then callback('{}') end
end)

RegisterNetEvent('photos:ask', function(ticket, room, best)
    local data, why
    for _, width in ipairs(WIDTHS) do
        data, why = take(width, best)
        if not data or #data <= room then break end
        data, why = nil, 'it is too big to be sent'
    end
    if not data then return TriggerServerEvent('photos:piece', ticket, 0, 0, tostring(why)) end
    local count = math.ceil(#data / PIECE)
    for i = 1, count do
        TriggerServerEvent('photos:piece', ticket, i, count, data:sub((i - 1) * PIECE + 1, i * PIECE))
        if i < count then Wait(EVERY) end
    end
end)
