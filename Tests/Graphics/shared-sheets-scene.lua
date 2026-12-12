-- SharedSheets.Scene.cs.txt: the game marks success once its three visits got the same images back. The two sheets of
-- the shared palette use one sprite palette in OAM, the ordinary sheet another one.
local frames = 0
emu.addEventCallback(function()
    frames = frames + 1
    if emu.read(0x10000, emu.memType.snesWorkRam) == 0xaa then
        local function palette(slot) return (emu.read(slot * 4 + 3, emu.memType.snesSpriteRam) >> 1) & 7 end
        if palette(0) ~= palette(1) or palette(2) == palette(0) then
            print(string.format('palettes %d %d %d', palette(0), palette(1), palette(2))); emu.stop(2)
        else emu.stop(0) end
    elseif frames > 120 then
        emu.stop(1)
    end
end, emu.eventType.endFrame)
