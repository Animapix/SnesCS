-- Work RAM holds any value at power on: success counts once the game writes $AA to $7F:0000.
local marked = false
emu.addMemoryCallback(function(address, value) if value == 0xaa then marked = true end end, emu.callbackType.write, 0x7f0000)
local frames = 0
emu.addEventCallback(function()
    frames = frames + 1
    if marked then
        local heap = emu.read(4, emu.memType.snesWorkRam) + 256 * emu.read(5, emu.memType.snesWorkRam)
        -- Four vector-header bytes, eight rectangular-header bytes, word-aligned payloads.
        emu.stop(heap == 0x2000 + 8 + 10 + 16 + 14 + 20 + 32 + 8 and 0 or 2)
    elseif frames > 120 then
        emu.stop(1)
    end
end, emu.eventType.endFrame)
