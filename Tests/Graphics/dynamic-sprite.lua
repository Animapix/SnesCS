-- Checks Graphics.LoadDynamicSprite: after each frame, the VRAM block of the dynamic sprite
-- holds the same tiles as the frame drawn from the resident sheet.
local function wram(address) return emu.read(address, emu.memType.snesMemory) end
local function vram(byteAddress) return emu.read(byteAddress, emu.memType.snesVideoRam) end
local function oam(i) return emu.read(i, emu.memType.snesSpriteRam) end
local function tileOf(slot) return oam(slot * 4 + 2) | ((oam(slot * 4 + 3) & 1) << 8) end
local function paletteOf(slot) return (oam(slot * 4 + 3) >> 1) & 7 end

-- A 16 × 16 sprite at tile t uses tiles t, t + 1, t + 16 and t + 17 (32 bytes each).
local function sameBlock(a, b)
  for row = 0, 1 do
    for i = 0, 63 do
      if vram((a + row * 16) * 32 + i) ~= vram((b + row * 16) * 32 + i) then return false end
    end
  end
  return true
end

local steps = 0
emu.addMemoryCallback(function(_, value)
  steps = steps + 1
  if value ~= steps then emu.stop(10) return end
  if not sameBlock(tileOf(1), tileOf(0)) then emu.stop(20 + value) return end
  if not sameBlock(tileOf(2), tileOf(3)) then emu.stop(40 + value) return end
  if paletteOf(1) ~= paletteOf(2) or paletteOf(1) == paletteOf(0) then emu.stop(11) return end
  if (oam(2 * 4 + 3) & 0x40) == 0 then emu.stop(12) return end -- twin drawn mirrored
end, emu.callbackType.write, 0x7f0001, 0x7f0001)

emu.addMemoryCallback(function(_, value)
  if value ~= 1 then return end
  local checks = wram(0x7f0002)
  if checks ~= 255 then emu.log(string.format("checks %02x", checks)) emu.stop(1) return end
  if steps ~= 6 then emu.stop(2) return end
  emu.stop(0)
end, emu.callbackType.write, 0x7f0000, 0x7f0000)

local frames = 0
emu.addEventCallback(function()
  frames = frames + 1
  if frames > 300 then emu.stop(9) end
end, emu.eventType.endFrame)
