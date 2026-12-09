-- Checks the labels that the compiler writes next to the ROM (SnesGame.mlb):
-- Mesen loads them with the ROM, a breakpoint set by method name stops at Add,
-- and the parameters and static fields read through their labels hold the C# values.
-- TestSdk.ps1 replaces AMOUNT and BONUS with the labels of Add's parameters, which
-- may be shared with other frames.
local function label(name)
  local found = emu.getLabelAddress(name)
  if found == nil then emu.stop(2) end
  return found
end
local function word(found, offset)
  local low = emu.read(found.address + offset, found.memType)
  return low | (emu.read(found.address + offset + 1, found.memType) << 8)
end

local add = label("Game_Add")
local score, calls = label("Game_score"), label("Game_calls")
local amount, bonus = label("AMOUNT"), label("BONUS")
local total = label("TOTAL")
-- reset starts with sei and clc, wherever the cartridge profile places it in the file.
local reset = label("reset")
if emu.read(reset.address, reset.memType) ~= 0x78 or emu.read(reset.address + 1, reset.memType) ~= 0x18 then emu.stop(3) end
if label("SuperNes_OamCopy").address ~= 0x200 then emu.stop(5) end
if emu.getLabelAddress("No_Such_Label") ~= nil then emu.stop(4) end

local hits = 0
emu.addMemoryCallback(function()
  hits = hits + 1
  if word(amount, 0) ~= hits * 16 or word(amount, 2) ~= 0 then emu.stop(10 + hits) return end
  if word(bonus, 0) ~= 5 then emu.stop(20 + hits) return end
  if word(calls, 0) ~= hits - 1 then emu.stop(30 + hits) return end
-- Set on the ROM offset itself, so the bank mirror the CPU runs from does not matter.
end, emu.callbackType.exec, add.address, add.address, emu.cpuType.snes, add.memType)

emu.addMemoryCallback(function(_, value)
  if value ~= 1 then return end
  if hits ~= 3 then emu.stop(40 + hits) return end
  if word(score, 0) ~= 0x1234 + 21 + 37 + 53 or word(calls, 0) ~= 3 then emu.stop(50) return end
  emu.stop(0)
end, emu.callbackType.write, 0x7f0000, 0x7f0000)
