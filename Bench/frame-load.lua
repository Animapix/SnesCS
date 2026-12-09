-- Measures the CPU time a SnesCS game spends outside SnesConsole.WaitForFrame, frame by frame.
-- The script finds the SDK wait routine (Native/console.asm, label frame) in the ROM and
-- times from its return to its next call. The OAM upload during VBlank is not counted.
-- It plays by itself: Start for 6 frames every 150 frames (to start or restart a round),
-- right held from frame 60 and a jump every 40 frames.
local warmup, measured = 120, 600
local prg = emu.memType.snesPrgRom
-- sep #$20 / lda $4212 / bmi / lda $4212 / bpl / jsr upload
local pattern = { 0xe2, 0x20, 0xad, 0x12, 0x42, 0x30, 0xfb, 0xad, 0x12, 0x42, 0x10, 0xfb, 0x20 }
local entry = nil
for offset = 0, 0x7fff - #pattern do
  local match = true
  for i = 1, #pattern do
    if emu.read(offset + i - 1, prg) ~= pattern[i] then match = false break end
  end
  if match then entry = offset break end
end
if entry == nil then print("error: wait routine not found") emu.stop(3) return end
local exit = entry + 25 -- rep #$20 after the transfer queue and the controller wait

local returned, busy = nil, 0
local frame, firstClock = 0, nil
local loads = {}

emu.addMemoryCallback(function()
  if returned ~= nil then busy = busy + emu.getState().masterClock - returned end
  returned = nil
end, emu.callbackType.exec, entry, entry, emu.cpuType.snes, prg)
emu.addMemoryCallback(function()
  returned = emu.getState().masterClock
end, emu.callbackType.exec, exit, exit, emu.cpuType.snes, prg)

emu.addEventCallback(function()
  local input = {}
  if frame % 150 >= 30 and frame % 150 < 36 then input.start = true end
  if frame >= 60 then input.right = true end
  if frame >= 60 and frame % 40 < 10 then input.b = true end
  emu.setInput(input, 0)
end, emu.eventType.inputPolled)

emu.addEventCallback(function()
  frame = frame + 1
  if frame == warmup then firstClock = emu.getState().masterClock end
  if frame > warmup then loads[#loads + 1] = busy end
  busy = 0
  if frame == warmup + measured then
    local length = (emu.getState().masterClock - firstClock) / measured
    local total, worst, over = 0, 0, 0
    for _, load in ipairs(loads) do
      total = total + load
      if load > worst then worst = load end
      if load > length then over = over + 1 end
    end
    print("frame " .. math.floor(length))
    print("average " .. math.floor(total / measured))
    print("worst " .. worst)
    print("over " .. over)
    emu.stop(0)
  end
end, emu.eventType.endFrame)
