local frames = 0
emu.addEventCallback(function()
    frames = frames + 1
    if emu.read(0x10000, emu.memType.snesWorkRam) == 0xaa then
        emu.stop(0)
    elseif frames > 120 then
        emu.stop(1)
    end
end, emu.eventType.endFrame)
