emu.addMemoryCallback(function(_,v)
    if v==2 and emu.read(0x10001,emu.memType.snesWorkRam)==expectedCount then emu.stop(0) else emu.stop(10+v) end
end,emu.callbackType.write,0x7f0000,0x7f0000)
