-- Check the displayed image, the map registers, transferred data and heap after each load.
local count, heap, map, bases = 0, nil, nil, nil
local images, pending = {}, nil
emu.addMemoryCallback(function(_, v) map = v end, emu.callbackType.write, 0x2107, 0x2107)
emu.addMemoryCallback(function(_, v) bases = v end, emu.callbackType.write, 0x210b, 0x210b)
emu.addMemoryCallback(function(_, id)
    if id == 3 then emu.stop(count == 41 and 0 or 1) return end
    if id ~= 1 and id ~= 2 then emu.stop(2) return end
    count = count + 1
    local game = count % 2 == 1
    local w = emu.memType.snesWorkRam
    local h = emu.read(4,w) + 256 * emu.read(5,w)
    if not heap then heap = h end
    if h ~= heap or game ~= (id == 1) then emu.stop(3) return end
    if bases ~= 2 or map ~= (game and 0x24 or 0x28) then emu.stop(4) return end
    if emu.read(1,emu.memType.snesSpriteRam) ~= (game and 72 or 224) then emu.stop(5) return end
    if game then
        if emu.read(0x4802,emu.memType.snesVideoRam) ~= 1 then emu.stop(6) return end
    else
        if emu.read(0x4000,emu.memType.snesVideoRam) ~= 255 or
            emu.read(2,emu.memType.snesCgRam) ~= 31 then emu.stop(7) return end
    end
    pending = id
end, emu.callbackType.write, 0x7f0000, 0x7f0000)

-- The headless renderer can skip presenting a buffer at turbo speed. Wait for
-- the requested scene to reach the output before releasing the cartridge.
emu.addEventCallback(function()
    if not pending then return end
    local pixels = emu.getScreenBuffer()
    local red, colored = 0, 0
    for i = 1, #pixels do
        if pixels[i] == 0xff0000 then red = red + 1
        elseif pixels[i] ~= 0 then colored = colored + 1 end
    end
    if pending == 2 and red < 256 * 220 then return end
    if pending == 1 and (colored < 4000 or red ~= 0) then return end
    local previous = images[pending]
    if previous then
        for i = 1, #pixels do
            if previous[i] ~= pixels[i] then emu.stop(8) return end
        end
    else images[pending] = pixels end
    pending = nil
    emu.write(0x10001, 1, emu.memType.snesWorkRam)
end, emu.eventType.endFrame)
