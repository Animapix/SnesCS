-- Example check, every picture of the scenario of Game.cs: the BG1 scroll is the camera of that frame, every cell under
-- the camera in VRAM holds the entry of that cell of the level, the brightness is the one of the fade, no VRAM DMA runs
-- while the display is on outside vertical blank, and the game never misses a frame.
-- Level: border cells use tile 0, a marker every 8 cells tile 1 + (c / 8 + r / 8) % 4, the other cells are empty.
local W, H = 128, 64
local function kind(c, r)
    if c == 0 or r == 0 or c == W - 1 or r == H - 1 then return 'border' end
    if c % 8 == 4 and r % 8 == 4 then return 'mark' .. ((c >> 3) + (r >> 3)) % 4 end
    return 'empty'
end
-- Camera and brightness of frame f, as Game.cs runs them.
local function scene(f)
    if f <= 60 then return 2 * f, 0, 15 end
    if f <= 100 then return 700, 33 + f - 61, 15 end
    if f <= 140 then return 300, 41 + f - 101, 15 end
    if f <= 150 then return 300, 80, 15 - (f - 141) end
    if f == 151 then return 300, 248, 6 end
    if f <= 190 then return 300, 248 + f - 151, math.min(15, 6 + f - 152) end
    return f - 191, 0, 15
end
local wram, vram, bus = emu.memType.snesWorkRam, emu.memType.snesVideoRam, emu.memType.snesMemory
local function stop(code, text) print(text); emu.stop(code) end
local display, outside = 0x80, 0
emu.addMemoryCallback(function(address, value) display = value end, emu.callbackType.write, 0x2100, 0x2100)
emu.addMemoryCallback(function(address, value)
    for channel = 0, 7 do
        if (value >> channel) & 1 == 1 and emu.read(0x4301 + channel * 16, bus) == 0x18
            and emu.getState()['ppu.scanline'] < 225 and (display & 0x80) == 0 then outside = outside + 1 end
    end
end, emu.callbackType.write, 0x420b, 0x420b)
local entries, previous, blank = {}, 0, 0
emu.addEventCallback(function()
    local f = emu.read(0x12000, wram)
    if previous == 0 and f ~= 1 then return end
    if f == previous then return stop(80, 'frame ' .. f .. ' missed') end
    previous = f
    if outside > 0 then return stop(81, 'VRAM DMA outside vertical blank at frame ' .. f) end
    local x, y, bright = scene(f)
    local s = emu.getState()
    if s['ppu.layers[0].hscroll'] ~= (x & 511) or s['ppu.layers[0].vscroll'] ~= ((y - 1) & 1023) then
        return stop(82, string.format('frame %d: scroll %d,%d for camera %d,%d', f, s['ppu.layers[0].hscroll'], s['ppu.layers[0].vscroll'], x, y))
    end
    if s['ppu.forcedBlank'] then blank = blank + 1
    elseif s['ppu.screenBrightness'] ~= bright then return stop(83, string.format('frame %d: brightness %d instead of %d', f, s['ppu.screenBrightness'], bright)) end
    for r = y >> 3, (y + 223) >> 3 do
        for c = x >> 3, (x + 255) >> 3 do
            local word = 0x4000 + ((c & 32) ~= 0 and 0x400 or 0) + (r & 31) * 32 + (c & 31)
            local entry = emu.read(word * 2, vram) | (emu.read(word * 2 + 1, vram) << 8)
            local k = kind(c, r)
            if f == 1 and entries[k] == nil then entries[k] = entry end
            if entries[k] ~= entry then return stop(84, string.format('frame %d camera %d,%d: cell %d,%d holds %04x instead of %04x', f, x, y, c, r, entry, entries[k] or -1)) end
        end
    end
    if f == 220 then print(string.format('OK, %d pictures in forced blank', blank)); emu.stop(0) end
end, emu.eventType.endFrame)
