-- The microphone, the sound and the indicator are the ones of Scarlett. Here is only how far a voice reaches: the server
-- has a limit of its own, that this cannot pass.
CreateThread(function()
    local before
    while true do
        local metres = tonumber(GetConvar('voice_range', ''))
        if metres and metres ~= before then
            NetworkSetTalkerProximity(metres + 0.0)
            before = metres
        end
        Wait(2000)
    end
end)
