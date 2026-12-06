local size = TILE_SIZE
local step, phase, frames, lastFrame = 0, 0, 0, 0
local xScroll, yScroll = 0, 0
local function watchScroll(address, update)
    local low, second = 0, false
    emu.addMemoryCallback(function(_, v)
        if second then update(low + 256*v) else low=v end
        second=not second
    end,emu.callbackType.write,address)
end
watchScroll(0x210d,function(v) xScroll=v%512 end)
watchScroll(0x210e,function(v) yScroll=(v+1)%(32*size) end)
local blank=true
emu.addMemoryCallback(function(_,v) blank=(v&128)~=0 end,emu.callbackType.write,0x2100)
local function checkTime()
    if not blank and emu.read(0x4212,emu.memType.snesMemory,false)&128==0 then emu.stop(8) end
end
emu.addMemoryCallback(checkTime,emu.callbackType.write,0x2116)
emu.addMemoryCallback(checkTime,emu.callbackType.write,0x210e)
emu.addMemoryCallback(function(_,v) phase=v end,emu.callbackType.write,0x7f0001)
emu.addEventCallback(function()
    frames=frames+1
    if frames>1300 then emu.stop(1);return end
    if phase==0 or blank then return end
    local x,y
    if phase==1 then
        if step>999 or (step>0 and frames~=lastFrame+1) then emu.stop(2);return end
        if emu.read(0x10000,emu.memType.snesWorkRam)~=step%256 then emu.stop(3);return end
        local leg=step//200
        local d=step%200
        local tileX=({d,199-d,0,d,199-d})[leg+1]
        local tileY=({d,199-d,d,199-d,0})[leg+1]
        x=math.min(tileX*size+3,200*size-256)
        y=math.min(tileY*size+5,200*size-224)
    else
        x=105*size; y=117*size
    end
    if xScroll~=x%512 or yScroll~=y%(32*size) then emu.stop(4);return end
    for row=y//size,(y+223)//size do
        for col=x//size,(x+255)//size do
            local v=(col*7+row*13+(col//8)+(row//16))%17
            if phase==1 and col==105 and row==117 then v=3 end
            local word=0
            if v<16 then
                local tile=size==8 and 96+v%4 or 128+2*(v%4)
                word=1024+tile+((v//4)<<14)
            end
            local block=size==8 and (col//32)%2 or 0
            local addr=0x8000+2*(block*1024+(row%32)*32+col%32)
            local got=emu.read(addr,emu.memType.snesVideoRam)+256*emu.read(addr+1,emu.memType.snesVideoRam)
            if got~=word then emu.stop(5);return end
        end
    end
    if phase==2 then emu.stop(step==1000 and 0 or 6);return end
    lastFrame=frames;step=step+1
end,emu.eventType.endFrame)
