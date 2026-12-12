-- UniformActiveArea bench: turns the marks of Jump/Game.cs into master cycles.
-- Prints "T <scenario> <query cycles> <read cycles>" per query, with the cost of the marks removed,
-- then "R <checked queries> <failures> <first failing query> <code>".
local wram = emu.memType.snesWorkRam
local starts, base, scenario, query = {}, nil, 0, nil
local function read16(offset) return emu.read(offset, wram) | (emu.read(offset + 1, wram) << 8) end
emu.addMemoryCallback(function(address, value)
  local clock = emu.getState()["masterClock"]
  if value == 99 then
    print(string.format("R %d %d %d %d", read16(0x12000), read16(0x12002), read16(0x12004), read16(0x12006)))
    emu.stop(0)
  elseif value % 2 == 1 then
    starts[value] = clock
  elseif value == 2 then
    base = clock - starts[1]
  elseif value == 16 then
    print(string.format("T %d %d %d %d", scenario, query, clock - starts[15] - base, emu.read(0x12012, wram)))
  else
    scenario = value - 1
    query = clock - starts[value - 1] - base
  end
end, emu.callbackType.write, 0x7f2010)
