local frames = 0
emu.addEventCallback(function()
    frames = frames + 1
    if frames == 40 then
        local x = emu.read(0, emu.memType.snesSpriteRam)
        local function sprite(i)
            return emu.read(i, emu.memType.snesSpriteRam)
        end
        local valid = sprite(508) == 255 and sprite(509) == 127
            and sprite(510) == 255 and sprite(511) == 255
            and sprite(500) == 64 and sprite(501) == 88
            and sprite(502) == 42 and sprite(503) == 0x14
            and sprite(543) == 0xf3
        emu.stop(x == 83 and valid and 0 or 21)
    end
end, emu.eventType.endFrame)
