-- Prints the cycles of each timed part (marks 1 to 4 at $7F:2010) and stops at mark 99 with the result of the checks.
local marks = {}
local wram = emu.memType.snesWorkRam
emu.addMemoryCallback(function(address, value)
    marks[value] = emu.getState()["masterClock"]
    if value == 4 then print(string.format('T 0 %d %d %d', marks[2] - marks[1], marks[3] - marks[2], marks[4] - marks[3])) end
    if value == 99 then
        local ok = emu.read(0x10000, wram) == 0xaa
        print(string.format('R %s failure=%d', ok and 'ok' or 'failed', emu.read(0x10001, wram)))
        emu.stop(ok and 0 or 1)
    end
end, emu.callbackType.write, 0x7f2010)
local frames = 0
emu.addEventCallback(function()
    frames = frames + 1
    if frames > 600 then print('timeout'); emu.stop(2) end
end, emu.eventType.endFrame)
