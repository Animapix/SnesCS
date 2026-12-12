-- Work RAM holds any value at power on: success counts once the game writes $AA to $7F:0000.
local marked = false
emu.addMemoryCallback(function(address, value) if value == 0xaa then marked = true end end, emu.callbackType.write, 0x7f0000)
-- SpriteBatch stress: times Game.Stress of Tests/Graphics/SpriteBatch.cs.txt, which changes all 20 slots
-- of a batch each frame (ten writes, ten hides) and applies them with a moving camera, and
-- Game.StressReference, which does the same with individual calls.
-- Prints one line per frame: "S <Stress> <native routine> <StressReference>", in master cycles.
local prg = emu.memType.snesPrgRom
local function label(name)
  local found = emu.getLabelAddress(name)
  if found == nil then print("error: label " .. name) emu.stop(2) end
  return found
end

-- PRG offset of the instruction after the call to target inside caller.
local function callExit(target, caller)
  local t = label(target).address
  local c = label(caller).address
  local bank, addr = t >> 15, 0x8000 | (t & 0x7fff)
  for o = c, c + 0x2000 do
    if emu.read(o, prg) == 0x22 and emu.read(o + 1, prg) == (addr & 0xff) and emu.read(o + 2, prg) == (addr >> 8)
      and (emu.read(o + 3, prg) & 0x7f) == bank then return o + 4 end
    if emu.read(o, prg) == 0x20 and emu.read(o + 1, prg) == (addr & 0xff) and emu.read(o + 2, prg) == (addr >> 8)
      and (o >> 15) == bank then return o + 3 end
  end
  print("error: no call to " .. target .. " in " .. caller) emu.stop(3)
end

local function timer(entry, exit)
  local t = { total = 0 }
  emu.addMemoryCallback(function() t.start = emu.getState().masterClock end, emu.callbackType.exec, entry, entry, emu.cpuType.snes, prg)
  emu.addMemoryCallback(function()
    if t.start then t.total = t.total + emu.getState().masterClock - t.start t.start = nil end
  end, emu.callbackType.exec, exit, exit, emu.cpuType.snes, prg)
  return t
end
local native = timer(label("sprite_batch_apply").address, label("sprite_batch_done").address)
local call = timer(label("Game_Stress").address, callExit("Game_Stress", "Game_Main"))
local reference = label("Game_StressReference").address
local individual = timer(reference, callExit("Game_StressReference", "Game_Main"))
-- Each frame starts with StressReference: the line of the previous frame goes out there, and at the end.
local function report()
  if call.total > 0 then print("S " .. call.total .. " " .. native.total .. " " .. individual.total) end
  call.total = 0
  native.total = 0
  individual.total = 0
end
emu.addMemoryCallback(function() report() end, emu.callbackType.exec, reference, reference, emu.cpuType.snes, prg)
local frames = 0
emu.addEventCallback(function()
  frames = frames + 1
  if marked then report() emu.stop(0)
  elseif frames > 600 then print("error: the test game did not finish") emu.stop(1) end
end, emu.eventType.endFrame)
