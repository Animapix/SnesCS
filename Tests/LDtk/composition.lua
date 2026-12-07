local function byte(address)
    return emu.read(address, emu.memType.snesVideoRam)
end

local function word(address)
    return byte(address * 2) + 256 * byte(address * 2 + 1)
end

local visits, heap = 0, nil
emu.addMemoryCallback(function(_, v)
    local w = emu.memType.snesWorkRam
    local h = emu.read(4,w) + 256 * emu.read(5,w)
    if not heap then heap = h end
    visits = visits + 1
    if h ~= heap or v ~= visits then emu.stop(3) end
end, emu.callbackType.write, 0x7f0001, 0x7f0001)
-- Power-on WRAM can already contain 0xaa. Only the ROM's final write
-- signals that all visits and camera updates have completed.
local finished = false
emu.addMemoryCallback(function(_, v)
    if v == 0xaa then finished = true end
end, emu.callbackType.write, 0x7f0000, 0x7f0000)
local frames = 0
emu.addEventCallback(function()
    frames = frames + 1
    if finished then
        -- One composite pattern: left half red, flipped green leaves on the right.
        local ok = byte(0x4000 + 32) == 0xf0 and byte(0x4000 + 33) == 0x0f
        -- Cells 1 and 3 use the same green motif from different layers.
        ok = ok and word(0x4001) == 0x402 and word(0x4002) == 0x403 and word(0x4003) == 0x402
        -- World cell (37,32) maps to the second screen block, wrapped row zero.
        ok = ok and word(0x4400 + 5) == 0x401
        ok = ok and word(0x6800) == 0x801 and byte(0xc000 + 32) == 0xf0
        ok = ok and word(0x7000) == 0x901 and byte(0xf000 + 16) == 0xf0
        emu.stop(ok and visits == 21 and 0 or 2)
    elseif frames > 1800 then
        emu.stop(1)
    end
end, emu.eventType.endFrame)
