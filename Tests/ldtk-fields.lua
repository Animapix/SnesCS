local f=0
emu.addEventCallback(function()
 f=f+1
 if f==120 then emu.stop(emu.read(0x10000,emu.memType.snesWorkRam)==77 and 0 or 2) end
end,emu.eventType.endFrame)
