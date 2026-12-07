-- Appended to the production monitor in this test, so the checks use its real sample.
local phase, frames, initialMissed, age = 0, 0, 0, 0
local cases = {
    -- slots, peak objects, peak slivers, first peak line, Range Over, Time Over
    {36,12,12,40,false,false}, {36,36,36,40,true,false},
    {17,17,34,40,false,false}, {18,18,36,40,false,true},
    {1,1,2,0,false,false}, {3,3,4,40,false,false}
}
emu.addMemoryCallback(function(_, v)
    phase, age = v, 0
    initialMissed = monitor.missed
    if v == 8 then emu.stop(0) end
end, emu.callbackType.write, 0x7f0000, 0x7f0000)

emu.addEventCallback(function()
    frames, age = frames+1, age+1
    if frames > 1500 then emu.stop(20+phase) return end
    if phase == 7 then
        if age >= 4 and monitor.missed >= initialMissed+2 then
            emu.write(0x10001, 1, emu.memType.snesWorkRam)
        end
        return
    end
    local expected, m = cases[phase], monitor.sample
    if not expected or not m or age < 3 then return end
    if m.prepared ~= expected[1] + (phase == 5 and 1 or 0) or
       m.slots ~= expected[1] or m.objects ~= expected[2] or m.strips ~= expected[3] or
       m.objectLine ~= expected[4] or m.stripLine ~= expected[4] or
       m.rangeOver ~= expected[5] or m.timeOver ~= expected[6] or
       not monitor.armed or monitor.missed ~= initialMissed then return end
    -- Wait for the presented buffer at turbo speed. The marker OBJ at X=200
    -- survives when dispersed and vanishes on the 33rd entry or excess fetch.
    local pixels = emu.getScreenBuffer()
    local width = emu.getScreenSize().width
    local marker, others = 0, 0
    for i = 1,#pixels do
        if pixels[i] == 0xffffff then
            if (i-1)%width >= 200 then marker = marker+1 else others = others+1 end
        end
    end
    local visible = phase == 1 or phase == 3 or phase == 6
    if (marker > 0) ~= visible or ((others > 0) ~= (phase ~= 5)) then return end
    emu.write(0x10001, 1, emu.memType.snesWorkRam)
end, emu.eventType.endFrame)
