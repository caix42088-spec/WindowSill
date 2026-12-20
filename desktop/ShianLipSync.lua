-- The only data leaving SV is a short, local animation frame. No lyrics or audio.
function getClientInfo()
    return {name="诗岸口型同步", category="Shian", author="WindowSill",
            versionNumber=1, minEditorVersion=0x020000}
end

local base = (os.getenv("LOCALAPPDATA") or "") .. "/WindowSill/sv-lips."
local cache, tick = {}, 0
local function emit(state, opening, form, track, mapped)
    local f = io.open(base.."frame", "wb")
    if not f then return false end
    local ok = f:write(string.format("S1 %d %d %d %d %d %d\n", tick, state,
        math.floor(opening*1000), math.floor(form*1000), track, mapped))
    f:close()
    return ok
end

-- Vowels determine jaw opening and lip spread. SV provides symbols, not
-- rendered phoneme boundaries, so consonant and final timings are estimates.
local function pose(ph, age, duration)
    local s = (ph or ""):lower():gsub("%d","")
    local first = s:match("^%s*(%S+)") or ""
    local last = s:match("(%S+)%s*$") or ""
    local open,form = .61,0
    if s:find("a") then open,form=.94,.08
    elseif s:find("o") then open,form=.73,-.64
    elseif s:find("[uvy]") then open,form=.39,-.65
    elseif s:find("e") or s:find("@") then open,form=.62,.22
    elseif s:find("i") then open,form=.35,.70 end
    local tail = duration-age
    local start = math.min(.065,duration*.23)
    if first:match("^[bpm]") and age<start then return 0,0 end
    if first:match("^[fvszhx]") and age<start then return .18,.32 end
    if last:match("n[g]?$") or last=="m" then
        open=open*(1-.57*math.max(0,1-tail/math.min(.10,duration*.32)))
    end
    local edge=math.min(.036,duration*.22)
    return open*math.min(1,.38+age/edge,.25+tail/edge),form
end

local function sample()
    local pb=SV:getPlayback()
    local status=pb:getStatus()
    if status~="playing" and status~="looping" then
        cache={}
        return 0,0,0,0,0
    end
    local project=SV:getProject()
    local axis=project:getTimeAxis()
    local seconds=pb:getPlayhead()
    local t=axis:getBlickFromSeconds(seconds)
    local editor=SV:getMainEditor()
    local ok,track=pcall(function() return editor:getCurrentTrack() end)
    if not ok or not track then track=project:getTrack(1) end
    local index=track:getIndexInParent()
    local audible=true
    pcall(function()
        local mix=track:getMixer()
        if mix:isMuted() then audible=false
        elseif not mix:isSolo() then
            for i=1,project:getNumTracks() do
                if project:getTrack(i):getMixer():isSolo() then audible=false;break end
            end
        end
    end)
    if not audible then return 1,0,0,index,0 end
    local best,spread,mapped=0,0,0
    for j=1,track:getNumGroups() do
        local ref=track:getGroupReference(j)
        if not ref:isInstrumental() then
            local group=ref:getTarget()
            local offset=ref:getTimeOffset()
            local count=group:getNumNotes()
            local lo,hi=1,count
            while lo<=hi do
                local mid=math.floor((lo+hi)/2)
                if group:getNote(mid):getOnset()+offset<=t then lo=mid+1 else hi=mid-1 end
            end
            if hi>0 then
                local note=group:getNote(hi)
                local a=offset+note:getOnset()
                local b=a+note:getDuration()
                local lyric=note:getLyrics()
                if t<b and lyric~="br" and lyric~="sil" and lyric~="pau" then
                    local key=group:getUUID().."@"..offset
                    local item=cache[key]
                    if not item or item.n~=count or tick>=item.untilTick then
                        local good,phones=pcall(function() return SV:getPhonemesForGroup(ref) end)
                        local list=good and phones or {}
                        item={phones=list,n=count,untilTick=tick+(list[hi] and 42 or 6)}
                        cache[key]=item
                    end
                    local ph=note:getPhonemes() or ""
                    if ph=="" then ph=item.phones[hi] or "" end
                    local onset=axis:getSecondsFromBlick(a)
                    local length=axis:getSecondsFromBlick(b)-onset
                    if length>0 then
                        local op,form=pose(ph,math.max(0,seconds-onset),length)
                        if op>=best then best,spread,mapped=op,form,ph~="" and 1 or 0 end
                    end
                end
            end
        end
    end
    return 1,best,spread,index,mapped
end

local function poll()
    tick=tick+1
    local stop=io.open(base.."stop","rb")
    if stop then
        stop:close()
        os.remove(base.."stop")
        os.remove(base.."frame")
        SV:finish()
        return
    end
    local ok,state,op,form,index,mapped=pcall(sample)
    if not ok then
        emit(2,0,0,0,0)
        SV:showMessageBox("诗岸口型同步",tostring(state))
        SV:finish()
        return
    end
    emit(state,op,form,index,mapped)
    SV:setTimeout(state==1 and 25 or 85,poll)
end

function main()
    os.remove(base.."stop")
    if not emit(0,0,0,0,0) then
        SV:showMessageBox("诗岸口型同步","请先启动窗沿桌宠，再运行脚本。")
        SV:finish()
        return
    end
    poll()
end
