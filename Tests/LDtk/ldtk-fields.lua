local f=0
emu.addEventCallback(function()
 f=f+1
 if f==120 then
    for col=0,4 do
        local addr=0x8000+2*(32+col)
        local entry=emu.read(addr,emu.memType.snesVideoRam)+256*emu.read(addr+1,emu.memType.snesVideoRam)
        -- Source tile 271 is the layer's only graphic, so all four flips use VRAM slot 1.
        if entry~=(col==4 and 0 or (0x0480 | (col<<14))) then emu.stop(3); return end
    end
    emu.stop(emu.read(0x10000,emu.memType.snesWorkRam)==77 and 0 or 2)
 end
end,emu.eventType.endFrame)
