local frame,step,count,total,peak=0,-1,0,0,0
local last,overhead,baseX,baseY,baseArm=0,0,nil,nil,nil
local drift=0
local words,collect={},false
emu.addMemoryCallback(function(addr,value)
    if collect then words[addr]=((words[addr] or 0)//256+256*value)%65536 end
end,emu.callbackType.write,0x211b,0x211e)
local function matrixMatches(n)
    local angle,zoom
    if n<=64 then angle,zoom=n,256
    elseif n<=128 then angle,zoom=64,256+4*(n-64)
    elseif n<=192 then angle,zoom=192-n,512
    else angle,zoom=0,512-4*(n-192) end
    local function coefficient(value)
        return math.modf(math.floor(value*256+0.5)*256/zoom)
    end
    local a=coefficient(math.cos(angle*math.pi/128))
    local b=coefficient(math.sin(angle*math.pi/128))
    return words[0x211b]==a%65536 and words[0x211c]==b%65536 and
           words[0x211d]==(-b)%65536 and words[0x211e]==a%65536
end
emu.addMemoryCallback(function(_,m)
    local now=emu.getState().masterClock
    if m==2 then overhead=now-last;collect=true end
    if m==3 then
        collect=false
        if not matrixMatches(count+1) then emu.stop(907);return end
        local cost=now-last-overhead
        count=count+1;total=total+cost;peak=math.max(peak,cost)
    end
    last=now
end,emu.callbackType.write,0x7f0000,0x7f0000)
emu.addMemoryCallback(function()
    if step>=76 and step<140 then return 128 end -- A: 1x to 2x
    return 0
end,emu.callbackType.read,0x4218,0x4218)
emu.addMemoryCallback(function()
    if step>=0 and step<64 then return 1 end -- Right: quarter turn
    if step>=152 and step<216 then return 2 end -- Left: return to zero
    if step>=228 and step<292 then return 128 end -- B: return to 1x
    return 0
end,emu.callbackType.read,0x4219,0x4219)
local function centers()
    local pixels=emu.getScreenBuffer()
    local w=emu.getScreenSize().width
    local nx,ny,n,ax,ay,a=0,0,0,0,0,0
    for i,c in ipairs(pixels) do
        if c==0xff0000 or c==0xffff00 then
            local x=(i-1)%w;local y=math.floor((i-1)/w)
            if c==0xff0000 then nx=nx+x;ny=ny+y;n=n+1
            else ax=ax+x;ay=ay+y;a=a+1 end
        end
    end
    if n>0 and a>0 then return nx/n,ny/n,ax/a,ay/a,w,pixels end
end
emu.addEventCallback(function()
    frame=frame+1
    if frame>440 then emu.stop(901);return end
    local x,y,ax,ay,w,pixels=centers()
    if not x then if step>=0 then emu.stop(902) end;return end
    if step<0 then baseX=x;baseY=y;baseArm=ax-x end
    local unit=w/256
    drift=math.max(drift,math.abs(x-baseX)/unit,math.abs(y-baseY)/unit)
    -- Follow a fixed screen pixel, independently of the rotating marker outline.
    local pivot=1+math.floor(baseY+0.5)*w+math.floor(baseX+0.5)
    if pixels[pivot]~=0xff0000 then emu.stop(906);return end
    if drift>1.5 then emu.stop(903);return end
    if step==72 or step==144 or step==224 or step==300 then
        local vertical=step==72 or step==144
        local distance=(step==144 or step==224) and 2*baseArm or baseArm
        if math.abs((ax-x)-(vertical and 0 or distance))>2*unit or
           math.abs((ay-y)-(vertical and distance or 0))>2*unit then emu.stop(904);return end
    end
    if step==300 then
        if count~=256 then emu.stop(905);return end
        local metrics={math.floor(total/count+0.5),peak,math.floor(drift*100+0.5),baseX,baseY}
        emu.stop(metrics[metric] or 0);return
    end
    step=step+1
end,emu.eventType.endFrame)
