local regs, events = {}, {}
local musicStarted, musicStopped = false, false
emu.addMemoryCallback(function(_, value)
    local reg = emu.read(0xf2, emu.memType.spcMemory)
    regs[reg] = value
    if reg == 0x4c and value == 128 then
        table.insert(events, regs[0x72] + regs[0x73]*256)
    elseif reg == 0x4c and value > 0 then
        musicStarted = true
    elseif reg == 0x5c and value == 128 then
        table.insert(events, -128)
    elseif reg == 0x5c and value > 0 then
        if value >= 128 then emu.stop(2) end
        musicStopped = true
    end
end, emu.callbackType.write, 0xf3, 0xf3, emu.cpuType.spc, emu.memType.spcMemory)
emu.addMemoryCallback(function()
    emu.stop(musicStarted and musicStopped and table.concat(events,",")=="4096,2048,3072,-128,4096,2048,3072" and 0 or 1)
end, emu.callbackType.write, 0x7f0000, 0x7f0000)
