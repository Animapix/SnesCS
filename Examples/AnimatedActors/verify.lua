-- Example check, every frame from 1 to 260. At the end of each picture, it decodes the two actors from OAM, VRAM and
-- CGRAM, the state the PPU used for that picture, and compares every pixel of the 32 x 32 sprite with the pose of the
-- PNG the scenario of Game.cs gives for that frame: position, mirror, colors, transparent outline. While it is hit, the
-- enemy is white, 4 frames out of 8, on its own pixels only; the hero never is.
-- It also counts the bytes written to VRAM per frame: none while both poses stay the same.
-- Prints "F <frame> <OAM of both actors> <VRAM bytes>" per frame, for a comparison with another build.
local colors = { skin = {248, 200, 152}, dark = {40, 40, 40}, blue = {0, 0, 248}, red = {248, 0, 0}, white = {248, 248, 248} }
local function actor(p, x, y)
    local h = (p == 1 and 1) or (p == 7 and 4) or 0
    if x == 17 and y == 7 + h then return 'dark' end
    if x >= 12 and x <= 19 and y >= 4 + h and y <= 11 + h then return 'skin' end
    if p == 6 and (x == 8 or x == 9 or x == 22 or x == 23) and y >= 4 and y <= 12 then return 'red' end
    if p ~= 6 and (x == 9 or x == 10 or x == 21 or x == 22) and y >= 14 and y <= 19 then return 'red' end
    if x >= 11 and x <= 20 and y >= 12 + h and y <= 21 + (p == 7 and 2 or 0) then return 'blue' end
    local dx = 0
    if p >= 2 and p <= 5 then dx = ({0, 2, 0, -2})[p - 1] end
    local top, bottom = (p == 7 and 24 or 22), (p == 7 and 27 or 29)
    if y >= top and y <= bottom and ((x >= 12 + dx and x <= 14 + dx) or (x >= 17 - dx and x <= 19 - dx)) then return 'dark' end
    return nil
end
-- The scenario of Game.cs.
local function heroPose(f)
    if f < 40 then return (f >> 4) & 1 end
    if f < 160 then return 2 + (f // 6) % 4 end
    if f < 190 then return 6 end
    if f < 200 then return 7 end
    return (f >> 4) & 1
end
local function heroX(f) if f < 40 then return 40 elseif f < 100 then return f elseif f < 160 then return 200 - f end return 40 end
local function heroY(f) if f < 160 or f >= 190 then return 120 end local t = f - 160; return 120 - (t * (30 - t)) // 6 end
local function enemyPose(f) return 2 + (f >> 3) % 4 end
local function enemyWhite(f) return f >= 80 and f < 140 and (f & 4) == 0 end

local wram, oam, vram, cgram = emu.memType.snesWorkRam, emu.memType.snesSpriteRam, emu.memType.snesVideoRam, emu.memType.snesCgRam
local function fail(code, text) print(text); emu.stop(code) end
-- Pixels of a large OBJ (32 x 32 with Size16x16And32x32), from OAM: x, y, flip, palette and the 4bpp tiles in VRAM.
local function sprite(slot)
    local x = emu.read(slot * 4, oam) | (((emu.read(512 + (slot >> 2), oam) >> ((slot & 3) * 2)) & 1) << 8)
    if x >= 256 then x = x - 512 end
    local y, tile, attr = emu.read(slot * 4 + 1, oam), emu.read(slot * 4 + 2, oam), emu.read(slot * 4 + 3, oam)
    local large = ((emu.read(512 + (slot >> 2), oam) >> ((slot & 3) * 2 + 1)) & 1) == 1
    return { x = x, y = y, tile = tile | ((attr & 1) << 8), palette = (attr >> 1) & 7, flipX = (attr & 0x40) ~= 0, large = large,
        bytes = string.format('%02x%02x%02x%02x', emu.read(slot * 4, oam), y, tile, attr) }
end
local function pixel(s, px, py)
    if s.flipX then px = 31 - px end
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
local function check(f, name, slot, pose, x, y, mirror, white)
    local s = sprite(slot)
    if not s.large or s.x ~= x or s.y ~= y or s.flipX ~= mirror then
        fail(70, string.format('frame %d, %s: OAM x %d y %d flip %s large %s instead of %d %d %s', f, name, s.x, s.y, tostring(s.flipX), tostring(s.large), x, y, tostring(mirror)))
        return nil
    end
    for py = 0, 31 do
        for px = 0, 31 do
            local c = actor(pose, mirror and 31 - px or px, py)
            local shown = pixel(s, px, py)
            local expected = c and colors[white and 'white' or c] or nil
            local same = (shown == nil) == (expected == nil)
            if same and shown then same = shown[1] == expected[1] >> 3 and shown[2] == expected[2] >> 3 and shown[3] == expected[3] >> 3 end
            if not same then
                fail(71, string.format('frame %d, %s pose %d pixel %d,%d: %s', f, name, pose, px, py, shown and string.format('%d,%d,%d', shown[1], shown[2], shown[3]) or 'transparent'))
                return nil
            end
        end
    end
    return s
end

-- VRAM bytes sent by DMA during each frame: channels started by a write to $420B whose destination is $2118.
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
local previous = { -1, -1 }
-- Work RAM holds any value at power on: the frame number counts once the game has written it.
local started = false
emu.addMemoryCallback(function() started = true end, emu.callbackType.write, 0x7f2000)
emu.addEventCallback(function()
    -- At the end of a picture, the game has drawn the frame it numbered last, and the PPU state is the one of the frame
    -- before: its OAM and the tiles queued with it.
    local f = (emu.read(0x12000, wram) | (emu.read(0x12001, wram) << 8)) - 1
    local bytes = written
    written = 0
    if not started then return end
    if f < 1 or f > 1000 then return end
    local hero = check(f, 'hero', 0, heroPose(f), heroX(f), heroY(f), f >= 100 and f < 230, false)
    if not hero then return end
    local enemy = check(f, 'enemy', 1, enemyPose(f), 180, 120, false, enemyWhite(f))
    if not enemy then return end
    if not enemyWhite(f) and hero.palette ~= enemy.palette then return fail(73, string.format('frame %d: two sprite palettes', f)) end
    -- Bytes sent at the start of this picture: for the poses of frame f, against those of frame f - 1.
    local changed = heroPose(f) ~= previous[1] or enemyPose(f) ~= previous[2]
    if previous[1] >= 0 and not changed and bytes ~= 0 then return fail(74, string.format('frame %d: %d VRAM bytes with the same poses', f, bytes)) end
    previous = { heroPose(f), enemyPose(f) }
    print(string.format('F %d %s %s %d', f, hero.bytes, enemy.bytes, bytes))
    if f >= 260 then print('OK'); emu.stop(0) end
end, emu.eventType.endFrame)
