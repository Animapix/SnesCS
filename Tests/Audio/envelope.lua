local frame, note, stops = 0, 0, 0
local regs, early, later = {}, {}, {}
local ok = true
emu.addMemoryCallback(function()
    return frame==55 and 128 or frame==180 and 64 or 0
end,emu.callbackType.read,0x4218,0x4218)
emu.addMemoryCallback(function()
    return frame==95 and 64 or (frame==85 or frame==170 or frame==200) and 128 or 0
end,emu.callbackType.read,0x4219,0x4219)
emu.addMemoryCallback(function(_,v)
    local r=emu.read(0xf2,emu.memType.spcMemory)
    regs[r]=v
    if r==0x4c and v==128 then
        note=note+1
        local adsr1=({0x8f,0x84,0})[note]
        ok=ok and regs[0x75]==adsr1 and regs[0x70]==80 and regs[0x71]==80
            and regs[0x72]==0 and regs[0x73]==16 and regs[0x74]==1
            and (note==3 and regs[0x77]==127 or note~=3 and regs[0x76]==224)
    elseif r==0x5c and v==128 then stops=stops+1 end
end,emu.callbackType.write,0xf3,0xf3,emu.cpuType.spc,emu.memType.spcMemory)
local function level()
    return emu.read(0x78,emu.memType.spcDspRegisters)
end
emu.addEventCallback(function()
    frame=frame+1
    if frame==59 then early[1]=level() end
    if frame==99 then early[2]=level() end
    if frame==116 then later[1]=level() end
    if frame==154 then later[2]=level() end
    if frame==210 then
        local rising=early[1]>=120 and early[2]<early[1] and early[2]<later[1] and later[1]<later[2]
        emu.stop(ok and note==3 and stops==3 and rising and 0 or 1)
    end
end,emu.eventType.endFrame)
