-- Checks Video.QueueVram, QueuePalette and QueueTiles: content, order, budget per frame,
-- and that every DMA of the queue starts and ends during vertical blank.
local function vram(byteAddress) return emu.read(byteAddress, emu.memType.snesVideoRam) end
local function wram(address) return emu.read(address, emu.memType.snesMemory) end
local function source(i) return (i * 7 + (i >> 8)) & 255 end
local function scanline() return emu.getState()["ppu.scanline"] end

-- The queue starts its DMA from $420B with channel 1 (value 2). The CPU stops during the
-- DMA, so the next read of $4212 in WaitForFrame comes after the transfers.
local started, latest = false, 0
emu.addMemoryCallback(function(_, value)
  if value ~= 2 or wram(0x7f0006) ~= 1 then return end
  local line = scanline()
  if line == nil then emu.stop(20) end
  if line < 225 then emu.stop(21) end
  started = true
end, emu.callbackType.write, 0x420b, 0x420b)
emu.addMemoryCallback(function()
  if not started then return end
  started = false
  local line = scanline()
  if line < 225 or line > 261 then emu.stop(22) end
  if line > latest then latest = line end
end, emu.callbackType.read, 0x4212, 0x4212)

local frames = 0
emu.addMemoryCallback(function(_, value)
  if value ~= 1 then return end
  local checks = wram(0x7f0002) | wram(0x7f0003) << 8 | wram(0x7f0004) << 16 | wram(0x7f0005) << 24
  if checks ~= (1 << 26) - 1 then emu.log(string.format("checks %08x", checks)); emu.stop(1); return end
  -- Three 1 KB copies at word $3000 (byte $6000): 3,072 consecutive bytes of the source.
  for i = 0, 3071 do if vram(0x6000 + i) ~= source(i) then emu.stop(2); return end end
  -- Palette entries 16 to 31 from source offset $c00. CGRAM keeps 15 bits per color.
  for i = 0, 31 do
    local mask = (i % 2 == 1) and 0x7f or 0xff
    if emu.read(32 + i, emu.memType.snesCgRam) & mask ~= source(0xc00 + i) & mask then emu.stop(3); return end
  end
  -- The last of two copies to word $5000 wins.
  if vram(0xa000) ~= source(0xc22) or vram(0xa001) ~= source(0xc23) then emu.stop(4); return end
  -- The copy larger than the lowered budget, and the small one after it.
  for i = 0, 1023 do if vram(0xe000 + i) ~= source(i) then emu.stop(5); return end end
  if vram(0xe800) ~= source(0xc24) then emu.stop(6); return end
  -- 2,048 bytes at word $7800 after the budget was restored.
  for i = 0, 2047 do if vram(0xf000 + i) ~= source(i) then emu.stop(7); return end end
  -- PNG tiles 2 to 4 at word $4000 (byte $8000), as LoadBackground placed them at word $2000.
  local nonzero = false
  for i = 0, 95 do
    local a = vram(0x8000 + i)
    if a ~= vram(0x4000 + 64 + i) then emu.stop(10); return end
    if a ~= 0 then nonzero = true end
  end
  if not nonzero then emu.stop(8); return end
  emu.log("latest scanline after the queue: " .. latest)
  emu.stop(0)
end, emu.callbackType.write, 0x7f0000, 0x7f0000)
emu.addEventCallback(function()
  frames = frames + 1
  if frames > 300 then emu.stop(9) end
end, emu.eventType.endFrame)
