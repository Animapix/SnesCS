-- UniformActiveArea grid mode (Bench/UniformActiveArea/Grid/Game.cs built with GRID): at mark 99, every query must
-- have given the IDs of a test of every rectangle and of an exact area over the same rectangles.
local wram = emu.memType.snesWorkRam
local function read16(offset) return emu.read(offset, wram) | (emu.read(offset + 1, wram) << 8) end
emu.addMemoryCallback(function(address, value)
  if value ~= 99 then return end
  local queries, failures = read16(0x12000), read16(0x12002)
  if failures == 0 and queries >= 3700 then emu.stop(0); return end
  print(string.format("%d of %d queries failed: first at query %d, code %d", failures, queries, read16(0x12004), read16(0x12006)))
  emu.stop(1)
end, emu.callbackType.write, 0x7f2010)
