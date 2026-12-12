-- Graphics.LoadPoseBlock test (PoseBlock.Queue.cs.txt). At the end of each picture, the PPU state is the one of the frame
-- the game numbered before: the expectations it wrote then. Slot 0 and slot 1 are decoded pixel by pixel.
local colors = { skin = {248, 200, 152}, dark = {40, 40, 40}, blue = {0, 0, 248}, red = {248, 0, 0} }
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
local wram, oam, vram, cgram, bus = emu.memType.snesWorkRam, emu.memType.snesSpriteRam, emu.memType.snesVideoRam, emu.memType.snesCgRam, emu.memType.snesMemory
local function stop(code, text) print(text); emu.stop(code) end
local function check(slot, pose, palette, flipped)
    local tile, attr = emu.read(slot * 4 + 2, oam), emu.read(slot * 4 + 3, oam)
    local flip = (attr & 0x40) ~= 0
    if flipped ~= nil and flip ~= flipped then return string.format("slot %d mirror %s", slot, tostring(flip)) end
    if palette and (attr >> 1) & 7 ~= palette then return string.format('slot %d palette %d instead of %d', slot, (attr >> 1) & 7, palette) end
    for py = 0, 31 do
        for px = 0, 31 do
            local sx = flip and 31 - px or px
            local t = (tile + (py >> 3) * 16 + (sx >> 3)) & 0xff
            local at, bit = t * 32 + (py & 7) * 2, 7 - (sx & 7)
            local index = ((emu.read(at, vram) >> bit) & 1) | (((emu.read(at + 1, vram) >> bit) & 1) << 1)
                | (((emu.read(at + 16, vram) >> bit) & 1) << 2) | (((emu.read(at + 17, vram) >> bit) & 1) << 3)
            local c = actor(pose, sx, py)
            if (index == 0) ~= (c == nil) then return string.format('slot %d pose %d pixel %d,%d', slot, pose, px, py) end
            if c and (attr >> 1) & 7 ~= 7 then
                local entry = (128 + ((attr >> 1) & 7) * 16 + index) * 2
                local v = emu.read(entry, cgram) | (emu.read(entry + 1, cgram) << 8)
                local e = colors[c]
                if v & 31 ~= e[1] >> 3 or (v >> 5) & 31 ~= e[2] >> 3 or (v >> 10) & 31 ~= e[3] >> 3 then return string.format('slot %d pose %d pixel %d,%d color', slot, pose, px, py) end
            end
        end
    end
    return nil
end
local written = 0
emu.addMemoryCallback(function(address, value)
    for channel = 0, 7 do
        if (value >> channel) & 1 == 1 and emu.read(0x4301 + channel * 16, bus) == 0x18 then
            local count = emu.read(0x4305 + channel * 16, bus) | (emu.read(0x4306 + channel * 16, bus) << 8)
            written = written + (count == 0 and 65536 or count)
        end
    end
end, emu.callbackType.write, 0x420b, 0x420b)
local expected, frames = nil, 0
emu.addEventCallback(function()
    local result = emu.read(0x10000, wram)
    if result ~= 0 and result ~= 0xaa then return stop(result, 'failed check ' .. result) end
    local bytes = written
    written = 0
    if expected and expected[4] ~= 254 then
        local problem = check(0, expected[1], nil) or check(1, expected[2], expected[3])
        if not problem and expected[5] ~= 255 then problem = check(2, expected[5], expected[6]) end
        if not problem and expected[4] ~= 255 and bytes ~= expected[4] then problem = string.format('%d VRAM bytes instead of %d', bytes, expected[4]) end
        if problem then return stop(80, 'frame ' .. frames .. ': ' .. problem) end
        frames = frames + 1
    end
    if result == 0xaa then
        if frames < 16 then return stop(81, frames .. ' frames checked') end
        return stop(0, 'OK ' .. frames)
    end
    expected = { emu.read(0x10010, wram), emu.read(0x10011, wram), emu.read(0x10012, wram), emu.read(0x10013, wram), emu.read(0x10014, wram), emu.read(0x10015, wram) }
    if expected[1] == 0 and expected[2] == 0 and expected[4] == 0 and frames == 0 then expected = nil end
end, emu.eventType.endFrame)
