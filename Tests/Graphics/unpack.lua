-- TestSdk.ps1 puts "local expected = {...}" before this script, with the bytes of unpack.bin.
-- Compares the array expanded by the game with the file, and the expanded PNG tiles with VRAM.
local function wram(a) return emu.read(a, emu.memType.snesMemory) end
local frames = 0
emu.addEventCallback(function()
  frames = frames + 1
  if frames > 900 then print("timeout") emu.stop(9) end
  if wram(0x7f0002) ~= 1 then return end
  if wram(0x7f0003) ~= 0 then print(wram(0x7f0003) .. " failed checks in the game") emu.stop(1) return end
  local size = wram(0x7f0004) + wram(0x7f0005) * 256
  if size ~= #expected then print("size " .. size .. ", expected " .. #expected) emu.stop(2) return end
  for i = 0, size - 1 do
    if wram(0x7f1000 + i) ~= expected[i + 1] then
      print(string.format("byte %d: %d, expected %d", i, wram(0x7f1000 + i), expected[i + 1])) emu.stop(3) return end
  end
  local tiles = wram(0x7f0006) + wram(0x7f0007) * 256
  local nonzero = false
  for i = 0, tiles - 1 do
    local v = emu.read(0x4000 + i, emu.memType.snesVideoRam)
    if wram(0x7f9000 + i) ~= v then print("tile byte " .. i) emu.stop(4) return end
    if v ~= 0 then nonzero = true end
  end
  if not nonzero then emu.stop(5) return end
  print(string.format("%d bytes and %d tile bytes identical", size, tiles))
  emu.stop(0)
end, emu.eventType.endFrame)
