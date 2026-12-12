-- Example check, every frame: the active coins are exactly those whose 16 x 16 rectangle overlaps the 256 x 224
-- camera window, the active walkers those whose envelope (47 x 31 pixels from the corner of their cell of 32 x 16)
-- overlaps the window widened by 16 pixels, and the exited IDs are those active at the previous frame and no
-- longer active. Touching edges do not count. The positions and the camera path are those of Game.cs.
local function cameraX(f)
    if f < 150 then return f * 2 elseif f < 250 then return 300 + (f - 150) * 2 end
    return (f // 10 * 173) % 700
end
local function cameraY(f)
    if f < 150 then return 40 elseif f < 250 then return 40 + f - 150 end
    return (f // 10 * 67) % 280
end
local function overlaps(x, y, w, h, wx, wy, ww, wh) return x + w > wx and x < wx + ww and y + h > wy and y < wy + wh end
local function coins(f)
    local set, cx, cy = {}, cameraX(f), cameraY(f)
    for i = 0, 59 do
        if overlaps(16 * (i * 7 % 64), 16 * (i * 5 % 32), 16, 16, cx, cy, 256, 224) then set[i] = true end
    end
    return set
end
local function walkers(f)
    local set, cx, cy = {}, cameraX(f), cameraY(f)
    for i = 0, 7 do
        local t = (f + 13 * i) % 192
        local x = 100 + 120 * i + (t < 96 and t or 191 - t)
        local y = 48 + 64 * (i % 4) + (((f + i) >> 2) & 7)
        if overlaps(x & -32, y & -16, 47, 31, cx - 16, cy - 16, 288, 256) then set[i] = true end
    end
    return set
end
local wram = emu.memType.snesWorkRam
local function byte(at) return emu.read(at, wram) end
local checked, last, changes = 0, -1, 0
-- Compares the published lists with the expected sets of frame f and f - 1.
local function compare(f, name, expected, previous, count, exited, activeAt, exitedAt)
    local seen, gone = {}, {}
    for k = 0, count - 1 do
        local id = byte(activeAt + k)
        if not expected[id] or seen[id] then return string.format('frame %d: %s %d listed as active', f, name, id) end
        seen[id] = true
    end
    for id in pairs(expected) do if not seen[id] then return string.format('frame %d: %s %d missing', f, name, id) end end
    for k = 0, exited - 1 do
        local id = byte(exitedAt + k)
        if not previous[id] or expected[id] or gone[id] then return string.format('frame %d: %s %d listed as exited', f, name, id) end
        gone[id] = true
    end
    for id in pairs(previous) do if not expected[id] and not gone[id] then return string.format('frame %d: exit of %s %d missing', f, name, id) end end
    changes = changes + exited
end
emu.addEventCallback(function()
    local f = byte(0x12000) + byte(0x12001) * 256
    -- Work RAM starts with any value: wait until the game has published a frame.
    if byte(0x12004) ~= 0x5a or f == last or f ~= byte(0x12006) + byte(0x12007) * 256 then return end
    last = f
    local error = compare(f, 'coin', coins(f), f > 0 and coins(f - 1) or {}, byte(0x12002), byte(0x12003), 0x12010, 0x12050)
        or compare(f, 'walker', walkers(f), f > 0 and walkers(f - 1) or {}, byte(0x12008), byte(0x12009), 0x12090, 0x120a0)
    if error then print(error); emu.stop(81); return end
    checked = checked + 1
    if f >= 330 then
        print(string.format('%d frames checked, %d exits', checked, changes))
        emu.stop(checked > 250 and 0 or 85)
    end
end, emu.eventType.endFrame)
