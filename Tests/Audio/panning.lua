local regs, attacks = {}, {}
local pass, phase, afterMusic, stops = 0, 0, false, 0
local ok = true
local swept = 0
emu.addMemoryCallback(function(_, v)
    local r = emu.read(0xf2, emu.memType.spcMemory)
    regs[r] = v
    if r == 0x4c and (v == 64 or v == 128) then
        local b = v == 64 and 0x60 or 0x70
        if phase == 6 then
            local pan = swept - 129
            local l, right = regs[b], regs[b+1]
            if swept < 259 then
                local balance = math.max(-128, math.min(128, pan))
                local gain = (79 * (128 - math.abs(balance)) + 64) // 128
                ok = ok and v == 64 and l == (balance > 0 and gain or 79)
                    and right == (balance < 0 and gain or 79)
            elseif swept == 259 then ok = ok and v == 128 and l == 127 and right == 0
            else ok = ok and v == 128 and l == 0 and right == 0 end
            swept = swept + 1
            return
        end
        local l = pass == 2 and v == 64 and 0 or 80
        local right = pass == 2 and v == 128 and 0 or 80
        ok = ok and phase == 2 and regs[b] == l and regs[b+1] == right
        ok = ok and regs[b+2]+256*regs[b+3] == (v==64 and 4096 or 2048)
        attacks[#attacks+1] = v
    elseif r == 0x5c and v ~= 0 and phase == 3 then
        stops = stops | v
    elseif phase == 4 then
        if r == 0x5c and (v & 192) ~= 0 then ok = false end
        if r == 0x4c and v > 0 and v < 64 then afterMusic = true end
    end
end,emu.callbackType.write,0xf3,0xf3,emu.cpuType.spc,emu.memType.spcMemory)
emu.addMemoryCallback(function(_, m)
    phase = m
    if m == 1 then pass=pass+1; attacks={}; stops=0; afterMusic=false end
    if m == 3 then ok = ok and table.concat(attacks,",")=="128,64" end
    if m == 4 then ok = ok and stops==128 end
    if m == 5 then ok = ok and afterMusic and regs[0x60]==80 and regs[0x61]==40 end
    if m == 7 then emu.stop(ok and pass==2 and swept==261 and 0 or 1) end
end,emu.callbackType.write,0x7f0000,0x7f0000)
