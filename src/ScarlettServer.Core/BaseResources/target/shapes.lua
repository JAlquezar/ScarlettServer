-- Scarlett (Apache-2.0). The places that have no thing: a ball, a box and a piece of ground with corners. Each one knows what is inside,
-- and where a look from one point to another goes into it.
Shapes = {}

local STEP = 0.15  -- metres, along the look

local function make(middle, far, inside)
    local shape = { middle = middle, far = far, inside = inside }
    function shape.cross(from, to)
        local way = to - from
        local length = #way
        if length < 0.01 then return inside(from) and from or nil end
        -- Only the piece of the look that passes near.
        local near = math.max(0.0, math.min(length, ((middle - from).x * way.x + (middle - from).y * way.y + (middle - from).z * way.z) / length))
        local closest = from + way * (near / length)
        if #(closest - middle) > far then return nil end
        if inside(closest) then return closest end
        for d = math.max(0.0, near - far), math.min(length, near + far), STEP do
            local point = from + way * (d / length)
            if inside(point) then return point end
        end
    end
    return shape
end

function Shapes.ball(middle, radius)
    return make(middle, radius, function(p) return #(p - middle) <= radius end)
end

-- size: across, along and up. turn: degrees.
function Shapes.box(middle, size, turn)
    local a = math.rad(-(turn or 0.0))
    local cos, sin = math.cos(a), math.sin(a)
    return make(middle, #size / 2, function(p)
        local d = p - middle
        return math.abs(d.x * cos - d.y * sin) <= size.x / 2 and math.abs(d.x * sin + d.y * cos) <= size.y / 2 and math.abs(d.z) <= size.z / 2
    end)
end

function Shapes.ground(corners, low, high)
    local x, y, far = 0.0, 0.0, 0.0
    for _, c in ipairs(corners) do x, y = x + c.x / #corners, y + c.y / #corners end
    local middle = vector3(x, y, (low + high) / 2)
    for _, c in ipairs(corners) do far = math.max(far, #(vector3(c.x, c.y, low) - middle)) end
    return make(middle, far, function(p)
        if p.z < low or p.z > high then return false end
        local odd, last = false, corners[#corners]
        for _, c in ipairs(corners) do
            if (c.y > p.y) ~= (last.y > p.y) and p.x < (last.x - c.x) * (p.y - c.y) / (last.y - c.y) + c.x then odd = not odd end
            last = c
        end
        return odd
    end)
end
