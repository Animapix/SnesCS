-- Takes VRAM and CGRAM right after each Draw of Tiled.cs.txt and checks that the Tiled layers draw exactly what the
-- LDtk layer draws, flips included.
local snapshots = {}
local function snapshot()
  local s = {}
  for i = 0, 0xffff do s[#s + 1] = emu.read(i, emu.memType.snesVideoRam) end
  for i = 0, 0x1ff do s[#s + 1] = emu.read(i, emu.memType.snesCgRam) end
  return s
end
emu.addMemoryCallback(function(_, value) if value ~= 0 then snapshots[value] = snapshot() end end,
  emu.callbackType.write, 0x7f0002, 0x7f0002)
local frames = 0
emu.addEventCallback(function()
  frames = frames + 1
  local m = emu.memType.snesMemory
  local failed = emu.read(0x7f0001, m)
  if failed ~= 0 then print("failed check " .. failed) emu.stop(failed) return end
  if emu.read(0x7f0000, m) ~= 0xaa then
    if frames > 300 then print("timeout") emu.stop(1) end
    return
  end
  for step = 2, 3 do
    if not snapshots[step] then print("no snapshot " .. step) emu.stop(2) return end
    for i = 1, #snapshots[1] do
      if snapshots[1][i] ~= snapshots[step][i] then
        print(string.format("draw %d differs from LDtk at %s 0x%04x", step, i <= 0x10000 and "VRAM" or "CGRAM", (i - 1) & 0xffff))
        emu.stop(3) return
      end
    end
  end
  -- The flipped tiles really carry their flip bits: some BG1 map entry has bit 14 (x) and one has bit 15 (y).
  local x, y = false, false
  for i = 1, 0x10000, 2 do
    local high = snapshots[1][i + 1]
    if high & 0x40 ~= 0 then x = true end
    if high & 0x80 ~= 0 then y = true end
  end
  if not (x and y) then print("no flipped entry") emu.stop(4) return end
  print("Tiled and LDtk layers match")
  emu.stop(0)
end, emu.eventType.endFrame)
