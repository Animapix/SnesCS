-- Example check: at every frame, the visible coins are exactly those whose 16 × 16 rectangle overlaps the
-- 256 × 224 camera window, and the exited coins are those visible at the previous frame and no longer visible.
-- The coin positions and the camera path are those of Game.cs.
local function cameraX(f)
    if f < 120 then return f * 3 elseif f < 200 then return 600 - (f - 120) * 4 elseif f < 280 then return 100 end
    return (f // 10 * 137) % 800
end
local function cameraY(f)
    if f < 120 then return f * 2 elseif f < 200 then return 500 elseif f < 280 then return 500 - (f - 200) * 3 end
    return (f // 10 * 91) % 700
end
local function visible(f)
    local set, cx, cy = {}, cameraX(f), cameraY(f)
    for i = 0, 191 do
        local x, y = i % 16 * 61 + i * 7 % 23, i // 16 * 83 + i * 13 % 29
        if i < 8 then x = x + f % 64 end
        local present = not (i == 40 and f >= 150 and f < 250)
        -- A partial overlap counts; touching edges do not.
        if present and x > cx - 16 and x < cx + 256 and y > cy - 16 and y < cy + 224 then set[i] = true end
    end
    return set
end
local wram = emu.memType.snesWorkRam
local function byte(at) return emu.read(at, wram) end
local checked, last, entries, exits = 0, -1, 0, 0
emu.addEventCallback(function()
    local f = byte(0x12000) + byte(0x12001) * 256
    -- Work RAM starts with any value: wait until the game has published a frame.
    if byte(0x12004) ~= 0x5a or f == last or f ~= byte(0x12006) + byte(0x12007) * 256 then return end
    last = f
    local expected = visible(f)
    local previous = f > 0 and visible(f - 1) or {}
    local count, exited = byte(0x12002), byte(0x12003)
    local seen = {}
    for k = 0, count - 1 do
        local id = byte(0x12010 + k)
        if not expected[id] or seen[id] then print(string.format('frame %d: coin %d listed as visible', f, id)); emu.stop(81); return end
        seen[id] = true
        if not previous[id] then entries = entries + 1 end
    end
    for id in pairs(expected) do if not seen[id] then print(string.format('frame %d: coin %d missing', f, id)); emu.stop(82); return end end
    local gone = {}
    for k = 0, exited - 1 do
        local id = byte(0x12050 + k)
        if not previous[id] or expected[id] or gone[id] then print(string.format('frame %d: coin %d listed as exited', f, id)); emu.stop(83); return end
        gone[id] = true
    end
    for id in pairs(previous) do if not expected[id] and not gone[id] then print(string.format('frame %d: exit of coin %d missing', f, id)); emu.stop(84); return end end
    exits = exits + exited
    checked = checked + 1
    if f >= 420 then
        print(string.format('%d frames checked, %d entries, %d exits', checked, entries, exits))
        emu.stop(checked > 300 and 0 or 85)
    end
end, emu.eventType.endFrame)
