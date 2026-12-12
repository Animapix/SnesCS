-- Work RAM holds any value at power on: success counts once the game writes $AA to $7F:0000.
local marked = false
emu.addMemoryCallback(function(address, value) if value == 0xaa then marked = true end end, emu.callbackType.write, 0x7f0000)
local frames = 0
emu.addEventCallback(function()
    frames = frames + 1
    if marked then
        emu.stop(0)
    elseif frames > 120 then
        emu.stop(1)
    end
end, emu.eventType.endFrame)
