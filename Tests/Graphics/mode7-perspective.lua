local previous, overhead, generation, frames = 0, 0, nil, 0
emu.addMemoryCallback(function(_, marker)
    local now = emu.getState().masterClock
    if marker == 2 then overhead = now - previous end
    if marker == 3 then generation = now - previous - overhead end
    previous = now
end, emu.callbackType.write, 0x7f0000, 0x7f0000)

emu.addEventCallback(function()
    if not generation then return end
    frames = frames + 1
    if frames < 30 then return end
    if generation > 70000 then emu.stop(903); return end
    local cursor = 0x11004
    for row = 0, 159 do
        if row == 127 then cursor = cursor + 1 end
        local word = emu.read(cursor, emu.memType.snesWorkRam) + 256 * emu.read(cursor+1, emu.memType.snesWorkRam)
        if word ~= 16384 // (16 + row) then emu.stop(902); return end
        cursor = cursor + 2
    end
    local pixels = emu.getScreenBuffer()
    local width = emu.getScreenSize().width
    local function edges(y)
        local count = 0
        for x = 1, width - 1 do
            if pixels[y*width+x] ~= pixels[y*width+x+1] then count = count + 1 end
        end
        return count
    end
    if edges(40) ~= 0 or edges(86) < 2 * edges(200) or edges(200) < 2 then
        emu.stop(901)
        return
    end
    if frames >= 34 then emu.stop(0) end
end, emu.eventType.endFrame)
