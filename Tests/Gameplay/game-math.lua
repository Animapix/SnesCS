-- Compares GameMath with exact references once the game has written its results (0x7f0002 = 1).
-- Angle: within one step of round(atan2(dy, dx) × 128 / pi). Distance: within 1 % plus one unit
-- of sqrt(dx² + dy²), exact on the axes. Sqrt: exact, rounded down; 0 for a negative value.
local function i32(a)
  local v = 0
  for k = 3, 0, -1 do v = v * 256 + emu.read(a + k, emu.memType.snesMemory) end
  if v >= 2147483648 then v = v - 4294967296 end
  return v
end

local frames = 0
emu.addEventCallback(function()
  frames = frames + 1
  if frames > 900 then print("timeout") emu.stop(9) end
  if emu.read(0x7f0002, emu.memType.snesMemory) ~= 1 then return end

  local fails = emu.read(0x7f0003, emu.memType.snesMemory)
  if fails ~= 0 then print(fails .. " failed checks in the game") emu.stop(1) return end

  local worstAngle, worstDistance, failed = 0, 0, nil
  for i = 0, 1023 do
    local a = 0x7f1000 + i * 16
    local dx, dy, angle, distance = i32(a), i32(a + 4), i32(a + 8), i32(a + 12)
    local exact = math.atan(dy, dx) * 128 / math.pi
    local ref = math.floor(exact + 0.5) % 256
    local gap = math.abs(angle - ref)
    if gap > 128 then gap = 256 - gap end
    if gap > 1 or angle < 0 or angle > 255 then
      print(string.format("angle (%d, %d): %d, expected %d", dx, dy, angle, ref)) failed = failed or 2 end
    local delta = math.abs(angle - exact % 256)
    if delta > 128 then delta = 256 - delta end
    if delta > worstAngle then worstAngle = delta end

    local length = math.sqrt(dx * dx + dy * dy)
    if math.abs(distance - length) > 1 + length / 100 then
      print(string.format("distance (%d, %d): %d, expected %.1f", dx, dy, distance, length)) failed = failed or 3 end
    if (dx == 0 or dy == 0) and distance ~= math.abs(dx + dy) then
      print(string.format("distance on an axis (%d, %d): %d", dx, dy, distance)) failed = failed or 4 end
    if length > 1000 and math.abs(distance - length) / length > worstDistance then
      worstDistance = math.abs(distance - length) / length end
  end

  for i = 0, 24 do
    local a = 0x7f6000 + i * 8
    local value, root = i32(a), i32(a + 4)
    local ok
    if value < 0 then ok = root == 0
    else ok = root >= 0 and root * root <= value and (root + 1) * (root + 1) > value end
    if not ok then print(string.format("sqrt(%d): %d", value, root)) failed = failed or 5 end
  end

  print(string.format("worst angle %.2f steps, worst distance %.2f %% above 1000", worstAngle, worstDistance * 100))
  emu.stop(failed or 0)
end, emu.eventType.endFrame)
