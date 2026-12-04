local frame=0
local function ram(offset)
    return emu.read(0x12000+offset,emu.memType.snesWorkRam)
end
emu.addEventCallback(function()
    emu.setInput({r=frame>=50 and frame<=170 and (frame-50)%20==0},0)
end,emu.eventType.inputPolled)
emu.addEventCallback(function()
    frame=frame+1
    if frame>=45 and (frame-45)%20==0 then
        local mode=(frame-45)/20
        if ram(2)~=mode or ram(0)<10 or ram(1)<10 then emu.stop(61+mode); return end
        local pix=emu.getScreenBuffer()
        local width=emu.getScreenSize().width
        local scale=math.floor(#pix/width)>300 and 2 or 1
        local function row(y)
            local unique={}
            for x=4,100 do unique[pix[width*y*scale+x]]=true end
            return unique
        end
        local bright,dim=row(32),row(88)
        local count,changed=0,false
        for c in pairs(bright) do count=count+1; if not dim[c] then changed=true end end
        if count<2 or not changed then emu.stop(71+mode); return end
        if mode==7 then emu.stop(0) end
    end
end,emu.eventType.endFrame)
