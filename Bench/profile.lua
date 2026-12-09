-- Counts the master cycles spent at each CPU address while the game plays by itself
-- (same inputs as frame-load.lua), then prints "address cycles" for every address used.
-- Bench/Bench.ps1 -Profile groups them by method with snes-code.json.
local warmup, measured = 120, 120
local frame = 0
local cycles = {}
local lastAddress, lastClock = nil, nil

emu.addMemoryCallback(function(address)
  if frame < warmup then return end
  local clock = emu.getState().masterClock
  if lastAddress ~= nil then cycles[lastAddress] = (cycles[lastAddress] or 0) + clock - lastClock end
  lastAddress, lastClock = address, clock
end, emu.callbackType.exec, 0x000000, 0xffffff)

emu.addEventCallback(function()
  local input = {}
  if frame % 150 >= 30 and frame % 150 < 36 then input.start = true end
  if frame >= 60 then input.right = true end
  if frame >= 60 and frame % 40 < 10 then input.b = true end
  emu.setInput(input, 0)
end, emu.eventType.inputPolled)

emu.addEventCallback(function()
  frame = frame + 1
  if frame == warmup + measured then
    print("frames " .. measured)
    for address, count in pairs(cycles) do print(string.format("%06x %d", address, count)) end
    emu.stop(0)
  end
end, emu.eventType.endFrame)
