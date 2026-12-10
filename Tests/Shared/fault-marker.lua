-- Passes when the game wrote 0xbb then stopped on a fault: it never writes 0xaa.
local frames = 0
emu.addEventCallback(function()
    frames = frames + 1
    local marker = emu.read(0x10000, emu.memType.snesWorkRam)
    if marker == 0xaa then
        emu.stop(2)
    elseif frames > 60 then
        emu.stop(marker == 0xbb and 0 or 1)
    end
end, emu.eventType.endFrame)
