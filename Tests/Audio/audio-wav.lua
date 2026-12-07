local registers = {}
local played = {}
emu.addMemoryCallback(function(_, value)
    local reg = emu.read(0xf2, emu.memType.spcMemory)
    registers[reg] = value
    if reg ~= 0x4c or value == 0 then return end
    local voice = value == 128 and 7 or value == 64 and 6
    if not voice then emu.stop(1); return end
    local base = voice * 16
    local volume = voice == 7 and 80 or 60
    local pitch = voice == 7 and 4096 or 3072
    -- The built-in instrument occupies slot 0; the sole WAV occupies slot 1.
    if registers[base+4] ~= 1 or registers[base] ~= volume or registers[base+1] ~= volume
        or registers[base+2]+256*registers[base+3] ~= pitch then emu.stop(2); return end
    played[voice] = (played[voice] or 0) + 1
    if voice == 6 and played[6] == 2 and (registers[0x65] ~= 0xbc or registers[0x66] ~= 0xb1) then emu.stop(4) end
end, emu.callbackType.write, 0xf3, 0xf3, emu.cpuType.spc, emu.memType.spcMemory)

emu.addMemoryCallback(function(_, value)
    if value == 1 then emu.stop(played[7] == 1 and played[6] == 2 and 0 or 3) end
end, emu.callbackType.write, 0x7f0000, 0x7f0000)
