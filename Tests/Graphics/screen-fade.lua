local expected = {}
for i = 15,0,-1 do expected[#expected+1]=i end
for i = 0,3 do expected[#expected+1]=i end
expected[#expected+1]=5
local seen = 0
emu.addMemoryCallback(function(_, value)
    if value == 128 and seen == 0 then return end
    seen = seen + 1
    if value ~= expected[seen] then emu.stop(1) end
end, emu.callbackType.write, 0x2100, 0x2100)
emu.addMemoryCallback(function(_, value)
    if value == 0xaa then emu.stop(seen == #expected and 0 or 2) end
end, emu.callbackType.write, 0x7f0000, 0x7f0000)
