-- Prints the master cycles of each pattern of Bench/Patterns/Game.cs, without the marker cost.
local clocks = {}
emu.addMemoryCallback(function(_, value)
  clocks[value] = emu.getState().masterClock
  if value == 99 then
    local marker = clocks[2] - clocks[1]
    local k = 2
    while clocks[k + 1] ~= nil do
      print("pattern " .. (k - 1) .. " " .. (clocks[k + 1] - clocks[k] - marker))
      k = k + 1
    end
    emu.stop(0)
  end
end, emu.callbackType.write, 0x7f0000, 0x7f0000)
local frames = 0
emu.addEventCallback(function()
  frames = frames + 1
  if frames > 600 then emu.stop(2) end
end, emu.eventType.endFrame)
