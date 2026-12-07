local cases = {
    {0x41,0x8507,7,251,11},
    {0xc1,0x0aff,129,10,23},
    {0x81,0x807f,127,0,5},
    {0x01,0xff80,0,129,1},
    {0x00,0xffff,0,0,0}
}
local sample, bit = 1, 0
local function row() return cases[sample] end
emu.addMemoryCallback(function() bit=0; return row()[1] end,emu.callbackType.read,0x4218,0x4218)
emu.addMemoryCallback(function() return 0 end,emu.callbackType.read,0x4219,0x4219)
emu.addMemoryCallback(function()
    if bit >= 16 then emu.stop(3); return 0 end
    bit=bit+1
    return (row()[2] >> (16-bit)) & 1
end,emu.callbackType.read,0x4016,0x4016)
emu.addMemoryCallback(function(_,flags)
    local r=row()
    if flags~=r[5] or bit~=(r[1]==0 and 0 or 16)
        or emu.read(0x10000,emu.memType.snesWorkRam)~=r[3]
        or emu.read(0x10001,emu.memType.snesWorkRam)~=r[4] then emu.stop(10+sample); return end
    sample=sample+1
    if sample>#cases then emu.stop(0) end
end,emu.callbackType.write,0x7f0002,0x7f0002)
