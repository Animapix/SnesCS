-- Prints the cost of each collision step (marks 1 then 2 at $7F:2010) and the result at mark 99.
local marks = {}
local wram = emu.memType.snesWorkRam
emu.addMemoryCallback(function(address, value)
    marks[value] = emu.getState()["masterClock"]
    if value == 2 then print(string.format('T %d %d', 0, marks[2] - marks[1])) end
    if value == 99 then
        local function word(a) return emu.read(a, wram) | (emu.read(a + 1, wram) << 8) end
        print(string.format('R trials=%d failures=%d first=%d checksum=%d', word(0x12000), word(0x12002), word(0x12004), word(0x12008)))
        emu.stop(word(0x12002) == 0 and word(0x12000) > 0 and 0 or 1)
    end
end, emu.callbackType.write, 0x7f2010)
local frames = 0
emu.addEventCallback(function()
    frames = frames + 1
    if frames > 900 then print('timeout'); emu.stop(2) end
end, emu.eventType.endFrame)
