-- Begin saving 4 over a battery containing 3. Stop during the second copy.
local frame = 0
emu.addEventCallback(function() frame=frame+1 end,emu.eventType.endFrame)
emu.addMemoryCallback(function() return frame==45 and 128 or 0 end,emu.callbackType.read,0x4218,0x4218)
emu.addMemoryCallback(function() return frame==65 and 16 or 0 end,emu.callbackType.read,0x4219,0x4219)
-- Mesen can finish the frame after emu.stop. Freeze the battery at the cut
-- by returning the old byte for every subsequent store to the target copy.
local writes = 0
emu.addMemoryCallback(function(addr, value)
    writes = writes + 1
    if writes > allowedWrites then return emu.read(addr,emu.memType.snesMemory) end
end,emu.callbackType.write,0x70000a,0x700013)
emu.addMemoryCallback(function(_,v)
    if v==3 then emu.stop(writes==11 and 0 or 1) end
end,emu.callbackType.write,0x7f0000,0x7f0000)