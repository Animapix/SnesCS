local starts, periods = 0, 0
local function dsp(reg) return emu.read(reg,emu.memType.spcDspRegisters) end
emu.addMemoryCallback(function(_,value)
    if emu.read(0xf2,emu.memType.spcMemory)==0x4c and value==128 then starts=starts+1 end
end,emu.callbackType.write,0xf3,0xf3,emu.cpuType.spc,emu.memType.spcMemory)
emu.addMemoryCallback(function()
    -- ENDX must be set again after being cleared. ENVX stays nonzero on the same note.
    if starts~=1 or dsp(0x7c)<128 or dsp(0x78)==0 then emu.stop(1); return end
    local entry=256*dsp(0x5d)+4*dsp(0x74)
    local function addr(p)
        return emu.read(p,emu.memType.spcMemory)+256*emu.read(p+1,emu.memType.spcMemory)
    end
    if addr(entry+2)-addr(entry)~=9 then emu.stop(2); return end
    periods=periods+1
    if periods==10 then emu.stop(0) end
end,emu.callbackType.write,0x7f0000,0x7f0000)
