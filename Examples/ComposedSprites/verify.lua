-- Example check, every frame from 1 to 300. At the end of each picture, it decodes the two robots from OAM, VRAM and
-- CGRAM, the state the PPU used for that picture, and compares every pixel of each 48 x 32 pose with the PNG: pose,
-- mirror of the whole robot, position, colors, transparent pixels. While it is hit, the second robot is white, 4 frames
-- out of 8, on its own pixels only. The 40 coins show the fourth pose of the coin, and no slot after them is visible.
-- It counts the bytes written to VRAM per frame: none once the game runs.
-- Prints "F <frame> <OAM of the first 12 slots> <VRAM bytes>" per frame, for a comparison with another build, and
-- "T <frame> <robot cycles> <coin cycles>" per frame: master cycles between the marks of Game.cs.
local colors = { red = {31, 0, 0}, green = {0, 31, 0}, blue = {0, 0, 31}, yellow = {31, 31, 0}, white = {31, 31, 31} }
local function robot(p, x, y)
    if y < 2 or y > 29 or x < 2 + (y >> 3) or x > 45 - 3 * p then return nil end
    if (x * 7 + y * 3 + p * 5) % 11 == 0 then return nil end
    if y < 8 and x < 12 then return 'yellow' end
    return ({'red', 'green', 'blue'})[((x >> 2) + (y >> 2) + p) % 3 + 1]
end
-- The scenario of Game.cs.
local function heroLeft(f) return (f // 80) % 2 == 1 end
local function heroX(f) if heroLeft(f) then return 180 - f % 80 * 2 end return 20 + f % 80 * 2 end
local function white(f) return f >= 80 and f < 140 and (f & 4) == 0 end

local wram, oam, vram, cgram = emu.memType.snesWorkRam, emu.memType.snesSpriteRam, emu.memType.snesVideoRam, emu.memType.snesCgRam
local function fail(code, text) print(text); emu.stop(code) end
local function sprite(slot)
    local high = emu.read(512 + (slot >> 2), oam) >> ((slot & 3) * 2)
    local x = emu.read(slot * 4, oam) | ((high & 1) << 8)
    if x >= 256 then x = x - 512 end
    local y, tile, attr = emu.read(slot * 4 + 1, oam), emu.read(slot * 4 + 2, oam), emu.read(slot * 4 + 3, oam)
    return { x = x, y = y, tile = tile | ((attr & 1) << 8), palette = (attr >> 1) & 7, flipX = (attr & 0x40) ~= 0,
        flipY = (attr & 0x80) ~= 0, large = (high & 2) ~= 0, bytes = string.format('%02x%02x%02x%02x%x', emu.read(slot * 4, oam), y, tile, attr, high & 3) }
end
-- Color of pixel px, py of a 16 x 16 sprite as shown, or nil when transparent.
local function pixel(s, px, py)
    if s.flipX then px = 15 - px end
    if s.flipY then py = 15 - py end
    local cx, cy = px >> 3, py >> 3
    local t = (s.tile & 0x100) | ((s.tile + cy * 16) & 0xf0) | ((s.tile + cx) & 0x0f)
    local at = t * 32 + (py & 7) * 2
    local bit = 7 - (px & 7)
    local index = ((emu.read(at, vram) >> bit) & 1) | (((emu.read(at + 1, vram) >> bit) & 1) << 1)
        | (((emu.read(at + 16, vram) >> bit) & 1) << 2) | (((emu.read(at + 17, vram) >> bit) & 1) << 3)
    if index == 0 then return nil end
    local entry = (128 + s.palette * 16 + index) * 2
    local c = emu.read(entry, cgram) | (emu.read(entry + 1, cgram) << 8)
    return { c & 31, (c >> 5) & 31, (c >> 10) & 31 }
end
-- Checks the six sprites from slot: together, they must show pose of the robot at x, y, mirrored or not, every pixel.
local function check(f, name, slot, pose, x, y, mirror, isWhite)
    local shown, bytes = {}, ''
    for i = 0, 5 do
        local s = sprite(slot + i)
        bytes = bytes .. s.bytes
        if not s.large then return fail(70, string.format('frame %d, %s: slot %d is not 16 x 16', f, name, slot + i)) end
        for py = 0, 15 do
            for px = 0, 15 do
                local c = pixel(s, px, py)
                if c then
                    local key = (s.x + px) * 1000 + s.y + py
                    if shown[key] then return fail(71, string.format('frame %d, %s: two sprites on one pixel', f, name)) end
                    shown[key] = c
                end
            end
        end
    end
    local count = 0
    for k in pairs(shown) do count = count + 1 end
    local expected = 0
    for ly = 0, 31 do
        for lx = 0, 47 do
            local c = robot(pose, mirror and 47 - lx or lx, ly)
            local got = shown[(x + lx) * 1000 + y + ly]
            if c then
                expected = expected + 1
                local want = colors[isWhite and 'white' or c]
                if not got or got[1] ~= want[1] or got[2] ~= want[2] or got[3] ~= want[3] then
                    return fail(72, string.format('frame %d, %s pose %d pixel %d,%d: %s', f, name, pose, lx, ly,
                        got and string.format('%d,%d,%d', got[1], got[2], got[3]) or 'transparent'))
                end
            elseif got then
                return fail(73, string.format('frame %d, %s pose %d pixel %d,%d: opaque', f, name, pose, lx, ly))
            end
        end
    end
    if count ~= expected then return fail(74, string.format('frame %d, %s: %d pixels shown for %d', f, name, count, expected)) end
    return bytes
end

local written = 0
local bus = emu.memType.snesMemory
emu.addMemoryCallback(function(address, value)
    for channel = 0, 7 do
        if (value >> channel) & 1 == 1 and emu.read(0x4301 + channel * 16, bus) == 0x18 then
            local count = emu.read(0x4305 + channel * 16, bus) | (emu.read(0x4306 + channel * 16, bus) << 8)
            written = written + (count == 0 and 65536 or count)
        end
    end
end, emu.callbackType.write, 0x420b, 0x420b)
local marks, drawn = {}, 0
emu.addMemoryCallback(function(address, value)
    marks[value] = emu.getState()["masterClock"]
    if value == 3 then
        print(string.format('T %d %d %d', drawn, marks[2] - marks[1], marks[3] - marks[2]))
        drawn = drawn + 1
    end
end, emu.callbackType.write, 0x7f2010)
local coinTile = nil
-- Work RAM holds any value at power on: the frame number counts once the game has written it.
local started = false
emu.addMemoryCallback(function() started = true end, emu.callbackType.write, 0x7f2000)
emu.addEventCallback(function()
    local f = (emu.read(0x12000, wram) | (emu.read(0x12001, wram) << 8)) - 1
    local bytes = written
    written = 0
    if not started then return end
    if f < 1 or f > 1000 then return end
    local hero = check(f, 'robot', 0, f // 8 % 3, heroX(f), 120, heroLeft(f), false)
    if not hero then return end
    local twin = check(f, 'hit robot', 6, f // 16 % 3, 150, 40, false, white(f))
    if not twin then return end
    if not white(f) and sprite(0).palette ~= sprite(6).palette then return fail(75, string.format('frame %d: two sprite palettes', f)) end
    for i = 0, 39 do
        local s = sprite(12 + i)
        coinTile = coinTile or s.tile
        if s.x ~= 8 + i % 10 * 24 or s.y ~= 160 + i // 10 * 12 or s.tile ~= coinTile or not s.large or s.flipX then
            return fail(76, string.format('frame %d: coin %d is %s', f, i, s.bytes))
        end
    end
    for slot = 52, 63 do
        local s = sprite(slot)
        if s.y ~= 224 then return fail(77, string.format('frame %d: slot %d is visible', f, slot)) end
    end
    if bytes ~= 0 then return fail(78, string.format('frame %d: %d VRAM bytes', f, bytes)) end
    print(string.format('F %d %s %s %s %d', f, hero, twin, sprite(12).bytes, bytes))
    if f >= 300 then print('OK'); emu.stop(0); return end
end, emu.eventType.endFrame)
