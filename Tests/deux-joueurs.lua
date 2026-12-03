local frame = 0
local function read(i)
    return emu.read(i, emu.memType.snesSpriteRam)
end

emu.addEventCallback(function()
    emu.setInput({right = frame >= 45 and frame < 55, b = frame >= 75 and frame < 85, down = frame >= 75 and frame < 85}, 0)

end, emu.eventType.inputPolled)

emu.addEventCallback(function()
    frame = frame + 1
    local x1, y1, x2, y2 = read(0), read(1), read(4), read(5)
    if frame == 40 then
        local pixels = emu.getScreenBuffer()
        local width = emu.getScreenSize().width
        local left, right = 0, 0
        for i = 1, #pixels do
            if pixels[i] ~= pixels[1] then
                if ((i - 1) % width) < width / 2 then left = left + 1
                else right = right + 1 end
            end
        end
        if left < 16 or right < 16 then emu.stop(14) end
    end
    if frame == 40 and (x1 ~= 64 or y1 ~= 96 or x2 ~= 160 or y2 ~= 96) then
        emu.stop(11)
    elseif frame == 70 and (x1 ~= 64 + 10 * speed or y1 ~= 96 or x2 ~= 160 or y2 ~= 96) then
        emu.stop(12)
    elseif frame == 100 then
        if x1 == 64 + 10 * speed and y1 == 96 and x2 == 160 and y2 == 96 + 10 * speed then
            emu.stop(0)
        else
            emu.stop(13)
        end
    end
end, emu.eventType.endFrame)



