local frame = 0
emu.addEventCallback(function() frame=frame+1 end,emu.eventType.endFrame)
emu.addMemoryCallback(function() return (frame==45 or frame==55 or frame==65) and 128 or 0 end,emu.callbackType.read,0x4218,0x4218)
emu.addMemoryCallback(function() return frame==85 and 16 or 0 end,emu.callbackType.read,0x4219,0x4219)
emu.addMemoryCallback(function(_,v)
    if v==2 or v==4 then emu.stop(20+v) end
    if v==3 then
        local m=emu.memType.snesMemory
        if emu.read(0x700008,m)~=3 or emu.read(0x700009,m)~=0 then emu.stop(8) else emu.stop(0) end
    end
end,emu.callbackType.write,0x7f0000,0x7f0000)
