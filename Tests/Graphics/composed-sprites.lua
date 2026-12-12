-- Checks Tests/Graphics/ComposedSprites.Edges.cs.txt on frames 1 to 200: the robot poses of LoadPoses in fragmented
-- OBJ memory, pixel by pixel in both orientations, the sprites of a pose that crosses an edge hidden when they show no
-- pixel, poses out of the screen and the second pose of a small range refused, the slots of a pose replaced by a single
-- coin hidden, a coin drawn with palette 7 for one draw only, and no VRAM transfer once the game runs.
local wram, oam, vram, cgram = emu.memType.snesWorkRam, emu.memType.snesSpriteRam, emu.memType.snesVideoRam, emu.memType.snesCgRam
local colors = { red = {31, 0, 0}, green = {0, 31, 0}, blue = {0, 0, 31}, yellow = {31, 31, 0} }
local function robot(p, x, y)
    if y < 2 or y > 29 or x < 2 + (y >> 3) or x > 45 - 3 * p then return nil end
    if (x * 7 + y * 3 + p * 5) % 11 == 0 then return nil end
    if y < 8 and x < 12 then return 'yellow' end
    return ({'red', 'green', 'blue'})[((x >> 2) + (y >> 2) + p) % 3 + 1]
end
local function fail(code, text) print(text); emu.stop(code) end
local function sprite(slot)
    local high = emu.read(512 + (slot >> 2), oam) >> ((slot & 3) * 2)
    local x = emu.read(slot * 4, oam) | ((high & 1) << 8)
    local y, tile, attr = emu.read(slot * 4 + 1, oam), emu.read(slot * 4 + 2, oam), emu.read(slot * 4 + 3, oam)
    return { x = x, y = y, tile = tile | ((attr & 1) << 8), palette = (attr >> 1) & 7, flipX = (attr & 0x40) ~= 0,
        flipY = (attr & 0x80) ~= 0, large = (high & 2) ~= 0 }
end
local function hidden(s) return s.y == 224 end
local function pixel(s, px, py)
    if s.flipX then px = 15 - px end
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
-- The six sprites of a pose from slot: each at its place in the pose, mirrored with the whole pose, every pixel as in
-- the PNG; a sprite that shows no pixel hidden.
local function pose(f, name, slot, p, x, y, mirror)
    for i = 0, 5 do
        local column, row = i % 3, i // 3
        local sx, sy = x + (mirror and 32 - column * 16 or column * 16), y + row * 16
        local s = sprite(slot + i)
        if sx <= -16 or sx >= 256 or sy <= -16 or sy >= 224 then
            if not hidden(s) then return fail(80, string.format('frame %d, %s sprite %d at %d,%d: not hidden', f, name, i, sx, sy)) end
        else
            if s.x ~= (sx & 511) or s.y ~= (sy & 255) or not s.large or s.flipX ~= mirror or s.flipY then
                return fail(81, string.format('frame %d, %s sprite %d: OAM %d,%d instead of %d,%d', f, name, i, s.x, s.y, sx, sy))
            end
            for v = 0, 15 do
                for u = 0, 15 do
                    local lx, ly = sx + u - x, sy + v - y
                    local c = robot(p, mirror and 47 - lx or lx, ly)
                    local got = pixel(s, u, v)
                    local want = c and colors[c]
                    if (got == nil) ~= (want == nil) or (got and (got[1] ~= want[1] or got[2] ~= want[2] or got[3] ~= want[3])) then
                        return fail(82, string.format('frame %d, %s pose %d pixel %d,%d', f, name, p, lx, ly))
                    end
                end
            end
        end
    end
    return true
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
-- Work RAM holds any value at power on: the frame number counts once the game has written it.
local started = false
emu.addMemoryCallback(function() started = true end, emu.callbackType.write, 0x7f2000)
emu.addEventCallback(function()
    local f = (emu.read(0x12000, wram) | (emu.read(0x12001, wram) << 8)) - 1
    local bytes = written
    written = 0
    if not started then return end
    if f < 1 or f > 1000 then return end
    if emu.read(0x12002, wram) ~= 7 then return fail(83, string.format('loads: %d instead of 7 (Load refused, LoadPoses and LoadSheet loaded)', emu.read(0x12002, wram))) end
    if bytes ~= 0 then return fail(84, string.format('frame %d: %d VRAM bytes', f, bytes)) end
    local p, flip = f // 4 % 3, f // 32 % 2 == 1
    local next = 0
    if f < 150 then
        if not pose(f, 'robot', 0, p, 100, 96, flip) then return end
        next = 6
    else
        local s = sprite(0)
        if s.x ~= 100 or s.y ~= 96 or not s.large then return fail(85, string.format('frame %d: slot 0 is not the coin', f)) end
        next = 1
    end
    if not pose(f, 'left robot', next, p, -40 + f % 50, 200, flip) then return end
    if not pose(f, 'right robot', next + 6, p, 230 - f % 30, -20, not flip) then return end
    for slot = next + 12, 23 do
        if not hidden(sprite(slot)) then return fail(86, string.format('frame %d: slot %d is visible', f, slot)) end
    end
    if emu.read(0x12004, wram) ~= 5 then return fail(87, string.format('frame %d: small range results %d instead of 5', f, emu.read(0x12004, wram))) end
    if not pose(f, 'small range robot', 40, p, 100, 20, false) then return end
    local coin = sprite(46)
    if coin.x ~= 200 or coin.y ~= 20 or not coin.large or coin.palette ~= 7 then return fail(88, string.format('frame %d: slot 46 is not the coin with palette 7', f)) end
    if f >= 150 and (coin.tile ~= sprite(0).tile + 2 or sprite(0).palette == 7) then return fail(90, string.format('frame %d: coin frames or palettes', f)) end
    if not hidden(sprite(47)) then return fail(89, string.format('frame %d: slot 47 is visible', f)) end
    if f >= 200 then print('OK'); emu.stop(0); return end
end, emu.eventType.endFrame)
