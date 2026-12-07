local trace, music = {}, 0
local verified = false
local regs = {}
local mute = 0
emu.addMemoryCallback(function(_, v)
    local r = emu.read(0xf2, emu.memType.spcMemory)
    regs[r] = v
    if r == 0x4c then
        if v == 64 or v == 128 then
            local base = v == 64 and 0x60 or 0x70
            table.insert(trace, v .. "/" .. (regs[base+2]+256*regs[base+3]))
        else
            music = music | v
        end
    elseif r == 0x5c and v ~= 0 then
        mute = mute | v
    end
end, emu.callbackType.write, 0xf3, 0xf3, emu.cpuType.spc, emu.memType.spcMemory)
emu.addMemoryCallback(function(_, m)
    if m == 7 then
        local expected = voices == 2 and "128/2048,64/4096,128/3072" or "128/4096,128/3072"
        verified = table.concat(trace,",") == expected and music == 7 and mute == 7
    elseif m == 8 then
        verified = verified and mute == (voices == 2 and 199 or 135)
        trace = {}
    elseif m == 9 then
        local expected = voices == 2 and "128/2048,64/3072,64/4096" or "128/3072,128/4096"
        emu.stop(verified and table.concat(trace,",") == expected and 0 or 2)
    end
end, emu.callbackType.write, 0x7f0000, 0x7f0000)
