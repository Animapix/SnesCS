-- Example check: every pixel of the four sprites shows the exact color of its PNG, transparent pixels show the
-- backdrop, and the four sprites use one sprite palette. The pixel rules are those that drew the PNGs.
local colors = { blue = {0, 0, 248}, skin = {248, 200, 152}, dark = {40, 40, 40}, white = {248, 248, 248},
    yellow = {248, 248, 0}, red = {248, 0, 0} }
local function hero(p, x, y)
    if y >= 9 and y <= 10 and (x == 13 + p or x == 18 + p) then return 'dark' end
    if y >= 6 and y <= 13 and x >= 10 and x <= 21 then return 'skin' end
    if y == 20 and x >= 8 and x <= 23 then return 'dark' end
    if y >= 26 and y <= 29 then
        local legs = (p == 0 and ((x >= 9 and x <= 14) or (x >= 17 and x <= 22))) or (p == 1 and x >= 11 and x <= 20)
        return legs and 'white' or nil
    end
    if y >= 14 and y <= 25 and x >= 8 and x <= 23 then return 'blue' end
    return nil
end
local function spark(p, x, y)
    local d = math.abs(x - 8) + math.abs(y - 8)
    if d == 0 then return 'white' end
    if d <= 2 then return 'yellow' end
    if d <= 4 + 2 * p then return 'red' end
    return nil
end
-- An 8-bit PNG component as the SNES shows it: 5 bits, widened again by the emulator.
local function widen(c) local v = c >> 3; return (v << 3) | (v >> 2) end
local function rgb(c) return (widen(c[1]) << 16) | (widen(c[2]) << 8) | widen(c[3]) end
local frame = 0
emu.addEventCallback(function()
    frame = frame + 1
    if frame ~= 60 then return end
    -- OAM byte 3 of each slot holds the sprite palette in bits 1 to 3.
    local palettes = {}
    for slot = 0, 3 do palettes[slot] = (emu.read(slot * 4 + 3, emu.memType.snesSpriteRam) >> 1) & 7 end
    if palettes[1] ~= palettes[0] or palettes[2] ~= palettes[0] or palettes[3] ~= palettes[0] then
        print(string.format('palettes %d %d %d %d', palettes[0], palettes[1], palettes[2], palettes[3])); emu.stop(71); return
    end
    local pixels = emu.getScreenBuffer()
    local width = emu.getScreenSize().width
    local scale = math.floor(#pixels / width) > 300 and 2 or 1
    local function at(x, y) return pixels[(y * scale) * width + x * scale + 1] & 0xffffff end
    -- A 239-line PAL picture centers the 224 lines of the game.
    local top = (math.floor(#pixels / width / scale) - 224) // 2
    local backdrop = rgb({32, 48, 96})
    local function check(name, rule, pose, size, left, spriteTop)
        for y = 0, size - 1 do
            for x = 0, size - 1 do
                local c = rule(pose, x, y)
                local expected = c and rgb(colors[c]) or backdrop
                local shown = at(left + x, top + spriteTop + y)
                if shown ~= expected then
                    print(string.format('%s frame %d pixel %d,%d: %06x instead of %06x', name, pose, x, y, shown, expected)); emu.stop(72); return false
                end
            end
        end
        return true
    end
    if not check('hero', hero, 0, 32, 32, 40) or not check('hero', hero, 1, 32, 80, 40)
        or not check('spark', spark, 0, 16, 136, 48) or not check('spark', spark, 1, 16, 168, 48) then return end
    print(string.format('sprite palette %d', palettes[0]))
    emu.stop(0)
end, emu.eventType.endFrame)
