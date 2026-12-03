local image = 0
emu.addEventCallback(function()
    image = image + 1
    if image == 50 then
        local oam = emu.memType.snesSpriteRam
        emu.stop(emu.read(0, oam) == 106 and emu.read(1, oam) == 96 and 0 or 41)
    end
end, emu.eventType.endFrame)
