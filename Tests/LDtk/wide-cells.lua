-- Work RAM holds any value at power on: success counts once the game writes $AA to $7F:0000.
local marked = false
emu.addMemoryCallback(function(address, value) if value == 0xaa then marked = true end end, emu.callbackType.write, 0x7f0000)
local frames = 0
emu.addEventCallback(function()
    frames = frames + 1
    if marked then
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
