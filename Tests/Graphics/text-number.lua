local expected = {"   0", "-007", "-2147483648", " 99", "##", "2147483647", "199999", "65535"}
emu.addMemoryCallback(function(_, marker)
    if marker ~= 0xaa then return end
    for i, line in ipairs(expected) do
        for col = 1, #line do
            local address = 0x8000 + (i-1)*64 + (col-1)*2
            local tile = emu.read(address, emu.memType.snesVideoRam)
            local attr = emu.read(address+1, emu.memType.snesVideoRam)
            if tile ~= line:byte(col)-32+(i==6 and 32 or 0) or attr ~= (i==6 and 32 or 0) then
                emu.stop(i); return
            end
        end
    end
    emu.stop(0)
end, emu.callbackType.write, 0x7f0000, 0x7f0000)
