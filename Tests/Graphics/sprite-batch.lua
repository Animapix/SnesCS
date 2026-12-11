-- SpriteBatch test: the ROM sets $7f:0000 to $aa once every pass matched. On a mismatch it stops with
-- the pass number at $7f:0001 and the first differing slot at $7f:0002.
local frames = 0
emu.addEventCallback(function()
    frames = frames + 1
    local wram = emu.memType.snesWorkRam
    if emu.read(0x10000, wram) == 0xaa then
        emu.stop(0)
    elseif frames > 600 then
        print(string.format('pass %d, slot %d', emu.read(0x10001, wram), emu.read(0x10002, wram)))
        emu.stop(1)
    end
end, emu.eventType.endFrame)
