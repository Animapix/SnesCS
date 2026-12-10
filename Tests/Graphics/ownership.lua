-- Checks the ownership of the DMA channels on the picture. The game marks the end of each step in
-- 0x7f0002; the last frame of the step is then compared. Mesen's buffer has 239 rows: screen
-- line L is row L + 7. A 5-bit component c shows as (c << 3) | (c >> 2).
-- In a diagnostic build (0x7f0004 = 1), the first overlap of step 2 must stop the ROM on step 1.
local function c8(c) return (c << 3) | (c >> 2) end
local function rgb(r, g, b) return (c8(r) << 16) | (c8(g) << 8) | c8(b) end
local GREEN, RED, BLUE = rgb(0, 31, 0), rgb(31, 0, 0), rgb(0, 0, 31)

local last, lastStep, failed, verified = nil, -1, nil, 0
local function check(step, ok, what)
  if not ok and not failed then failed = step print("step " .. step .. ": " .. what) end
end

local function verify(step, b)
  verified = verified + 1
  local function px(x, line) return b[(line + 7) * 256 + x + 1] & 0xffffff end
  -- First x of the green stripe of BG1 on a line, or -1.
  local function stripe(line)
    for x = 0, 255 do
      if px(x, line) == GREEN and px((x + 255) % 256, line) ~= GREEN then return x end
    end
    return -1
  end
  local fails = emu.read(0x7f0003, emu.memType.snesMemory)
  check(step, fails == 0, fails .. " failed checks in the game")
  check(step, px(128, 0) == RED, "gradient: red above it")
  check(step, px(128, 223) == BLUE, "gradient: blue below it")
  check(step, stripe(50) == 0, "queued color 1 on BG1")
  if step == 1 then
    check(1, stripe(99) == 0, "game HDMA: BG1 shown above line 100")
    check(1, stripe(100) == -1, "game HDMA: BG1 hidden from line 100")
  elseif step == 2 then
    check(2, stripe(150) == 0, "game channel released: BG1 shown again")
  end
end

local diagnostic = nil
local frames, stuck = 0, 0
emu.addEventCallback(function()
  frames = frames + 1
  diagnostic = diagnostic or emu.read(0x7f0004, emu.memType.snesMemory)
  local step = emu.read(0x7f0002, emu.memType.snesMemory)
  if last and step ~= lastStep and step >= 1 and step <= 2 and step == lastStep + 1 then verify(step, last) end
  if failed then emu.stop(failed) end
  if diagnostic == 1 then
    if step > 1 then print("diagnostic build: the overlap did not stop the ROM") emu.stop(7) end
    if step == 1 then stuck = stuck + 1 end
    -- Step 2 takes a few frames without overlap checks: 200 frames on step 1 means a stop.
    if stuck > 200 then
      -- The safety stop: HDMA off, no layer, red backdrop on the whole screen.
      local b = emu.getScreenBuffer()
      for _, l in ipairs({0, 50, 150, 223}) do
        if (b[(l + 7) * 256 + 129] & 0xffffff) ~= RED then print("stop screen not red at line " .. l) emu.stop(6) end
      end
      emu.stop(verified == 1 and 0 or 8)
    end
  elseif step == 2 and lastStep == 1 then
    emu.stop(verified == 2 and 0 or 8)
  end
  last = emu.getScreenBuffer()
  lastStep = step
  if frames > 900 then emu.stop(9) end
end, emu.eventType.endFrame)
