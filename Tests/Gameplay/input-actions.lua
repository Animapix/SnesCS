-- Feed the two auto-joypad ports directly for reproducibility on single-pad profiles.
local tick, reads, checked = -1, {}, 0
local function inputs(t)
    return t >= 2 and t <= 8 or t == 11, t >= 2 and t <= 3 or t >= 5 and t <= 9 or t == 11 or t == 13,
        t == 4 or t == 8
end

emu.addMemoryCallback(function(_, value)
    tick = value
    reads = {0, 0, 0, 0}
end, emu.callbackType.write, 0x7f0000, 0x7f0000)

emu.addMemoryCallback(function(addr)
    if tick < 0 then return end
    local i = addr - 0x4218 + 1
    reads[i] = reads[i] + 1
    local a, b, secondB = inputs(tick)
    if i == 1 then return a and 128 or 0 end
    if i == 2 then return b and 128 or 0 end
    if i == 4 then return secondB and 128 or 0 end
    return 0
end, emu.callbackType.read, 0x4218, 0x421b)

local ageA, ageB = -1, -1
emu.addMemoryCallback(function(_, flags)
    local a, b, second = inputs(tick)
    local prevA, prevB, prevSecond = inputs(tick - 1)
    ageA = a and ageA + 1 or -1
    ageB = b and ageB + 1 or -1
    local age = -1
    if tick < 6 then age = ageA elseif tick < 12 then age = ageB end
    local expected = (age >= 0 and 1 or 0) + (age == 0 and 2 or 0)
        + (age >= 0 and age % 2 == 0 and 4 or 0) + (b and not prevB and 8 or 0)
        + (tick >= 4 and a and not prevA and 16 or 0) + (second and not prevSecond and 32 or 0)
        + (age == 0 and b and not prevB and 64 or 0) + (a and 128 or 0)
    if checked ~= tick or flags ~= expected then emu.stop(20 + tick) return end
    for i = 1, 4 do
        if reads[i] ~= 1 then emu.stop(50 + i) return end
    end
    checked = checked + 1
    if checked == 15 then emu.stop(0) end
end, emu.callbackType.write, 0x7f0001, 0x7f0001)
