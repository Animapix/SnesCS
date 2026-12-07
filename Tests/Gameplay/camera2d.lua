local origins = {{0,0}, {128,0}, {128,96}, {0,96}, {0,0}, {52,38}}
local scroll, last, frames = {}, 0, 0
emu.addMemoryCallback(function(address, value)
    scroll[address] = (((scroll[address] or 0) >> 8) | (value << 8)) & 0xffff
end, emu.callbackType.write, 0x210d, 0x210e)
emu.addMemoryCallback(function(_, stage)
    local origin = origins[stage]
    if not origin or stage ~= last + 1 then emu.stop(1); return end
    local x, y = origin[1], origin[2]
    local o = emu.memType.snesSpriteRam
    if scroll[0x210d] ~= x or scroll[0x210e] ~= ((y-1) & 0xffff)
        or emu.read(0,o) ~= 160-x or emu.read(1,o) ~= 128-y
        or emu.read(4,o) ~= 8 or emu.read(5,o) ~= 8 then emu.stop(2); return end
    last = stage
    if last == #origins then emu.stop(0) end
end, emu.callbackType.write, 0x7f0000, 0x7f0000)
emu.addEventCallback(function()
    frames = frames + 1
    if frames > 300 then emu.stop(3) end
end, emu.eventType.endFrame)
