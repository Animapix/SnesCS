local frames = 0
emu.addEventCallback(function()
    frames = frames + 1
    if emu.read(0x10000, emu.memType.snesWorkRam) == 0xaa then
        for row = 0, 16 do
            for col = 0, 15 do
                local addr = 0x8000 + 2 * (32 * row + col)
                local entry = emu.read(addr, emu.memType.snesVideoRam)
                    + 256 * emu.read(addr + 1, emu.memType.snesVideoRam)
                local expected = row == 16 and 0 or (0x0400 + 96 + 16 * row + col)
                if entry ~= expected then emu.stop(2); return end
            end
        end
        emu.stop(0)
    elseif frames > 300 then
        emu.stop(1)
    end
end, emu.eventType.endFrame)
