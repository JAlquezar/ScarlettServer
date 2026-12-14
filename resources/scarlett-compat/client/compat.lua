-- Clean-room opt-in client compatibility helpers (Apache-2.0, zero external GPL/LGPL code)
local keyMappings = {}

function RegisterKeyMapping(commandName, description, defaultMapper, defaultParameter)
    keyMappings[commandName] = {
        description = description or commandName,
        mapper = defaultMapper or "keyboard",
        key = defaultParameter or "",
    }
end

function PlayerPedId()
    return InvokeNative(GetHashKey("PLAYER_PED_ID"))
end

function GetEntityCoords(entity)
    return InvokeNative(GetHashKey("GET_ENTITY_COORDS"), entity or PlayerPedId(), true)
end

function IsControlJustPressed(padIndex, controlHash)
    return InvokeNative(GetHashKey("IS_CONTROL_JUST_PRESSED"), padIndex or 0, controlHash or 0) == true
end

function DisableControlAction(padIndex, controlHash, disable)
    InvokeNative(GetHashKey("DISABLE_CONTROL_ACTION"), padIndex or 0, controlHash or 0, disable ~= false)
end

function DrawMarker(markerType, x, y, z, dx, dy, dz, rx, ry, rz, sx, sy, sz, r, g, b, a, bobUpAndDown, faceCamera)
    InvokeNative(GetHashKey("DRAW_MARKER"), markerType or 1, x or 0.0, y or 0.0, z or 0.0,
        dx or 0.0, dy or 0.0, dz or 0.0, rx or 0.0, ry or 0.0, rz or 0.0,
        sx or 1.0, sy or 1.0, sz or 1.0, r or 226, g or 59, b or 78, a or 180,
        bobUpAndDown == true, faceCamera == true)
end

function AddBlipForCoord(x, y, z)
    return InvokeNative(GetHashKey("ADD_BLIP_FOR_COORD"), x or 0.0, y or 0.0, z or 0.0)
end

function SetBlipSprite(blip, spriteId)
    InvokeNative(GetHashKey("SET_BLIP_SPRITE"), blip or 0, spriteId or 1)
end

function RemoveBlip(blip)
    InvokeNative(GetHashKey("REMOVE_BLIP"), blip or 0)
end
