-- Traces the PPU register accesses of BusAccess.cs.txt between its markers and checks every address, value and
-- their order: no access merged, reordered, repeated or added.
local tracing = false
local log = {}
emu.addMemoryCallback(function(_, value) tracing = value == 1 end, emu.callbackType.write, 0x7f0003, 0x7f0003)
emu.addMemoryCallback(function(address, value)
  if tracing then log[#log + 1] = string.format("w%04x=%02x", address & 0xffff, value) end
end, emu.callbackType.write, 0x2100, 0x21ff)
emu.addMemoryCallback(function(address)
  if tracing then log[#log + 1] = string.format("r%04x", address & 0xffff) end
end, emu.callbackType.read, 0x2100, 0x21ff)

local expected = {
  "w2115=80", "w2116=34", "w2117=12", "w2118=ef", "w2119=be", "w2118=fe", "w2119=ca",
  "w210d=23", "w210d=01", "w210e=fe", "w210f=45", "w2116=34", "w2117=12",
  "r2139", "r213a", "r2139", "r213a", "r2139", "r213a", "r213f"
}

local function fail(message, code) print(message) emu.stop(code) end
local frames = 0
emu.addEventCallback(function()
  frames = frames + 1
  if frames < 10 then return end
  local m = emu.memType.snesMemory
  if emu.read(0x7f0000, m) ~= 0xaa then return fail("game did not finish", 1) end
  local got = table.concat(log, " ")
  if got ~= table.concat(expected, " ") then return fail("trace: " .. got, 2) end
  local v = emu.memType.snesVideoRam
  local vram = emu.read(0x2468, v) | emu.read(0x2469, v) << 8 | emu.read(0x246a, v) << 16 | emu.read(0x246b, v) << 24
  if vram ~= 0xcafebeef then return fail(string.format("VRAM %08x", vram), 3) end
  local function at(i) return emu.read(0x7f0020 + i, m) end
  if (at(0) | at(1) << 8) ~= 0xbeef or (at(2) | at(3) << 8) ~= 0xbeef or (at(8) | at(9) << 8) ~= 0xcafe then
    return fail(string.format("VRAM reads %02x%02x %02x%02x %02x%02x", at(1), at(0), at(3), at(2), at(9), at(8)), 4)
  end
  if at(4) ~= 0xfe or at(5) ~= 0xff or at(6) ~= 0x00 then return fail(string.format("WRAM %02x %02x %02x", at(4), at(5), at(6)), 5) end
  if at(7) ~= 1 then return fail("STAT78 changed between two reads " .. at(7), 6) end
  print("bus accesses traced in order")
  emu.stop(0)
end, emu.eventType.endFrame)
