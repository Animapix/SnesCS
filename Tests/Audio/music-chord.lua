local events, regs = {}, {}
local pitches = { 901, 1802, 451 }
local volumes = { 40, 60, 80 }
emu.addMemoryCallback(function(_, value)
    local reg = emu.read(0xf2, emu.memType.spcMemory)
    regs[reg] = value
    if reg == 0x4c and value > 0 then
        local voice = ({ [1]=1, [2]=2, [4]=3 })[value]
        if not voice then emu.stop(1); return end
        local base = (voice-1)*16
        if regs[base] ~= volumes[voice] or regs[base+1] ~= volumes[voice]
            or regs[base+2]+256*regs[base+3] ~= pitches[voice] or regs[base+4] ~= 0 then
            emu.stop(2); return
        end
        table.insert(events, value)
    elseif reg == 0x5c and value > 0 then
        table.insert(events, -value)
    end
end, emu.callbackType.write, 0xf3, 0xf3, emu.cpuType.spc, emu.memType.spcMemory)

emu.addMemoryCallback(function(_, value)
    if value == 1 then
        local expected = "1,2,4,-1,-2,-4,1,2,4,-7"
        emu.stop(table.concat(events, ",") == expected and 0 or 3)
    end
end, emu.callbackType.write, 0x7f0000, 0x7f0000)
