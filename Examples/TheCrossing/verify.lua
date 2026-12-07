local notes, effets = 0, 0
emu.addMemoryCallback(function(address,value)
    if emu.read(0xf2,emu.memType.spcMemory) == 0x4c then
        if value == 1 then notes = notes + 1 end
        if value == 128 then effets = effets + 1 end
    end
end,emu.callbackType.write,0xf3,0xf3,emu.cpuType.spc,emu.memType.spcMemory)
local frame = 0
local heap
local function heapEnd()
    return emu.read(4,emu.memType.snesWorkRam)+256*emu.read(5,emu.memType.snesWorkRam)
end
local function ligne(y)
    local text = ""
    for x = 0,31 do
        local tile = emu.read(0x8000 + 2*(32*y+x), emu.memType.snesVideoRam)
        text = text .. string.char(32 + (tile % 96))
    end
    return text
end

emu.addEventCallback(function()
    emu.setInput({
        start = frame == 70 or frame == 150 or frame == 345,
        right = (frame >= 80 and frame < 135) or (frame >= 193 and frame < 325),
        up = frame >= 155 and frame < 188
    },0)
end,emu.eventType.inputPolled)

emu.addEventCallback(function()
    frame = frame + 1
    -- Include the sprite tile allocator's 32 Int32 rows and four-byte array header.
    if frame == 60 then heap=heapEnd(); if heap ~= 0x2034 + 32*4 + 4 then emu.stop(57) end end
    if frame > 60 and heapEnd()~=heap then emu.stop(56); return end
    if frame == 60 and (not ligne(7):find("LA TRAVERSEE") or not ligne(23):find("GAMECODEUR")) then emu.stop(51)
    elseif frame == 100 then
        local x = emu.read(0,emu.memType.snesSpriteRam)
        if x <= 8 or not ligne(3):find("DEPART") then emu.stop(52) end
    elseif frame == 140 and not ligne(10):find("TOUCHE") then emu.stop(53)
    elseif frame == 330 and not ligne(10):find("TRAVERSEE REUSSIE") then emu.stop(54)
    elseif frame == 355 then
        local x = emu.read(0,emu.memType.snesSpriteRam)
        if not ligne(3):find("DEPART") or x ~= 8 or notes < 2 or effets < 2 then emu.stop(55) end
    elseif frame == 1800 then
        emu.stop(0)
    end
end,emu.eventType.endFrame)


