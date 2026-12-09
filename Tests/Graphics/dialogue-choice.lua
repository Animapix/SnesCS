-- The automated route answers No in British English and yes in American English,
-- with held A on both final question pages. X replaces the loaded tile graphics in-place.
local page, age, reveal, menus, fonts = 0, 0, 0, 0, 0
local pages = {
 {"Is the café open?", "Near the grey oak.", "The door is locked."},
 {"Open the door?"}, {"Stay a while."}, {"you stay here."},
 {"where is the key?", "Near the oak.", "The door is locked."},
 {"Open the door?"}, {"The door is open."}
}
local clocks, heap, normal = {}, {}, {}
local vram = emu.memType.snesVideoRam
local charset = " !à#âäçéèêëî,-.ï0123456789:ôöùû?üA€CDEFGHI»ÙLMNOP’RSTU…ÛŒÆ«ÿœæÀÂÇabcdefghijklmnopqrstuvwxyzÉÈÊÎÔ"
local glyphs, index = {}, 0
for _, code in utf8.codes(charset) do glyphs[utf8.char(code)] = index; index = index + 1 end
local function encode(text)
    local out = {}
    for _, code in utf8.codes(text) do out[#out + 1] = string.char(32 + (glyphs[utf8.char(code)] or 31)) end
    return table.concat(out)
end
local function row(x,y,width,line)
    line=encode(line)
    for i=1,width do
        local a=2*(0x4000+32*y+x+i-1)
        if emu.read(a,vram)~=(line:byte(i) or 32)-32 or emu.read(a+1,vram)~=0 then
            emu.stop(10000+1000*page+32*y+i);return
        end
    end
end
local function checkPage()
    for i=1,3 do row(6,8+i,20,pages[page][i] or "") end
end
emu.addEventCallback(function() age=age+1 end,emu.eventType.endFrame)
emu.addMemoryCallback(function()
    if (page==1 or page==5) and age==25 then return 64 end -- X
    if age>=12 and age<=29 and (page==2 or page==6) then return 128 end
    if age==12 or ((page==1 or page==4 or page==5) and age==36) or
       ((page==2 or page==6) and age==48) then return 128 end
    return 0
end,emu.callbackType.read,0x4218,0x4218)
emu.addMemoryCallback(function()
    if page==2 and age==36 then return 4 end -- Down
    if page==3 and age==30 then return 32 end -- Select
    return 0
end,emu.callbackType.read,0x4219,0x4219)
emu.addMemoryCallback(function(_,m)
    if m>=40 and m<=42 then
        local w=emu.memType.snesWorkRam
        heap[m]=emu.read(4,w)+256*emu.read(5,w)
    elseif m>=50 then
        clocks[m]=emu.getState().masterClock
        if m==53 then row(6,9,20,"See you at the café.") end
    elseif m==1 then
        if (page==2 or page==6) and age<48 then emu.stop(8);return end
        page=page+1;age=0
        row(6,7,2,page<4 and "EN" or "US")
        if page==1 then
            for i=0,3071 do normal[i]=emu.read(0x4000+i,vram) end
        end
    elseif m==2 then
        reveal=reveal+1
        checkPage()
        if page==7 then
            if reveal~=7 or menus~=2 or fonts~=2 then emu.stop(9);return end
            if heap[42]~=emu.read(4,emu.memType.snesWorkRam)+256*emu.read(5,emu.memType.snesWorkRam) then emu.stop(10);return end
            local overhead=clocks[51]-clocks[50]
            local layout=clocks[52]-clocks[51]-overhead
            local draw=clocks[53]-clocks[52]-overhead
            emu.log("layout="..layout.." draw="..draw.." catalogHeap="..(heap[41]-heap[40]).." bufferHeap="..(heap[42]-heap[41]))
            emu.stop(0)
        end
    elseif m==3 or m==4 then
        if page~=2 and page~=6 then emu.stop(6);return end
        if m==3 then menus=menus+1 end
        row(4,14,2,m==3 and "-" or "")
        row(4,15,2,m==3 and "" or "-")
        row(6,14,5,page==2 and "Sure" or "yes")
        row(6,15,5,"No")
    elseif m==30 or m==31 then
        fonts=fonts+1
        -- Check every row of every tile against the bitmap transformation.
        -- The two fonts use the same palette and one foreground bitplane.
        for i=0,3071 do
            local expected=normal[i]
            if m==31 then expected=expected | (expected >> 1) end
            if emu.read(0x4000+i,vram)~=expected then emu.stop(7);return end
        end
        checkPage()
    end
end,emu.callbackType.write,0x7f0000,0x7f0000)
