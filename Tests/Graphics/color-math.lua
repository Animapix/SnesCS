-- Checks ColorMath and Windows on the picture itself. BG1 is blue on the left half, BG2 green
-- on the whole subscreen and the backdrop red. Pixels at x = 16 and 64 (BG1, window 1 spans
-- 32 to 95) and x = 192 (backdrop) must show each expected picture, in order.
-- Mesen turns a 5-bit component c into (c << 3) | (c >> 2): 31 -> ff, 15 -> 7b, 16 -> 84, 8 -> 42.
local expected = {
  {0x0000ff, 0x0000ff, 0xff0000}, -- no color math
  {0x00ffff, 0x00ffff, 0xffff00}, -- Blend Add: BG1 and backdrop plus green
  {0x007b7b, 0x007b7b, 0xff0000}, -- Blend Average: BG1 only, half blue and half green
  {0x0000ff, 0x0000ff, 0x7b0000}, -- Tint Subtract 16 red from the backdrop
  {0x0042ff, 0x0042ff, 0xff4200}, -- Tint Add 8 green to BG1 and the backdrop
  {0x0000ff, 0xff0000, 0xff0000}, -- BG1 masked inside window 1
  {0xff0000, 0x0000ff, 0xff0000}, -- BG1 masked outside window 1
  {0x0000ff, 0x0042ff, 0xff0000}, -- Tint limited to window 1
  {0x0000ff, 0x000000, 0xff0000}, -- Darken inside window 1
  {0x0000ff, 0x0000ff, 0xff0000}, -- Windows.Off
}
local step, frames = 1, 0
emu.addEventCallback(function()
  frames = frames + 1
  local b = emu.getScreenBuffer()
  local row = 100 * 256 + 1
  local e = expected[step]
  if (b[row + 16] & 0xffffff) == e[1] and (b[row + 64] & 0xffffff) == e[2] and (b[row + 192] & 0xffffff) == e[3] then
    step = step + 1
    if step > #expected then emu.stop(0) end
  end
  -- 10 settings of 10 frames each, after about 20 frames of startup.
  if frames > 200 then emu.stop(step) end
end, emu.eventType.endFrame)
