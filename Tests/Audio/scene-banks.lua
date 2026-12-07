local visits, start, frame, last, muted = 0, 0, 0, 0, false
-- Length and checksum of each complete BRR stream, including its END block.
local expected = {{1152,29005},{4608,7281}}
local function ram(p) return emu.read(p,emu.memType.spcMemory) end
local function dsp(r) return emu.read(r,emu.memType.spcDspRegisters) end
emu.addMemoryCallback(function()
    return visits>0 and frame-last==10 and 128 or 0
end,emu.callbackType.read,0x4218,0x4218)
emu.addEventCallback(function()
    frame=frame+1
    if frame>550 then emu.stop(20+visits) end
end,emu.eventType.endFrame)
emu.addMemoryCallback(function(_,v)
    if ram(0xf2)==0x6c and v==0xe0 then muted=true end
end,emu.callbackType.write,0xf3,0xf3,emu.cpuType.spc,emu.memType.spcMemory)
emu.addMemoryCallback(function(_,m)
    local now=emu.getState().masterClock
    if m==1 then start=now; muted=false end
    if m==2 then
        if not muted then emu.stop(41); return end
        if visits+1==measure then emu.stop(now-start); return end
    end
    if m~=3 then return end
    visits=visits+1
    last=frame
    local id=dsp(0x74)
    if id<1 or id>2 or dsp(4)~=id then emu.stop(42); return end
    local function addr(i) return ram(0x300+4*i)+256*ram(0x301+4*i) end
    if ram(addr(3-id))~=1 or ram(addr(3-id)+1)~=0 then emu.stop(43); return end
    local reference=expected[(visits-1)%2+1]
    local first,hash=addr(id),0
    for i=0,reference[1]-1 do hash=(31*hash+ram(first+i))%65521 end
    if hash~=reference[2] then emu.stop(44); return end
    if visits==5 then emu.stop(0) end
end,emu.callbackType.write,0x7f0000,0x7f0000)
