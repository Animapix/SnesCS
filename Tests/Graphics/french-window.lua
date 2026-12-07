-- Expected encoded bytes for the two French pages, in atlas order.
local long = {"\079\061\032\101\115\116\032\112\097\115\115\039\101\032\108\097\032\099\108\039", "\063", "\090\032\096\097\032\099\111\062\116\101\032\050\032\066\032\074"}
local short = {"\076\101\032\099\092\117\114\086\032\063", "", ""}
local frame, pages = 0, 0
emu.addEventCallback(function() frame = frame + 1 end, emu.eventType.endFrame)
emu.addMemoryCallback(function()
    return ((frame >= 45 and frame <= 65) or frame == 85) and 128 or 0
end, emu.callbackType.read, 0x4218, 0x4218)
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
    pages = pages + 1
    local expectedOffset = phase == 2 and 40 or 0
    if emu.read(0x10001, emu.memType.snesWorkRam) ~= expectedOffset or
       phase ~= (pages == 2 and 4 or 2) or (pages == 2 and frame < 45) or
       (pages == 3 and frame < 85) then emu.stop(3); return end
    if pages == 3 then emu.stop(0) end
end, emu.callbackType.write, 0x7f0000, 0x7f0000)
