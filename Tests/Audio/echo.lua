-- A 64 ms echo: 4 steps of 2 KB at $DF00-$FEFF, below the IPL window.
local first, last = 0xdf00, 0xfeff
local function ram(address) return emu.read(address, emu.memType.spcRam) end
local function dsp(register) return emu.read(register, emu.memType.spcDspRegisters) end
-- The samples, the directory and the driver: they must not change when the echo runs.
local function samples()
    local sum = 0
    for address = 0x0200, first - 1 do sum = (sum * 31 + ram(address)) % 1000000007 end
    return sum
end
local before, frames, playing = nil, 0, nil
emu.addMemoryCallback(function(_, value)
    if value == 1 then before = samples() end
    if value == 2 then
        -- The buffer is silent before any sound goes into it.
        for address = first, last do if ram(address) ~= 0 then emu.stop(2) return end end
    end
    if value == 3 then playing = 0 end
end, emu.callbackType.write, 0x7f0000, 0x7f0000)
emu.addEventCallback(function()
    frames = frames + 1
    if playing then playing = playing + 1 end
    if playing == 30 then
        if dsp(0x6d) ~= 0xdf or dsp(0x7d) ~= 4 or (dsp(0x6c) & 0x20) ~= 0 then emu.stop(3) return end
        if dsp(0x2c) ~= 90 or dsp(0x3c) ~= 90 or dsp(0x0d) ~= 100 or dsp(0x4d) ~= 128 or dsp(0x0f) ~= 127 then emu.stop(4) return end
        local echoed = 0
        for address = first, last do if ram(address) ~= 0 then echoed = echoed + 1 end end
        if echoed < 256 then emu.stop(5) return end
        if before == nil or samples() ~= before then emu.stop(6) return end
        emu.stop(0)
    elseif frames > 600 then emu.stop(1) end
end, emu.eventType.endFrame)
