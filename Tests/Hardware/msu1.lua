-- Checks Msu1.cs.txt with the MSU-1 files next to the ROM ("present" true) or without them (false).
local present = PRESENT
local function data(i) return (i * 13 + 1) & 255 end
local frames = 0
emu.addEventCallback(function()
  frames = frames + 1
  local m = emu.memType.snesMemory
  if emu.read(0x7f0000, m) ~= 0xaa then
    if frames > 600 then print("timeout") emu.stop(1) end
    return
  end
  local function r(i) return emu.read(0x7f0010 + i, m) end
  local yes, no = 1, 2
  local want = present
    and {[1] = yes, [2] = no, [3] = no, [4] = yes, [5] = yes, [6] = no, [7] = yes, [8] = yes, [9] = no, [10] = yes, [11] = no, [12] = yes}
    or {[1] = no, [2] = no, [3] = no, [4] = no, [5] = no, [6] = no, [7] = no, [8] = no, [9] = no, [10] = no, [11] = no, [12] = no}
  for i = 1, 12 do
    if r(i) ~= want[i] then print(string.format("result %d: %d, expected %d", i, r(i), want[i])) emu.stop(10 + i) return end
  end
  for i = 0, 3 do
    local expected = present and data(2 + i) or 0xff   -- ReadByte returns -1 without an MSU-1
    if r(0x10 + i) ~= expected then print(string.format("ReadByte %d: %02x, expected %02x", i, r(0x10 + i), expected)) emu.stop(30) return end
  end
  for i = 0, 9 do
    local expected = (i == 0 or i == 9) and 0x77 or (present and data(5 + i) or 0)
    if r(0x18 + i) ~= expected then print(string.format("Read %d: %02x, expected %02x", i, r(0x18 + i), expected)) emu.stop(31) return end
  end
  if present then
    for i = 0, 15 do
      local v = emu.read(0x2000 + i, emu.memType.snesVideoRam)
      if v ~= data(16 + i) then print(string.format("VRAM %d: %02x, expected %02x", i, v, data(16 + i))) emu.stop(32) return end
    end
  end
  print(present and "MSU-1: tracks, loop, stop and data stream" or "no MSU-1: every call refused, standard driver kept")
  emu.stop(0)
end, emu.eventType.endFrame)
