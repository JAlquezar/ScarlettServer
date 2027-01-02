-- Counts how many times it has started, and it is kept between one start and the next.
local times = GetResourceKvpInt('times') + 1
SetResourceKvpInt('times', times)
print(('smoke-lua times=%d'):format(times))
exports('double', function(n) return n * 2 end)
