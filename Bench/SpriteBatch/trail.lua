-- Mushroom Quest jump trail: replays long diagonal falls with a moving camera,
-- times the trail code and logs the OAM after every upload.
local warmup, cycle, cycles = 120, 160, 6
local prg = emu.memType.snesPrgRom
local wram = emu.memType.snesWorkRam
local function label(name, optional)
  local found = emu.getLabelAddress(name)
  if found == nil and not optional then print("error: label " .. name) emu.stop(2) end
  return found
end
local function write32(found, value)
  for i = 0, 3 do emu.write(found.address + i, (value >> (8 * i)) & 0xff, found.memType) end
end
local function read16(found) return emu.read(found.address, found.memType) | (emu.read(found.address + 1, found.memType) << 8) end

-- PRG offset of the instruction after the call to target inside caller.
local function callExit(target, caller)
  local t = label(target).address
  local c = label(caller).address
  local bank, addr = t >> 15, 0x8000 | (t & 0x7fff)
  for o = c, c + 0x1000 do
    if emu.read(o, prg) == 0x22 and emu.read(o + 1, prg) == (addr & 0xff) and emu.read(o + 2, prg) == (addr >> 8)
      and (emu.read(o + 3, prg) & 0x7f) == bank then return o + 4 end
    if emu.read(o, prg) == 0x20 and emu.read(o + 1, prg) == (addr & 0xff) and emu.read(o + 2, prg) == (addr >> 8)
      and (o >> 15) == bank then return o + 3 end
  end
  print("error: no call to " .. target .. " in " .. caller) emu.stop(3)
end

local timers = {}
local function timer(name, entry, exit)
  local t = { start = nil, total = 0 }
  timers[name] = t
  emu.addMemoryCallback(function() t.start = emu.getState().masterClock end, emu.callbackType.exec, entry, entry, emu.cpuType.snes, prg)
  emu.addMemoryCallback(function()
    if t.start then t.total = t.total + emu.getState().masterClock - t.start t.start = nil end
  end, emu.callbackType.exec, exit, exit, emu.cpuType.snes, prg)
end
timer("draw", label("JumpTrail_Draw").address, callExit("JumpTrail_Draw", "Game_DrawScene"))
timer("sample", label("JumpTrail_Sample").address, callExit("JumpTrail_Sample", "Player_Update"))
timer("clear", label("JumpTrail_Clear").address, callExit("JumpTrail_Clear", "Player_Move"))
local native = label("sprite_batch_apply", true)
if native then timer("native", native.address, label("sprite_batch_done").address) end

-- Wait routine of the SDK (as in Bench/frame-load.lua).
local pattern = { 0xe2, 0x20, 0xad, 0x12, 0x42, 0x30, 0xfb, 0xad, 0x12, 0x42, 0x10, 0xfb, 0x20 }
local entry
for offset = 0, 0x7fff - #pattern do
  local match = true
  for i = 1, #pattern do if emu.read(offset + i - 1, prg) ~= pattern[i] then match = false break end end
  if match then entry = offset break end
end
if entry == nil then print("error: wait routine not found") emu.stop(3) return end
local exit = entry + 25

local px, py, speedY, grounded = label("Player_x"), label("Player_y"), label("Player_speedY"), label("Player_grounded")
local active = label("JumpTrail_activeCount")
local frame = 0
emu.addMemoryCallback(function()
  local f = frame - warmup
  if f >= 0 and f % cycle == 0 then
    write32(px, 1180) write32(py, 40) write32(speedY, 0) write32(grounded, 0)
  end
end, emu.callbackType.exec, label("Player_Update").address, label("Player_Update").address, emu.cpuType.snes, prg)

emu.addEventCallback(function()
  local f = frame - warmup
  local input = { right = true }
  if f >= 0 and f % cycle >= 40 and f % cycle < 52 then input.a = true end
  emu.setInput(input, 0)
end, emu.eventType.inputPolled)

-- VRAM writes by the CPU and by DMA.
local vram = 0
emu.addMemoryCallback(function() vram = vram + 1 end, emu.callbackType.write, 0x2118, 0x2119, emu.cpuType.snes, emu.memType.snesMemory)
emu.addMemoryCallback(function(address, value)
  for c = 0, 7 do
    if value & (1 << c) ~= 0 then
      local port = emu.read(0x4301 + c * 16, emu.memType.snesMemory)
      if port == 0x18 or port == 0x19 then vram = vram + 1000 end
    end
  end
end, emu.callbackType.write, 0x420b, 0x420b, emu.cpuType.snes, emu.memType.snesMemory)

local hex = {}
for i = 0, 255 do hex[i] = string.format("%02x", i) end
emu.addMemoryCallback(function()
  frame = frame + 1
  local f = frame - warmup
  if f > 0 then
    local oam, missed = {}, 0
    for i = 0, 543 do
      local b = emu.read(i, emu.memType.snesSpriteRam)
      oam[#oam + 1] = hex[b]
      if b ~= emu.read(0x200 + i, wram) then missed = missed + 1 end
    end
    local line = "F " .. f .. " active " .. read16(active) .. " vram " .. vram .. " missed " .. missed
    for _, name in ipairs({ "draw", "sample", "clear", "native" }) do
      if timers[name] then line = line .. " " .. name .. " " .. timers[name].total end
    end
    print(line .. " oam " .. table.concat(oam))
  end
  for _, t in pairs(timers) do t.total = 0 end
  vram = 0
  if f >= cycle * cycles then emu.stop(0) end
end, emu.callbackType.exec, exit, exit, emu.cpuType.snes, prg)
