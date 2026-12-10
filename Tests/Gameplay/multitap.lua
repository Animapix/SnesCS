-- Players 2 to 5 through a multitap in port 2. Mesen's Lua cannot press buttons on the sockets of its
-- multitap, so this script plays the multitap on the bus, following the documented wiring: with WRIO
-- bit 7 high, sockets A and B answer on the two data lines of port 2 (JOY2 and JOY4 for the automatic
-- reading); with bit 7 low, sockets C and D answer on $4017 bits 0 and 1, first bit = B. While the latch
-- is held, data line 2 stays high, which tells a multitap from a controller. With "multitap" false the
-- script leaves port 2 to Mesen's plain controller. Mesen runs with --Snes.Port2.Type=Multitap or
-- SnesController, so Detect also sees the emulator's own device.
local multitap = MULTITAP
local first = {
  {a = true}, {b = true, up = true}, {x = true, start = true},
  {l = true, right = true, y = true}, {r = true, select = true, down = true}
}
local second = {
  {select = true}, {left = true}, {a = true, b = true}, {x = true}, {start = true, l = true}
}
local bits = {b = 0x8000, y = 0x4000, select = 0x2000, start = 0x1000, up = 0x800, down = 0x400,
  left = 0x200, right = 0x100, a = 0x80, x = 0x40, l = 0x20, r = 0x10}
local function mask(t) local m = 0 for k in pairs(t) do m = m + bits[k] end return m end
local frames = 0
local function current() return frames < 40 and first or second end

emu.addEventCallback(function()
  local set = current()
  emu.setInput(set[1], 0, 0)
  if not multitap then emu.setInput(set[2], 0, 1) end
end, emu.eventType.inputPolled)

if multitap then
  local select, latch, shift = 0x80, 0, 0
  emu.addMemoryCallback(function(_, v) select = v & 0x80 end, emu.callbackType.write, 0x4201, 0x4201)
  emu.addMemoryCallback(function(_, v)
    if latch == 1 and (v & 1) == 0 then shift = 0 end
    latch = v & 1
  end, emu.callbackType.write, 0x4016, 0x4016)
  emu.addMemoryCallback(function()
    if latch == 1 then return 2 end
    if select ~= 0 then return 0 end
    local set = current()
    local bit = 15 - shift
    shift = shift + 1
    if bit < 0 then return 3 end
    return ((mask(set[4]) >> bit) & 1) | (((mask(set[5]) >> bit) & 1) << 1)
  end, emu.callbackType.read, 0x4017, 0x4017)
  local function joy(player, high)
    return function()
      local m = mask(current()[player])
      return high and (m >> 8) or (m & 0xff)
    end
  end
  emu.addMemoryCallback(joy(2, false), emu.callbackType.read, 0x421a, 0x421a)
  emu.addMemoryCallback(joy(2, true), emu.callbackType.read, 0x421b, 0x421b)
  emu.addMemoryCallback(joy(3, false), emu.callbackType.read, 0x421e, 0x421e)
  emu.addMemoryCallback(joy(3, true), emu.callbackType.read, 0x421f, 0x421f)
end

local function check(set, label)
  for p = 1, 5 do
    local got = emu.read(0x7f1000 + (p - 1) * 2, emu.memType.snesMemory) + emu.read(0x7f1001 + (p - 1) * 2, emu.memType.snesMemory) * 256
    local want = (multitap or p <= 2) and mask(set[p]) or 0
    if got ~= want then print(string.format("%s player %d: %04x, expected %04x", label, p, got, want)) emu.stop(10 + p) return false end
  end
  return true
end

emu.addEventCallback(function()
  frames = frames + 1
  if frames == 30 then
    local detected = emu.read(0x7f0011, emu.memType.snesMemory)
    if detected ~= (multitap and 1 or 0) then print("detect " .. detected) emu.stop(2) return end
    if not check(first, "first") then return end
  elseif frames == 70 then
    if not check(second, "second") then return end
    print((multitap and "multitap" or "controller") .. ": players read on the right Controller")
    emu.stop(0)
  end
end, emu.eventType.endFrame)
