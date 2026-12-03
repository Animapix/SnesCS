local frames = 0
emu.addEventCallback(function()
    frames = frames + 1
    if frames == 40 then
        local x = emu.read(0, emu.memType.snesSpriteRam)
        emu.stop(x == 83 and 0 or 21)
    end
end, emu.eventType.endFrame)
