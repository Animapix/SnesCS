-- Example check: the portal goes through its six poses and the screen shows the portal and the stars.
local seen, count, frame = {}, 0, 0
emu.addEventCallback(function()
    frame = frame + 1
    local pose = emu.read(0x12000, emu.memType.snesWorkRam)
    if frame > 20 and pose < 6 and not seen[pose] then seen[pose] = true; count = count + 1 end
    if frame == 200 then
        if count ~= 6 then emu.stop(61); return end
        local pixels = emu.getScreenBuffer()
        local width = emu.getScreenSize().width
        local scale = math.floor(#pixels / width) > 300 and 2 or 1
        local function at(x, y) return pixels[(y * scale) * width + x * scale + 1] end
        local background = at(4, 4)
        -- Portal ring (top edge) and center, and the star on the right of the circle.
        if at(128, 84) == background or at(128, 112) == background then emu.stop(62); return end
        local star = false
        for y = 104, 120 do for x = 172, 188 do if at(x, y) ~= background then star = true end end end
        if not star then emu.stop(63); return end
        emu.stop(0)
    end
end, emu.eventType.endFrame)
