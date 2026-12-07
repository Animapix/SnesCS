local long = {"LE CHAMPIGNON", "RAMASSE UNE PIECE.", "PORTAIL OUVERT"}
local short = {"BRAVO !", "", ""}
local started
emu.addMemoryCallback(function(_, phase)
    if phase == 1 or phase == 3 then
        started = emu.getState().masterClock
        return
    end
    if phase ~= 2 and phase ~= 4 then return end
    local elapsed = emu.getState().masterClock - started
    local lines = phase == 2 and long or short
    for row = 9, 13 do
        for col = 5, 26 do
            local glyph = 35
            if row > 9 and row < 13 and col > 5 and col < 26 then
                glyph = lines[row-9]:byte(col-5) or 32
            end
            local address = 2 * (0x4000 + row*32 + col)
            if emu.read(address, emu.memType.snesVideoRam) ~= glyph-32 or
               emu.read(address+1, emu.memType.snesVideoRam) ~= 0 then
                emu.stop(10 + row)
                return
            end
        end
    end
    emu.log("phase " .. phase .. " master clocks " .. elapsed)
    if phase == 4 then emu.stop(0) end
end, emu.callbackType.write, 0x7f0000, 0x7f0000)
