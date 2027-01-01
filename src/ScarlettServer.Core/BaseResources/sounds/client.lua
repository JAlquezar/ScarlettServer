-- Sounds (Apache-2.0). What the scripts ask xsound and interact-sound for, over ScarlettPlaySound.
local playing = {}   -- by the name that the script gave: { id, url, volume, position, distance, loop, ... }
local told = {}
local watching = false

local function once(text)
    if told[text] then return end
    told[text] = true
    print(text)
end

-- Where the file is: in the resource that the address names, or in any of them by its name.
local function file(url)
    url = tostring(url or '')
    local resource, path = url:match('^nui://([^/]+)/(.+)$')
    if not resource then resource, path = url:match('^https?://cfx%-nui%-([^/]+)/(.+)$') end
    if resource then return '@' .. resource .. '/' .. path end
    if url:match('^%a[%w+.-]*://') then
        once(('%s: the sounds of the internet are not heard. Put the file in a resource, in WAV or Opus'):format(url))
        return nil
    end
    local name = url:match('([^/\\]+)$') or url
    local found = ScarlettFindSound((name:gsub('%.%w+$', '')))
    if not found then once(("'%s': no resource has a sound with that name, in .ogg (Opus) or .wav"):format(name)) end
    return found
end

local function call(sound, what)
    local todo = sound.on[what]
    if not todo then return end
    local ok, why = pcall(todo, sound.info)
    if not ok then once(('%s of %s: %s'):format(what, sound.info.id, why)) end
end

local function watch()
    if watching then return end
    watching = true
    CreateThread(function()
        while next(playing) do
            for name, sound in pairs(playing) do
                local state = sound.number and ScarlettSoundState(sound.number)
                if state then
                    sound.info.timeStamp, sound.info.maxDuration = state.seconds, state.length
                    if state.state == 'playing' and not sound.begun then
                        sound.begun, sound.info.playing = true, true
                        call(sound, 'start')
                    end
                elseif sound.number then
                    sound.number, sound.info.playing = nil, false
                    if sound.info.destroyOnFinish and playing[name] == sound then playing[name] = nil end
                    call(sound, 'finish')
                end
            end
            Wait(100)
        end
        watching = false
    end)
end

local function begin(name, url, volume, loop, at, options)
    name = tostring(name)
    if playing[name] and playing[name].number then ScarlettStopSound(playing[name].number, 50) end
    playing[name] = nil
    local what = file(url)
    if not what then return end
    volume = tonumber(volume) or 1.0
    local sound = { on = { start = options and options.onPlayStart, finish = options and options.onPlayEnd } }
    sound.info = { id = name, url = url, volume = volume, position = at, distance = 10.0, loop = loop == true, isDynamic = at ~= nil, playing = false, paused = false, timeStamp = 0, maxDuration = 0, destroyOnFinish = true }
    sound.file = what
    sound.number = ScarlettPlaySound(what, { at = at, range = sound.info.distance, volume = volume, loop = loop == true })
    if not sound.number then return end
    playing[name] = sound
    watch()
end

local function change(name, options)
    local sound = playing[tostring(name)]
    if sound and sound.number then return ScarlettChangeSound(sound.number, options) end
    return false
end
local function info(name) local sound = playing[tostring(name)] return sound and sound.info end

local does = {}
function does.PlayUrl(name, url, volume, loop, options) begin(name, url, volume, loop, nil, options) end
function does.PlayUrlPos(name, url, volume, at, loop, options) begin(name, url, volume, loop, vector3(at.x, at.y, at.z), options) end
function does.Position(name, at)
    local i = info(name)
    if not i or not at then return end
    i.position, i.isDynamic = vector3(at.x, at.y, at.z), true
    change(name, { at = i.position })
end
function does.Distance(name, metres)
    local i = info(name)
    if i and tonumber(metres) then i.distance = metres + 0.0 change(name, { range = i.distance }) end
end
function does.setVolume(name, volume)
    local i = info(name)
    if i and tonumber(volume) then i.volume = volume + 0.0 change(name, { volume = i.volume }) end
end
does.setVolumeMax = does.setVolume
function does.setTimeStamp(name, seconds) if tonumber(seconds) then change(name, { from = seconds + 0.0 }) end end
function does.setSoundLoop(name, loop) local i = info(name) if i then i.loop = loop == true change(name, { loop = i.loop }) end end
function does.setSoundDynamic(name, on)
    local i = info(name)
    if not i then return end
    i.isDynamic = on == true
    if on and i.position then change(name, { at = i.position }) elseif not on then change(name, { at = false }) end
end
function does.setSoundURL(name, url) local i = info(name) if i then begin(name, url, i.volume, i.loop, i.isDynamic and i.position or nil) end end
function does.repeatSound(name) local i = info(name) if i then begin(name, i.url, i.volume, i.loop, i.isDynamic and i.position or nil) end end
function does.destroyOnFinish(name, on) local i = info(name) if i then i.destroyOnFinish = on ~= false end end
function does.Destroy(name)
    local sound = playing[tostring(name)]
    if not sound then return end
    if sound.number then ScarlettStopSound(sound.number, 50) end
    playing[tostring(name)] = nil
end
function does.Pause(name)
    local sound = playing[tostring(name)]
    if sound and not sound.info.paused then sound.info.paused, sound.info.playing = true, false change(name, { paused = true }) call(sound, 'pause') end
end
function does.Resume(name)
    local sound = playing[tostring(name)]
    if sound and sound.info.paused then sound.info.paused, sound.info.playing = false, true change(name, { paused = false }) call(sound, 'resume') end
end

local function slide(name, from, to, ms)
    CreateThread(function()
        local steps = math.max(1, math.min(200, math.floor((tonumber(ms) or 1000) / 50)))
        for i = 1, steps do
            if not playing[tostring(name)] then return end
            does.setVolume(name, from + (to - from) * i / steps)
            Wait(50)
        end
    end)
end
function does.fadeOut(name, ms) local i = info(name) if i then slide(name, i.volume, 0.0, ms) end end
function does.fadeIn(name, ms, volume) local i = info(name) if i then slide(name, 0.0, tonumber(volume) or i.volume, ms) end end

for name, what in pairs(does) do exports(name, what) end

-- What they ask about a sound.
local function ask(name, key, otherwise) exports(name, function(id) local i = info(id) if i then return i[key] end return otherwise end) end
ask('getLink', 'url') ask('getPosition', 'position') ask('isLooped', 'loop', false) ask('isPlaying', 'playing', false) ask('isPaused', 'paused', false)
ask('getDistance', 'distance') ask('getVolume', 'volume') ask('isDynamic', 'isDynamic', false) ask('getTimeStamp', 'timeStamp', -1) ask('getMaxDuration', 'maxDuration', -1)
exports('getInfo', function(id) return info(id) end)
exports('soundExists', function(id) return info(id) ~= nil end)
exports('getAllAudioInfo', function() local all = {} for name, sound in pairs(playing) do all[name] = sound.info end return all end)
exports('isPlayerInStreamerMode', function() return false end)
exports('isPlayerCloseToAnySound', function()
    for _, sound in pairs(playing) do
        local state = sound.info.isDynamic and sound.number and ScarlettSoundState(sound.number)
        if state and state.heard then return true end
    end
    return false
end)
for name, what in pairs({ onPlayStart = 'start', onPlayEnd = 'finish', onPlayPause = 'pause', onPlayResume = 'resume' }) do
    exports(name, function(id, todo) local sound = playing[tostring(id)] if sound then sound.on[what] = todo end end)
end

RegisterNetEvent('sounds:do', function(what, ...) if does[what] then does[what](...) end end)

-- ---------------------------------------------------------------- interact-sound

local last
RegisterNetEvent('InteractSound_CL:PlayOnOne', function(name, volume)
    if last then ScarlettStopSound(last, 50) end
    local what = file(name)
    last = what and ScarlettPlaySound(what, { volume = tonumber(volume) or 1.0 })
end)
RegisterNetEvent('InteractSound_CL:PlayOnAll', function(name, volume)
    local what = file(name)
    if what then ScarlettPlaySound(what, { volume = tonumber(volume) or 1.0 }) end
end)
RegisterNetEvent('InteractSound_CL:PlayWithinDistance', function(at, metres, name, volume)
    local what = file(name)
    if what and at then ScarlettPlaySound(what, { at = vector3(at.x, at.y, at.z), range = (tonumber(metres) or 10) + 0.0, volume = tonumber(volume) or 1.0 }) end
end)
