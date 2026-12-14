-- Clean-room opt-in server command / ACE compatibility bridge (Apache-2.0)
exports("GetRegisteredCommands", function()
    local list = {}
    for k, _ in pairs(ScarlettCompatCommands) do
        table.insert(list, k)
    end
    return list
end)

AddEventHandler("scarlett:executeCommand", function(sourceId, cmdName, args)
    local entry = ScarlettCompatCommands[cmdName]
    if not entry then return end
    if entry.restricted and not IsPrincipalAceAllowed("identifier." .. tostring(sourceId), "command." .. tostring(cmdName)) then
        return
    end
    entry.handler(sourceId, args or {}, "")
end)
