-- Example check: every pixel of the six poses shows the exact color of its PNG, transparent pixels show the
-- backdrop, the three sheets use one sprite palette and the slime drawn with the hit palette is white.
-- The pixel rules are those that drew the PNGs.
local colors = { green = {0, 200, 0}, dark = {40, 40, 40}, white = {248, 248, 248}, blue = {0, 0, 248}, red = {248, 0, 0} }
local function slime(p, x, y)
    if y < 4 + p or x == 0 or x == 15 then return nil end
    if y == 7 and (x == 5 or x == 10) then return 'dark' end
    if y == 5 + p and x == 4 then return 'white' end
    return 'green'
end
local function bat(p, x, y)
    if y < 4 or y > 11 then return nil end
    if x >= 6 and x <= 9 then return (y == 6 and (x == 7 or x == 8)) and 'red' or 'dark' end
    return ((p == 0 and y < 8) or (p == 1 and y >= 8)) and 'blue' or nil
end
local function spark(p, x, y)
    local d = math.abs(x - 8) + math.abs(y - 8)
    if d == 0 then return 'pulse' end
    if d <= 1 then return 'white' end
    if d <= 3 + 2 * p then return 'red' end
    return nil
end
-- An 8-bit PNG component as the SNES shows it: 5 bits, widened again by the emulator.
local function widen(c) local v = c >> 3; return (v << 3) | (v >> 2) end
local function rgb(c) return (widen(c[1]) << 16) | (widen(c[2]) << 8) | widen(c[3]) end
local wram = emu.memType.snesWorkRam
local frame = 0
emu.addEventCallback(function()
    frame = frame + 1
    if frame ~= 60 then return end
    local slot, batSlot, sparkSlot = emu.read(0x12000, wram), emu.read(0x12001, wram), emu.read(0x12002, wram)
    if slot ~= batSlot or slot ~= sparkSlot then print(string.format('palettes %d %d %d', slot, batSlot, sparkSlot)); emu.stop(71); return end
    local pulse = emu.read(0x12004, wram)
    local pixels = emu.getScreenBuffer()
    local width = emu.getScreenSize().width
    local scale = math.floor(#pixels / width) > 300 and 2 or 1
    local function at(x, y) return pixels[(y * scale) * width + x * scale + 1] & 0xffffff end
    -- A 239-line PAL picture centers the 224 lines of the game.
    local top = (math.floor(#pixels / width / scale) - 224) // 2
    local backdrop = at(8, 160)
    local function check(name, rule, pose, left, spriteTop, flash)
        for y = 0, 15 do
            for x = 0, 15 do
                local c = rule(pose, x, y)
                local expected = backdrop
                local shown = at(left + x, top + spriteTop + y)
                if c == 'pulse' then
                    -- The game may already have written the pulse of the next picture: either one is right.
                    local previous = pulse == 16 and 31 or pulse - 1
                    expected = (widen(pulse << 3) << 16) | (widen(pulse << 3) << 8)
                    if shown == (widen(previous << 3) << 16) | (widen(previous << 3) << 8) then expected = shown end
                elseif c then expected = flash and 0xffffff or rgb(colors[c]) end
                if shown ~= expected then
                    print(string.format('%s pose %d pixel %d,%d: %06x instead of %06x', name, pose, x, y, shown, expected)); emu.stop(72); return false
                end
            end
        end
        return true
    end
    for pose = 0, 1 do
        if not check('slime', slime, pose, 32 + pose * 32, 40) then return end
        if not check('bat', bat, pose, 96 + pose * 32, 40) then return end
        if not check('spark', spark, pose, 160 + pose * 32, 40) then return end
    end
    if not check('hit slime', slime, 0, 32, 80, true) then return end
    emu.stop(0)
end, emu.eventType.endFrame)
