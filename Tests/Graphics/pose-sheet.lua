-- PoseSheet test, with Tests/Graphics/PoseSheet.cs.txt. At each step the ROM publishes the pose in the
-- shared block; the block must hold the tiles that Graphics.LoadSheet loaded for that pose.
local wram, vram, oam = emu.memType.snesWorkRam, emu.memType.snesVideoRam, emu.memType.snesSpriteRam
local function byte(at) return emu.read(0x10000 + at, wram) end
local function word(at) return byte(at) + byte(at + 1) * 256 end
-- Compares count tiles of 32 bytes, rows of 16 tiles apart.
local function same(a, b, width, height)
    for row = 0, height - 1 do
        for i = 0, width * 32 - 1 do
            if emu.read(((a + row * 16) * 32) + i, vram) ~= emu.read(((b + row * 16) * 32) + i, vram) then return false end
        end
    end
    return true
end
local frames, checked = 0, 0
-- Queued copies after each change: 1 for a whole pose (4 rows merged), more for runs of changed tiles.
local copies = {}
emu.addEventCallback(function()
    frames = frames + 1
    if frames > 1500 then print('timeout at step ' .. checked); emu.stop(2) end
    if byte(1) ~= 0x5a then return end
    local result = byte(0)
    if result ~= 0 and result ~= 0xaa then print('check ' .. result); emu.stop(3) end
    local step = byte(2)
    if step ~= 0 and step ~= checked then
        local block, reference, pose = word(4), word(6), word(8)
        -- Pose p is column p // 3, row p % 3 of 64 × 64 cells; LoadSheet frames are 32 × 32, four per row.
        for sprite = 0, 3 do
            local frame = ((pose % 3) * 2 + sprite // 2) * 4 + (pose // 3) * 2 + sprite % 2
            local expected = reference + (frame // 4) * 64 + (frame % 4) * 4
            if not same(block + sprite * 4, expected, 4, 4) then
                print(string.format('step %d pose %d sprite %d differs', step - 1, pose, sprite)); emu.stop(4)
            end
        end
        if step > 1 then copies[#copies + 1] = word(14) end
        checked = step
        emu.write(0x10003, step, wram)
    end
    if result == 0xaa then
        if not same(word(10), word(12), 16, 2) then print('sparkle tiles differ'); emu.stop(5) end
        -- Mirrored portal from slot 2: sprite 0 on the right, sprite 1 on the left.
        local block, palette = word(4), word(8)
        for sprite = 0, 3 do
            local at = (2 + sprite) * 4
            local x, y = emu.read(at, oam), emu.read(at + 1, oam)
            local tile = emu.read(at + 2, oam) + (emu.read(at + 3, oam) & 1) * 256
            local attributes = emu.read(at + 3, oam)
            local ex, ey = 40 + (1 - sprite % 2) * 32, 50 + (sprite // 2) * 32
            if x ~= ex or y ~= ey or tile ~= block + sprite * 4 or attributes & 0x40 == 0 or attributes & 0x80 ~= 0
                or (attributes >> 1) & 7 ~= palette or (attributes >> 4) & 3 ~= 2 then
                print(string.format('sprite %d: %d,%d tile %d attributes %x', sprite, x, y, tile, attributes)); emu.stop(6)
            end
            local high = emu.read(512 + (2 + sprite) // 4, oam) >> (((2 + sprite) % 4) * 2)
            if high & 2 == 0 then print('sprite ' .. sprite .. ' is not large'); emu.stop(7) end
        end
        -- Sprites 2 and 3 of the portal, written from command -2, on slots 0 and 1.
        for slot = 0, 1 do
            local x, y, tile = emu.read(slot * 4, oam), emu.read(slot * 4 + 1, oam), emu.read(slot * 4 + 2, oam) + (emu.read(slot * 4 + 3, oam) & 1) * 256
            if x ~= 10 + slot * 32 or y ~= 42 or tile ~= block + (2 + slot) * 4 then print('negative index, slot ' .. slot); emu.stop(8) end
        end
        -- Sparkle pose 5 on slot 6: tile 10 of the sheet, flipped vertically, priority 1, small.
        local attributes = emu.read(27, oam)
        local tile = emu.read(26, oam) + (attributes & 1) * 256
        if emu.read(24, oam) ~= 200 or emu.read(25, oam) ~= 20 or tile ~= word(10) + 10 or attributes & 0xc0 ~= 0x80
            or (attributes >> 1) & 7 ~= word(16) or (attributes >> 4) & 3 ~= 1 or emu.read(513, oam) & 0x20 ~= 0 then
            print(string.format('sparkle: %d,%d tile %d attributes %x', emu.read(24, oam), emu.read(25, oam), tile, attributes)); emu.stop(9)
        end
        -- KeepColorIndexes: every opaque pixel of the two poses uses index 9, and color 9 is the PNG color.
        local bus = emu.memType.snesMemory
        local tiles, colors = word(18) + word(20) * 65536, word(22) + word(24) * 65536
        local opaque = 0
        -- Two rows of 16 tiles, the VRAM order of the sheet.
        for t = 0, 31 do
            for row = 0, 7 do
                for x = 0, 7 do
                    local index = 0
                    for plane = 0, 3 do
                        local b = emu.read(tiles + t * 32 + (plane // 2) * 16 + plane % 2 + row * 2, bus)
                        if (b >> (7 - x)) & 1 == 1 then index = index | (1 << plane) end
                    end
                    if index ~= 0 and index ~= 9 then print('indexed sheet: index ' .. index); emu.stop(10) end
                    if index == 9 then opaque = opaque + 1 end
                end
            end
        end
        local color = emu.read(colors + 18, bus) + emu.read(colors + 19, bus) * 256
        if opaque ~= 35 or color ~= 0x15ff then print(string.format('indexed sheet: %d pixels, color %x', opaque, color)); emu.stop(11) end
        print('copies per change: ' .. table.concat(copies, ' '))
        emu.stop(0)
    end
end, emu.eventType.endFrame)
