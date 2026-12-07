local frame, row = 0, 0
local ages = { -1, -1, -1 }
local seen = { 0, 0, 0 }
local function step(i, down, delay, interval)
    ages[i] = down and ages[i] + 1 or -1
    local age = ages[i]
    local fire = age == 0 or (age >= delay and (age - delay) % interval == 0)
    if fire then seen[i] = seen[i] + 1 end
    return fire
end

emu.addEventCallback(function()
    emu.setInput({down = (frame >= 40 and frame < 41) or (frame >= 47 and frame < 76)
        or (frame >= 80 and frame < 82), a = frame >= 50 and frame < 70}, 0)
end, emu.eventType.inputPolled)

-- Provide player two's auto-joypad high byte even on single-pad Mesen profiles.
emu.addMemoryCallback(function()
    return (frame >= 55 and frame < 65) and 4 or 0
end, emu.callbackType.read, 0x421b, 0x421b)

emu.addEventCallback(function()
    frame = frame + 1
    if frame < 35 then return end
    local flags = emu.read(0x10000, emu.memType.snesWorkRam)
    local repeatDown = step(1, flags & 1 ~= 0, 15, 4)
    local repeatA = step(2, flags & 16 ~= 0, 2, 3)
    local repeatSecond = step(3, flags & 64 ~= 0, 1, 1)
    if repeatDown then row = row + 1 end
    if (flags & 2 ~= 0) ~= (ages[1] == 0) or (flags & 4 ~= 0) ~= repeatDown
        or (flags & 8 ~= 0) ~= repeatDown or (flags & 32 ~= 0) ~= repeatA
        or (flags & 128 ~= 0) ~= repeatSecond
        or emu.read(0x10001, emu.memType.snesWorkRam) ~= row then emu.stop(1) end
    if frame == 100 then
        local cursorY = emu.read(1, emu.memType.snesSpriteRam)
        if row == 7 and cursorY == 128 and seen[2] == 7 and seen[3] == 10 then
            emu.stop(0)
        else
            emu.stop(2)
        end
    end
end, emu.eventType.endFrame)
