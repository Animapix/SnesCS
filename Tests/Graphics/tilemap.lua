local frames, checked, mode = 0, 0, 0
local size = 0
-- Start each comparison when the ROM signals readiness, regardless of power-on WRAM.
emu.addMemoryCallback(function(_, value)
    size = value
    emu.write(0x10001, 0, emu.memType.snesWorkRam)
end, emu.callbackType.write, 0x7f0000, 0x7f0000)
emu.addMemoryCallback(function(_,v) mode=v end, emu.callbackType.write,0x2105,0x2105)
local function byte(a) return emu.read(a,emu.memType.snesVideoRam) end
local function cell(page,x,y)
    local p=0x8000+2*(page*1024+y*32+x)
    return byte(p)+256*byte(p+1)
end
local small = {}
emu.addEventCallback(function()
    frames=frames+1
    if size==64 then
        emu.stop(checked==2 and cell(0,0,0)==1024+134 and 0 or 4)
    elseif (size==8 or size==16) and size~=emu.read(0x10001,emu.memType.snesWorkRam) then
        local large=size==16
        local first=large and 134 or 101
        if mode~=(large and 0x11 or 1) or cell(0,0,0)~=1024+first or cell(0,1,0)~=1024
            or cell(large and 0 or 1, large and 16 or 0,1)~=1024+first then emu.stop(2); return end
        -- Compare every byte of the four native 16px motifs to the 8px atlas.
        for i=0,15 do
            local x,y=i%4,i//4
            local largeIndex=128+2*((y//2)*2+x//2)+(y%2)*16+x%2
            for b=0,31 do
                if large then
                    if byte(0x4000+32*largeIndex+b)~=small[i*32+b] then emu.stop(5); return end
                else small[i*32+b]=byte(0x4000+32*(96+i)+b) end
            end
        end
        checked=checked+1
        emu.write(0x10001,size,emu.memType.snesWorkRam)
    elseif frames>300 then emu.stop(3) end
end,emu.eventType.endFrame)
