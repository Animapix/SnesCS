-- Camera streaming check (Tests/LDtk/CameraJumps.cs.txt). At the end of each picture: the BG1 scroll is the camera the game wrote, and
-- every map entry of the 33 x 29 cells under the camera in VRAM is the one a direct load gives for that cell of the
-- level, tile (5c + 7r) % 61 (learned from the first picture, loaded by Draw). It also logs INIDISP writes and VRAM DMA
-- with their scanline: no DMA while the display is on outside vertical blank, the brightness the game chose on every
-- visible picture, a blank picture while the game keeps forced blank.
-- Prints "P <frame> <x> <y> <blank 0/1> <VRAM bytes> <scanline of the last VRAM DMA>" per picture, then
-- "S <pictures> <blank pictures> <skipped frames> <DMA outside vblank>" and stops with 0, or with an error code.
local wram, vram, bus = emu.memType.snesWorkRam, emu.memType.snesVideoRam, emu.memType.snesMemory
local function read16(a) return emu.read(a, wram) | (emu.read(a + 1, wram) << 8) end
local function stop(code, text) print(text); emu.stop(code) end
local display, writes, bytes, outside, lastLine = 0x80, {}, 0, 0, -1
emu.addMemoryCallback(function(address, value)
    table.insert(writes, { emu.getState()['ppu.scanline'], value })
    display = value
end, emu.callbackType.write, 0x2100, 0x2100)
emu.addMemoryCallback(function(address, value)
    local line = emu.getState()['ppu.scanline']
    for channel = 0, 7 do
        if (value >> channel) & 1 == 1 and emu.read(0x4301 + channel * 16, bus) == 0x18 then
            local count = emu.read(0x4305 + channel * 16, bus) | (emu.read(0x4306 + channel * 16, bus) << 8)
            bytes = bytes + (count == 0 and 65536 or count)
            lastLine = line
            if line < 225 and (display & 0x80) == 0 then outside = outside + 1 end
        end
    end
end, emu.callbackType.write, 0x420b, 0x420b)

local mapping, previous, pictures, blanks, skipped, startState = nil, nil, 0, 0, 0, 0x80
local expectedBrightness, callerBlank = 15, false
emu.addEventCallback(function()
    -- Forced blank on this picture: at its first line or set during its visible lines.
    local state, blank = startState, false
    for _, w in ipairs(writes) do
        if w[1] >= 225 then state = w[2] else blank = blank or (w[2] & 0x80) ~= 0 end
    end
    blank = blank or (state & 0x80) ~= 0
    for _, w in ipairs(writes) do if w[1] < 225 then state = w[2] end end
    startState = display
    writes = {}
    local sent, line = bytes, lastLine
    bytes, lastLine = 0, -1
    if emu.read(0x12008, wram) == 0xaa then
        print(string.format('S %d %d %d %d', pictures, blanks, skipped, outside))
        return stop(outside == 0 and 0 or 90, outside == 0 and 'OK' or 'VRAM DMA outside vertical blank')
    end
    local frame = read16(0x12000)
    if frame == 0 then return end
    if previous and frame ~= previous + 1 then skipped = skipped + (frame == previous and 1 or frame - previous - 1) end
    pictures = pictures + 1
    if blank then blanks = blanks + 1 end
    -- The game did not finish a frame during this picture: it shows the previous frame again.
    if previous == frame then print(string.format('P %d repeated %d', frame, blank and 1 or 0)); return end
    previous = frame
    local x, y, op = read16(0x12002), read16(0x12004), emu.read(0x12006, wram)
    if op == 1 then callerBlank = true elseif op == 2 then callerBlank = false; expectedBrightness = 15 elseif op == 3 then expectedBrightness = 8 end
    local s = emu.getState()
    if s['ppu.layers[0].hscroll'] ~= (x & 511) or s['ppu.layers[0].vscroll'] ~= ((y - 1) & 1023) then
        return stop(91, string.format('frame %d: scroll %d,%d for camera %d,%d', frame, s['ppu.layers[0].hscroll'], s['ppu.layers[0].vscroll'], x, y))
    end
    if callerBlank and not s['ppu.forcedBlank'] then return stop(92, string.format('frame %d: the game forced blank, the display is on', frame)) end
    if not blank and s['ppu.screenBrightness'] ~= expectedBrightness then
        return stop(93, string.format('frame %d: brightness %d instead of %d', frame, s['ppu.screenBrightness'], expectedBrightness))
    end
    if not mapping then mapping = {} end
    for r = y >> 3, (y + 223) >> 3 do
        for c = x >> 3, (x + 255) >> 3 do
            local word = 0x4000 + ((c & 32) ~= 0 and 0x400 or 0) + (r & 31) * 32 + (c & 31)
            local entry = emu.read(word * 2, vram) | (emu.read(word * 2 + 1, vram) << 8)
            local t = (5 * c + 7 * r) % 61
            if mapping[t] == nil and frame == 1 then mapping[t] = entry end
            if mapping[t] ~= entry then
                return stop(94, string.format('frame %d camera %d,%d: cell %d,%d (VRAM row %d) holds %04x instead of %04x', frame, x, y, c, r, r & 31, entry, mapping[t] or -1))
            end
        end
    end
    print(string.format('P %d %d %d %d %d %d', frame, x, y, blank and 1 or 0, sent, line))
end, emu.eventType.endFrame)
