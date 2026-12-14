-- Clean-room opt-in Citizen / FiveM shared compatibility layer (Apache-2.0)
Citizen = Citizen or {}
Citizen.CreateThread = CreateThread
Citizen.Wait = Wait
Citizen.SetTimeout = SetTimeout

ScarlettCompatCommands = ScarlettCompatCommands or {}

function RegisterCommand(name, handler, restricted)
    if type(name) ~= "string" or type(handler) ~= "function" then return end
    ScarlettCompatCommands[name] = { handler = handler, restricted = (restricted == true) }
end

exports("GetCompatVersion", function()
    return "2.2.0-cleanroom"
end)
