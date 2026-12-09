-- TestSdk.ps1 puts "local expected = {...}" before this script, with the bytes of packed-vram.bin.
-- The file mixes a zero block, runs and literals, a raw random block, a mixed block and a partial block.
local function vram(byteAddress) return emu.read(byteAddress, emu.memType.snesVideoRam) end
local function compare(base, first, count, code)
  for i = 0, count - 1 do
    if vram(base + i) ~= expected[first + i + 1] then emu.stop(code); return false end
  end
  return true
end
-- VRAM is not cleared at power-on: remember what follows the last partial block.
local after = {}
for i = 0, 15 do after[i] = vram(0xC000 + 100 + i) end
local frames = 0
emu.addMemoryCallback(function(_, value)
  if value ~= 1 then return end
  if not compare(0x2000, 0, #expected, 1) then return end   -- whole file at word $1000
  if not compare(0x8000, 512, 512, 2) then return end       -- blocks 2 and 3 at word $4000
  if not compare(0xC000, 1024, 100, 3) then return end      -- block 4 only, clamped count
  for i = 0, 15 do if vram(0xC000 + 100 + i) ~= after[i] then emu.stop(4); return end end
  if emu.read(0x7f0001, emu.memType.snesMemory) ~= 1 then emu.stop(5); return end
  -- The packed PNG must match the tiles of the usual loader, and not be empty.
  local nonzero = false
  for i = 0, 511 do
    local a = vram(0x4000 + i)
    if a ~= vram(0xA000 + i) then emu.stop(6); return end
    if a ~= 0 then nonzero = true end
  end
  if not nonzero then emu.stop(7); return end
  emu.stop(0)
end, emu.callbackType.write, 0x7f0000, 0x7f0000)
emu.addEventCallback(function()
  frames = frames + 1
  if frames > 300 then emu.stop(9) end
end, emu.eventType.endFrame)
