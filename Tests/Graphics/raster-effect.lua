-- Checks RasterEffect on the picture, line by line. The game marks the end of each step in
-- 0x7f0002; the last frame of the step is then compared. Mesen's buffer has 239 rows: screen
-- line L is row L + 7. A 5-bit component c shows as (c << 3) | (c >> 2).
local function c8(c) return (c << 3) | (c >> 2) end
local function rgb(r, g, b) return (c8(r) << 16) | (c8(g) << 8) | c8(b) end
local WHITE, BLACK, RED, BLUE = 0xffffff, 0, rgb(31, 0, 0), rgb(0, 0, 31)

-- The gradient of step 1, computed like RasterEffect: steps in 1/256, rounded.
local function gradient(i)
  local step = (31 << 8) // 63
  local red = (31 << 8) + 128 - step * i
  local blue = 128 + step * i
  return rgb(red >> 8, 0, blue >> 8)
end

local last, lastStep, failed, verified = nil, -1, nil, 0
local function check(step, ok, what)
  if not ok and not failed then failed = step print("step " .. step .. ": " .. what) end
end

local function verify(step, b)
  verified = verified + 1
  local function px(x, line) return b[(line + 7) * 256 + x + 1] & 0xffffff end
  -- First x of the white stripe of BG1 on a line, or -1.
  local function stripe(line)
    for x = 0, 255 do
      if px(x, line) == WHITE and px((x + 255) % 256, line) ~= WHITE then return x end
    end
    return -1
  end
  local function dark(line)
    local first, final = -1, -1
    for x = 0, 255 do if px(x, line) == BLACK then if first < 0 then first = x end final = x end end
    return first .. "-" .. final
  end
  if step == 1 then
    for _, l in ipairs({0, 31}) do check(1, px(128, l) == RED, "red above the gradient, line " .. l) end
    for _, i in ipairs({0, 17, 40, 62}) do check(1, px(128, 32 + i) == gradient(i), "gradient line " .. (32 + i)) end
    for _, l in ipairs({95, 223}) do check(1, px(128, l) == BLUE, "blue below the gradient, line " .. l) end
    check(1, stripe(0) == 0, "white stripe: color 1 kept")
  elseif step == 2 then
    for l, x in pairs({[0] = 0, [49] = 0, [50] = 240, [99] = 240, [100] = 156, [223] = 156}) do
      check(2, stripe(l) == x, "band scroll, line " .. l .. ": " .. stripe(l)) end
  elseif step == 3 then
    -- Line 116 reaches the top of the wave, line 124 its bottom: shifts 0, 1, 8, 5, 0, -6, -8.
    for l, x in pairs({[0] = 0, [99] = 0, [100] = 0, [101] = 255, [108] = 248, [112] = 251, [116] = 0, [120] = 6, [124] = 8, [150] = 0, [223] = 0}) do
      check(3, stripe(l) == x, "wave, line " .. l .. ": " .. stripe(l)) end
  elseif step == 4 then
    for l, x in pairs({[0] = 224, [99] = 224, [100] = 216, [108] = 224, [116] = 232, [150] = 224, [223] = 224}) do
      check(4, stripe(l) == x, "moved wave, line " .. l .. ": " .. stripe(l)) end
  elseif step == 5 then
    for l, span in pairs({[71] = "-1--1", [72] = "122-134", [73] = "118-138", [112] = "88-168", [152] = "122-134", [153] = "-1--1"}) do
      check(5, dark(l) == span, "disc, line " .. l .. ": " .. dark(l)) end
  elseif step == 6 then
    for l, black in pairs({[0] = true, [15] = true, [16] = false, [207] = false, [208] = true, [223] = true}) do
      check(6, (px(128, l) == BLACK) == black, "bands, line " .. l) end
  elseif step == 7 then
    check(7, stripe(99) == 0, "BG1 shown above line 100")
    check(7, stripe(100) == -1, "BG1 hidden from line 100")
    check(7, emu.read(0x7f0003, emu.memType.snesMemory) == 0, "channel checks of the game")
  end
end

local frames = 0
emu.addEventCallback(function()
  frames = frames + 1
  local step = emu.read(0x7f0002, emu.memType.snesMemory)
  if last and step ~= lastStep and step >= 1 and step <= 7 and step == lastStep + 1 then verify(step, last) end
  if failed then emu.stop(failed) end
  -- Every step must have been compared: a missed transition fails the run.
  if step == 7 and lastStep == 6 then emu.stop(verified == 7 and 0 or 8) end
  last = emu.getScreenBuffer()
  lastStep = step
  if frames > 900 then emu.stop(9) end
end, emu.eventType.endFrame)
