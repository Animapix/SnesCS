local frame, page, last, overhead, cost = 0, 0, 0, 0, 0
local charset = " !à#âäçéèêëî,-.ï0123456789:ôöùû?üA€CDEFGHI»ÙLMNOP’RSTU…ÛŒÆ«ÿœæÀÂÇabcdefghijklmnopqrstuvwxyzÉÈÊÎÔ"
local glyphs, index = {}, 0
for _, code in utf8.codes(charset) do glyphs[utf8.char(code)] = index; index = index + 1 end
local function encode(text)
    local out = {}
    for _, code in utf8.codes(text) do out[#out + 1] = string.char(32 + (glyphs[utf8.char(code)] or 31)) end
    return table.concat(out)
end
local pages = {
    {"Café closed. The", "colour of the door", "is grey."},
    {"Look by the bridge.", "", ""},
    {"The door is locked.", "Have you seen a key?", "Look by the bridge."},
    {"It may be there.", "", ""},
    {"The key!", "The door is open.", ""},
    {"Found the key!", "The café is open.", ""}
}
emu.addEventCallback(function() frame=frame+1 end, emu.eventType.endFrame)
emu.addMemoryCallback(function()
    return ((frame>=45 and frame<=49) or frame==85 or frame==105) and 128 or 0
end,emu.callbackType.read,0x4218,0x4218)
emu.addMemoryCallback(function()
    return (frame==65 or frame==125) and 32 or 0
end,emu.callbackType.read,0x4219,0x4219)
emu.addMemoryCallback(function(_, marker)
    local now=emu.getState().masterClock
    if marker==1 then last=now; return end
    if marker==2 then overhead=now-last; last=now; return end
    if marker==3 then cost=now-last-overhead; return end
    if marker~=4 then return end
    page=page+1
    for row,line in ipairs(pages[page]) do
        line=encode(line)
        for col=1,20 do
            local address=2*(0x4000+(9+row)*32+5+col)
            if emu.read(address,emu.memType.snesVideoRam)~=(line:byte(col) or 32)-32 or
               emu.read(address+1,emu.memType.snesVideoRam)~=0 then emu.stop(100*page+row);return end
        end
    end
    emu.log("Page "..page.." lookup master clocks "..cost)
    if page==6 then emu.stop(0) end
end,emu.callbackType.write,0x7f0000,0x7f0000)
