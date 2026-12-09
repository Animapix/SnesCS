-- Compare every intermediate tilemap to the expected visible prefix.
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
    {"The key!", "The door is open.", ""}
}
local page, age, letters, complete, start, overhead, peak = 0, 0, 0, false, 0, 0, 0
local lastAge
local function check()
    local seen=0
    for row,line in ipairs(pages[page]) do
        line=encode(line)
        for col=1,20 do
            local code=line:byte(col) or 32
            if code~=32 then seen=seen+1 end
            if not complete and seen>letters then code=32 end
            local addr=2*(0x4000+(9+row)*32+5+col)
            if emu.read(addr,emu.memType.snesVideoRam)~=code-32 or emu.read(addr+1,emu.memType.snesVideoRam)~=0 then
                emu.stop(1000*page+row*100+col); return
            end
        end
    end
end
emu.addEventCallback(function() age=age+1 end,emu.eventType.endFrame)
emu.addMemoryCallback(function()
    if page==1 and ((age>=22 and age<=28) or age==35) then return 128 end
    if page==3 and (age==22 or age==35) then return 128 end
    if page==4 and age==100 then return 128 end
    return 0
end,emu.callbackType.read,0x4218,0x4218)
emu.addMemoryCallback(function()
    if page==2 and age==12 then return 32 end
    if page==4 and age==3 then return 8 end
    return 0
end,emu.callbackType.read,0x4219,0x4219)
emu.addMemoryCallback(function(_, marker)
    local now=emu.getState().masterClock
    if marker==1 then start=now;return end
    if marker==2 then overhead=now-start;start=now;return end
    if marker==4 then
        if (page==1 or page==3) and (not complete or age<35) then emu.stop(11);return end
        if page==4 and (complete or letters~=#("Itmaybethere.")) then emu.stop(12);return end
        page=page+1;age=0;letters=0;complete=false;lastAge=nil
        check()
        if page==5 then emu.log("Peak glyph clocks "..peak);emu.stop(0) end
    elseif marker==3 then
        if complete then emu.stop(13);return end
        if lastAge and (page==1 or (page==4 and letters>=4)) and
           age-lastAge~=(page==1 and 3 or 2) then emu.stop(14);return end
        lastAge=age
        letters=letters+1
        peak=math.max(peak,now-start-overhead)
        check()
    elseif marker==5 then
        if letters==0 or complete then emu.stop(15);return end
        complete=true;check()
    end
end,emu.callbackType.write,0x7f0000,0x7f0000)
