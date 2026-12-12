-- Work RAM holds any value at power on: success counts once the game writes $AA to $7F:0000.
local marked = false
emu.addMemoryCallback(function(address, value) if value == 0xaa then marked = true end end, emu.callbackType.write, 0x7f0000)
local function word(address, memory)
    return emu.read(address*2, memory) + 256*emu.read(address*2+1, memory)
end

local frames = 0
emu.addEventCallback(function()
    frames = frames + 1
    if marked then
        local vram, cgram = emu.memType.snesVideoRam, emu.memType.snesCgRam
        local a, b = word(0x4000,vram), word(0x4001,vram)
        local ok = (a >> 10) == 1 and (b >> 10) == 3
        for color = 1, 15 do
            ok = ok and word(16+color,cgram) == color and word(48+color,cgram) == color*1024
        end
        ok = ok and word(33,cgram) == 31*32 and word(9,cgram) == 31*32
        emu.stop(ok and 0 or 2)
    elseif frames > 300 then
        emu.stop(1)
    end
end, emu.eventType.endFrame)
