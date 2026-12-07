local expected = {
    {40,60,80,80}, {40,60,80,80}, {20,30,40,80}, {20,30,40,0}, {40,60,80,0}, {20,30,40,80}
}
local previous, overhead = 0, 0
local function snapshot(_, marker)
    local now = emu.getState().masterClock
    for i,base in ipairs({0,16,32,112}) do
        for side=0,1 do
            if emu.read(base+side,emu.memType.spcDspRegisters) ~= expected[marker][i] then
                emu.stop(100 + marker*10 + i)
                return
            end
        end
    end
    if marker == 2 then overhead = now-previous end
    if marker == measure then emu.stop(now-previous-overhead) end
    if marker == 6 then emu.stop(0) end
    previous = now
end
emu.addMemoryCallback(snapshot,emu.callbackType.write,0x7f0000,0x7f0000)
