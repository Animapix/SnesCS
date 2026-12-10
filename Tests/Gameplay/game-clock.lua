-- Checks GameClock once the game has written its results (0x7f0002 = 1). The emulator counts the
-- video frames between the two markers: three seconds must last 150 frames in PAL and 180 in NTSC.
local function i32(a)
  local v = 0
  for k = 3, 0, -1 do v = v * 256 + emu.read(a + k, emu.memType.snesMemory) end
  if v >= 2147483648 then v = v - 4294967296 end
  return v
end

local frame, startFrame, endFrame = 0, nil, nil
emu.addMemoryCallback(function(_, v)
  if v == 1 then startFrame = frame elseif v == 2 then endFrame = frame end
end, emu.callbackType.write, 0x7f0010, 0x7f0010)

emu.addEventCallback(function()
  frame = frame + 1
  if frame > 900 then print("timeout") emu.stop(9) end
  if emu.read(0x7f0002, emu.memType.snesMemory) ~= 1 then return end
  local r = {}
  for i = 0, 11 do r[i + 1] = i32(0x7f1000 + i * 4) end
  local pal, duration, steps, fewest, most, position, late, lateFrames, regional, second, back =
    r[1] == 1, r[2], r[3], r[4], r[5], r[6], r[7], r[8], r[9], r[10], r[11]
  local rounded = r[12]
  local fps = pal and 50 or 60
  local measured = endFrame - startFrame
  print(string.format("%s: 3 s = %d frames (emulator %d), %d steps, %d to %d per frame, %.2f px, late %d (%d missed), regional %d",
    pal and "PAL" or "NTSC", duration, measured, steps, fewest, most, position / 256, late, lateFrames, regional))
  local failed = nil
  local function check(ok, text) if not ok then print("FAILED: " .. text) failed = failed or 1 end end
  check(duration == 3 * fps, "frames of 3 s")
  check(measured == duration, "emulator frames")
  check(steps == 180, "180 logic steps in 3 s")
  check(fewest == 1 and most == (pal and 2 or 1), "steps per frame")
  check(math.abs(position - 180 * 256) <= 256, "distance within one pixel of 180")
  check(late == 2 or (pal and late == 3), "catch-up after a missed frame")
  check(lateFrames == 1, "one missed frame")
  check(regional == 11, "one step per frame in regional mode")
  check(second == fps, "frames for one second")
  check(back == (pal and -307 or -256), "negative speed")
  check(rounded == (pal and 461 or 384), "speed rounded to the nearest")
  emu.stop(failed or 0)
end, emu.eventType.endFrame)
