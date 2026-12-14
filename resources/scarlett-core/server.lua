-- Scarlett Core Economy & Spawn Lua module (Apache-2.0 clean-room)
local catalogCount = 12

exports("GetDefaultSpawn", function()
    return ScarlettCoreConfig.DefaultSpawn
end)

exports("GetCatalogCount", function()
    return catalogCount
end)

exports("ComputeTaxedPrice", function(basePrice)
    local p = tonumber(basePrice) or 0
    return math.floor(p * (1.0 + ScarlettCoreConfig.TaxRate) + 0.5)
end)

AddEventHandler("onResourceStart", function(resName)
    if resName == GetCurrentResourceName() then
        SetResourceKvp("core:boot_hash", tostring(ScarlettCoreConfig.FeaturedVehicleHash))
        SetStateBagValue("global", "coreTaxRate", tostring(ScarlettCoreConfig.TaxRate), true)
    end
end)

CreateThread(function()
    Wait(50)
    print("[scarlett-core] CfxLua runtime active, spawn=" .. tostring(ScarlettCoreConfig.DefaultSpawn))
end)
