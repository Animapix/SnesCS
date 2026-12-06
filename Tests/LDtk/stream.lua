local positions = {0, 1, 8, 255, 257, 505, 512, 511, 504, 4093, 7936, 0, 4089, 0}
local words = {[0]=1121, [1*1024+32]=1121|0x4000, [2*1024+64]=1122|0x8000, [3*1024+511]=1123|0xc000,
               [4*1024+512]=1124, [30*1024+1023]=1122}
local frames, checked, lastFrame = 0, 0, 0
local step=0
emu.addMemoryCallback(function(_, v) step=v end, emu.callbackType.write, 0x7f0000)
local function checkBlank()
    if step>0 and emu.read(0x4212,emu.memType.snesMemory,false)&0x80==0 then emu.stop(6) end
end
emu.addMemoryCallback(function(_, v) if v==2 then checkBlank() end end, emu.callbackType.write, 0x420b)
emu.addMemoryCallback(function(_, v) if v==0x80 then checkBlank() end end, emu.callbackType.write, 0x2115)
local scroll, low, second = 0, 0, false
emu.addMemoryCallback(function(_, v)
    if second then scroll=(low+256*v)%512 else low=v end
    second=not second
end, emu.callbackType.write, 0x210d)
local top, lowY, secondY = 0, 0, false
emu.addMemoryCallback(function(_, v)
    if secondY then top=(lowY+256*v+1)%1024 else lowY=v end
    secondY=not secondY
end, emu.callbackType.write, 0x210e)
emu.addEventCallback(function()
    frames=frames+1
    if step==0xff then emu.stop(checked==#positions and 0 or 1); return end
    if frames>300 then emu.stop(2); return end
    if step==0 then return end
    if step~=checked+1 or (checked>0 and frames~=lastFrame+1) then emu.stop(3); return end
    local x=positions[step]
    local expectedY=step==#positions and 0 or math.max(0,math.min(32,(step-1)*5-4))
    if top~=expectedY then emu.stop(7); return end
    if scroll~=x%512 then emu.stop(4); return end
    for col=x//8,(x+255)//8 do
        local block=(col//32)%2
        for row=0,31 do
            local addr=0x8000+2*(block*1024+row*32+col%32)
            local got=emu.read(addr,emu.memType.snesVideoRam)+256*emu.read(addr+1,emu.memType.snesVideoRam)
            if got~=(words[row*1024+col] or 0) then emu.stop(5); return end
        end
    end
    checked=step; lastFrame=frames
end,emu.eventType.endFrame)
