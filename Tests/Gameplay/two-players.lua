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
        -- The border strips differ from the background even when the sprites are empty.
        -- Each mushroom must bring several colors to its half of the screen.
        local colors = {{}, {}}
        local count = {0, 0}
        for i = 1, #pixels do
            local side = ((i - 1) % width) < width / 2 and 1 or 2
            local pixel = pixels[i]
            if not colors[side][pixel] then
                colors[side][pixel] = true
                count[side] = count[side] + 1
            end
        end
        if count[1] < 4 or count[2] < 4 then emu.stop(14) end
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



