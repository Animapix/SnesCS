-- Read physical BG1 entries directly, including flips and palette bits.
local function tile(col, row)
    local addr = 0x8000 + 2 * ((col // 32 % 2) * 1024 + row * 32 + col % 32)
    local v = emu.memType.snesVideoRam
    return emu.read(addr, v) | (emu.read(addr + 1, v) << 8)
end
local first = {1120, 0, 0, 0, 1123, 0, 1122}
local last, frames = 0, 0
emu.addMemoryCallback(function(_, stage)
    if stage ~= last + 1 or tile(0, 0) ~= first[stage] then emu.stop(1); return end
    -- Column 64 reuses column zero's physical slot and contains a flipped tile on row two.
    if tile(0, 2) ~= (stage == 3 and (1122 | 0x8000) or 0) then emu.stop(2); return end
    last = stage
    if stage == 7 then emu.stop(0) end
end, emu.callbackType.write, 0x7f0000, 0x7f0000)
emu.addEventCallback(function()
    frames = frames + 1
    if frames > 600 then emu.stop(10 + last) end
end, emu.eventType.endFrame)
