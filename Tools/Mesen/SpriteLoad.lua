-- SPDX-License-Identifier: MPL-2.0
-- SnesCS sprite load monitor for Mesen 2. Open in the Script Window.
-- Sample the hardware OAM that was actually displayed, including manual slots.
local monitor = { missed = 0, armed = false, uploads = 0 }
local widths  = {8,8,8,16,16,32,16,16, 16,32,64,32,64,64,32,32}
local heights = {8,8,8,16,16,32,32,32, 16,32,64,32,64,64,64,32}
local ram = emu.memType.snesSpriteRam

local function measure(state)
    local lines = state["ppu.overscanMode"] and 239 or 224
    local objects, strips = {}, {}
    for y = 0, lines-1 do objects[y], strips[y] = 0, 0 end
    local sample = { prepared=0, slots=0, objects=0, strips=0, objectLine=0, stripLine=0,
        rangeOver=state["ppu.rangeOver"], timeOver=state["ppu.timeOver"] }
    for slot = 0,127 do
        local high = emu.read(512 + slot//4, ram) >> ((slot%4)*2)
        local x = emu.read(slot*4, ram) - ((high & 1)*256)
        local top = emu.read(slot*4+1, ram)
        local index = state["ppu.oamMode"] + ((high & 2)*4) + 1
        local width, height = widths[index], heights[index]
        -- The PPU fetches the full width at X=-256 even though no pixels appear.
        local fetchX = x == -256 and 0 or x
        local columns = 0
        for offset = 0,width-1,8 do
            local left = fetchX + offset
            if left < 256 and left+8 > 0 then columns = columns+1 end
        end
        local counted = false
        if columns > 0 then
            for row = 0,height-1 do
                local y = (top+row) % 256
                if y < lines then
                    objects[y] = objects[y]+1
                    strips[y] = strips[y]+columns
                    counted = true
                end
            end
        end
        if counted then sample.slots = sample.slots+1 end
        -- InitializeBlank and HideSprite park entries differently. An OAM
        -- snapshot cannot distinguish a game intentionally writing a parked pose.
        if counted or not (top == 224 and (x == -128 or x == 0)) then
            sample.prepared = sample.prepared+1
        end
    end
    for y = 0,lines-1 do
        if objects[y] > sample.objects then sample.objects, sample.objectLine = objects[y], y end
        if strips[y] > sample.strips then sample.strips, sample.stripLine = strips[y], y end
    end
    return sample
end

-- Identify the SDK's full channel-0 shadow OAM upload, independent of ROM layout.
emu.addMemoryCallback(function(_, value)
    if value & 1 == 0 then return end
    local s = emu.getState()
    local ch = "dmaController.channel[0]."
    if s[ch.."srcBank"] == 0 and s[ch.."srcAddress"] == 0x0200 and
       s[ch.."transferSize"] == 544 and s[ch.."destAddress"] == 4 and
       s[ch.."transferMode"] == 0 and not s[ch.."invertDirection"] then
        monitor.uploads = monitor.uploads+1
    end
end, emu.callbackType.write, 0x420b, 0x420b)

emu.addEventCallback(function()
    local s = emu.getState()
    if s["ppu.forcedBlank"] then
        monitor.armed, monitor.uploads, monitor.sample = false, 0, nil
        return
    end
    if monitor.armed and monitor.uploads == 0 then monitor.missed = monitor.missed+1 end
    monitor.armed = monitor.armed or monitor.uploads > 0
    monitor.uploads = 0
    if s["ppu.objInterlace"] then
        monitor.sample = nil
        emu.drawString(2, 2, "OBJ interlace: estimate unavailable", 0xffffff, 0)
        return
    end
    local m = measure(s)
    monitor.sample = m
    emu.drawString(2, 2, string.format("OAM %d/128 (%d in range)", m.prepared, m.slots), 0xffffff, 0)
    emu.drawString(2, 12, string.format("OBJ %d/32 @Y%d   8px %d/34 @Y%d",
        m.objects, m.objectLine, m.strips, m.stripLine), 0xffffff, 0)
    emu.drawString(2, 22, string.format("Range:%d Time:%d   No SDK update:%d",
        m.rangeOver and 1 or 0, m.timeOver and 1 or 0, monitor.missed), 0xffffff, 0)
end, emu.eventType.endFrame)
