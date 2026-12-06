local function byte(address)
    return emu.read(address, emu.memType.snesVideoRam)
end

local function word(address)
    return byte(address * 2) + 256 * byte(address * 2 + 1)
end

local frames = 0
emu.addEventCallback(function()
    frames = frames + 1
    if emu.read(0x10000, emu.memType.snesWorkRam) == 0xaa then
        -- One composite pattern: left half red, flipped green leaves on the right.
        local ok = byte(0x4000 + 32) == 0xf0 and byte(0x4000 + 33) == 0x0f
        -- Cells 1 and 3 use the same green motif from different layers.
        ok = ok and word(0x4001) == 0x402 and word(0x4002) == 0x403 and word(0x4003) == 0x402
        -- World cell (37,32) maps to the second screen block, wrapped row zero.
        ok = ok and word(0x4400 + 5) == 0x401
        ok = ok and word(0x6800) == 0x801 and byte(0xc000 + 32) == 0xf0
        ok = ok and word(0x7000) == 0x901 and byte(0xf000 + 16) == 0xf0
        emu.stop(ok and 0 or 2)
    elseif frames > 300 then
        emu.stop(1)
    end
end, emu.eventType.endFrame)
